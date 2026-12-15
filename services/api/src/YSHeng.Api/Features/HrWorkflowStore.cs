using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text.Json;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public static class HrWorkflowStore
{
    public static async Task<string?> ValidateDraftSource(AppDbContext db, HrPayslip slip)
    {
        var period = await db.HrPayPeriods.AsNoTracking().FirstAsync(item => item.Id == slip.PayPeriodId);
        if (period.EndDate >= HrWorkflowRules.LocalDate(DateTime.UtcNow)) return "Submit payroll after the pay period has ended so attendance is complete.";
        var profile = await db.HrPayrollProfiles.AsNoTracking().FirstOrDefaultAsync(item => item.StaffUserId == slip.StaffUserId);
        if (profile is null) return "The payroll profile no longer exists.";
        if (await HrLoanCommissionClaims.UnresolvedCandidates(db, period.Id, slip.StaffUserId) is { Count: > 0 })
            return "Boss Admin must review special loan document cases before generating payroll.";
        if (await db.HrAttendanceCorrections.AnyAsync(item => item.StaffUserId == slip.StaffUserId && item.Status == HrCorrectionStatus.Pending && item.AttendanceDate >= period.StartDate && item.AttendanceDate <= period.EndDate)) return "Resolve pending attendance corrections before submitting.";
        var leaves = await db.HrLeaveRequests.AsNoTracking().Where(item => item.StaffUserId == slip.StaffUserId && item.StartDate <= period.EndDate && item.EndDate >= period.StartDate).ToListAsync();
        if (leaves.Any(item => item.Type == HrLeaveType.UnpaidLeave && item.Status == HrLeaveStatus.Approved && (item.StartDate < period.StartDate || item.EndDate > period.EndDate))) return "Resolve cross-period unpaid leave before submitting payroll.";
        if (leaves.Any(item => item.Status == HrLeaveStatus.Pending)) return "Resolve pending leave requests before submitting.";
        var attendance = await db.HrAttendanceRecords.AsNoTracking().Where(item => item.StaffUserId == slip.StaffUserId && item.AttendanceDate >= period.StartDate && item.AttendanceDate <= period.EndDate).ToListAsync();
        if (profile.EmploymentType == HrEmploymentType.Hourly && attendance.Any(item => item.CheckInAt != null && item.CheckOutAt == null)) return "Resolve incomplete attendance before submitting.";
        HrPayrollDayReview? dayReview = null;
        if (profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26 && profile.EmploymentType == HrEmploymentType.Monthly)
        {
            dayReview = await db.HrPayrollDayReviews.AsNoTracking().FirstOrDefaultAsync(item => item.PayPeriodId == period.Id && item.StaffUserId == slip.StaffUserId);
            if (dayReview is null || dayReview.SourceHash != await DayReviewSourceHashAsync(db, period, slip.StaffUserId, leaves, attendance) || dayReview.SourceHash != slip.DayReviewSourceHash || dayReview.CreditedDays != slip.ReviewedCreditedDays || dayReview.Notes != slip.DayReviewNotes)
                return "Attendance or the reviewed credited days changed. Review days and regenerate payroll.";
        }
        var current = HrRules.GeneratePayslip(profile, period, leaves, attendance, dayReview: dayReview, existingOvertime: slip.OvertimePay);
        if (await HrLoanCommissionClaims.HasInvalidApprovedClaim(db, slip))
            return "A loan or sale changed after commission approval. Ask Boss Admin to review the affected claim.";
        var claimStatuses = await db.HrLoanCommissionClaims.AsNoTracking()
            .Where(item => item.StaffUserId == slip.StaffUserId && item.PayPeriodId == period.Id && item.IsSpecialCase)
            .Select(item => new { item.Status, item.Amount }).ToListAsync();
        if (claimStatuses.Any(item => item.Status == HrLoanClaimStatus.Pending)) return "Ask Boss Admin to review pending loan document commission claims.";
        current = HrLoanCommissionClaims.IncludeApproved(current, claimStatuses.Where(item => item.Status == HrLoanClaimStatus.Approved).Select(item => item.Amount));
        current = HrWorkflowRules.WithBonus(current, slip.Bonus);
        if (current.AdminLoanClaimCount != slip.AdminLoanClaimCount || current.AdminLoanCommission != slip.AdminLoanCommission)
            return "Approved loan document commissions changed. Regenerate payroll and review statutory amounts.";
        if (current.EmploymentType != slip.EmploymentType || current.MonthlyPayrollMethod != slip.MonthlyPayrollMethod || current.WorkerExtraDayPay != slip.WorkerExtraDayPay || current.WorkerDayDeduction != slip.WorkerDayDeduction || current.WorkingDays != slip.WorkingDays || current.DailySalary != slip.DailySalary || current.UnpaidLeaveDays != slip.UnpaidLeaveDays || current.BaseSalary != slip.BaseSalary || current.HourlyRate != slip.HourlyRate || current.WorkedHours != slip.WorkedHours || current.OvertimePay != slip.OvertimePay || current.Allowances != slip.Allowances || current.ManualDeductions != slip.ManualDeductions || current.UnpaidLeaveDeduction != slip.UnpaidLeaveDeduction || current.GrossPay != slip.GrossPay)
            return "Payroll inputs changed after preparation. Regenerate and recheck statutory amounts before submitting.";
        return null;
    }
    public static Task<bool> HasLockedPayroll(AppDbContext db, string staffId, DateOnly date) => HasLockedPayrollRange(db, staffId, date, date);

    public static async Task<bool> HasLockedPayrollRange(AppDbContext db, string staffId, DateOnly start, DateOnly end)
    {
        var candidates = await (from slip in db.HrPayslips.AsNoTracking()
                                join period in db.HrPayPeriods.AsNoTracking() on slip.PayPeriodId equals period.Id
                                where slip.StaffUserId == staffId && slip.Status != HrPayslipStatus.Draft && period.StartDate <= end && period.EndDate >= start
                                select new { Slip = slip, Period = period }).ToListAsync();
        var today = HrWorkflowRules.LocalDate(DateTime.UtcNow);
        return candidates.Any(item => IsLocked(item.Slip, item.Period, today));
    }

    public static async Task<List<HrPayrollCandidate>> BuildPreview(AppDbContext db, HrPayPeriod period)
    {
        var existing = await db.HrPayslips.AsNoTracking().Where(slip => slip.PayPeriodId == period.Id).ToListAsync();
        var profiles = await db.HrPayrollProfiles.AsNoTracking().OrderBy(profile => profile.StaffUserId).ToListAsync();
        var staffNames = await db.Users.AsNoTracking().ToDictionaryAsync(user => user.Id, user => user.DisplayName);
        var leaves = await db.HrLeaveRequests.AsNoTracking().Where(leave => leave.StartDate <= period.EndDate && leave.EndDate >= period.StartDate).ToListAsync();
        var attendance = await db.HrAttendanceRecords.AsNoTracking().Where(record => record.AttendanceDate >= period.StartDate && record.AttendanceDate <= period.EndDate).ToListAsync();
        var dayReviews = await db.HrPayrollDayReviews.AsNoTracking().Where(item => item.PayPeriodId == period.Id).ToListAsync();
        var corrections = await db.HrAttendanceCorrections.AsNoTracking().Where(item => item.AttendanceDate >= period.StartDate && item.AttendanceDate <= period.EndDate && item.Status == HrCorrectionStatus.Pending).ToListAsync();
        var overlappingStaff = await (from slip in db.HrPayslips.AsNoTracking()
                                      join other in db.HrPayPeriods.AsNoTracking() on slip.PayPeriodId equals other.Id
                                      where other.Id != period.Id && other.StartDate <= period.EndDate && other.EndDate >= period.StartDate
                                      select slip.StaffUserId).Distinct().ToListAsync();
        var invalidClaimIds = await HrLoanCommissionClaims.IneligibleApprovedClaims(db, period.Id).ToHashSetAsync();
        var unresolvedCandidates = await HrLoanCommissionClaims.UnresolvedCandidates(db, period.Id);
        var claims = await db.HrLoanCommissionClaims.AsNoTracking().Where(item => item.PayPeriodId == period.Id && item.IsSpecialCase && item.Status != HrLoanClaimStatus.Rejected)
            .OrderBy(item => item.Id).Select(item => new { item.Id, item.StaffUserId, item.Status, item.Amount }).ToListAsync();
        var result = new List<HrPayrollCandidate>();
        var today = HrWorkflowRules.LocalDate(DateTime.UtcNow);
        foreach (var profile in profiles)
        {
            var old = existing.FirstOrDefault(item => item.StaffUserId == profile.StaffUserId);
            var staffClaims = claims.Where(item => item.StaffUserId == profile.StaffUserId).ToList();
            var staffCandidates = unresolvedCandidates.Where(item => item.StaffUserId == profile.StaffUserId).ToList();
            var hasStaff = staffNames.TryGetValue(profile.StaffUserId, out var staffName);
            staffName ??= old?.StaffName ?? profile.StaffUserId;
            var staffLeaves = leaves.Where(item => item.StaffUserId == profile.StaffUserId).OrderBy(item => item.Id).ToList();
            var staffAttendance = attendance.Where(item => item.StaffUserId == profile.StaffUserId).OrderBy(item => item.Id).ToList();
            var dayReview = dayReviews.FirstOrDefault(item => item.StaffUserId == profile.StaffUserId);
            var currentDaySourceHash = dayReview is not null && profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26
                ? await DayReviewSourceHashAsync(db, period, profile.StaffUserId, staffLeaves, staffAttendance) : null;
            string? reason = old is not null && IsLocked(old, period, today)
                ? old.Status == HrPayslipStatus.Generated ? "This finalized legacy payslip is locked." : "This payslip is under review or published and cannot be recalculated."
                : staffClaims.Any(item => invalidClaimIds.Contains(item.Id)) ? "A loan or sale changed after commission approval. Ask Boss Admin to review the affected claim."
                : staffCandidates.Count > 0 ? "Boss Admin must review special loan document cases before preparing payroll."
                : staffClaims.Any(item => item.Status == HrLoanClaimStatus.Pending) ? "Ask Boss Admin to review pending loan document commission claims."
                : !hasStaff ? "The payroll profile references a missing staff account."
                : overlappingStaff.Contains(profile.StaffUserId) ? "An overlapping period already contains payroll for this staff member."
                : corrections.Any(item => item.StaffUserId == profile.StaffUserId) ? "Resolve pending attendance corrections before preparing payroll."
                : profile.MonthlyPayrollMethod != HrMonthlyPayrollMethod.Legacy && profile.EmploymentType == HrEmploymentType.Monthly && (period.StartDate.Day != 1 || period.EndDate != period.StartDate.AddMonths(1).AddDays(-1)) ? "This payroll method requires a full calendar month."
                : profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26 && profile.EmploymentType == HrEmploymentType.Monthly && staffAttendance.Any(item => item.CheckInAt != null && item.CheckOutAt == null) ? "Resolve incomplete attendance sessions before reviewing worker days."
                : profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26 && profile.EmploymentType == HrEmploymentType.Monthly && staffLeaves.Any(item => item.Status == HrLeaveStatus.Pending) ? "Resolve pending leave before reviewing worker days."
                : profile.MonthlyPayrollMethod == HrMonthlyPayrollMethod.Worker26 && profile.EmploymentType == HrEmploymentType.Monthly && (dayReview is null || dayReview.SourceHash != currentDaySourceHash) ? "HR must review credited days against current attendance and leave before preparing payroll."
                : profile.EmploymentType == HrEmploymentType.Hourly && staffAttendance.Any(item => item.CheckInAt != null && item.CheckOutAt == null) ? "Resolve incomplete attendance sessions before preparing hourly payroll."
                // Leave days are an aggregate: never guess their distribution across periods.
                : staffLeaves.Any(item => item.Type == HrLeaveType.UnpaidLeave && item.Status == HrLeaveStatus.Approved && (item.StartDate < period.StartDate || item.EndDate > period.EndDate)) ? "Unpaid leave crosses a payroll boundary. Resolve its per-period day allocation before preparing payroll."
                : null;
            if (reason is not null)
            {
                result.Add(new(profile.StaffUserId, staffName, old, null, null, reason, null));
                continue;
            }
            var action = old is null ? "Prepare" : "Recalculate";
            var draft = HrRules.GeneratePayslip(profile, period, staffLeaves, staffAttendance, old?.Id, dayReview, old?.OvertimePay ?? 0m) with
            {
                StaffName = staffName, Status = HrPayslipStatus.Draft, Version = (old?.Version ?? 0) + 1
            };
            draft = HrWorkflowRules.WithBonus(draft, old?.Bonus ?? 0m);
            draft = HrLoanCommissionClaims.IncludeApproved(draft, staffClaims.Where(item => item.Status == HrLoanClaimStatus.Approved).Select(item => item.Amount));
            // Bind confirmation to the reviewed inputs and original record, not volatile draft IDs/timestamps.
            var token = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                CalculationVersion = 2, period, profile, staffName, old, action, Claims = staffClaims,
                Leaves = staffLeaves, Attendance = staffAttendance, DayReview = dayReview
            })));
            result.Add(new(profile.StaffUserId, staffName, old, draft, action, null, token));
        }
        return result;
    }

    public static async Task<(List<HrPayslip> Drafts, string? Error)> BuildDrafts(AppDbContext db, HrPayPeriod period, HrPayrollPreparationRequest request)
    {
        var selections = request.Selections;
        if (selections is null || selections.Count == 0 || selections.Any(item => item is null || string.IsNullOrWhiteSpace(item.StaffUserId) || string.IsNullOrWhiteSpace(item.PreviewToken) || item.Action is not ("Prepare" or "Recalculate")))
            return ([], "Select staff and review their payslips before confirming preparation.");
        if (selections.Select(item => item.StaffUserId).Distinct(StringComparer.Ordinal).Count() != selections.Count)
            return ([], "Select each staff member only once.");

        var preview = await BuildPreview(db, period);
        var drafts = new List<HrPayslip>();
        foreach (var selection in selections)
        {
            var candidate = preview.FirstOrDefault(item => item.StaffUserId == selection.StaffUserId);
            if (candidate is null) return ([], "A selected payroll profile no longer exists. Refresh the preview.");
            if (candidate.BlockingReason is not null) return ([], $"{candidate.StaffName}: {candidate.BlockingReason}");
            if (candidate.Action != selection.Action || candidate.PreviewToken != selection.PreviewToken)
                return ([], $"{candidate.StaffName}: Payroll changed after preview. Refresh and review the changes before confirming.");
            drafts.Add(candidate.Draft!);
        }
        return (drafts, null);
    }

    public static async Task<string> DayReviewSourceHashAsync(AppDbContext db, HrPayPeriod period, string staffId, IEnumerable<HrLeaveRequest> leaves, IEnumerable<HrAttendanceRecord> attendance)
    {
        var schedules = await db.HrWorkSchedules.AsNoTracking().Where(item => item.StaffUserId == staffId && item.AttendanceDate >= period.StartDate && item.AttendanceDate <= period.EndDate).OrderBy(item => item.Id).ToListAsync();
        var holidays = await db.HrPublicHolidays.AsNoTracking().Where(item => item.StateCode == "JHR" && item.Date >= period.StartDate && item.Date <= period.EndDate).OrderBy(item => item.Id).ToListAsync();
        var trips = await db.HrBusinessTrips.AsNoTracking().Where(item => item.StaffUserId == staffId && item.StartDate <= period.EndDate && item.EndDate >= period.StartDate).OrderBy(item => item.Id).ToListAsync();
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            period.Id, period.StartDate, period.EndDate, Leaves = leaves.OrderBy(item => item.Id),
            Attendance = attendance.OrderBy(item => item.Id), Schedules = schedules, Holidays = holidays, Trips = trips
        })));
    }

    private static bool IsLocked(HrPayslip slip, HrPayPeriod period, DateOnly today) =>
        IsLocked(slip.Status, slip.GeneratedAt, period.EndDate, today);

    internal static bool IsLocked(HrPayslipStatus status, DateTime generatedAt, DateOnly periodEnd, DateOnly today) =>
        status != HrPayslipStatus.Draft && !(status == HrPayslipStatus.Generated &&
            (periodEnd >= today || HrWorkflowRules.LocalDate(generatedAt) <= periodEnd));
}
