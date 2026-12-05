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

public sealed class TradeInCreditPostgresTests
{
    // Concurrent receivables must never consume the same seller entitlement.
    [TradeInPostgresFact]
    public async Task Concurrent_cross_book_allocations_cannot_overspend_and_reversal_restores_both_balances()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(connectionString.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", connectionString.Database);
        var database = "trade_in_check_" + Guid.NewGuid().ToString("N");
        await using (var connection = new NpgsqlConnection(connectionString.ConnectionString))
        {
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection);
            await create.ExecuteNonQueryAsync();
        }
        connectionString.Database = database;
        await using var factory = new TradeInFactory(connectionString.ConnectionString);
        using var admin = factory.CreateClient();
        await LoginAsync(admin, "trade-in-admin@example.test");
        using var newUser = await admin.PostAsJsonAsync("/api/admin/users", new
        {
            email = "trade-in-finance@example.test", displayName = "Synthetic Finance", password = "Synthetic-CI-123!", role = "Finance"
        });
        Assert.Equal(HttpStatusCode.Created, newUser.StatusCode);
        using var finance = factory.CreateClient();
        await LoginAsync(finance, "trade-in-finance@example.test");

        var buyer = new Customer { Name = "Synthetic Trade-in Buyer", Phone = "0197710124", IcNumber = "910101-01-0101" };
        var owner = new Owner { Name = buyer.Name, Phone = buyer.Phone, IcNumber = "910101010101" };
        var previousCar = new Vehicle { PlateNumber = "TI1000", OwnerId = owner.Id, HasBankDebt = true, StockOwner = StockOwner.KS };
        var firstSale = new Vehicle { PlateNumber = "TI2001", CustomerId = buyer.Id };
        var secondSale = new Vehicle { PlateNumber = "TI2002", CustomerId = buyer.Id };
        var purchase = new PurchaseInvoice
        {
            VehicleId = previousCar.Id, OwnerId = owner.Id, Amount = 10_000m, InvoiceNumber = "PI-TRADE-TEST",
            SourceType = PurchaseInvoiceSourceType.OwnerAcquisition, CurrentRevisionNumber = 1, AccountingStatus = AccountingConfirmationStatus.FinanceConfirmed
        };
        var revision = new PurchaseInvoiceRevision
        {
            PurchaseInvoiceId = purchase.Id, InvoiceNumber = purchase.InvoiceNumber, RevisionNumber = 1, Amount = purchase.Amount,
            SellerName = owner.Name, SellerIcNumber = owner.IcNumber, SourceVehicleId = previousCar.Id, SourceOwnerId = owner.Id,
            Content = [1], AccountingStatus = AccountingConfirmationStatus.FinanceConfirmed
        };
        var first = CreateReceivable(firstSale, buyer, 10_000m);
        var second = CreateReceivable(secondSale, buyer, 10_000m);
        var historical = new CollectionTransaction
        {
            PaymentRecordId = second.Payment.Id, Amount = 2_000m, Method = CollectionMethod.TradeInCredit, Status = CollectionStatus.Reconciled
        };
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(buyer, owner, previousCar, firstSale, secondSale, purchase, revision, first.Payment, first.Invoice, second.Payment, second.Invoice, historical,
            new SettlementReminder
            {
                VehicleId = previousCar.Id, OwnerId = owner.Id, Amount = 4_000m, BankDebtAmount = 4_000m, IsPaid = true, Direction = SettlementDirection.PayBank
            },
            new PaymentVoucher { VehicleId = previousCar.Id, PayeeName = owner.Name, Amount = 500m, Status = PaymentVoucherStatus.Paid });
        await db.SaveChangesAsync();

