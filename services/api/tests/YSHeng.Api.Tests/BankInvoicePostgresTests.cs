using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class BankInvoicePostgresTests
{
    [BankInvoicePostgresFact]
    public async Task Confirmed_unrecorded_bank_debt_replaces_only_the_reviewed_open_historical_record()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(connection.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", connection.Database);
        var database = "settlement_test_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(connection.ConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        connection.Database = database;
        await using var factory = new BankInvoiceFactory(connection.ConnectionString);
        using var boss = factory.CreateClient();
        using var anonymous = factory.CreateClient(new() { AllowAutoRedirect = false });
        await LoginAsync(boss, "bank-copy-admin@example.test");
        using (var setup = await boss.PostAsJsonAsync("/api/admin/users", new { email = "settlement-finance@example.test", displayName = "Finance", password = "Synthetic-CI-123!", role = "Finance" }))
            Assert.Equal(HttpStatusCode.Created, setup.StatusCode);
        using var finance = factory.CreateClient(new() { AllowAutoRedirect = false });
        await LoginAsync(finance, "settlement-finance@example.test");

        var due = BusinessClock.Today();
        var vehicle = new Vehicle { PlateNumber = "QA90", Make = "Synthetic", Model = "Sedan", Year = 2020, ChassisNumber = "QA90CH", EngineNumber = "QA90EN" };
        var secondVehicle = vehicle with { Id = Guid.NewGuid(), PlateNumber = "QA91", ChassisNumber = "QA91CH", EngineNumber = "QA91EN" };
        var knownVehicle = vehicle with { Id = Guid.NewGuid(), PlateNumber = "QA92", ChassisNumber = "QA92CH", EngineNumber = "QA92EN" };
        var source = new SettlementReminder { VehicleId = vehicle.Id, Direction = SettlementDirection.PaySeller, Amount = 5000m, BankDebtAmount = null, PurchasePriceSnapshot = 20000m, Deadline = due };
        var zero = source with { Id = Guid.NewGuid(), VehicleId = secondVehicle.Id, BankDebtAmount = 0m };
        var known = source with { Id = Guid.NewGuid(), VehicleId = knownVehicle.Id, BankDebtAmount = 12000m };
        var paid = source with { Id = Guid.NewGuid(), IsPaid = true };
        var replaced = source with { Id = Guid.NewGuid(), SupersededById = Guid.NewGuid() };
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(vehicle, secondVehicle, knownVehicle, source, zero, known, paid, replaced);
        await db.SaveChangesAsync();

        var request = new BankSettlementRequest(vehicle.Id, 15000m, due, "Test Bank", "00123", source.Id, true);
        using (var denied = await anonymous.PostAsJsonAsync("/api/bank-settlements", request)) Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        using (var denied = await finance.PostAsJsonAsync("/api/bank-settlements", request)) Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using (var denied = await boss.PostAsJsonAsync("/api/bank-settlements", request with { ReplacesSettlementId = null })) Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        using (var denied = await boss.PostAsJsonAsync("/api/bank-settlements", request with { ConfirmUnrecordedBankDebt = false })) Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        using (var denied = await boss.PostAsJsonAsync("/api/bank-settlements", request with { BankDebtAmount = 0m })) Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        using (var denied = await boss.PostAsJsonAsync("/api/bank-settlements", request with { Deadline = due.AddDays(1) })) Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        using (var denied = await boss.PostAsJsonAsync("/api/bank-settlements", request with { VehicleId = secondVehicle.Id })) Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using (var denied = await boss.PostAsJsonAsync("/api/bank-settlements", request with { VehicleId = knownVehicle.Id, ReplacesSettlementId = known.Id, BankDebtAmount = 12000m })) Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        using (var denied = await boss.PostAsJsonAsync("/api/bank-settlements", request with { ReplacesSettlementId = paid.Id })) Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        using (var denied = await boss.PostAsJsonAsync("/api/bank-settlements", request with { ReplacesSettlementId = replaced.Id })) Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);

        using var created = await boss.PostAsJsonAsync("/api/bank-settlements", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var replacement = await created.Content.ReadFromJsonAsync<JsonElement>();
        var replacementId = replacement.GetProperty("id").GetGuid();
        Assert.Equal(source.Id, replacement.GetProperty("replacesSettlementId").GetGuid());
        Assert.Equal(vehicle.Id, replacement.GetProperty("vehicleId").GetGuid());
        Assert.Equal(15000m, replacement.GetProperty("amount").GetDecimal());
        Assert.False(replacement.GetProperty("isPaid").GetBoolean());
        using (var duplicate = await boss.PostAsJsonAsync("/api/bank-settlements", request)) Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var concurrent = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => boss.PostAsJsonAsync("/api/bank-settlements", request with { VehicleId = secondVehicle.Id, ReplacesSettlementId = zero.Id })));
        Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }.Order(), concurrent.Select(response => response.StatusCode).Order());
        foreach (var response in concurrent) response.Dispose();

        db.ChangeTracker.Clear();
        var preserved = await db.SettlementReminders.SingleAsync(item => item.Id == source.Id);
        Assert.Null(preserved.BankDebtAmount);
        Assert.Equal(5000m, preserved.Amount);
        Assert.Equal(20000m, preserved.PurchasePriceSnapshot);
        Assert.Equal(replacementId, preserved.SupersededById);
        Assert.False(preserved.IsPaid);
        Assert.Equal(0m, (await db.SettlementReminders.SingleAsync(item => item.Id == zero.Id)).BankDebtAmount);
        Assert.Single(await db.SettlementReminders.Where(item => item.ReplacesSettlementId == source.Id).ToListAsync());
        Assert.Single(await db.SettlementReminders.Where(item => item.ReplacesSettlementId == zero.Id).ToListAsync());
        Assert.Contains(await db.AuditLogs.ToListAsync(), item => item.EntityId == source.Id && item.Action == "settlementReminder.superseded");
        Assert.Contains(await db.AuditLogs.ToListAsync(), item => item.EntityId == replacementId && item.Action == "bankSettlement.created");
    }

    [BankInvoicePostgresFact]
    public async Task Bank_copy_is_immutable_and_only_matching_full_disbursement_clears_boss_reminder()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(connection.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", connection.Database);
        var database = "bank_invoice_test_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(connection.ConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        connection.Database = database;
        await using var factory = new BankInvoiceFactory(connection.ConnectionString);
        using var boss = factory.CreateClient();
        using var external = factory.CreateClient(new() { AllowAutoRedirect = false });
        using var denied = await external.GetAsync("/api/bank-invoices/eligible-loans");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        await LoginAsync(boss, "bank-copy-admin@example.test");
        using var staffSetup = await boss.PostAsJsonAsync("/api/admin/users",
            new { email = "bank-copy-finance@example.test", displayName = "Bank Copy Finance", password = "Synthetic-CI-123!", role = "Finance" });
        Assert.Equal(HttpStatusCode.Created, staffSetup.StatusCode);
        using var finance = factory.CreateClient();
        await LoginAsync(finance, "bank-copy-finance@example.test");

        var postedDate = BusinessClock.Today().AddDays(-14);
        var buyer = new Customer { Name = "Synthetic Bank Hirer", Phone = "0100004670" };
        var anotherBuyer = new Customer { Name = "Unmatched Buyer", Phone = "0100004671" };
        var vehicle = new Vehicle { PlateNumber = "BT4670", CustomerId = buyer.Id, SellingPrice = 44_000m, Make = "Synthetic", Model = "Sedan", Year = 2020, ChassisNumber = "BANKCH001", EngineNumber = "BANKEN001" };
        var loan = new LoanApplication
        {
            VehicleId = vehicle.Id, CustomerId = buyer.Id, Status = LoanStatus.Approved,
            LoanBank = "Original Bank", LoanAmount = 25_000m, FinalSellingPrice = 42_000m, DepositAmount = 2_000m
        };
        var chosen = new LoanBankOption { LoanApplicationId = loan.Id, Status = LoanBankOptionStatus.Approved, IsSelected = true, BankName = "Synthetic Final Bank", LoanAmount = 26_000m };
        var payment = new PaymentRecord { FinanceWorkflowVersion = 2, VehicleId = vehicle.Id, CustomerId = buyer.Id, LoanBankReference = "FIN-BANK-01" };
        var financeInvoice = new FinanceInvoice { PaymentRecordId = payment.Id, VehicleId = vehicle.Id, CustomerId = buyer.Id, InvoiceNumber = "SI-BANK-TEST", Content = [1] };
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(buyer, anotherBuyer, vehicle, loan, chosen, payment, financeInvoice);
        await db.SaveChangesAsync();

        var choices = await finance.GetFromJsonAsync<JsonElement>("/api/bank-invoices/eligible-loans");
        var option = choices.EnumerateArray().Single(item => item.GetProperty("loanId").GetGuid() == loan.Id);
        Assert.Equal("Synthetic Final Bank", option.GetProperty("bankName").GetString());
        Assert.Equal(26_000m, option.GetProperty("loanAmount").GetDecimal());
        Assert.Equal("Pending", await ReadSaleStatus(finance, payment.Id));
        var draft = (await finance.GetFromJsonAsync<BankInvoice>($"/api/bank-invoices/defaults?loanId={loan.Id}"))!;
        Assert.Equal(42_000m, draft.SalesPrice);
        Assert.Equal("FIN-BANK-01", draft.BankReference);
        using var created = await finance.PostAsJsonAsync("/api/bank-invoices", draft with { InvoiceDate = postedDate, Remarks = "Reviewed draft note" });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var saved = (await created.Content.ReadFromJsonAsync<BankInvoice>())!;
        using var issue = await finance.PostAsJsonAsync($"/api/bank-invoices/{saved.Id}/issue", new BankInvoiceVersion(saved.Version));
        Assert.Equal(HttpStatusCode.OK, issue.StatusCode);
        var issued = (await issue.Content.ReadFromJsonAsync<BankInvoice>())!;
        Assert.Equal("Issued", issued.Status);
        using var locked = await finance.PostAsJsonAsync("/api/bank-invoices", issued with { SalesPrice = 80_000m });
        Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
        var pdf = await finance.GetByteArrayAsync($"/api/bank-invoices/{saved.Id}/content");
        using var post = await finance.PostAsJsonAsync($"/api/bank-invoices/{saved.Id}/post", new BankInvoicePostRequest(issued.Version, postedDate));
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.Equal(pdf, await finance.GetByteArrayAsync($"/api/bank-invoices/{saved.Id}/content"));
        Assert.Contains(await ReadReminders(boss), item => item.SourceId == saved.Id);
        var financeActions = await finance.GetFromJsonAsync<List<PriorityActionItem>>("/api/priority-actions");
        Assert.DoesNotContain(financeActions!, item => item.SourceId == saved.Id);
        Assert.Equal("Posted", await ReadSaleStatus(finance, payment.Id));

        db.Entry(payment).CurrentValues.SetValues(payment with { CustomerId = anotherBuyer.Id });
        var wrongBuyer = Collection(payment.Id, postedDate, 26_000m);
        db.Add(wrongBuyer);
        await db.SaveChangesAsync();
        Assert.Contains(await ReadReminders(boss), item => item.SourceId == saved.Id);
        db.Entry(payment).CurrentValues.SetValues(payment with { CustomerId = buyer.Id });
        db.Entry(wrongBuyer).CurrentValues.SetValues(wrongBuyer with { Status = CollectionStatus.Reversed });
        db.AddRange(Collection(payment.Id, postedDate.AddDays(-1), 26_000m),
            Collection(payment.Id, postedDate, 26_000m) with { Status = CollectionStatus.Pending, ReconciledAt = null },
            Collection(payment.Id, postedDate, 12_000m));
        await db.SaveChangesAsync();
        Assert.Contains(await ReadReminders(boss), item => item.SourceId == saved.Id);
        db.Add(Collection(payment.Id, postedDate, 14_000m));
        await db.SaveChangesAsync();
        Assert.DoesNotContain(await ReadReminders(boss), item => item.SourceId == saved.Id);
        Assert.Equal("Disbursed", await ReadSaleStatus(finance, payment.Id));
        var statuses = await finance.GetFromJsonAsync<JsonElement>("/api/bank-invoices/sales-status");
        Assert.Equal(BusinessClock.Today().ToString("yyyy-MM-dd"), statuses.EnumerateArray()
            .Single(row => row.GetProperty("paymentRecordId").GetGuid() == payment.Id).GetProperty("statusDate").GetString());
    }

    [BankInvoicePostgresFact]
    public async Task Sales_exports_keep_issued_lender_and_never_use_approval_reference_or_another_buyer()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(connection.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", connection.Database);
        var database = "invoice_lender_test_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(connection.ConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        connection.Database = database;
        await using var factory = new BankInvoiceFactory(connection.ConnectionString);
        using var boss = factory.CreateClient();
        await LoginAsync(boss, "bank-copy-admin@example.test");

        var buyer = new Customer { Name = "Synthetic export buyer", Phone = "0100004672" };
        var otherBuyer = new Customer { Name = "Synthetic non-matching buyer", Phone = "0100004673" };
        var financed = new Vehicle
        {
            PlateNumber = "QA4672", CustomerId = buyer.Id, SellingPrice = 20_000m, BossConfirmed = true,
            SalesAgentName = "Test Assigned Agent", SalesAgentUserId = "test-agent-id"
        };
        var cash = financed with { Id = Guid.NewGuid(), PlateNumber = "QA4673", SalesAgentName = null, SalesAgentUserId = null };
        var legacy = financed with { Id = Guid.NewGuid(), PlateNumber = "QA4674" };
        var payment = new PaymentRecord
        {
            FinanceWorkflowVersion = 2, VehicleId = financed.Id, CustomerId = buyer.Id,
            LoanBankReference = "APPROVAL-12345", SalesPrice = 20_000m, CalculatedNettPrice = 20_000m, NettPrice = 20_000m
        };
        var cashPayment = payment with { Id = Guid.NewGuid(), VehicleId = cash.Id };
        var legacyPayment = payment with { Id = Guid.NewGuid(), VehicleId = legacy.Id };
        var loan = new LoanApplication { VehicleId = financed.Id, CustomerId = buyer.Id, Status = LoanStatus.Approved };
        var otherLoan = loan with { Id = Guid.NewGuid(), VehicleId = cash.Id, CustomerId = otherBuyer.Id };
        var linkedLoan = loan with { Id = Guid.NewGuid(), VehicleId = legacy.Id };
        var selected = new LoanBankOption
        {
            LoanApplicationId = loan.Id, Status = LoanBankOptionStatus.Approved, IsSelected = true,
            BankName = "Synthetic Selected Bank", LoanAmount = 18_000m
        };
        var now = DateTime.UtcNow;
        var legacyInvoice = new FinanceInvoice
        {
            PaymentRecordId = legacyPayment.Id, VehicleId = legacy.Id, CustomerId = buyer.Id,
            InvoiceNumber = "SI-LEGACY-LENDER", VehiclePlateNumber = legacy.PlateNumber,
            InvoiceDate = AutoCountDateRules.SingaporeAccountingDate(now), CreatedAt = now,
            SalesPrice = 20_000m, Amount = 20_000m, LoanBankReference = "LEGACY-REFERENCE"
        };
        var issuedBankInvoice = new BankInvoice
        {
            PaymentRecordId = legacyPayment.Id, VehicleId = legacy.Id, CustomerId = buyer.Id, LoanId = linkedLoan.Id,
            BankName = "Synthetic Linked Bank", LoanAmount = 17_000m, IssuedAt = now.AddHours(-1)
        };
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(buyer, otherBuyer, financed, cash, legacy, payment, cashPayment, legacyPayment,
            loan, otherLoan, linkedLoan, selected, legacyInvoice, issuedBankInvoice,
            selected with { Id = Guid.NewGuid(), LoanApplicationId = otherLoan.Id, BankName = "Wrong Buyer Bank" });
        await db.SaveChangesAsync();

        foreach (var receivable in new[] { payment, cashPayment })
        {
            using var issue = await boss.PostAsync($"/api/payments/{receivable.Id}/invoice", null);
            Assert.Equal(HttpStatusCode.OK, issue.StatusCode);
        }
        var saved = await db.FinanceInvoices.AsNoTracking()
            .Where(invoice => invoice.PaymentRecordId == payment.Id || invoice.PaymentRecordId == cashPayment.Id)
            .ToDictionaryAsync(invoice => invoice.PaymentRecordId);
        Assert.Equal("Synthetic Selected Bank", saved[payment.Id].LoanBankName);
        Assert.Equal("Test Assigned Agent", saved[payment.Id].SalesAgentName);
        Assert.Equal("test-agent-id", saved[payment.Id].SalesAgentUserId);
        Assert.Contains("Sales agent: Test Assigned Agent", System.Text.Encoding.ASCII.GetString(saved[payment.Id].Content));
        Assert.Null(saved[cashPayment.Id].LoanBankName);

        db.Entry(selected).CurrentValues.SetValues(selected with { BankName = "Amended Later Bank" });
        db.Entry(financed).CurrentValues.SetValues(financed with { SalesAgentName = "Reassigned later" });
        await db.SaveChangesAsync();

        using var exported = new System.IO.Compression.ZipArchive(
            new MemoryStream(await boss.GetByteArrayAsync("/api/payments/export-autocount")),
            System.IO.Compression.ZipArchiveMode.Read);
        var headers = AutoCountExportTests.Rows(exported, "SalesInvoices")
            .Where(row => row["CarPlate"] is "QA4672" or "QA4673" or "QA4674")
            .ToDictionary(row => row["CarPlate"]);
        Assert.Equal("Synthetic Selected Bank", headers["QA4672"]["LoanBankName"]);
        Assert.Equal("Test Assigned Agent", headers["QA4672"]["SalesAgent"]);
        Assert.Equal("", headers["QA4673"]["SalesAgent"]);
        Assert.Equal("", headers["QA4673"]["LoanBankName"]);
        Assert.Equal("Synthetic Linked Bank", headers["QA4674"]["LoanBankName"]);
        Assert.Equal("APPROVAL-12345", headers["QA4672"]["LoanBankReference"]);
    }
    private static CollectionTransaction Collection(Guid paymentId, DateOnly date, decimal amount) => new()
    {
        PaymentRecordId = paymentId, Method = CollectionMethod.BankDisbursement,
        FinancingStatus = FinancingStatus.Disbursed, Status = CollectionStatus.Reconciled,
        ReceivedDate = date, Amount = amount, CreatedAt = DateTime.UtcNow, ReconciledAt = DateTime.UtcNow
    };

    private static async Task<List<ReminderItem>> ReadReminders(HttpClient client) =>
        (await client.GetFromJsonAsync<List<ReminderItem>>("/api/dashboard/reminders"))!;

    private static async Task<string?> ReadSaleStatus(HttpClient client, Guid id)
    {
        var rows = await client.GetFromJsonAsync<JsonElement>("/api/bank-invoices/sales-status");
        return rows.EnumerateArray().Single(row => row.GetProperty("paymentRecordId").GetGuid() == id).GetProperty("status").GetString();
    }

    private static async Task LoginAsync(HttpClient client, string email)
    {
        using var result = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = "Synthetic-CI-123!" });
        result.EnsureSuccessStatusCode();
    }

    private sealed class BankInvoiceFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("SeedData:Enabled", "true");
            builder.UseSetting("SeedAdmin:Email", "bank-copy-admin@example.test");
            builder.UseSetting("SeedAdmin:Password", "Synthetic-CI-123!");
            builder.UseSetting("Worker:Enabled", "false");
            builder.UseSetting("WhatsApp:SendingEnabled", "false");
            builder.UseSetting("WhatsApp:CaptureEnabled", "false");
            builder.ConfigureLogging(logging => logging.ClearProviders());
        }
    }

    private sealed class BankInvoicePostgresFactAttribute : FactAttribute
    {
        public BankInvoicePostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")))
                Skip = "Set WHATSAPP_TEST_POSTGRES to an isolated local whatsapp_ci database.";
        }
    }
}
