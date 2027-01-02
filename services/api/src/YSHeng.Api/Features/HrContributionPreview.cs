using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

internal sealed record HrContributionPreview(
    decimal EmployeeEpf, decimal EmployerEpf, decimal EmployeeSocso, decimal EmployerSocso,
    decimal EmployeeEis, decimal EmployerEis, decimal EpfWages, decimal SocsoWages, string Reference)
{
    internal const string Prefix = "MY-AUTO:";

    public static async Task<(HrContributionPreview? Preview, string? Error)> CalculateAsync(AppDbContext db, HrPayslip slip)
    {
        if (slip.Status is not (HrPayslipStatus.Draft or HrPayslipStatus.PendingBoss) || slip.EmploymentType != HrEmploymentType.Monthly)
            return (null, "Automatic contributions require an active monthly payslip.");
        if (!await db.HrPayrollProfiles.AnyAsync(p => p.StaffUserId == slip.StaffUserId && p.StandardMalaysianContributions))
            return (null, "Confirm standard contribution eligibility in Payroll Profile or enter amounts manually.");
        var period = await db.HrPayPeriods.AsNoTracking().SingleOrDefaultAsync(p => p.Id == slip.PayPeriodId);
        if (period is null || period.StartDate < new DateOnly(2026, 6, 1) || period.EndDate >= new DateOnly(2028, 6, 1) ||
            period.StartDate.Day != 1 || period.StartDate.AddMonths(1).AddDays(-1) != period.EndDate)
            return (null, "These rates cover full calendar months from June 2026 to May 2028 only.");
        if (slip.Bonus != 0 || slip.WorkerExtraDayPay != 0)
            return (null, "Check bonus or extra-day pay classification and enter contributions manually.");

        // Gross already includes commissions and allowances. Only wage reductions affect the bases.
        var socso = slip.GrossPay - slip.UnpaidLeaveDeduction - slip.WorkerDayDeduction;
        var epf = socso - slip.OvertimePay;
        if (epf <= 0 || socso <= 0)
            return (null, "Review zero or negative contribution wages manually.");
        try
        {
            var rates = MalaysiaRates.Lookup(epf, socso);
            var reference = FormattableString.Invariant($"{Prefix} {period.StartDate:yyyy-MM} eligibility confirmed, EPF A 2025-10 RM{epf:F2}, SOCSO I L24 phase 1 + EIS RM{socso:F2}, PCB manual");
            return (new(rates.EmployeeEpf, rates.EmployerEpf, rates.EmployeeSocso, rates.EmployerSocso,
                rates.EmployeeEis, rates.EmployerEis, epf, socso, reference), null);
        }
        catch (ArgumentOutOfRangeException)
        {
            return (null, "Contribution wages outside the supported schedule. Enter amounts manually.");
        }
    }

    public static async Task<string?> CheckAsync(AppDbContext db, HrPayslip slip, HrStatutoryInput input)
    {
        if (!input.Reference.Trim().StartsWith(Prefix, StringComparison.Ordinal)) return null;
        var (expected, error) = await CalculateAsync(db, slip);
        if (expected is null) return error;
        return input.Reference == expected.Reference && input.EmployeeEpf == expected.EmployeeEpf &&
            input.EmployerEpf == expected.EmployerEpf && input.EmployeeSocso == expected.EmployeeSocso &&
            input.EmployerSocso == expected.EmployerSocso && input.EmployeeEis == expected.EmployeeEis &&
            input.EmployerEis == expected.EmployerEis ? null : "Contributions changed. Review the payroll draft again.";
    }
}
