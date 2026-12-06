using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using SkiaSharp;
using UglyToad.PdfPig;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class BookingDepositPostgresTests
{
    private const string Password = "Synthetic-Booking-123!";
    private const string BossEmail = "booking-boss@example.test";
    private const string SalesEmail = "booking-sales@example.test";
    private const string Route = "/api/booking-deposits";

    [BookingPostgresFact]
    public async Task Sales_records_bank_and_cash_topups_before_invoice_and_finance_credits_each_original_receipt_once()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(connection.Host, new[] { "localhost", "127.0.0.1" });
        Assert.Equal("whatsapp_ci", connection.Database);
        var database = "booking_check_" + Guid.NewGuid().ToString("N");
        await using (var postgres = new NpgsqlConnection(connection.ConnectionString))
        {
            await postgres.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", postgres);
            await create.ExecuteNonQueryAsync();
        }
        connection.Database = database;
        await using var factory = new BookingFactory(connection.ConnectionString);
        using var boss = factory.CreateClient();
        using var sales = factory.CreateClient();
        using var otherSales = factory.CreateClient();
        using var finance = factory.CreateClient();
        using var loanHandler = factory.CreateClient();
        using var otherLoan = factory.CreateClient();
        await LoginAsync(boss, BossEmail);
        await AddUserAsync(boss, sales, SalesEmail, "Sales");
        await AddUserAsync(boss, otherSales, "booking-other-sales@example.test", "Sales");
        await AddUserAsync(boss, finance, "booking-finance@example.test", "Finance");
        await AddUserAsync(boss, loanHandler, "booking-loan@example.test", "Loan");
        await AddUserAsync(boss, otherLoan, "booking-other-loan@example.test", "Loan");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var salesId = await db.Users.Where(user => user.Email == SalesEmail).Select(user => user.Id).SingleAsync();
        var loanUserId = await db.Users.Where(user => user.Email == "booking-loan@example.test").Select(user => user.Id).SingleAsync();
        var buyer = new Customer { Name = "Synthetic Booking Buyer", Phone = "0197776543" };
        var vehicle = new Vehicle { PlateNumber = "BK1101", CustomerId = buyer.Id, SalesAgentUserId = salesId, SellingPrice = 10_000m, BossConfirmed = true };
        var loan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer.Id, Status = LoanStatus.Approved, TakenByUserId = loanUserId };
        db.AddRange(buyer, vehicle, loan, new DocumentBlob
        {
            VehicleId = vehicle.Id, CustomerId = buyer.Id, OwnershipType = DocumentOwnershipType.Seller, Category = FileCategory.IdentityCard
        });
        await db.SaveChangesAsync();

        var today = AutoCountDateRules.SingaporeAccountingDate(DateTime.UtcNow);
        var bankKey = Guid.NewGuid();
        var jpeg = CreateJpeg();
        using var missingBuyerEvidence = await RecordAsync(sales, vehicle, buyer, "BankTransfer", "500", today, bankKey, "BOOKING-TEST-1", jpeg);
        Assert.Equal(HttpStatusCode.BadRequest, missingBuyerEvidence.StatusCode);
        db.DocumentBlobs.Add(new DocumentBlob
        {
            VehicleId = vehicle.Id, CustomerId = buyer.Id, OwnershipType = DocumentOwnershipType.Buyer,
            Category = FileCategory.IdentityCard, FileName = "synthetic-buyer.jpg", MimeType = "image/jpeg", Content = jpeg
        });
        await db.SaveChangesAsync();
        using var unassignedSales = await RecordAsync(otherSales, vehicle, buyer, "BankTransfer", "500", today, bankKey, "BOOKING-TEST-1", jpeg);
        Assert.Equal(HttpStatusCode.Forbidden, unassignedSales.StatusCode);
        using var invalidDate = await RecordAsync(sales, vehicle, buyer, "BankTransfer", "500", today.AddDays(1), bankKey, "BOOKING-TEST-1", jpeg);
        Assert.Equal(HttpStatusCode.BadRequest, invalidDate.StatusCode);
        using var noBankProof = await RecordAsync(sales, vehicle, buyer, "BankTransfer", "500", today, bankKey, "BOOKING-TEST-1");
        Assert.Equal(HttpStatusCode.BadRequest, noBankProof.StatusCode);
        using var zeroPayment = await RecordAsync(sales, vehicle, buyer, "Cash", "0", today, Guid.NewGuid(), "Invalid amount");
        Assert.Equal(HttpStatusCode.BadRequest, zeroPayment.StatusCode);

        using var bankCreated = await RecordAsync(sales, vehicle, buyer, "BankTransfer", "500", today, bankKey, "BOOKING-TEST-1", jpeg);
        var bank = await ReadAsync(bankCreated, HttpStatusCode.Created);
        var bankId = bank.GetProperty("id").GetGuid();
        var bankUrl = $"{Route}/{bankId}";
        using var retry = await RecordAsync(sales, vehicle, buyer, "BankTransfer", "500", today, bankKey, "BOOKING-TEST-1", jpeg);
        Assert.Equal(bankId, (await ReadAsync(retry, HttpStatusCode.OK)).GetProperty("id").GetGuid());
        using var duplicateBankReference = await RecordAsync(sales, vehicle, buyer, "BankTransfer", "500", today, Guid.NewGuid(), "booking-test-1", jpeg);
        Assert.Equal(HttpStatusCode.Conflict, duplicateBankReference.StatusCode);
        Assert.Single((await sales.GetFromJsonAsync<JsonElement>(Route)).EnumerateArray());
        Assert.Empty((await otherSales.GetFromJsonAsync<JsonElement>(Route)).EnumerateArray());
        using var hiddenProof = await otherSales.GetAsync(bankUrl + "/evidence/content");
        Assert.Equal(HttpStatusCode.Forbidden, hiddenProof.StatusCode);
        using var ownProof = await sales.GetAsync(bankUrl + "/evidence/content");
        Assert.Equal(jpeg, await ownProof.Content.ReadAsByteArrayAsync());
        using var pendingReceipt = await sales.GetAsync(bankUrl + "/receipt/content");
        Assert.Equal(HttpStatusCode.NotFound, pendingReceipt.StatusCode);
        using var financeSelfPosting = await finance.PostAsync(bankUrl + "/confirm", null);
        Assert.Equal(HttpStatusCode.Forbidden, financeSelfPosting.StatusCode);
        using var bankConfirmed = await boss.PostAsync(bankUrl + "/confirm", null);
        bank = await ReadAsync(bankConfirmed, HttpStatusCode.OK);
        var bankReceiptId = bank.GetProperty("officialReceiptId").GetGuid();
        using var confirmAgain = await boss.PostAsync(bankUrl + "/confirm", null);
        Assert.Equal(bankReceiptId, (await ReadAsync(confirmAgain, HttpStatusCode.OK)).GetProperty("officialReceiptId").GetGuid());
        var originalBankReceipt = await ReadReceiptAsync(sales, bankUrl, bank.GetProperty("officialReceiptNumber").GetString()!, "Bank transfer");

        using var cashCreated = await RecordAsync(sales, vehicle, buyer, "Cash", "250", today, Guid.NewGuid(), "Cash top-up", jpeg);
        var cash = await ReadAsync(cashCreated, HttpStatusCode.Created);
        var cashId = cash.GetProperty("id").GetGuid();
        var cashUrl = $"{Route}/{cashId}";
        var handoverId = cash.GetProperty("cashHandoverId").GetGuid();
        var handoverUrl = $"/api/cash-handovers/{handoverId}";
        Assert.Equal("ReceivedBySales", cash.GetProperty("cashHandoverStatus").GetString());
        Assert.True(cash.GetProperty("hasEvidence").GetBoolean());
        using var prematureAcceptance = await boss.PostAsync(handoverUrl + "/accept", null);
        Assert.Equal(HttpStatusCode.BadRequest, prematureAcceptance.StatusCode);
        using var handoverRequest = await sales.PostAsync(handoverUrl + "/request-handover", null);
        Assert.Equal(HttpStatusCode.OK, handoverRequest.StatusCode);
        using var handedOver = await finance.PostAsync(handoverUrl + "/hand-over", null);
        Assert.Equal(HttpStatusCode.OK, handedOver.StatusCode);
        using var selfAccepted = await finance.PostAsync(handoverUrl + "/accept", null);
        Assert.Equal(HttpStatusCode.BadRequest, selfAccepted.StatusCode);
        using var cashAccepted = await boss.PostAsync(handoverUrl + "/accept", null);
        var acceptedCash = await ReadAsync(cashAccepted, HttpStatusCode.OK);
        var cashReceiptId = acceptedCash.GetProperty("officialReceiptId").GetGuid();
        var originalCashReceipt = await ReadReceiptAsync(sales, cashUrl, acceptedCash.GetProperty("officialReceiptNumber").GetString()!, "Cash");
        Assert.False(await db.CollectionTransactions.AnyAsync(item => item.BookingDepositId == bankId || item.BookingDepositId == cashId));
        Assert.False(await db.FinanceInvoices.AnyAsync(item => item.VehicleId == vehicle.Id));

        var sale = new FinanceSaleRequest(vehicle.Id, 10_000m, 0m, 0m, 0m, null, null, salesId);
        using var unsignedSale = await finance.PostAsJsonAsync("/api/payments/finance-sale", sale);
        Assert.Equal(HttpStatusCode.BadRequest, unsignedSale.StatusCode);
        Assert.Contains("finance_loan_signature_required", await unsignedSale.Content.ReadAsStringAsync());
        db.Entry(loan).Property(item => item.AgreementSignedAt).CurrentValue = today.AddDays(1);
        await db.SaveChangesAsync();
        using var futureSale = await finance.PostAsJsonAsync("/api/payments/finance-sale", sale);
        Assert.Contains("finance_loan_signature_required", await futureSale.Content.ReadAsStringAsync());
        db.Entry(loan).Property(item => item.AgreementSignedAt).CurrentValue = today;
        var extraLoan = loan with { Id = Guid.NewGuid(), AgreementSignedAt = today };
        db.Add(extraLoan);
        await db.SaveChangesAsync();
        using var ambiguousSale = await finance.PostAsJsonAsync("/api/payments/finance-sale", sale);
        Assert.Contains("sale_identity_ambiguous", await ambiguousSale.Content.ReadAsStringAsync());
        db.Entry(extraLoan).Property(item => item.Status).CurrentValue = LoanStatus.Rejected;
        await db.SaveChangesAsync();
        using var saleCreated = await finance.PostAsJsonAsync("/api/payments/finance-sale", sale);
        var paymentId = (await ReadAsync(saleCreated, HttpStatusCode.Created)).GetProperty("id").GetGuid();

        using var tooMuch = await finance.PostAsJsonAsync($"/api/payments/{paymentId}/collections", new
        {
            amount = 9_251m, method = "BankTransfer", reference = "BOOKING-EXCESS-TEST", receivedDate = today, idempotencyKey = Guid.NewGuid()
        });
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
        using var wrongBook = await finance.PostAsJsonAsync(bankUrl + "/link", new { paymentRecordId = paymentId, accountingBook = "YSHengAutomotive" });
        Assert.Equal(HttpStatusCode.Conflict, wrongBook.StatusCode);
        var scopedUrl = $"/api/loan-booking-deposits/{loan.Id}";
        using var deniedSales = await otherSales.GetAsync(scopedUrl);
        Assert.Equal(HttpStatusCode.NotFound, deniedSales.StatusCode);
        using var deniedLoan = await otherLoan.GetAsync(scopedUrl);
        Assert.Equal(HttpStatusCode.NotFound, deniedLoan.StatusCode);
        using var deniedFinance = await finance.GetAsync(scopedUrl);
        Assert.Equal(HttpStatusCode.Forbidden, deniedFinance.StatusCode);
        var options = await loanHandler.GetFromJsonAsync<JsonElement>(scopedUrl);
        Assert.Equal(2, options.GetProperty("deposits").GetArrayLength());
        Assert.Contains(options.GetProperty("invoices").EnumerateArray(), invoice => invoice.GetProperty("paymentRecordId").GetGuid() == paymentId);
        var link = new { paymentRecordId = paymentId, accountingBook = "YSHengAuto" };
        await db.PaymentRecords.Where(item => item.Id == paymentId).ExecuteUpdateAsync(update => update.SetProperty(item => item.SaleKind, "Cash"));
        var cashInvoiceOptions = await loanHandler.GetFromJsonAsync<JsonElement>(scopedUrl);
        Assert.Empty(cashInvoiceOptions.GetProperty("invoices").EnumerateArray());
        using var wrongSale = await loanHandler.PostAsJsonAsync($"{scopedUrl}/{bankId}/link", link);
        Assert.Equal(HttpStatusCode.Conflict, wrongSale.StatusCode);
        await db.PaymentRecords.Where(item => item.Id == paymentId).ExecuteUpdateAsync(update => update.SetProperty(item => item.SaleKind, (string?)null));
        var legacyOptions = await loanHandler.GetFromJsonAsync<JsonElement>(scopedUrl);
        Assert.Empty(legacyOptions.GetProperty("invoices").EnumerateArray());
        var bankInvoiceEvidence = new BankInvoice { LoanId = loan.Id, VehicleId = vehicle.Id, CustomerId = buyer.Id, PaymentRecordId = paymentId, IssuedAt = DateTime.UtcNow };
        db.BankInvoices.Add(bankInvoiceEvidence);
        await db.SaveChangesAsync();
        legacyOptions = await loanHandler.GetFromJsonAsync<JsonElement>(scopedUrl);
        Assert.Single(legacyOptions.GetProperty("invoices").EnumerateArray());
        db.BankInvoices.Remove(bankInvoiceEvidence);
        await db.SaveChangesAsync();
        await db.PaymentRecords.Where(item => item.Id == paymentId).ExecuteUpdateAsync(update => update.SetProperty(item => item.SaleKind, "Financed"));
        await db.LoanApplications.Where(item => item.Id == loan.Id).ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, LoanStatus.Rejected));
        using var rejectedOptions = await loanHandler.GetAsync(scopedUrl);
        Assert.Equal(HttpStatusCode.NotFound, rejectedOptions.StatusCode);
        using var rejectedLink = await loanHandler.PostAsJsonAsync($"{scopedUrl}/{bankId}/link", link);
        Assert.Equal(HttpStatusCode.NotFound, rejectedLink.StatusCode);
        await db.LoanApplications.Where(item => item.Id == loan.Id).ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, LoanStatus.Approved));
        await db.LoanApplications.Where(item => item.Id == extraLoan.Id).ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, LoanStatus.Approved));
        using var ambiguousOptions = await loanHandler.GetAsync(scopedUrl);
        Assert.Equal(HttpStatusCode.NotFound, ambiguousOptions.StatusCode);
        await db.LoanApplications.Where(item => item.Id == extraLoan.Id).ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, LoanStatus.Rejected));
        var laterBuyer = new Customer { Name = "Synthetic later buyer" };
        db.Customers.Add(laterBuyer);
        await db.SaveChangesAsync();
        await db.Vehicles.Where(item => item.Id == vehicle.Id).ExecuteUpdateAsync(update => update.SetProperty(item => item.CustomerId, laterBuyer.Id));
        using var staleBuyer = await loanHandler.GetAsync(scopedUrl);
        Assert.Equal(HttpStatusCode.NotFound, staleBuyer.StatusCode);
        await db.Vehicles.Where(item => item.Id == vehicle.Id).ExecuteUpdateAsync(update => update.SetProperty(item => item.CustomerId, buyer.Id));
        using var deniedLink = await otherSales.PostAsJsonAsync($"{scopedUrl}/{bankId}/link", link);
        Assert.Equal(HttpStatusCode.NotFound, deniedLink.StatusCode);
        using var assignedLink = await loanHandler.PostAsJsonAsync($"{scopedUrl}/{bankId}/link", link);
        Assert.Equal(bankReceiptId, (await ReadAsync(assignedLink, HttpStatusCode.OK)).GetProperty("officialReceiptId").GetGuid());
        await db.LoanApplications.Where(item => item.Id == loan.Id).ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, LoanStatus.Rejected));
        using var rejectedRetry = await loanHandler.PostAsJsonAsync($"{scopedUrl}/{bankId}/link", link);
        Assert.Equal(HttpStatusCode.NotFound, rejectedRetry.StatusCode);
        await db.LoanApplications.Where(item => item.Id == loan.Id).ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, LoanStatus.Approved));
        var concurrentLinks = await Task.WhenAll(finance.PostAsJsonAsync(bankUrl + "/link", link), finance.PostAsJsonAsync(bankUrl + "/link", link));
        foreach (var response in concurrentLinks)
        {
            using (response)
                Assert.Equal(bankReceiptId, (await ReadAsync(response, HttpStatusCode.OK)).GetProperty("officialReceiptId").GetGuid());
        }
        using var cashLinked = await sales.PostAsJsonAsync($"{scopedUrl}/{cashId}/link", link);
        Assert.Equal(cashReceiptId, (await ReadAsync(cashLinked, HttpStatusCode.OK)).GetProperty("officialReceiptId").GetGuid());
        Assert.Equal(originalBankReceipt, await ReadReceiptAsync(sales, bankUrl, bank.GetProperty("officialReceiptNumber").GetString()!, "Bank transfer"));
        Assert.Equal(originalCashReceipt, await ReadReceiptAsync(sales, cashUrl, acceptedCash.GetProperty("officialReceiptNumber").GetString()!, "Cash"));

        var posted = await db.CollectionTransactions.AsNoTracking().Where(item => item.PaymentRecordId == paymentId).ToListAsync();
        Assert.Equal(2, posted.Count);
        Assert.Equal(750m, FinanceV2Rules.CollectedAmount(posted));
        var bankCollection = Assert.Single(posted, item => item.BookingDepositId == bankId);
        Assert.Equal(bankReceiptId, bankCollection.OfficialReceiptId);
        var cashHandover = await db.CashHandovers.AsNoTracking().SingleAsync(item => item.Id == handoverId);
        Assert.Equal(paymentId, cashHandover.PaymentRecordId);
        Assert.Equal(cashReceiptId, cashHandover.OfficialReceiptId);
        Assert.Equal(InspectionCompany.YSHengAuto, (await db.FinanceInvoices.SingleAsync(item => item.PaymentRecordId == paymentId)).AccountingBook);

        var reversal = new { reason = "Synthetic bank posting correction" };
        using var bypass = await boss.PostAsJsonAsync($"/api/collection-transactions/{bankCollection.Id}/reverse", reversal);
        Assert.Equal(HttpStatusCode.Conflict, bypass.StatusCode);
        using var reversed = await boss.PostAsJsonAsync(bankUrl + "/reverse", reversal);
        Assert.True((await ReadAsync(reversed, HttpStatusCode.OK)).GetProperty("officialReceiptVoided").GetBoolean());
        using var reversedAgain = await boss.PostAsJsonAsync(bankUrl + "/reverse", reversal);
        Assert.Equal(HttpStatusCode.OK, reversedAgain.StatusCode);
        using var voidedReceipt = await sales.GetAsync(bankUrl + "/receipt/content");
        Assert.Equal(HttpStatusCode.Conflict, voidedReceipt.StatusCode);
        using var voidedLinkedReceipt = await finance.GetAsync($"/api/collection-transactions/{bankCollection.Id}/official-receipt/content");
        Assert.Equal(HttpStatusCode.Conflict, voidedLinkedReceipt.StatusCode);
        posted = await db.CollectionTransactions.AsNoTracking().Where(item => item.PaymentRecordId == paymentId).ToListAsync();
        Assert.Equal(250m, FinanceV2Rules.CollectedAmount(posted));
        var payment = await db.PaymentRecords.AsNoTracking().SingleAsync(item => item.Id == paymentId);
        Assert.Equal(9_750m, FinanceV2Rules.Balance(payment, posted));
        Assert.Equal(2, await db.OfficialReceipts.CountAsync(item => item.PaymentRecordId == paymentId));
        Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.EntityId == bankId && item.Action == "bookingDeposit.reversed"));

        var cancel = new { outcome = "Refunded", alreadyPosted = true, reference = "QA-REFUND-1", reason = "Customer cancelled" };
        using var missingAccountingStatus = await boss.PostAsJsonAsync(cashUrl + "/cancel", new { outcome = "Refunded", reference = "QA-REFUND-1", reason = "Customer cancelled" });
        Assert.Equal(HttpStatusCode.BadRequest, missingAccountingStatus.StatusCode);
        using var unauthorisedCancel = await sales.PostAsJsonAsync(cashUrl + "/cancel", cancel);
        Assert.Equal(HttpStatusCode.Forbidden, unauthorisedCancel.StatusCode);
        using var cancelled = await boss.PostAsJsonAsync(cashUrl + "/cancel", cancel);
        var cancellation = await ReadAsync(cancelled, HttpStatusCode.OK);
        Assert.Equal("Cancelled", cancellation.GetProperty("status").GetString());
        Assert.False(cancellation.GetProperty("officialReceiptVoided").GetBoolean());
        Assert.Equal("Refunded", cancellation.GetProperty("cancellationOutcome").GetString());
        using var cancelRetry = await boss.PostAsJsonAsync(cashUrl + "/cancel", cancel);
        Assert.Equal(HttpStatusCode.OK, cancelRetry.StatusCode);
        using var conflictingCancel = await boss.PostAsJsonAsync(cashUrl + "/cancel", new { outcome = "Forfeited", alreadyPosted = true, reference = "QA-REFUND-1", reason = "Customer cancelled" });
        Assert.Equal(HttpStatusCode.Conflict, conflictingCancel.StatusCode);
        using var cancellationReceipt = await sales.GetAsync(cashUrl + "/receipt/content");
        Assert.Equal(HttpStatusCode.OK, cancellationReceipt.StatusCode);
        using var cannotVoidCancellation = await boss.PostAsJsonAsync(cashUrl + "/reverse", reversal);
        Assert.Equal(HttpStatusCode.Conflict, cannotVoidCancellation.StatusCode);
        var afterCancellation = await db.CollectionTransactions.AsNoTracking().Where(item => item.PaymentRecordId == paymentId).ToListAsync();
        Assert.Equal(0m, FinanceV2Rules.CollectedAmount(afterCancellation));
        Assert.False((await db.OfficialReceipts.AsNoTracking().SingleAsync(item => item.Id == cashReceiptId)).IsVoided);
        Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.EntityId == cashId && item.Action == "bookingDeposit.cancellationRecorded"));

        // A separate registered cash sale has no LoanApplication and is reachable only by its assigned broker.
        var cashVehicle = vehicle with { Id = Guid.NewGuid(), PlateNumber = "CASH1102", SaleKind = "Cash", SaleKindCustomerId = buyer.Id };
        var cashPayment = payment with { Id = Guid.NewGuid(), VehicleId = cashVehicle.Id, SaleKind = "Cash", NettPrice = 500m, CalculatedNettPrice = 500m, NettPriceVariance = 0m };
        var originalInvoice = await db.FinanceInvoices.AsNoTracking().SingleAsync(item => item.PaymentRecordId == paymentId);
        var cashInvoice = originalInvoice with { Id = Guid.NewGuid(), VehicleId = cashVehicle.Id, PaymentRecordId = cashPayment.Id, VehiclePlateNumber = cashVehicle.PlateNumber, InvoiceNumber = "QA-CASH-1102", Amount = 500m };
        var originalDeposit = await db.BookingDeposits.AsNoTracking().SingleAsync(item => item.Id == bankId);
        var standaloneDeposit = originalDeposit with { Id = Guid.NewGuid(), VehicleId = cashVehicle.Id, PlateNumber = cashVehicle.PlateNumber, Status = BookingDepositStatus.Confirmed, IdempotencyKey = Guid.NewGuid(), NormalizedReference = "QA-CASH-BOOKING-1102", Reference = "QA-CASH-BOOKING-1102", PaymentRecordId = null, FinanceInvoiceId = null, LinkedAt = null, LinkedBy = null, ReversedAt = null, ReversedBy = null, ReversalReason = null };
        var standaloneReceipt = new OfficialReceipt { BookingDepositId = standaloneDeposit.Id, ReceiptNumber = "QA-CASH-RCPT-1102", Amount = standaloneDeposit.Amount, CreatedBy = salesId, Content = originalBankReceipt };
        db.AddRange(cashVehicle, cashPayment, cashInvoice, standaloneDeposit, standaloneReceipt);
        await db.SaveChangesAsync();
        Assert.False(await db.LoanApplications.AnyAsync(item => item.VehicleId == cashVehicle.Id));
        var cashScope = $"/api/vehicle-booking-deposits/{cashVehicle.Id}";
        using var otherCashOptions = await otherSales.GetAsync(cashScope);
        Assert.Equal(HttpStatusCode.NotFound, otherCashOptions.StatusCode);
        using var otherCashLink = await otherSales.PostAsJsonAsync($"{cashScope}/{standaloneDeposit.Id}/link", new { paymentRecordId = cashPayment.Id, accountingBook = "YSHengAuto" });
        Assert.Equal(HttpStatusCode.NotFound, otherCashLink.StatusCode);
        var cashOptions = await sales.GetFromJsonAsync<JsonElement>(cashScope);
        Assert.Single(cashOptions.GetProperty("deposits").EnumerateArray());
        Assert.Single(cashOptions.GetProperty("invoices").EnumerateArray());
        using var cashSaleLinked = await sales.PostAsJsonAsync($"{cashScope}/{standaloneDeposit.Id}/link", new { paymentRecordId = cashPayment.Id, accountingBook = "YSHengAuto" });
        Assert.Equal(HttpStatusCode.OK, cashSaleLinked.StatusCode);
        Assert.Equal(standaloneReceipt.Id, (await ReadAsync(cashSaleLinked, HttpStatusCode.OK)).GetProperty("officialReceiptId").GetGuid());
        var cashCollections = await db.CollectionTransactions.AsNoTracking().Where(item => item.PaymentRecordId == cashPayment.Id).ToListAsync();
        Assert.Equal(0m, FinanceV2Rules.Balance(cashPayment, cashCollections));
        using var cashSaleCancelled = await boss.PostAsJsonAsync($"/api/booking-deposits/{standaloneDeposit.Id}/cancel", new { outcome = "Forfeited", alreadyPosted = false, reference = "QA-FORFEIT-1", reason = "Cancelled cash sale" });
        Assert.Equal(HttpStatusCode.OK, cashSaleCancelled.StatusCode);
        cashCollections = await db.CollectionTransactions.AsNoTracking().Where(item => item.PaymentRecordId == cashPayment.Id).ToListAsync();
        Assert.Equal(500m, FinanceV2Rules.Balance(cashPayment, cashCollections));
        var originalCollections = await db.CollectionTransactions.AsNoTracking().Where(item => item.PaymentRecordId == paymentId).ToListAsync();
        Assert.Equal(0m, FinanceV2Rules.CollectedAmount(originalCollections));
    }

    private static async Task<HttpResponseMessage> RecordAsync(HttpClient client, Vehicle vehicle, Customer buyer, string method,
        string amount, DateOnly date, Guid retryKey, string reference, byte[]? evidence = null)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(vehicle.Id.ToString()), "vehicleId");
        form.Add(new StringContent(buyer.Id.ToString()), "customerId");
        form.Add(new StringContent(method), "method");
        form.Add(new StringContent("YSHengAuto"), "accountingBook");
        form.Add(new StringContent(amount), "amount");
        form.Add(new StringContent(date.ToString("yyyy-MM-dd")), "receivedDate");
        form.Add(new StringContent(reference), "reference");
        form.Add(new StringContent(retryKey.ToString()), "idempotencyKey");
        if (evidence is not null)
        {
            var file = new ByteArrayContent(evidence);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(file, "evidence", "synthetic-evidence.jpg");
        }
        return await client.PostAsync(Route, form);
    }

    private static byte[] CreateJpeg()
    {
        using var bitmap = new SKBitmap(2, 2);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        return encoded.ToArray();
    }

    private static async Task<byte[]> ReadReceiptAsync(HttpClient client, string url, string receiptNumber, string method)
    {
        using var response = await client.GetAsync(url + "/receipt/content");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        using var pdf = PdfDocument.Open(bytes);
        var visibleText = string.Join(' ', pdf.GetPage(1).GetWords().Select(word => word.Text));
        Assert.Contains("Booking Deposit", visibleText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(receiptNumber, visibleText);
        Assert.Contains("YS Heng Auto", visibleText);
        Assert.Contains(method, visibleText);
        return bytes;
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}. {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task AddUserAsync(HttpClient admin, HttpClient client, string email, string role)
    {
        using var response = await admin.PostAsJsonAsync("/api/admin/users", new { email, role, password = Password, displayName = $"Synthetic {role}" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await LoginAsync(client, email);
    }

    private static async Task LoginAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private sealed class BookingFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("SeedData:Enabled", "true");
            builder.UseSetting("SeedAdmin:Email", BossEmail);
            builder.UseSetting("SeedAdmin:Password", Password);
            builder.UseSetting("Worker:Enabled", "false");
            builder.UseSetting("WhatsApp:SendingEnabled", "false");
            builder.UseSetting("WhatsApp:CaptureEnabled", "false");
            builder.ConfigureLogging(logging => logging.ClearProviders());
        }
    }

    private sealed class BookingPostgresFactAttribute : FactAttribute
    {
        public BookingPostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")))
                Skip = "Set WHATSAPP_TEST_POSTGRES to an isolated local whatsapp_ci database.";
        }
    }
}