        var options = await OptionsAsync(finance, first.Payment.Id);
        Assert.Equal(5_500m, options.GetProperty("sellerPayableAmount").GetDecimal());
        var request = new CreateCollectionRequest(3_500m, CollectionMethod.TradeInCredit, "ACT-TRADE-IN-1", null, null, null, Guid.NewGuid(),
            previousCar.Id, InspectionCompany.YSHengAuto, InspectionCompany.YSHengAutomotive);
        using var tooMuch = await finance.PostAsJsonAsync($"/api/payments/{first.Payment.Id}/collections", request with { Amount = 5_501m });
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        var firstCall = finance.PostAsJsonAsync($"/api/payments/{first.Payment.Id}/collections", request);
        var secondRequest = request with { Reference = "ACT-TRADE-IN-2", IdempotencyKey = Guid.NewGuid() };
        var secondCall = finance.PostAsJsonAsync($"/api/payments/{second.Payment.Id}/collections", secondRequest);
        await Task.WhenAll(firstCall, secondCall);
        using var firstResult = await firstCall;
        using var secondResult = await secondCall;
        var winner = firstResult.StatusCode == HttpStatusCode.Created ? (first, request, firstResult) : (second, secondRequest, secondResult);
        var loser = firstResult.StatusCode == HttpStatusCode.Created ? secondResult : firstResult;
        Assert.Equal(HttpStatusCode.Created, winner.Item3.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, loser.StatusCode);
        var created = await winner.Item3.Content.ReadFromJsonAsync<JsonElement>();
        var collectionId = created.GetProperty("collections").EnumerateArray().Single(item => item.GetProperty("tradeInVehicleId").ValueKind != JsonValueKind.Null).GetProperty("id").GetGuid();
        var collectionUrl = $"/api/collection-transactions/{collectionId}";
        var historicalAmount = winner.Item1.Payment.Id == second.Payment.Id ? 2_000m : 0m;
        Assert.Equal(historicalAmount, created.GetProperty("collectedAmount").GetDecimal());
        var remainingOptions = await OptionsAsync(finance, winner.Item1.Payment.Id);
        Assert.Equal(2_000m, remainingOptions.GetProperty("availableAmount").GetDecimal());
        Assert.Equal("YSHengAuto", remainingOptions.GetProperty("salesAccountingBook").GetString());
        Assert.Equal("YSHengAutomotive", remainingOptions.GetProperty("purchaseAccountingBook").GetString());
        using var inconsistentBook = await finance.PostAsJsonAsync($"/api/payments/{winner.Item1.Payment.Id}/collections", winner.Item2 with
        {
            Amount = 100m, Reference = "ACT-TRADE-IN-OTHER-BOOK", IdempotencyKey = Guid.NewGuid(), PurchaseAccountingBook = InspectionCompany.YSHengAuto
        });
        Assert.Equal(HttpStatusCode.BadRequest, inconsistentBook.StatusCode);
        using var retryCreate = await finance.PostAsJsonAsync($"/api/payments/{winner.Item1.Payment.Id}/collections", winner.Item2);
        Assert.Equal(HttpStatusCode.OK, retryCreate.StatusCode);

