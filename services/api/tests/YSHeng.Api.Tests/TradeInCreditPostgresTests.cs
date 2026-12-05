using System.IO.Compression;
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
        var unclassifiedPaidVoucher = new PaymentVoucher { VehicleId = previousCar.Id, PayeeName = "Synthetic Seller Nominee", Amount = 500m, Status = PaymentVoucherStatus.Paid };
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(buyer, owner, previousCar, firstSale, secondSale, purchase, revision, first.Payment, first.Invoice, second.Payment, second.Invoice, historical,
            new SettlementReminder
            {
                VehicleId = previousCar.Id, OwnerId = owner.Id, Amount = 4_000m, BankDebtAmount = 4_000m, IsPaid = true, Direction = SettlementDirection.PayBank
            },
            unclassifiedPaidVoucher);
        await db.SaveChangesAsync();

        var options = await OptionsAsync(finance, first.Payment.Id);
        Assert.Equal(6_000m, options.GetProperty("sellerPayableAmount").GetDecimal());
        Assert.Equal(5_500m, options.GetProperty("availableAmount").GetDecimal());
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
        Assert.Equal(6_000m, allocation.SellerPayableBefore);
        Assert.Equal(2_500m, allocation.SellerPayableAfter);
        Assert.Equal(purchase.Id, allocation.PurchaseInvoiceId);
        var officialReceipt = Assert.Single(await db.OfficialReceipts.AsNoTracking().Where(item => item.CollectionTransactionId == collectionId).ToListAsync());
        Assert.Equal(2_500m, (await OptionsAsync(finance, winner.Item1.Payment.Id)).GetProperty("sellerPayableAmount").GetDecimal());
        var reviewedInvoices = await admin.GetFromJsonAsync<JsonElement>("/api/purchase-invoices");
        var reviewedPurchase = reviewedInvoices.EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == purchase.Id);
        Assert.Equal(3_500m, reviewedPurchase.GetProperty("tradeInOffsetTotal").GetDecimal());
        Assert.Equal(2_500m, reviewedPurchase.GetProperty("remainingSellerPayable").GetDecimal());
        using var unauthenticated = factory.CreateClient();
        using var deniedExport = await unauthenticated.GetAsync("/api/payments/export-autocount");
        Assert.Equal(HttpStatusCode.Unauthorized, deniedExport.StatusCode);
        var postedRows = await ContraRowsAsync(finance);
        Assert.Equal(4, postedRows.Count);
        Assert.All(postedRows, row =>
        {
            Assert.Equal("Posting", row["Event"]);
            Assert.Equal($"TC-{allocation.Id:N}", row["ContraReference"]);
            Assert.Equal(winner.Item1.Invoice.InvoiceNumber, row["SalesInvoiceNumber"]);
            Assert.Equal(purchase.InvoiceNumber, row["PurchaseInvoiceNumber"]);
            Assert.Equal(officialReceipt.ReceiptNumber, row["CustomerReceipt"]);
            Assert.Equal(previousCar.PlateNumber, row["TradeInPlate"]);
        });
        Assert.Contains(postedRows, row => row["AccountRole"] == "A/P - trade-in seller" && row["AccountingBook"] == "YS Heng Automotive" && row["Debit"] == "3500");
        Assert.Contains(postedRows, row => row["AccountRole"] == "A/R - vehicle buyer" && row["AccountingBook"] == "YS Heng Auto" && row["Credit"] == "3500");

        using var denied = await finance.PostAsJsonAsync(collectionUrl + "/reverse", new { reason = "Trade-in cancelled" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var reversed = await admin.PostAsJsonAsync(collectionUrl + "/reverse", new { reason = "Trade-in cancelled" });
            Assert.Equal(HttpStatusCode.OK, reversed.StatusCode);
            var aggregate = await reversed.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(historicalAmount, aggregate.GetProperty("collectedAmount").GetDecimal());
        }
        Assert.Equal(6_000m, (await OptionsAsync(finance, winner.Item1.Payment.Id)).GetProperty("sellerPayableAmount").GetDecimal());
        Assert.True((await db.OfficialReceipts.AsNoTracking().SingleAsync(item => item.CollectionTransactionId == collectionId)).IsVoided);
        Assert.NotNull((await db.TradeInAllocations.AsNoTracking().SingleAsync()).ReversedAt);
        Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.EntityId == allocation.Id && item.Action == "finance.tradeInAllocationPosted"));
        Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.EntityId == allocation.Id && item.Action == "finance.tradeInAllocationReversed"));
        Assert.Equal(CollectionStatus.Reconciled, (await db.CollectionTransactions.AsNoTracking().SingleAsync(item => item.Id == historical.Id)).Status);
        var contraHistory = await ContraRowsAsync(finance);
        Assert.Equal(8, contraHistory.Count);
        var reversalRows = contraHistory.Where(row => row["Event"] == "Reversal").ToList();
        Assert.Equal(4, reversalRows.Count);
        Assert.All(reversalRows, row =>
        {
            Assert.Equal($"TC-{allocation.Id:N}", row["ContraReference"]);
            Assert.Equal("Trade-in cancelled", row["ReversalReason"]);
        });
        Assert.Contains(reversalRows, row => row["AccountRole"] == "A/P - trade-in seller" && row["Credit"] == "3500");
        Assert.Contains(reversalRows, row => row["AccountRole"] == "A/R - vehicle buyer" && row["Debit"] == "3500");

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

        var classifyPaidRoute = $"/api/payment-vouchers/{unclassifiedPaidVoucher.Id}/classify-seller-payment";
        using var deniedClassification = await finance.PostAsJsonAsync(classifyPaidRoute, new { paysVehicleSeller = false, reason = "Separate historical fee" });
        Assert.Equal(HttpStatusCode.Forbidden, deniedClassification.StatusCode);
        using var reasonRequired = await admin.PostAsJsonAsync(classifyPaidRoute, new { paysVehicleSeller = false, reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, reasonRequired.StatusCode);
        using var releasePaid = await admin.PostAsJsonAsync(classifyPaidRoute, new { paysVehicleSeller = false, reason = "Separate historical fee" });
        Assert.Equal(HttpStatusCode.OK, releasePaid.StatusCode);
        using var repeatClassification = await admin.PostAsJsonAsync(classifyPaidRoute, new { paysVehicleSeller = true, reason = "Already classified" });
        Assert.Equal(HttpStatusCode.Conflict, repeatClassification.StatusCode);
        var classifiedPaid = await db.PaymentVouchers.AsNoTracking().SingleAsync(item => item.Id == unclassifiedPaidVoucher.Id);
        Assert.False(classifiedPaid.PaysVehicleSeller);
        Assert.Equal("Separate historical fee", classifiedPaid.SellerClassificationReason);
        Assert.NotNull(classifiedPaid.SellerClassifiedAt);
        Assert.Equal(unclassifiedPaidVoucher.Status, classifiedPaid.Status);
        Assert.Equal(unclassifiedPaidVoucher.Amount, classifiedPaid.Amount);
        Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.EntityId == unclassifiedPaidVoucher.Id && item.Action == "paymentVoucher.legacySellerClassificationRecorded"));
        Assert.Equal(6_000m, (await OptionsAsync(finance, first.Payment.Id)).GetProperty("availableAmount").GetDecimal());

        var secondPreviousCar = previousCar with { Id = Guid.NewGuid(), PlateNumber = "TI1001", HasBankDebt = false };
        var secondPurchase = purchase with { Id = Guid.NewGuid(), VehicleId = secondPreviousCar.Id, Amount = 6_000m, InvoiceNumber = "PI-TRADE-FULL" };
        var nomineeVoucher = new PaymentVoucher
        {
            VehicleId = secondPreviousCar.Id, PayeeName = "Confirmed Seller Nominee", Amount = 500m, Status = PaymentVoucherStatus.Paid
        };
        var unclassifiedApprovedVoucher = new PaymentVoucher
        {
            VehicleId = secondPreviousCar.Id, PayeeName = "Separate Supplier", Amount = 250m, Status = PaymentVoucherStatus.Approved
        };
        db.AddRange(secondPreviousCar, secondPurchase, revision with
        {
            Id = Guid.NewGuid(), PurchaseInvoiceId = secondPurchase.Id, InvoiceNumber = secondPurchase.InvoiceNumber,
            SourceVehicleId = secondPreviousCar.Id, Amount = secondPurchase.Amount
        }, nomineeVoucher, unclassifiedApprovedVoucher);
        await db.SaveChangesAsync();
        using var confirmSeller = await admin.PostAsJsonAsync($"/api/payment-vouchers/{nomineeVoucher.Id}/classify-seller-payment",
            new { paysVehicleSeller = true, reason = "Verified seller nominee" });
        Assert.Equal(HttpStatusCode.OK, confirmSeller.StatusCode);
        var fullCreditRequest = sameBook with
        {
            Amount = 5_500m, Reference = "ACT-TRADE-IN-FINAL", IdempotencyKey = Guid.NewGuid(), TradeInVehicleId = secondPreviousCar.Id
        };
        using var blockedByUnknownApproved = await finance.PostAsJsonAsync($"/api/payments/{first.Payment.Id}/collections", fullCreditRequest);
        Assert.Equal(HttpStatusCode.BadRequest, blockedByUnknownApproved.StatusCode);
        using var classifyApproved = await admin.PostAsJsonAsync($"/api/payment-vouchers/{unclassifiedApprovedVoucher.Id}/classify-seller-payment",
            new { paysVehicleSeller = false, reason = "Separate supplier invoice" });
        Assert.Equal(HttpStatusCode.OK, classifyApproved.StatusCode);
        using var fullCredit = await finance.PostAsJsonAsync($"/api/payments/{first.Payment.Id}/collections", fullCreditRequest);
        Assert.Equal(HttpStatusCode.Created, fullCredit.StatusCode);
        var savedFullCredit = await fullCredit.Content.ReadFromJsonAsync<JsonElement>();
        var fullCreditId = savedFullCredit.GetProperty("collections").EnumerateArray().Single(item => item.GetProperty("reference").GetString() == "ACT-TRADE-IN-FINAL").GetProperty("id").GetGuid();
        db.DocumentBlobs.Add(new DocumentBlob
        {
            VehicleId = first.Payment.VehicleId, PaymentRecordId = first.Payment.Id, CollectionTransactionId = fullCreditId,
            Category = FileCategory.PaymentInvoice, FileName = "synthetic-final-trade-in-invoice.pdf"
        });
        await db.SaveChangesAsync();
        using var finalized = await finance.PostAsync($"/api/collection-transactions/{fullCreditId}/reconcile", null);
        Assert.Equal(HttpStatusCode.OK, finalized.StatusCode);
        var fullAllocation = await db.TradeInAllocations.AsNoTracking().SingleAsync(item => item.CollectionTransactionId == fullCreditId);
        Assert.Equal(fullAllocation.SalesAccountingBook, fullAllocation.PurchaseAccountingBook);
        Assert.Equal(0m, fullAllocation.SellerPayableAfter);
        var repeatPayout = new PaymentVoucher
        {
            VehicleId = secondPreviousCar.Id, PayeeName = "Alternate Seller Nominee", Amount = 1m, PaysVehicleSeller = true,
            Purpose = "Acquisition payment", IssuedDate = new DateOnly(2026, 12, 1), SourceAccountCode = "BANK", AccountingAccountCode = "AP"
        };
        using var rejectedPayout = await finance.PostAsJsonAsync("/api/payment-vouchers", repeatPayout);
        Assert.Equal(HttpStatusCode.Conflict, rejectedPayout.StatusCode);
        Assert.False(await db.PaymentVouchers.AnyAsync(item => item.Id == repeatPayout.Id));
        var otherExpense = repeatPayout with { Id = Guid.NewGuid(), PaysVehicleSeller = false, Purpose = "Separate repair expense" };
        using var createdExpense = await finance.PostAsJsonAsync("/api/payment-vouchers", otherExpense);
        Assert.Equal(HttpStatusCode.Created, createdExpense.StatusCode);
        using var approvedExpense = await admin.PostAsync($"/api/payment-vouchers/{otherExpense.Id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approvedExpense.StatusCode);
        using var relabelled = await finance.PutAsJsonAsync($"/api/payment-vouchers/{otherExpense.Id}", otherExpense with { PaysVehicleSeller = true });
        Assert.Equal(HttpStatusCode.Conflict, relabelled.StatusCode);
        using var paidExpense = await finance.PostAsJsonAsync($"/api/payment-vouchers/{otherExpense.Id}/mark-paid", new { paymentEvidenceReference = "REPAIR-TEST-TRANSFER" });
        Assert.Equal(HttpStatusCode.OK, paidExpense.StatusCode);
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

    private static async Task<IReadOnlyList<Dictionary<string, string>>> ContraRowsAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/payments/export-autocount");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType?.MediaType);
        using var archive = new ZipArchive(new MemoryStream(await response.Content.ReadAsByteArrayAsync()));
        return AutoCountExportTests.Rows(archive, "TradeInContra");
    }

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
