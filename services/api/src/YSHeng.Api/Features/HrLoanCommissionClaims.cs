using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public static class HrLoanCommissionClaims
{
    public const decimal PerCase = 100m;
    public sealed record Submission(Guid LoanId, Guid PayPeriodId, bool PreparedAllDocuments, bool IsSpecialCase = true);
    public sealed record Decision(bool Approve, string? Comment, decimal? Amount = null);
    public sealed record SpecialCaseDecision(bool Enabled);
    public sealed record CandidateDecision(Guid PayPeriodId, bool Approve, string? Comment, decimal? Amount = null, string? StaffUserId = null);
    public sealed record CandidateUploader(string StaffUserId, string StaffName);
    public sealed record CandidateBankVersion(Guid BankOptionId, string BankName, Guid DocumentId, string Version);
    public sealed class CaseOption
    {
        public Guid LoanId { get; init; }
        public string Plate { get; init; } = "";
        public DateTime? CompletedAt { get; init; }
    }
    public sealed class ReviewCandidateRow
    {
        public Guid LoanId { get; init; }
        public Guid PayPeriodId { get; init; }
        public string Plate { get; init; } = "";
        public string StaffUserId { get; init; } = "";
        public string StaffName { get; init; } = "";
        public int UploadCount { get; init; }
        public IReadOnlyList<string> UploadFileNames { get; init; } = [];
        public IReadOnlyList<string> BankNames { get; init; } = [];
        public IReadOnlyList<CandidateUploader> Uploaders { get; init; } = [];
        public IReadOnlyList<CandidateBankVersion> BankVersions { get; init; } = [];
        public Guid? ClaimId { get; init; }
        public HrLoanClaimStatus? Status { get; init; }
        public decimal Amount { get; init; }
    }

    private static Task<bool> IsClerical(AppDbContext db, string staffId) => db.HrPayrollProfiles.AnyAsync(
        item => item.StaffUserId == staffId && item.EmploymentType == HrEmploymentType.Monthly &&
                item.MonthlyPayrollMethod == HrMonthlyPayrollMethod.ClericalCalendar);

    // Match the actual buyer as well as the vehicle so an old sale cannot qualify another customer's loan.
    internal static IQueryable<CaseOption> QualifyingCases(AppDbContext db) =>
        from loan in db.LoanApplications.AsNoTracking()
        join car in db.Vehicles.AsNoTracking() on loan.VehicleId equals car.Id
        where loan.IsSpecialCase && (loan.Status == LoanStatus.Approved ||
              (loan.Status == LoanStatus.Done && ((car.CustomerId == loan.CustomerId && (car.Status == VehicleStatus.Sold ||
                    db.BrokerVehicleDeals.Any(deal => deal.VehicleId == car.Id))) ||
               db.Leads.Any(lead => lead.VehicleId == car.Id && lead.CustomerId == loan.CustomerId &&
                    lead.Status == LeadStatus.Closed && lead.ClosureOutcome == LeadClosureOutcome.Sold))))
        select new CaseOption { LoanId = loan.Id, Plate = car.PlateNumber, CompletedAt = loan.LastUpdatedAt };

    internal static IQueryable<Guid> IneligibleApprovedClaims(AppDbContext db, Guid periodId)
    {
        var qualifying = QualifyingCases(db);
        return db.HrLoanCommissionClaims.Where(claim => claim.PayPeriodId == periodId && claim.IsSpecialCase && claim.Status == HrLoanClaimStatus.Approved &&
            !qualifying.Any(loan => loan.LoanId == claim.LoanId)).Select(claim => claim.Id);
    }

    internal static async Task<List<ReviewCandidateRow>> ReviewCandidates(AppDbContext db, Guid periodId)
    {
        var period = await db.HrPayPeriods.AsNoTracking().FirstOrDefaultAsync(item => item.Id == periodId);
        if (period is null) return [];
        var start = new DateTimeOffset(period.StartDate.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(8)).UtcDateTime;
        var end = new DateTimeOffset(period.EndDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(8)).UtcDateTime;
        var documents = await db.DocumentBlobs.AsNoTracking().Where(item => item.LoanApplicationId.HasValue &&
            (item.Category == FileCategory.LoanDocument || item.Category == FileCategory.LoanOriginalDocument || item.Category == FileCategory.LoanEditedDocument) &&
            item.UploadedAt >= start && item.UploadedAt < end).ToListAsync();
        var loanIds = documents.Select(item => item.LoanApplicationId!.Value).Distinct().ToList();
        if (loanIds.Count == 0) return [];
        var loans = await db.LoanApplications.AsNoTracking().Where(item => loanIds.Contains(item.Id) && item.IsSpecialCase &&
            (item.Status == LoanStatus.Approved || item.Status == LoanStatus.Done)).ToListAsync();
        var vehicles = await db.Vehicles.AsNoTracking().Where(item => loans.Select(loan => loan.VehicleId).Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var users = await db.Users.AsNoTracking().ToListAsync();
        var profiles = await db.HrPayrollProfiles.AsNoTracking().Where(item => item.EmploymentType == HrEmploymentType.Monthly && item.MonthlyPayrollMethod == HrMonthlyPayrollMethod.ClericalCalendar).ToDictionaryAsync(item => item.StaffUserId);
        var banks = await db.LoanBankOptions.AsNoTracking().Where(item => loanIds.Contains(item.LoanApplicationId)).ToListAsync();
        var claims = await db.HrLoanCommissionClaims.AsNoTracking().Where(item => loanIds.Contains(item.LoanId)).ToListAsync();
        var result = new List<ReviewCandidateRow>();
        foreach (var loan in loans)
        {
            if (!vehicles.TryGetValue(loan.VehicleId, out var vehicle)) continue;
            if (claims.Any(item => item.LoanId == loan.Id && item.PayPeriodId != periodId && item.Status != HrLoanClaimStatus.Pending)) continue;
            var related = documents.Where(item => item.LoanApplicationId == loan.Id).ToList();
            var uploaderGroups = related.GroupBy(item => users.FirstOrDefault(user => user.Id == item.UploadedBy || user.UserName == item.UploadedBy || user.Email == item.UploadedBy)?.Id ?? item.UploadedBy)
                .Where(group => profiles.ContainsKey(group.Key)).OrderByDescending(group => group.Count()).ThenBy(group => group.Key).ToList();
            if (uploaderGroups.Count == 0) continue;
            var claim = claims.FirstOrDefault(item => item.LoanId == loan.Id && item.PayPeriodId == periodId);
            var assigned = loan.TakenByUserId is not null ? uploaderGroups.FirstOrDefault(group => group.Key == loan.TakenByUserId) : null;
            var chosen = claim is not null ? uploaderGroups.FirstOrDefault(group => group.Key == claim.StaffUserId) : assigned;
            chosen ??= uploaderGroups.Count == 1 ? uploaderGroups[0] : null;
            var uploaders = uploaderGroups.Select(group => new CandidateUploader(group.Key, users.FirstOrDefault(user => user.Id == group.Key)?.DisplayName ?? group.Key)).ToList();
            var staffId = claim?.StaffUserId ?? chosen?.Key ?? "";
            var uploader = chosen is null ? null : users.FirstOrDefault(user => user.Id == chosen.Key);
            var uploadIds = related.Select(item => item.Id).ToHashSet();
            var bankVersions = new List<CandidateBankVersion>();
            foreach (var bank in banks.Where(bank => (bank.LouDocumentId.HasValue && uploadIds.Contains(bank.LouDocumentId.Value)) ||
                (bank.EditedLouDocumentId.HasValue && uploadIds.Contains(bank.EditedLouDocumentId.Value))))
            {
                if (bank.LouDocumentId is { } original && uploadIds.Contains(original)) bankVersions.Add(new(bank.Id, bank.BankName, original, "Original"));
                if (bank.EditedLouDocumentId is { } edited && uploadIds.Contains(edited)) bankVersions.Add(new(bank.Id, bank.BankName, edited, "Edited"));
            }
            var bankNames = bankVersions.Select(item => item.BankName).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name).ToList();
            result.Add(new ReviewCandidateRow { LoanId = loan.Id, PayPeriodId = periodId, Plate = vehicle.PlateNumber,
                StaffUserId = staffId, StaffName = uploader?.DisplayName ?? (staffId.Length == 0 ? "Select uploader" : staffId),
                UploadCount = related.Count, UploadFileNames = related.Select(item => item.FileName).OrderBy(name => name).ToList(), BankNames = bankNames,
                Uploaders = uploaders, BankVersions = bankVersions,
                ClaimId = claim?.Id, Status = claim?.Status, Amount = claim?.Amount ?? PerCase });
        }
        return result.OrderBy(item => item.StaffName).ThenBy(item => item.Plate).ToList();
    }

    internal static async Task<List<ReviewCandidateRow>> UnresolvedCandidates(AppDbContext db, Guid periodId, string? staffUserId = null) =>
        (await ReviewCandidates(db, periodId)).Where(item => (staffUserId is null || item.StaffUserId.Length == 0 || item.StaffUserId == staffUserId) && (item.Status is null or HrLoanClaimStatus.Pending)).ToList();

    public static async Task<bool> HasInvalidApprovedClaim(AppDbContext db, HrPayslip slip)
    {
        var ineligible = IneligibleApprovedClaims(db, slip.PayPeriodId);
        return await db.HrLoanCommissionClaims.AnyAsync(item => item.StaffUserId == slip.StaffUserId && ineligible.Contains(item.Id));
    }

    internal static HrPayslip IncludeApproved(HrPayslip slip, int count) => IncludeApproved(slip, Enumerable.Repeat(PerCase, count));

    internal static HrPayslip IncludeApproved(HrPayslip slip, IEnumerable<decimal> approvedAmounts)
    {
        var amounts = approvedAmounts.ToArray();
        var amount = amounts.Sum();
        return slip with { AdminLoanClaimCount = amounts.Length, AdminLoanCommission = amount,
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
                    claim.Status, claim.IsSpecialCase, claim.SubmittedAt, claim.ReviewNote, claim.ReviewedAt, Amount = claim.Amount,
                    EligibilityChanged = claim.Status == HrLoanClaimStatus.Approved && !qualifying.Any(loan => loan.LoanId == claim.LoanId) &&
                        !db.HrPayslips.Any(slip => slip.PayPeriodId == period.Id && slip.StaffUserId == claim.StaffUserId && slip.Status == HrPayslipStatus.Published) }).ToListAsync());
        });
        hr.MapPut("/loan-document-claims/cases/{loanId:guid}/special-case", ToggleSpecialCase);
        hr.MapGet("/loan-document-claims/review-candidates", async (Guid payPeriodId, AppDbContext db, HttpContext context) =>
        {
            if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
            if (await db.HrPayPeriods.FindAsync(payPeriodId) is null) return Results.NotFound();
            return Results.Ok(await ReviewCandidates(db, payPeriodId));
        });
        hr.MapPost("/loan-document-claims/review-candidates/{loanId:guid}", ReviewCandidate);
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
        if (!request.PreparedAllDocuments) return Results.BadRequest(new ApiError("Confirm you prepared the complete loan documentation."));
        var loan = await QualifyingCases(db).FirstOrDefaultAsync(item => item.LoanId == request.LoanId);
        if (loan is null) return Results.BadRequest(new ApiError("Select a completed loan with a recorded sale to the same buyer."));
        var period = await db.HrPayPeriods.FindAsync(request.PayPeriodId);
        if (period is null) return Results.NotFound();
        if (await HrWorkflowStore.HasLockedPayrollRange(db, me, period.StartDate, period.EndDate))
            return Results.Conflict(new ApiError("Payroll is locked for this period. Choose an open pay period."));
        if (await db.HrLoanCommissionClaims.AnyAsync(item => item.LoanId == loan.LoanId && item.Status != HrLoanClaimStatus.Rejected))
            return Results.Conflict(new ApiError("There is already a claim for this loan."));
        var hasUpload = await (from document in db.DocumentBlobs.AsNoTracking()
                               join user in db.Users.AsNoTracking() on document.UploadedBy equals user.Id into users
                               from user in users.DefaultIfEmpty()
                               where document.LoanApplicationId == loan.LoanId &&
                                   (document.Category == FileCategory.LoanDocument || document.Category == FileCategory.LoanOriginalDocument || document.Category == FileCategory.LoanEditedDocument) &&
                                   document.UploadedAt >= period.StartDate.ToDateTime(TimeOnly.MinValue) &&
                                   document.UploadedAt < period.EndDate.AddDays(1).ToDateTime(TimeOnly.MinValue) &&
                                   (document.UploadedBy == me || user.UserName == me || user.Email == me)
                               select document.Id).AnyAsync();
        if (!hasUpload) return Results.BadRequest(new ApiError("Upload a loan document in this pay period before submitting the special-case review."));
        var claim = new HrLoanCommissionClaim { LoanId = loan.LoanId, VehiclePlate = loan.Plate, StaffUserId = me, PayPeriodId = period.Id, IsSpecialCase = true, Amount = PerCase };
        db.HrLoanCommissionClaims.Add(claim);
        ApiAudit.Add(db, context.User, "hr.loanDocumentClaim.submitted", nameof(HrLoanCommissionClaim), claim.Id);
        await db.SaveChangesAsync();
        return Results.Ok(new { claim.Id });
    }

    internal static async Task<IResult> ToggleSpecialCase(Guid loanId, SpecialCaseDecision decision, AppDbContext db, HttpContext context)
    {
        if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
        var loan = await db.LoanApplications.FindAsync(loanId);
        if (loan is null) return Results.NotFound();
        var saved = loan with { IsSpecialCase = decision.Enabled, LastUpdatedAt = DateTime.UtcNow };
        db.Entry(loan).CurrentValues.SetValues(saved);
        ApiAudit.Add(db, context.User, decision.Enabled ? "loan.specialCase.enabled" : "loan.specialCase.disabled", nameof(LoanApplication), loanId);
        await db.SaveChangesAsync();
        return Results.Ok(new { saved.Id, saved.IsSpecialCase });
    }

    internal static async Task<IResult> ReviewCandidate(Guid loanId, CandidateDecision decision, AppDbContext db, HttpContext context)
    {
        if (!DepartmentAccess.IsBossAdmin(context.User)) return Results.Forbid();
        if (string.IsNullOrWhiteSpace(decision.Comment) || decision.Comment.Length > 1000)
            return Results.BadRequest(new ApiError("Enter a review comment of up to 1,000 characters."));
        var candidate = (await ReviewCandidates(db, decision.PayPeriodId)).FirstOrDefault(item => item.LoanId == loanId);
        if (candidate is null) return Results.BadRequest(new ApiError("This loan has no special-case document upload in the selected pay period."));
        var period = await db.HrPayPeriods.FindAsync(decision.PayPeriodId);
        if (period is null) return Results.NotFound();
        var staffId = decision.StaffUserId ?? candidate.StaffUserId;
        if (string.IsNullOrWhiteSpace(staffId) || !candidate.Uploaders.Any(item => item.StaffUserId == staffId))
            return Results.BadRequest(new ApiError("Select the staff member whose uploaded loan documents support this case."));
        if (!await IsClerical(db, staffId)) return Results.Conflict(new ApiError("The uploaded-by staff member has no clerical payroll profile."));
        if (await HrWorkflowStore.HasLockedPayrollRange(db, staffId, period.StartDate, period.EndDate))
            return Results.Conflict(new ApiError("This pay period is locked."));
        var amount = decision.Amount ?? PerCase;
        if (decision.Approve && (amount < 0m || amount > 10000m)) return Results.BadRequest(new ApiError("Enter an approved amount from RM0 to RM10,000."));
        var existing = await db.HrLoanCommissionClaims.FirstOrDefaultAsync(item => item.LoanId == loanId && item.PayPeriodId == decision.PayPeriodId);
        if (existing is not null && existing.Status != HrLoanClaimStatus.Pending)
            return Results.Conflict(new ApiError("This special-case loan already has a final review."));
        var saved = existing is null
            ? new HrLoanCommissionClaim { LoanId = loanId, VehiclePlate = candidate.Plate, StaffUserId = staffId, PayPeriodId = decision.PayPeriodId, IsSpecialCase = true }
            : existing;
        saved = saved with { Status = decision.Approve ? HrLoanClaimStatus.Approved : HrLoanClaimStatus.Rejected,
            Amount = decision.Approve ? amount : 0m, ReviewedBy = StaffIdentity.CurrentUserId(context), ReviewedAt = DateTime.UtcNow, ReviewNote = decision.Comment.Trim() };
        if (existing is null) db.HrLoanCommissionClaims.Add(saved); else db.Entry(existing).CurrentValues.SetValues(saved);
        ApiAudit.Add(db, context.User, $"hr.loanDocumentClaim.candidate.{saved.Status}", nameof(HrLoanCommissionClaim), saved.Id);
        await db.SaveChangesAsync();
        return Results.Ok(new { saved.Id, saved.LoanId, saved.Status, saved.Amount, saved.ReviewedBy, saved.ReviewedAt });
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
        var amount = decision.Amount ?? PerCase;
        if (decision.Approve && (amount < 0m || amount > 10000m)) return Results.BadRequest(new ApiError("Enter an approved amount from RM0 to RM10,000."));
        var saved = claim with { Status = decision.Approve ? HrLoanClaimStatus.Approved : HrLoanClaimStatus.Rejected,
            Amount = decision.Approve ? amount : 0m,
            ReviewedBy = StaffIdentity.CurrentUserId(context), ReviewedAt = DateTime.UtcNow, ReviewNote = decision.Comment.Trim() };
        db.Entry(claim).CurrentValues.SetValues(saved);
        ApiAudit.Add(db, context.User, $"hr.loanDocumentClaim.{saved.Status}", nameof(HrLoanCommissionClaim), id);
        await db.SaveChangesAsync();
        return Results.Ok(new { saved.Id, saved.Status });
    }
}