        using var missingEvidence = await finance.PostAsync(collectionUrl + "/reconcile", null);
        Assert.Equal(HttpStatusCode.BadRequest, missingEvidence.StatusCode);
        Assert.Empty(await db.TradeInAllocations.AsNoTracking().ToListAsync());
        db.DocumentBlobs.Add(new DocumentBlob
        {
            VehicleId = winner.Item1.Payment.VehicleId, PaymentRecordId = winner.Item1.Payment.Id, CollectionTransactionId = collectionId,
            Category = FileCategory.PaymentInvoice, FileName = "synthetic-trade-in-invoice.pdf"
        });
        await db.SaveChangesAsync();
        var postResponses = await Task.WhenAll(finance.PostAsync(collectionUrl + "/reconcile", null), finance.PostAsync(collectionUrl + "/reconcile", null));
        foreach (var response in postResponses)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var aggregate = await response.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(historicalAmount + 3_500m, aggregate.GetProperty("collectedAmount").GetDecimal());
            }
        }
        var allocation = Assert.Single(await db.TradeInAllocations.AsNoTracking().ToListAsync());
        Assert.Equal(InspectionCompany.YSHengAuto, allocation.SalesAccountingBook);
        Assert.Equal(InspectionCompany.YSHengAutomotive, allocation.PurchaseAccountingBook);
        Assert.Equal(5_500m, allocation.SellerPayableBefore);
        Assert.Equal(2_000m, allocation.SellerPayableAfter);
        Assert.Equal(purchase.Id, allocation.PurchaseInvoiceId);
        Assert.Single(await db.OfficialReceipts.AsNoTracking().Where(item => item.CollectionTransactionId == collectionId).ToListAsync());
        Assert.Equal(2_000m, (await OptionsAsync(finance, winner.Item1.Payment.Id)).GetProperty("sellerPayableAmount").GetDecimal());
        var reviewedInvoices = await admin.GetFromJsonAsync<JsonElement>("/api/purchase-invoices");
        var reviewedPurchase = reviewedInvoices.EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == purchase.Id);
        Assert.Equal(3_500m, reviewedPurchase.GetProperty("tradeInOffsetTotal").GetDecimal());
        Assert.Equal(2_000m, reviewedPurchase.GetProperty("remainingSellerPayable").GetDecimal());

        using var denied = await finance.PostAsJsonAsync(collectionUrl + "/reverse", new { reason = "Trade-in cancelled" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var reversed = await admin.PostAsJsonAsync(collectionUrl + "/reverse", new { reason = "Trade-in cancelled" });
            Assert.Equal(HttpStatusCode.OK, reversed.StatusCode);
            var aggregate = await reversed.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(historicalAmount, aggregate.GetProperty("collectedAmount").GetDecimal());
        }
        Assert.Equal(5_500m, (await OptionsAsync(finance, winner.Item1.Payment.Id)).GetProperty("sellerPayableAmount").GetDecimal());
        Assert.True((await db.OfficialReceipts.AsNoTracking().SingleAsync(item => item.CollectionTransactionId == collectionId)).IsVoided);
        Assert.NotNull((await db.TradeInAllocations.AsNoTracking().SingleAsync()).ReversedAt);
        Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.EntityId == allocation.Id && item.Action == "finance.tradeInAllocationPosted"));
        Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.EntityId == allocation.Id && item.Action == "finance.tradeInAllocationReversed"));
        Assert.Equal(CollectionStatus.Reconciled, (await db.CollectionTransactions.AsNoTracking().SingleAsync(item => item.Id == historical.Id)).Status);

        var sameBook = request with
        {
            Amount = 1_000m, PurchaseAccountingBook = request.SalesAccountingBook, Reference = "ACT-TRADE-IN-3", IdempotencyKey = Guid.NewGuid()
        };
        using var sameBookCreated = await finance.PostAsJsonAsync($"/api/payments/{first.Payment.Id}/collections", sameBook);
        Assert.Equal(HttpStatusCode.Created, sameBookCreated.StatusCode);
        var savedSameBook = await sameBookCreated.Content.ReadFromJsonAsync<JsonElement>();
        var pendingId = savedSameBook.GetProperty("collections").EnumerateArray().Single(item => item.GetProperty("reference").GetString() == "ACT-TRADE-IN-3").GetProperty("id").GetGuid();
        using var discarded = await admin.PostAsJsonAsync($"/api/collection-transactions/{pendingId}/reverse", new { reason = "Discard draft" });
        Assert.Equal(HttpStatusCode.OK, discarded.StatusCode);
        Assert.Equal(5_500m, (await OptionsAsync(finance, first.Payment.Id)).GetProperty("availableAmount").GetDecimal());
        Assert.Equal(1, await db.TradeInAllocations.CountAsync());
    }

    [Fact]
    public void Seller_entitlement_requires_verified_debt_and_excludes_completed_seller_payments()
    {
        var car = new Vehicle();
        var invoice = new PurchaseInvoice { Amount = 10_000m };
        Assert.Null(TradeInCredits.SellerPayable(car, invoice, null, []));
        Assert.Equal(10_000m, TradeInCredits.SellerPayable(car with { HasBankDebt = false }, invoice, null, []));
        Assert.Equal(0m, TradeInCredits.SellerPayable(car, invoice, "Bank evidence", []));
        Assert.Equal(0m, TradeInCredits.SellerPayable(car, invoice, null,
            [new SettlementReminder { Direction = SettlementDirection.PaySeller, Amount = 8_000m, IsPaid = true }]));
        Assert.Equal(8_000m, TradeInCredits.SellerPayable(car with { HasBankDebt = true }, invoice, null,
            [new SettlementReminder { Direction = SettlementDirection.PayBank, Amount = 2_000m, BankDebtAmount = 2_000m, IsPaid = true }]));
    }

    private static async Task LoginAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = "Synthetic-CI-123!" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<JsonElement> OptionsAsync(HttpClient client, Guid paymentId) =>
        Assert.Single((await client.GetFromJsonAsync<JsonElement>($"/api/payments/{paymentId}/trade-in-options")).EnumerateArray());

    private static (PaymentRecord Payment, FinanceInvoice Invoice) CreateReceivable(Vehicle vehicle, Customer buyer, decimal amount)
    {
        var payment = new PaymentRecord { VehicleId = vehicle.Id, CustomerId = buyer.Id, NettPrice = amount, FinanceWorkflowVersion = 2 };
        var invoice = new FinanceInvoice
        {
            PaymentRecordId = payment.Id, VehicleId = vehicle.Id, CustomerId = buyer.Id, CustomerName = buyer.Name, VehiclePlateNumber = vehicle.PlateNumber,
            Amount = amount, InvoiceNumber = $"SI-{vehicle.PlateNumber}"
        };
        return (payment, invoice);
    }

    private sealed class TradeInFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("SeedData:Enabled", "true");
            builder.UseSetting("SeedAdmin:Email", "trade-in-admin@example.test");
            builder.UseSetting("SeedAdmin:Password", "Synthetic-CI-123!");
            builder.UseSetting("Worker:Enabled", "false");
            builder.UseSetting("WhatsApp:SendingEnabled", "false");
            builder.UseSetting("WhatsApp:CaptureEnabled", "false");
            builder.ConfigureLogging(logging => logging.ClearProviders());
        }
    }

    private sealed class TradeInPostgresFactAttribute : FactAttribute
    {
        public TradeInPostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")))
                Skip = "Set WHATSAPP_TEST_POSTGRES to an isolated local whatsapp_ci database.";
        }
    }
}
