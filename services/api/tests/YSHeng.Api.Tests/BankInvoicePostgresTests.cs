using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using SkiaSharp;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class BankInvoicePostgresTests
{
    [BankInvoicePostgresFact]
    public async Task Only_boss_can_backfill_a_missing_done_loan_signing_date_once_with_audited_reason()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(connection.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", connection.Database);
        var database = "loan_signing_test_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(connection.ConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        connection.Database = database;
        await using var factory = new BankInvoiceFactory(connection.ConnectionString);
        using var boss = factory.CreateClient();
        using var sales = factory.CreateClient();
        using var anonymous = factory.CreateClient();
        await LoginAsync(boss, "bank-copy-admin@example.test");
        using var userResponse = await boss.PostAsJsonAsync("/api/admin/users", new { email = "signing-sales@example.test", role = "Sales", password = "Synthetic-CI-123!", displayName = "Synthetic Sales" });
        Assert.Equal(HttpStatusCode.Created, userResponse.StatusCode);
        await LoginAsync(sales, "signing-sales@example.test");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var buyer = new Customer { Name = "Synthetic buyer" };
        var vehicle = new Vehicle { PlateNumber = "QASIGN", CustomerId = buyer.Id };
        var loan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer.Id, Status = LoanStatus.Done };
        var pending = new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer.Id, Status = LoanStatus.Approved };
        db.AddRange(buyer, vehicle, loan, pending);
        await db.SaveChangesAsync();
        var outboxBefore = await db.WhatsAppOutbox.CountAsync();
        var workflowBefore = await db.WhatsAppWorkflowEvents.CountAsync();
        var today = AutoCountDateRules.SingaporeAccountingDate(DateTime.UtcNow);
        var url = $"/api/loans/{loan.Id}/agreement-signing-date";
        var request = new { agreementSignedAt = today, reason = "Signed agreement checked" };
        using var unauthenticated = await anonymous.PostAsJsonAsync(url, request);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using var denied = await sales.PostAsJsonAsync(url, request);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var notDone = await boss.PostAsJsonAsync($"/api/loans/{pending.Id}/agreement-signing-date", request);
        Assert.Equal(HttpStatusCode.Conflict, notDone.StatusCode);
        using var missingReason = await boss.PostAsJsonAsync(url, new { agreementSignedAt = today, reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);
        using var longReason = await boss.PostAsJsonAsync(url, new { agreementSignedAt = today, reason = new string('x', 501) });
        Assert.Equal(HttpStatusCode.BadRequest, longReason.StatusCode);
        using var future = await boss.PostAsJsonAsync(url, new { agreementSignedAt = today.AddDays(1), reason = "Synthetic" });
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
        var attempts = await Task.WhenAll(boss.PostAsJsonAsync(url, request), boss.PostAsJsonAsync(url, new { agreementSignedAt = today.AddDays(-1), reason = "Other date" }));
        Assert.Single(attempts, item => item.StatusCode == HttpStatusCode.OK);
        Assert.Single(attempts, item => item.StatusCode == HttpStatusCode.Conflict);
        var acceptedFirst = attempts[0].StatusCode == HttpStatusCode.OK;
        var winningDate = acceptedFirst ? today : today.AddDays(-1);
        var winningReason = acceptedFirst ? "Signed agreement checked" : "Other date";
        foreach (var attempt in attempts) attempt.Dispose();
        using var retry = await boss.PostAsJsonAsync(url, new { agreementSignedAt = winningDate, reason = winningReason });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var body = await retry.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(winningDate.ToString("yyyy-MM-dd"), body.GetProperty("agreementSignedAt").GetString());
        Assert.False(body.TryGetProperty("agreementSigningBackfillReason", out _));
        using var overwrite = await boss.PostAsJsonAsync(url, new { agreementSignedAt = winningDate.AddDays(-2), reason = "Replace" });
        Assert.Equal(HttpStatusCode.Conflict, overwrite.StatusCode);
        using var genericEdit = await boss.PutAsJsonAsync($"/api/loans/{loan.Id}", loan with { AgreementSignedAt = winningDate.AddDays(-2) });
        Assert.Equal(HttpStatusCode.BadRequest, genericEdit.StatusCode);
        var saved = await db.LoanApplications.AsNoTracking().SingleAsync(item => item.Id == loan.Id);
        Assert.Equal(winningDate, saved.AgreementSignedAt);
        Assert.Equal(winningReason, saved.AgreementSigningBackfillReason);
        Assert.Equal(await db.Users.Where(item => item.Email == "bank-copy-admin@example.test").Select(item => item.Id).SingleAsync(), saved.AgreementSigningBackfillBy);
        Assert.NotNull(saved.AgreementSigningBackfilledAt);
        Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.EntityId == loan.Id && item.Action == "loan.agreementSigningDateBackfilled"));
        Assert.Equal(outboxBefore, await db.WhatsAppOutbox.CountAsync());
        Assert.Equal(workflowBefore, await db.WhatsAppWorkflowEvents.CountAsync());
    }

    [BankInvoicePostgresFact]
    public async Task Cash_and_financed_sales_issue_collect_and_book_delivery_for_the_correct_buyer()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(connection.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", connection.Database);
        var database = "sales_flow_test_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(connection.ConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        connection.Database = database;
        await using var factory = new BankInvoiceFactory(connection.ConnectionString);
        using var boss = factory.CreateClient();
        using var broker = factory.CreateClient();
        await LoginAsync(boss, "bank-copy-admin@example.test");
        using var createdUser = await boss.PostAsJsonAsync("/api/admin/users", new { email = "sale-flow-broker@example.test", role = "Sales", password = "Synthetic-CI-123!", displayName = "Synthetic Broker" });
        Assert.Equal(HttpStatusCode.Created, createdUser.StatusCode);
        await LoginAsync(broker, "sale-flow-broker@example.test");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var brokerId = await db.Users.Where(user => user.Email == "sale-flow-broker@example.test").Select(user => user.Id).SingleAsync();
        var bossId = await db.Users.Where(user => user.Email == "bank-copy-admin@example.test").Select(user => user.Id).SingleAsync();
        var buyer = new Customer { Name = "Synthetic cash buyer", Phone = "0199991111" };
        var financeBuyer = new Customer { Name = "Synthetic financed buyer", Phone = "0199992222" };
        var cash = new Vehicle { PlateNumber = "QACASH11", CustomerId = buyer.Id, SalesAgentUserId = brokerId, SellingPrice = 10000m, BossConfirmed = true };
        var financed = new Vehicle { PlateNumber = "QALOAN11", CustomerId = financeBuyer.Id, SalesAgentUserId = brokerId, SellingPrice = 10000m, BossConfirmed = true };
        var legacyCash = new Vehicle { PlateNumber = "QALEGACY11", CustomerId = buyer.Id, SalesAgentUserId = brokerId, SellingPrice = 10000m, BossConfirmed = true };
        var legacyPayment = new PaymentRecord { VehicleId = legacyCash.Id, CustomerId = buyer.Id, FinanceWorkflowVersion = 2 };
        var legacyInvoice = new FinanceInvoice { VehicleId = legacyCash.Id, CustomerId = buyer.Id, PaymentRecordId = legacyPayment.Id, InvoiceNumber = "SI-QALEGACY11" };
        var loan = new LoanApplication { VehicleId = financed.Id, CustomerId = financeBuyer.Id, Status = LoanStatus.Approved, LouApproved = true, SubmittedAt = AutoCountDateRules.SingaporeAccountingDate(DateTime.UtcNow) };
        db.AddRange(buyer, financeBuyer, cash, financed, legacyCash, legacyPayment, legacyInvoice, loan);
        await db.SaveChangesAsync();
        using var confirmLegacy = await broker.PostAsJsonAsync($"/api/vehicles/{legacyCash.Id}/cash-sale", new { customerId = buyer.Id });
        Assert.Equal(HttpStatusCode.OK, confirmLegacy.StatusCode);
        Assert.Equal("Cash", (await db.PaymentRecords.AsNoTracking().SingleAsync(item => item.Id == legacyPayment.Id)).SaleKind);
        var today = AutoCountDateRules.SingaporeAccountingDate(DateTime.UtcNow);
        var cashSale = new FinanceSaleRequest(cash.Id, 10000m, 0m, 0m, 0m, null, null, brokerId);
        var financedSale = cashSale with { VehicleId = financed.Id };

        using var unclassified = await boss.PostAsJsonAsync("/api/payments/finance-sale", cashSale);
        Assert.Equal(HttpStatusCode.BadRequest, unclassified.StatusCode);
        using var wrongBuyer = await broker.PostAsJsonAsync($"/api/vehicles/{cash.Id}/cash-sale", new { customerId = financeBuyer.Id });
        Assert.Equal(HttpStatusCode.Conflict, wrongBuyer.StatusCode);
        using var register = await broker.PostAsJsonAsync($"/api/vehicles/{cash.Id}/cash-sale", new { customerId = buyer.Id });
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        using var cashResponse = await boss.PostAsJsonAsync("/api/payments/finance-sale", cashSale);
        Assert.Equal(HttpStatusCode.Created, cashResponse.StatusCode);
        var cashPayment = await cashResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Cash", cashPayment.GetProperty("saleKind").GetString());
        var cashPaymentId = cashPayment.GetProperty("id").GetGuid();

        using var unsigned = await boss.PostAsJsonAsync("/api/payments/finance-sale", financedSale);
        Assert.Equal(HttpStatusCode.BadRequest, unsigned.StatusCode);
        Assert.Contains("finance_loan_signature_required", await unsigned.Content.ReadAsStringAsync());
        var delivery = new DeliverySchedule { VehicleId = financed.Id, ScheduledDate = today.AddDays(1), ScheduledTime = new TimeOnly(10, 0), PicUserId = bossId };
        using var earlyDelivery = await boss.PostAsJsonAsync("/api/deliveries", delivery);
        Assert.Equal(HttpStatusCode.BadRequest, earlyDelivery.StatusCode);
        using var sign = await boss.PutAsJsonAsync($"/api/loans/{loan.Id}", loan with { AgreementSignedAt = today });
        Assert.True(sign.IsSuccessStatusCode, await sign.Content.ReadAsStringAsync());
        using var financeResponse = await boss.PostAsJsonAsync("/api/payments/finance-sale", financedSale);
        Assert.Equal(HttpStatusCode.Created, financeResponse.StatusCode);
        var financePayment = await financeResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Financed", financePayment.GetProperty("saleKind").GetString());
        var financePaymentId = financePayment.GetProperty("id").GetGuid();

        // This fixture represents a loan completed through the separately tested LOU workflow.
        db.Entry(loan).Property(item => item.Status).CurrentValue = LoanStatus.Done;
        await db.SaveChangesAsync();
        using var loanBooking = await boss.PostAsJsonAsync("/api/deliveries", delivery);
        Assert.Equal(HttpStatusCode.Created, loanBooking.StatusCode);

        foreach (var (vehicle, paymentId) in new[] { (cash, cashPaymentId), (financed, financePaymentId) })
        {
            for (var part = 1; part <= 2; part++)
            {
                var disbursement = vehicle.Id == financed.Id && part == 2;
                using var collectionResponse = await boss.PostAsJsonAsync($"/api/payments/{paymentId}/collections", new CreateCollectionRequest(5000m, disbursement ? CollectionMethod.BankDisbursement : CollectionMethod.BankTransfer, $"SYN-{vehicle.PlateNumber}-{part}", today, null, disbursement ? FinancingStatus.Pending : FinancingStatus.NotApplicable, Guid.NewGuid()));
                Assert.Equal(HttpStatusCode.Created, collectionResponse.StatusCode);
                var aggregate = await collectionResponse.Content.ReadFromJsonAsync<JsonElement>();
                var collectionId = aggregate.GetProperty("collections").EnumerateArray().Single(item => item.GetProperty("reference").GetString() == $"SYN-{vehicle.PlateNumber}-{part}").GetProperty("id").GetGuid();
                using var bitmap = new SKBitmap(2, 2);
                using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
                using var form = new MultipartFormDataContent();
                using var file = new ByteArrayContent(encoded.ToArray());
                file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
                form.Add(file, "file", "synthetic.jpg");
                using var upload = await boss.PostAsync($"/api/vehicles/{vehicle.Id}/documents?category=PaymentReceipt&paymentRecordId={paymentId}&collectionTransactionId={collectionId}", form);
                Assert.True(upload.IsSuccessStatusCode, await upload.Content.ReadAsStringAsync());
                if (disbursement)
                {
                    using var premature = await boss.PostAsync($"/api/collection-transactions/{collectionId}/reconcile", null);
                    Assert.Equal(HttpStatusCode.BadRequest, premature.StatusCode);
                    Assert.Contains("collection_not_disbursed", await premature.Content.ReadAsStringAsync());
                    using var approved = await boss.PostAsJsonAsync($"/api/collection-transactions/{collectionId}/financing-status", new UpdateFinancingStatusRequest(FinancingStatus.Approved));
                    Assert.True(approved.IsSuccessStatusCode, await approved.Content.ReadAsStringAsync());
                    using var disbursed = await boss.PostAsJsonAsync($"/api/collection-transactions/{collectionId}/financing-status", new UpdateFinancingStatusRequest(FinancingStatus.Disbursed));
                    Assert.True(disbursed.IsSuccessStatusCode, await disbursed.Content.ReadAsStringAsync());
                }
                using var reconciled = await boss.PostAsync($"/api/collection-transactions/{collectionId}/reconcile", null);
                Assert.Equal(HttpStatusCode.OK, reconciled.StatusCode);
                var result = await reconciled.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(10000m - 5000m * part, result.GetProperty("balanceAmount").GetDecimal());
                using var receipt = await boss.GetAsync($"/api/collection-transactions/{collectionId}/official-receipt/content");
                Assert.Equal(HttpStatusCode.OK, receipt.StatusCode);
                Assert.Equal("application/pdf", receipt.Content.Headers.ContentType?.MediaType);
            }
        }
        using var cashBooking = await boss.PostAsJsonAsync("/api/deliveries", delivery with { Id = Guid.NewGuid(), VehicleId = cash.Id });
        Assert.Equal(HttpStatusCode.Created, cashBooking.StatusCode);
    }

    [BankInvoicePostgresFact]
    public async Task Sales_bank_summary_uses_only_a_verified_matching_sale_and_lender()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(connection.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", connection.Database);
        var database = "bank_summary_test_" + Guid.NewGuid().ToString("N");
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
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var buyer = new Customer { Name = "Synthetic buyer" };
        var otherBuyer = new Customer { Name = "Synthetic other buyer" };
        var vehicle = new Vehicle { PlateNumber = "QATEST1", CustomerId = buyer.Id };
        var partialCar = new Vehicle { PlateNumber = "QATEST2", CustomerId = buyer.Id };
        var cashCar = new Vehicle { PlateNumber = "QATEST3", CustomerId = buyer.Id };
        var ambiguousCar = new Vehicle { PlateNumber = "QATEST4", CustomerId = buyer.Id };
        var historicalCar = new Vehicle { PlateNumber = "QATEST5", CustomerId = otherBuyer.Id };
        var legacyCar = new Vehicle { PlateNumber = "QATEST6", CustomerId = buyer.Id };
        var payment = new PaymentRecord { VehicleId = vehicle.Id, CustomerId = buyer.Id, FinanceWorkflowVersion = 2 };
        var partial = new PaymentRecord { VehicleId = partialCar.Id, CustomerId = buyer.Id, FinanceWorkflowVersion = 2 };
        var cash = new PaymentRecord { VehicleId = cashCar.Id, CustomerId = buyer.Id, FinanceWorkflowVersion = 2 };
        var ambiguous = new PaymentRecord { VehicleId = ambiguousCar.Id, CustomerId = buyer.Id, FinanceWorkflowVersion = 2 };
        var oldSale = new PaymentRecord { VehicleId = historicalCar.Id, CustomerId = buyer.Id, FinanceWorkflowVersion = 2 };
        var laterSale = new PaymentRecord { VehicleId = historicalCar.Id, CustomerId = otherBuyer.Id, FinanceWorkflowVersion = 1 };
        var oldLegacy = new PaymentRecord { VehicleId = legacyCar.Id, CustomerId = buyer.Id, FinanceWorkflowVersion = 1 };
        var newSale = new PaymentRecord { VehicleId = legacyCar.Id, CustomerId = buyer.Id, FinanceWorkflowVersion = 2 };
        var historicalInvoice = new FinanceInvoice { PaymentRecordId = oldSale.Id, VehicleId = historicalCar.Id, CustomerId = buyer.Id, InvoiceNumber = "SYN-SNAPSHOT", LoanBankName = "Historical Bank" };
        var loan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer.Id, Status = LoanStatus.Done, LouApproved = true, LoanBank = "Old Bank", LoanAmount = 99999m };
        var partialLoan = new LoanApplication { VehicleId = partialCar.Id, CustomerId = buyer.Id, Status = LoanStatus.Approved, LouApproved = true, LoanBank = "Different Bank", LoanAmount = 99999m };
        var chosen = new LoanBankOption { LoanApplicationId = loan.Id, Status = LoanBankOptionStatus.Approved, IsSelected = true, BankName = "Selected Bank", LoanAmount = 25000m };
        var partialChosen = new LoanBankOption { LoanApplicationId = partialLoan.Id, Status = LoanBankOptionStatus.Approved, IsSelected = true, BankName = "Partial Bank" };
        var firstLoan = new LoanApplication { VehicleId = ambiguousCar.Id, CustomerId = buyer.Id, Status = LoanStatus.Done };
        var secondLoan = firstLoan with { Id = Guid.NewGuid() };
        var laterLoan = new LoanApplication { VehicleId = historicalCar.Id, CustomerId = otherBuyer.Id, Status = LoanStatus.Done, LouApproved = true, LoanBank = "Later Bank", LoanAmount = 80000m };
        var wrongBuyerLoan = new LoanApplication { VehicleId = cashCar.Id, CustomerId = otherBuyer.Id, Status = LoanStatus.Done, LouApproved = true, LoanBank = "Wrong Buyer Bank", LoanAmount = 40000m };
        var legacyLoan = new LoanApplication { VehicleId = legacyCar.Id, CustomerId = buyer.Id, Status = LoanStatus.Done, LouApproved = true, LoanBank = "Old Legacy Bank", LoanAmount = 20000m };
        db.AddRange(buyer, otherBuyer, vehicle, partialCar, cashCar, ambiguousCar, historicalCar, legacyCar, payment, partial, cash, ambiguous, oldSale, laterSale, oldLegacy, newSale, historicalInvoice,
            loan, partialLoan, chosen, partialChosen, firstLoan, secondLoan, laterLoan, wrongBuyerLoan, legacyLoan);
        await db.SaveChangesAsync();

        async Task<JsonElement> Read(Guid id)
        {
            var rows = await boss.GetFromJsonAsync<JsonElement>("/api/bank-invoices/sales-status");
            return rows.EnumerateArray().Single(row => row.GetProperty("paymentRecordId").GetGuid() == id);
        }
        var summary = await Read(payment.Id);
        Assert.Equal("Loan", summary.GetProperty("source").GetString());
        Assert.Equal("Selected Bank", summary.GetProperty("bankName").GetString());
        Assert.Equal(25000m, summary.GetProperty("loanAmount").GetDecimal());
        var partialSummary = await Read(partial.Id);
        Assert.Equal("Partial Bank", partialSummary.GetProperty("bankName").GetString());
        Assert.Equal(JsonValueKind.Null, partialSummary.GetProperty("loanAmount").ValueKind);
        Assert.Equal("Unavailable", (await Read(cash.Id)).GetProperty("source").GetString());
        Assert.Equal("Ambiguous", (await Read(ambiguous.Id)).GetProperty("source").GetString());
        var historical = await Read(oldSale.Id);
        Assert.Equal("InvoiceSnapshot", historical.GetProperty("source").GetString());
        Assert.Equal("Historical Bank", historical.GetProperty("bankName").GetString());
        Assert.Equal(JsonValueKind.Null, historical.GetProperty("loanAmount").ValueKind);
        Assert.Equal("Ambiguous", (await Read(newSale.Id)).GetProperty("source").GetString());

        var louFile = new DocumentBlob { VehicleId = vehicle.Id, Category = FileCategory.LoanOriginalDocument, FileName = "synthetic.pdf", Content = [1] };
        var reviewedLou = new LoanBankLouDocument { DocumentId = louFile.Id, BankOptionId = chosen.Id, ReviewedAt = DateTime.UtcNow, BankName = "Reviewed Bank", LoanAmount = 24000m };
        db.AddRange(louFile, reviewedLou);
        db.Entry(loan).CurrentValues.SetValues(loan with { FinalLouDocumentId = louFile.Id });
        await db.SaveChangesAsync();
        var reviewed = await Read(payment.Id);
        Assert.Equal("Reviewed Bank", reviewed.GetProperty("bankName").GetString());
        Assert.Equal(24000m, reviewed.GetProperty("loanAmount").GetDecimal());

        var issued = new BankInvoice { LoanId = loan.Id, VehicleId = vehicle.Id, CustomerId = buyer.Id, PaymentRecordId = payment.Id,
            BankName = "Issued Bank", LoanAmount = 23000m, InvoiceDate = BusinessClock.Today(), IssuedAt = DateTime.UtcNow, PostedDate = BusinessClock.Today() };
        db.Add(issued);
        await db.SaveChangesAsync();
        var issuedSummary = await Read(payment.Id);
        Assert.Equal("BankInvoice", issuedSummary.GetProperty("source").GetString());
        Assert.Equal("Issued Bank", issuedSummary.GetProperty("bankName").GetString());
        Assert.Equal(23000m, issuedSummary.GetProperty("loanAmount").GetDecimal());
        Assert.Equal("Posted", issuedSummary.GetProperty("status").GetString());
        db.Add(new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer.Id, Status = LoanStatus.Submitted });
        await db.SaveChangesAsync();
        Assert.Equal("BankInvoice", (await Read(payment.Id)).GetProperty("source").GetString());
    }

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
        var loan = new LoanApplication { VehicleId = financed.Id, CustomerId = buyer.Id, Status = LoanStatus.Approved, AgreementSignedAt = AutoCountDateRules.SingaporeAccountingDate(DateTime.UtcNow) };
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

        using var conflictingBuyer = await boss.PostAsync($"/api/payments/{cashPayment.Id}/invoice", null);
        Assert.Equal(HttpStatusCode.BadRequest, conflictingBuyer.StatusCode);
        Assert.Contains("sale_identity_ambiguous", await conflictingBuyer.Content.ReadAsStringAsync());
        db.Entry(otherLoan).Property(item => item.Status).CurrentValue = LoanStatus.Rejected;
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
