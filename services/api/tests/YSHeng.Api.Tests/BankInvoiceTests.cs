using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using UglyToad.PdfPig;
using Xunit;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class BankInvoiceTests
{
    [Fact]
    public void Follow_up_counts_three_working_days_after_posting_excluding_weekend_and_johor_holidays()
    {
        var postedOnFriday = new DateOnly(2026, 12, 4);
        var holidays = new HashSet<DateOnly> { new(2026, 12, 7), new(2026, 12, 9) };
        Assert.Equal(new DateOnly(2026, 12, 11), BankInvoices.FollowUpDate(postedOnFriday, holidays));
    }

    [Fact]
    public void A_posted_invoice_surfaces_when_due_and_confirmed_disbursement_removes_the_follow_up()
    {
        var due = new DateOnly(2026, 12, 11);
        var invoice = new BankInvoice { IssuedAt = DateTime.UtcNow, PostedDate = due.AddDays(-4), FollowUpDate = due };
        Assert.False(BankInvoices.ReadStatus(invoice, false, due.AddDays(-1)).IsFollowUpDue);
        Assert.True(BankInvoices.ReadStatus(invoice, false, due).IsFollowUpDue);
        var disbursed = BankInvoices.ReadStatus(invoice, true, due);
        Assert.Equal("Disbursed", disbursed.Status);
        Assert.False(disbursed.IsFollowUpDue);
    }

    [Fact]
    public void Bank_pdf_has_separate_cash_and_hire_purchase_breakdowns_and_draft_watermark()
    {
        var invoice = new BankInvoice
        {
            InvoiceDate = BusinessClock.Today(), BankName = "Synthetic Lender", BuyerName = "Synthetic Hirer",
            PlateNumber = "TEST4670", VehicleDescription = "Synthetic Sedan", VehicleYear = 2020,
            ChassisNumber = "CHASSIS-TEST-001", EngineNumber = "ENGINE-TEST-001",
            SalesPrice = 39_800m, DiscountAmount = 200m, RegistrationFee = 100m,
            InsuranceAmount = 750m, RoadTaxAmount = 90m, InsuranceIncludedInPrice = false, RoadTaxIncludedInPrice = false, DepositAmount = 8_500m, LoanAmount = 30_000m
        };

        Assert.Null(BankInvoices.Validate(invoice, true));
        Assert.Equal(40_540m, invoice.TotalAmount);
        Assert.Equal(2_040m, invoice.BalanceAmount);
        Assert.Equal(39_700m, (invoice with { InsuranceIncludedInPrice = true, RoadTaxIncludedInPrice = true }).TotalAmount);
        Assert.NotNull(BankInvoices.Validate(invoice with { LoanAmount = 40_000m }, true));
        using var draft = PdfDocument.Open(BankInvoicePdf.Create(invoice));
        var draftText = draft.GetPage(1).Text;
        Assert.Contains("BANK COPY - DRAFT", draftText);
        Assert.Contains("HIRE PURCHASE PARTICULARS", draftText);
        Assert.Contains("RM 2,040.00", draftText);
        using var official = PdfDocument.Open(BankInvoicePdf.Create(invoice with { InvoiceNumber = "YSH-BI-SYNTHETIC" }));
        var officialText = official.GetPage(1).Text;
        Assert.Contains("YSH-BI-SYNTHETIC", officialText);
        Assert.Contains("Hirer signature / date", officialText);
        Assert.DoesNotContain("DRAFT", officialText);
    }
    [Fact]
    public async Task Sqlite_digest_uses_matching_bank_funding_and_keeps_reminders_boss_only()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var today = new DateOnly(2026, 12, 10);
        var timestamp = new DateTime(2026, 12, 10, 2, 0, 0, DateTimeKind.Utc);
        var buyer = new Customer { Name = "Synthetic Digest Buyer", Phone = "0100004678" };
        var vehicle = new Vehicle { PlateNumber = "BK4678", CustomerId = buyer.Id };
        var loan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer.Id, Status = LoanStatus.Approved };
        var payment = new PaymentRecord { VehicleId = vehicle.Id, CustomerId = buyer.Id, FinanceWorkflowVersion = 2 };
        var invoice = new BankInvoice
        {
            LoanId = loan.Id, CustomerId = buyer.Id, VehicleId = vehicle.Id, PaymentRecordId = payment.Id, PlateNumber = vehicle.PlateNumber,
            IssuedAt = timestamp.AddDays(-5), InvoiceDate = today.AddDays(-5), PostedDate = today.AddDays(-3), FollowUpDate = today,
            LoanAmount = 21_000m
        };
        db.AddRange(buyer, vehicle, loan, payment, invoice);
        await db.SaveChangesAsync();
        var sources = await WhatsAppDueDigest.LoadAsync(db, today, 3);
        Assert.Contains(WhatsAppDueDigest.Project(sources, today, 3, "boss", "BossAdmin")!.Items,
            item => item.Kind == "BankInvoiceFollowUp" && item.SourceId == invoice.Id);
        Assert.Null(WhatsAppDueDigest.Project(sources, today, 3, "sales", "Sales"));
        db.CollectionTransactions.Add(new CollectionTransaction
        {
            PaymentRecordId = payment.Id, Amount = invoice.LoanAmount, ReceivedDate = today,
            Method = CollectionMethod.BankDisbursement, FinancingStatus = FinancingStatus.Disbursed,
            Status = CollectionStatus.Reconciled, CreatedAt = timestamp, ReconciledAt = timestamp
        });
        await db.SaveChangesAsync();
        Assert.DoesNotContain(await BankInvoices.RemindersAsync(db, today, default), item => item.SourceId == invoice.Id);
    }

}
