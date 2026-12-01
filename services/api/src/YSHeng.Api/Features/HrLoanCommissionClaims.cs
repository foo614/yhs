using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public static class HrLoanCommissionClaims
{
    public const decimal PerCase = 100m;
    public sealed record Submission(Guid LoanId, Guid PayPeriodId, bool PreparedAllDocuments, bool IsSpecialCase = true);
    public sealed record Decision(bool Approve, string? Comment);
    public sealed class CaseOption
    {
        public Guid LoanId { get; init; }
        public string Plate { get; init; } = "";
        public DateTime? CompletedAt { get; init; }
    }

    private static Task<bool> IsClerical(AppDbContext db, string staffId) => db.HrPayrollProfiles.AnyAsync(
        item => item.StaffUserId == staffId && item.EmploymentType == HrEmploymentType.Monthly &&
                item.MonthlyPayrollMethod == HrMonthlyPayrollMethod.ClericalCalendar);

    // Match the actual buyer as well as the vehicle so an old sale cannot qualify another customer's loan.
    internal static IQueryable<CaseOption> QualifyingCases(AppDbContext db) =>
        from loan in db.LoanApplications.AsNoTracking()
        join car in db.Vehicles.AsNoTracking() on loan.VehicleId equals car.Id
        where loan.Status == LoanStatus.Done &&
              ((car.CustomerId == loan.CustomerId && (car.Status == VehicleStatus.Sold ||
                    db.BrokerVehicleDeals.Any(deal => deal.VehicleId == car.Id))) ||
               db.Leads.Any(lead => lead.VehicleId == car.Id && lead.CustomerId == loan.CustomerId &&
                    lead.Status == LeadStatus.Closed && lead.ClosureOutcome == LeadClosureOutcome.Sold))
        select new CaseOption { LoanId = loan.Id, Plate = car.PlateNumber, CompletedAt = loan.LastUpdatedAt };

    internal static IQueryable<Guid> IneligibleApprovedClaims(AppDbContext db, Guid periodId)
    {
        var qualifying = QualifyingCases(db);
        return db.HrLoanCommissionClaims.Where(claim => claim.PayPeriodId == periodId && claim.IsSpecialCase && claim.Status == HrLoanClaimStatus.Approved &&
            !qualifying.Any(loan => loan.LoanId == claim.LoanId)).Select(claim => claim.Id);
    }

    public static async Task<bool> HasInvalidApprovedClaim(AppDbContext db, HrPayslip slip)
    {
        var ineligible = IneligibleApprovedClaims(db, slip.PayPeriodId);
        return await db.HrLoanCommissionClaims.AnyAsync(item => item.StaffUserId == slip.StaffUserId && ineligible.Contains(item.Id));
    }

    internal static HrPayslip IncludeApproved(HrPayslip slip, int count)
    {
        var amount = count * PerCase;
        return slip with { AdminLoanClaimCount = count, AdminLoanCommission = amount,
            GrossPay = slip.GrossPay - slip.AdminLoanCommission + amount,
            NetPay = slip.NetPay - slip.AdminLoanCommission + amount };
    }

    public static void MapLoanCommissionClaims(this RouteGroupBuilder hr)
    {
        hr.MapGet("/loan-document-claims", async (AppDbContext db, HttpContext context) =>
        {
            var me = StaffIdentity.CurrentUserId(context);
            var qualifying = QualifyingCases(db);
            var claims = db.HrLoanCommissionClaims.AsNoTracking();
            if (!DepartmentAccess.IsBossAdmin(context.User)) claims = claims.Where(item => item.StaffUserId == me);
            return Results.Ok(await (from claim in claims
                join period in db.HrPayPeriods on claim.PayPeriodId equals period.Id
                join staff in db.Users on claim.StaffUserId equals staff.Id
                orderby claim.SubmittedAt descending
                select new { claim.Id, claim.VehiclePlate, StaffName = staff.DisplayName, claim.PayPeriodId, PeriodName = period.Name,
                    claim.Status, claim.IsSpecialCase, claim.SubmittedAt, claim.ReviewNote, claim.ReviewedAt, Amount = PerCase,
                    EligibilityChanged = claim.Status == HrLoanClaimStatus.Approved && !qualifying.Any(loan => loan.LoanId == claim.LoanId) &&
                        !db.HrPayslips.Any(slip => slip.PayPeriodId == period.Id && slip.StaffUserId == claim.StaffUserId && slip.Status == HrPayslipStatus.Published) }).ToListAsync());
        });
        hr.MapGet("/loan-document-claims/cases", async (string plate, AppDbContext db, HttpContext context) =>
        {
            if (!await IsClerical(db, StaffIdentity.CurrentUserId(context))) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(plate) || plate.Length > 32) return Results.BadRequest(new ApiError("Enter the full vehicle plate."));
            var search = plate.Trim().Replace(" ", "").ToUpperInvariant();
            return Results.Ok(await QualifyingCases(db).Where(item => item.Plate.Replace(" ", "").ToUpper() == search)
                .OrderByDescending(item => item.CompletedAt).ToListAsync());
        });
        hr.MapPost("/loan-document-claims", Submit);
        hr.MapPut("/loan-document-claims/{id:guid}/decision", Review);
    }

    internal static async Task<IResult> Submit(Submission request, AppDbContext db, HttpContext context)
    {
        var me = StaffIdentity.CurrentUserId(context);
        if (!await IsClerical(db, me)) return Results.Forbid();
        if (!request.IsSpecialCase) return Results.BadRequest(new ApiError("Mark this loan as a special case before submitting the commission review."));
        if (!request.PreparedAllDocuments) return Results.BadRequest(new ApiError("Confirm you prepared the complete loan documentation."));
        var loan = await QualifyingCases(db).FirstOrDefaultAsync(item => item.LoanId == request.LoanId);
        if (loan is null) return Results.BadRequest(new ApiError("Select a completed loan with a recorded sale to the same buyer."));
        var period = await db.HrPayPeriods.FindAsync(request.PayPeriodId);
        if (period is null) return Results.NotFound();
        if (await HrWorkflowStore.HasLockedPayrollRange(db, me, period.StartDate, period.EndDate))
            return Results.Conflict(new ApiError("Payroll is locked for this period. Choose an open pay period."));
        if (await db.HrLoanCommissionClaims.AnyAsync(item => item.LoanId == loan.LoanId && item.Status != HrLoanClaimStatus.Rejected))
            return Results.Conflict(new ApiError("There is already a claim for this loan."));
        var claim = new HrLoanCommissionClaim { LoanId = loan.LoanId, VehiclePlate = loan.Plate, StaffUserId = me, PayPeriodId = period.Id, IsSpecialCase = true };
        db.HrLoanCommissionClaims.Add(claim);
        ApiAudit.Add(db, context.User, "hr.loanDocumentClaim.submitted", nameof(HrLoanCommissionClaim), claim.Id);
        await db.SaveChangesAsync();
        return Results.Ok(new { claim.Id });
    }

    internal static async Task<IResult> Review(Guid id, Decision decision, AppDbContext db, HttpContext context)
    {
        if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
        var claim = await db.HrLoanCommissionClaims.FindAsync(id);
        if (claim is null) return Results.NotFound();
        if (claim.StaffUserId == StaffIdentity.CurrentUserId(context)) return Results.Forbid();
        var correctingApproval = !decision.Approve && claim.Status == HrLoanClaimStatus.Approved &&
            !await QualifyingCases(db).AnyAsync(item => item.LoanId == claim.LoanId);
        if (claim.Status != HrLoanClaimStatus.Pending && !correctingApproval) return Results.Conflict(new ApiError("This claim already has a decision."));
        if (string.IsNullOrWhiteSpace(decision.Comment) || decision.Comment.Length > 1000)
            return Results.BadRequest(new ApiError("Enter a review comment of up to 1,000 characters."));
        if (decision.Approve && (!await IsClerical(db, claim.StaffUserId) ||
                !await QualifyingCases(db).AnyAsync(item => item.LoanId == claim.LoanId)))
            return Results.Conflict(new ApiError("Review the staff payroll profile and the completed sale before approving."));
        var period = await db.HrPayPeriods.FirstAsync(item => item.Id == claim.PayPeriodId);
        if ((decision.Approve || correctingApproval) && await HrWorkflowStore.HasLockedPayrollRange(db, claim.StaffUserId, period.StartDate, period.EndDate))
            return Results.Conflict(new ApiError("This pay period is locked."));
        var saved = claim with { Status = decision.Approve ? HrLoanClaimStatus.Approved : HrLoanClaimStatus.Rejected,
            ReviewedBy = StaffIdentity.CurrentUserId(context), ReviewedAt = DateTime.UtcNow, ReviewNote = decision.Comment.Trim() };
        db.Entry(claim).CurrentValues.SetValues(saved);
        ApiAudit.Add(db, context.User, $"hr.loanDocumentClaim.{saved.Status}", nameof(HrLoanCommissionClaim), id);
        await db.SaveChangesAsync();
        return Results.Ok(new { saved.Id, saved.Status });
    }
}
