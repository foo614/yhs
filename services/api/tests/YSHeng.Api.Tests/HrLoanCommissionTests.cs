using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class HrLoanCommissionTests
{
    private static DefaultHttpContext Actor(string id, string role) => new()
    {
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Role, role)], "Test"))
    };

    private static int? Status(IResult result) => ((IStatusCodeHttpResult)result).StatusCode;

    [Fact]
    public async Task Boss_reviews_uploaded_special_case_before_payroll_without_manual_claim()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var period = new HrPayPeriod { Name = "Payroll candidate", StartDate = new(2025, 6, 1), EndDate = new(2025, 6, 30), WorkingDays = 26 };
        var profile = new HrPayrollProfile { StaffUserId = "clerk", MonthlyBaseSalary = 2600m, MonthlyPayrollMethod = HrMonthlyPayrollMethod.ClericalCalendar };
        var buyer = new Customer { Name = "Candidate buyer" };
        var car = new Vehicle { PlateNumber = "CAND123", CustomerId = buyer.Id, Status = VehicleStatus.LoanProcessing };
        var loan = new LoanApplication { VehicleId = car.Id, CustomerId = buyer.Id, Status = LoanStatus.Approved, IsSpecialCase = true };
        db.AddRange(period, profile, buyer, car, loan, new AppUser { Id = "clerk", UserName = "clerk", DisplayName = "Clerk" },
            new DocumentBlob { VehicleId = car.Id, LoanApplicationId = loan.Id, Category = FileCategory.LoanOriginalDocument, UploadedBy = "clerk", UploadedAt = new DateTime(2025, 6, 10), FileName = "bank-lou.pdf", MimeType = "application/pdf", Content = [1] });
        await db.SaveChangesAsync();

        var blocked = Assert.Single(await HrWorkflowStore.BuildPreview(db, period));
        Assert.Contains("special loan document", blocked.BlockingReason);
        var candidates = await HrLoanCommissionClaims.ReviewCandidates(db, period.Id);
        var candidate = Assert.Single(candidates);
        Assert.Equal(loan.Id, candidate.LoanId);
        Assert.Equal("clerk", candidate.StaffUserId);
        Assert.Null(candidate.ClaimId);
        Assert.Equal(200, Status(await HrLoanCommissionClaims.ReviewCandidate(loan.Id,
            new(period.Id, true, "Reviewed", 125m), db, Actor("boss", "BossAdmin"))));
        var claim = Assert.Single(await db.HrLoanCommissionClaims.ToListAsync());
        Assert.Equal(125m, claim.Amount);
        var preview = Assert.Single(await HrWorkflowStore.BuildPreview(db, period));
        Assert.Equal(125m, preview.Draft!.AdminLoanCommission);
        Assert.Equal(HrLoanClaimStatus.Approved, Assert.Single(await HrLoanCommissionClaims.ReviewCandidates(db, period.Id)).Status);
        var nextPeriod = new HrPayPeriod { Name = "Next payroll", StartDate = new(2025, 7, 1), EndDate = new(2025, 7, 31), WorkingDays = 27 };
        db.HrPayPeriods.Add(nextPeriod);
        db.DocumentBlobs.Add(new DocumentBlob { VehicleId = car.Id, LoanApplicationId = loan.Id, Category = FileCategory.LoanEditedDocument, UploadedBy = "clerk", UploadedAt = new DateTime(2025, 7, 10), FileName = "bank-lou-v2.pdf", MimeType = "application/pdf", Content = [2] });
        await db.SaveChangesAsync();
        Assert.Empty(await HrLoanCommissionClaims.ReviewCandidates(db, nextPeriod.Id));
    }

    [Fact]
    public async Task Only_approved_successful_case_changes_clerk_gross_and_can_be_paid_once()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var clerk = Actor("clerk", "Loan");
        var boss = Actor("boss", "BossAdmin");
        var period = new HrPayPeriod { Name = "Payroll test", StartDate = new(2025, 6, 1), EndDate = new(2025, 6, 30), WorkingDays = 26 };
        var profile = new HrPayrollProfile { StaffUserId = "clerk", MonthlyBaseSalary = 2600m, MonthlyPayrollMethod = HrMonthlyPayrollMethod.ClericalCalendar };
        var buyer = new Customer { Name = "Test buyer" };
        var car = new Vehicle { PlateNumber = "CASE1234", CustomerId = buyer.Id, Status = VehicleStatus.Sold };
        var loan = new LoanApplication { VehicleId = car.Id, CustomerId = buyer.Id, Status = LoanStatus.Done, IsSpecialCase = true };
        var otherBuyer = new Customer { Name = "Different test buyer" };
        var wrongBuyerLoan = loan with { Id = Guid.NewGuid(), CustomerId = otherBuyer.Id };
        db.AddRange(new AppUser { Id = "clerk", UserName = "clerk", Email = "clerk@example.test", DisplayName = "Test clerk" }, buyer, otherBuyer, car, loan, wrongBuyerLoan, profile, period);
        await db.SaveChangesAsync();
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.ForbidHttpResult>(await HrLoanCommissionClaims.ToggleSpecialCase(wrongBuyerLoan.Id, new(true), db, clerk));
        Assert.Equal(200, Status(await HrLoanCommissionClaims.ToggleSpecialCase(wrongBuyerLoan.Id, new(true), db, boss)));
        Assert.True((await db.LoanApplications.FindAsync(wrongBuyerLoan.Id))!.IsSpecialCase);
        HrLoanCommissionClaims.Submission input = new(loan.Id, period.Id, true, true);
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.ForbidHttpResult>(await HrLoanCommissionClaims.Submit(input, db, Actor("other", "Finance")));
        Assert.Equal(400, Status(await HrLoanCommissionClaims.Submit(input with { LoanId = wrongBuyerLoan.Id }, db, clerk)));
        var initial = Assert.Single(await HrWorkflowStore.BuildPreview(db, period));
        Assert.Equal(2600m, initial.Draft!.GrossPay);
        db.DocumentBlobs.Add(new DocumentBlob { VehicleId = car.Id, LoanApplicationId = loan.Id, Category = FileCategory.LoanDocument, UploadedBy = "clerk", UploadedAt = new DateTime(2025, 6, 15), FileName = "loan.pdf", MimeType = "application/pdf", Content = [1] });
        await db.SaveChangesAsync();
        Assert.Equal(200, Status(await HrLoanCommissionClaims.Submit(input, db, clerk)));
        Assert.Equal(409, Status(await HrLoanCommissionClaims.Submit(input, db, clerk)));
        var claim = await db.HrLoanCommissionClaims.SingleAsync();
        Assert.Null(Assert.Single(await HrWorkflowStore.BuildPreview(db, period)).Draft);
        Assert.NotNull(await HrWorkflowStore.ValidateDraftSource(db, initial.Draft));
        Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.ForbidHttpResult>(await HrLoanCommissionClaims.Review(claim.Id, new(true, "Checked"), db, Actor("hr", "HrSalary")));
        Assert.Equal(400, Status(await HrLoanCommissionClaims.Review(claim.Id, new(true, ""), db, boss)));
        Assert.Equal(200, Status(await HrLoanCommissionClaims.Review(claim.Id, new(true, "Complete documentation"), db, boss)));
        Assert.Equal(409, Status(await HrLoanCommissionClaims.Review(claim.Id, new(true, "Again"), db, boss)));
        var after = Assert.Single(await HrWorkflowStore.BuildPreview(db, period));
        Assert.NotEqual(initial.PreviewToken, after.PreviewToken);
        Assert.NotNull(await HrWorkflowStore.ValidateDraftSource(db, initial.Draft));
        Assert.Equal(1, after.Draft!.AdminLoanClaimCount);
        Assert.Equal(100m, after.Draft.AdminLoanCommission);
        Assert.Equal(2700m, after.Draft.GrossPay);
        Assert.Equal(2700m, after.Draft.NetPay);
        Assert.Equal(100m, claim.Amount);
        var adjusted = HrLoanCommissionClaims.IncludeApproved(after.Draft, new[] { 125m, 75m });
        Assert.Equal(200m, adjusted.AdminLoanCommission);
        Assert.Null(await HrWorkflowStore.ValidateDraftSource(db, after.Draft));
        Assert.True(claim.IsSpecialCase);
        Assert.False(await HrLoanCommissionClaims.HasInvalidApprovedClaim(db, after.Draft));
        db.Entry(car).CurrentValues.SetValues(car with { Status = VehicleStatus.Available });
        await db.SaveChangesAsync();
        Assert.Null(Assert.Single(await HrWorkflowStore.BuildPreview(db, period)).Draft);
        Assert.NotNull(await HrWorkflowStore.ValidateDraftSource(db, after.Draft));
        var underReview = after.Draft with { Status = HrPayslipStatus.PendingFinance };
        db.HrPayslips.Add(underReview);
        await db.SaveChangesAsync();
        Assert.True(await HrLoanCommissionClaims.HasInvalidApprovedClaim(db, underReview));
        Assert.Equal(409, Status(await HrLoanCommissionClaims.Review(claim.Id, new(false, "Sale reversed"), db, boss)));
        db.Entry(underReview).CurrentValues.SetValues(underReview with { Status = HrPayslipStatus.Draft });
        await db.SaveChangesAsync();
        Assert.Equal(200, Status(await HrLoanCommissionClaims.Review(claim.Id, new(false, "Sale reversed before payroll"), db, boss)));
        Assert.Equal(2600m, Assert.Single(await HrWorkflowStore.BuildPreview(db, period)).Draft!.GrossPay);
        Assert.Equal(after.Draft.GrossPay, HrLoanCommissionClaims.IncludeApproved(after.Draft, 1).GrossPay);
    }
}
