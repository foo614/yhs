using System.Globalization;
using System.Text.Json;
using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record BrokerMonthlyCompensation(
    string Month,
    int SoldCount,
    decimal BasicSalary,
    decimal TargetBonus,
    BrokerMonthlyRestDayReviewStatus RestDayReviewStatus = BrokerMonthlyRestDayReviewStatus.PendingReview,
    BrokerRestDayDataQuality RestDayDataQuality = BrokerRestDayDataQuality.Incomplete,
    int? ConfirmedRestDays = null,
    decimal? RestDayDeduction = null,
    decimal? NetBasicSalary = null,
    string? RestDayReviewMessage = null)
{
    private static (decimal BasicSalary, decimal TargetBonus) PayTiers(int soldCount) =>
        (soldCount >= 3 ? 1700m : 0m, soldCount >= 8 ? 1000m : soldCount >= 5 ? 500m : 0m);

    public static BrokerMonthlyCompensation ForMonth(DateOnly month, int soldCount)
    {
        var (basicSalary, targetBonus) = PayTiers(soldCount);
        return new(month.ToString("yyyy-MM", CultureInfo.InvariantCulture), soldCount, basicSalary, targetBonus);
    }

    internal static decimal DeductionForDays(decimal basicSalary, int days) => Math.Min(basicSalary, days * 50m);

    public static BrokerMonthlyRestDayCalculation CalculateWithRestDays(int soldCount, int? confirmedRestDays)
    {
        if (soldCount < 0) throw new ArgumentOutOfRangeException(nameof(soldCount), "Sold count cannot be negative.");
        if (confirmedRestDays < 0) throw new ArgumentOutOfRangeException(nameof(confirmedRestDays), "Confirmed rest days cannot be negative.");

        var (basicSalary, targetBonus) = PayTiers(soldCount);
        var restDayDeduction = basicSalary == 0m
            ? 0m
            : confirmedRestDays is { } days
                ? DeductionForDays(basicSalary, days)
                : (decimal?)null;
        var netBasicSalary = restDayDeduction is { } deduction
            ? basicSalary - deduction
            : (decimal?)null;

        return new(soldCount, basicSalary, targetBonus, confirmedRestDays, confirmedRestDays.HasValue, restDayDeduction, netBasicSalary);
    }

    public static async Task<IResult> ReadAsync(AppDbContext db, string brokerUserId, string? month, CancellationToken token)
    {
        var today = BusinessClock.Today();
        var first = new DateOnly(today.Year, today.Month, 1);
        if (month is not null && !DateOnly.TryParseExact($"{month}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out first))
            return Results.BadRequest(new ApiError("Enter a deal month as YYYY-MM."));
        var last = new DateOnly(first.Year, first.Month, DateTime.DaysInMonth(first.Year, first.Month));
        var count = await db.BrokerVehicleDeals.AsNoTracking().CountAsync(
            sale => sale.BrokerUserId == brokerUserId && sale.DealDate >= first && sale.DealDate <= last, token);
        var compensation = ForMonth(first, count);
        var review = await db.BrokerMonthlyRestDayReviews.AsNoTracking()
            .SingleOrDefaultAsync(item => item.BrokerUserId == brokerUserId && item.Month == first, token);
        if (review is null)
            return Results.Ok(compensation with { RestDayReviewMessage = "Rest-day review is incomplete; no deduction has been applied." });
        if (review.Status == BrokerMonthlyRestDayReviewStatus.Confirmed)
            compensation = compensation with { SoldCount = review.SoldCount, BasicSalary = review.BasicSalary, TargetBonus = review.TargetBonus };
        return Results.Ok(compensation with
        {
            RestDayReviewStatus = review.Status,
            RestDayDataQuality = review.DataQuality,
            ConfirmedRestDays = review.Status == BrokerMonthlyRestDayReviewStatus.Confirmed ? review.ConfirmedRestDays : null,
            RestDayDeduction = review.Status == BrokerMonthlyRestDayReviewStatus.Confirmed ? review.RestDayDeduction : null,
            NetBasicSalary = review.Status == BrokerMonthlyRestDayReviewStatus.Confirmed ? review.NetBasicSalary : null,
            RestDayReviewMessage = review.Status == BrokerMonthlyRestDayReviewStatus.Confirmed
                ? (review.SoldCount == count ? "Rest-day deduction confirmed by Boss Admin." : "Sales records changed after confirmation. These amounts reflect the confirmed month.")
                : "Rest-day review is pending; no deduction has been applied."
        });
    }
}

public sealed record BrokerMonthlyRestDayCalculation(
    int SoldCount,
    decimal BasicSalary,
    decimal TargetBonus,
    int? ConfirmedRestDays,
    bool RestDaysConfirmed,
    decimal? RestDayDeduction,
    decimal? NetBasicSalary);

public sealed record BrokerRestDayDetail(DateOnly Date, string Classification, bool HasAttendance, bool Excluded, string Explanation);

public sealed record BrokerMonthlyRestDayReviewRequest(string? ReviewNotes, int Version = 0, DateOnly? CoverageStartDate = null, DateOnly? CoverageEndDate = null);
public sealed record BrokerMonthlyRestDayConfirmRequest(int Version = 0);

public sealed record BrokerMonthlyRestDayReviewResponse(
    Guid Id,
    string BrokerUserId,
    string BrokerName,
    string Month,
    BrokerMonthlyRestDayReviewStatus Status,
    BrokerRestDayDataQuality DataQuality,
    int Version,
    DateOnly[] ExpectedWorkDates,
    int? CandidateRestDays,
    int? ConfirmedRestDays,
    decimal BasicSalary,
    decimal TargetBonus,
    decimal? RestDayDeduction,
    decimal? NetBasicSalary,
    string? ReviewNotes,
    string? ReviewedByUserId,
    DateTime? ReviewedAt,
    string? ConfirmedByUserId,
    DateTime? ConfirmedAt,
    BrokerRestDayDetail[] DayDetails,
    string ReviewMessage)
{
    public decimal? ProposedDeduction => CandidateRestDays is { } days ? BrokerMonthlyCompensation.DeductionForDays(BasicSalary, days) : null;
}

public static class BrokerRestDayRules
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static DateOnly FirstOfMonth(DateOnly month) => new(month.Year, month.Month, 1);

    public static bool ValidCoverage(DateOnly month, DateOnly? start, DateOnly? end)
    {
        if (month > BusinessClock.Today()) return false;
        if (start is null && end is null) return true;
        return start is { } from && end is { } through && from >= month && from <= through
            && through <= BusinessClock.Today() && FirstOfMonth(through) == month;
    }

    public static DateOnly[] ParseExpectedDates(string json) =>
        JsonSerializer.Deserialize<DateOnly[]>(json, JsonOptions) ?? [];

    public static BrokerRestDayDetail[] ParseDetails(string json) =>
        JsonSerializer.Deserialize<BrokerRestDayDetail[]>(json, JsonOptions) ?? [];

    public static (BrokerRestDayDetail[] Details, BrokerRestDayDataQuality Quality) BuildDetails(
        DateOnly[] expectedDates,
        IReadOnlyCollection<HrAttendanceRecord> attendance,
        IReadOnlyCollection<HrLeaveRequest> leaves,
        IReadOnlyCollection<HrBusinessTrip> trips,
        IReadOnlyCollection<HrAttendanceCorrection> corrections,
        bool hasPendingRecords = false,
        IReadOnlyCollection<HrPublicHoliday>? holidays = null,
        bool explicitCoverageConfirmed = false,
        bool hasRecordedCoverage = true)
    {
        var details = expectedDates.Distinct().OrderBy(date => date).Select(date =>
        {
            var attendanceForDate = attendance.Where(item => item.AttendanceDate == date).ToArray();
            var hasCheckIn = attendanceForDate.Any(item => item.CheckInAt.HasValue);
            var hasCheckOut = attendanceForDate.Any(item => item.CheckOutAt.HasValue);
            if (hasCheckIn && hasCheckOut) return new BrokerRestDayDetail(date, "Worked", true, false, "A check-in and check-out were recorded; this day is not a rest day.");
            var holiday = holidays?.FirstOrDefault(item => item.Date == date);
            if (holiday is not null) return new BrokerRestDayDetail(date, "PublicHoliday", false, true, $"{holiday.Name} is an applicable public holiday; this date is excluded.");
            if (leaves.Any(item => item.StartDate <= date && item.EndDate >= date)) return new BrokerRestDayDetail(date, "ApprovedLeave", false, true, "Approved leave excludes this date from rest-day deduction.");
            if (trips.Any(item => item.StartDate <= date && item.EndDate >= date)) return new BrokerRestDayDetail(date, "ApprovedTrip", false, true, "Approved business trip excludes this date from rest-day deduction.");
            if (corrections.Any(item => item.AttendanceDate == date)) return new BrokerRestDayDetail(date, "ApprovedCorrection", false, true, "Approved attendance correction excludes this date from rest-day deduction.");
            if (hasCheckIn || hasCheckOut) return new BrokerRestDayDetail(date, "NeedsCorrection", true, true, "Only one punch was recorded; HR must correct or approve this attendance before any deduction.");
            return new BrokerRestDayDetail(date, "CandidateRestDay", false, false, "No attendance was recorded for this expected work date; HR must review.");
        }).ToArray();
        var quality = expectedDates.Length == 0 || hasPendingRecords || details.Any(item => item.Classification == "NeedsCorrection") || (!explicitCoverageConfirmed && !hasRecordedCoverage)
            ? BrokerRestDayDataQuality.Incomplete
            : BrokerRestDayDataQuality.ReadyForReview;
        return (details, quality);
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);
}

public static class BrokerRestDayReviews
{
    private sealed record Evidence(
        DateOnly[] ExpectedDates,
        BrokerRestDayDetail[] Details,
        BrokerRestDayDataQuality Quality,
        int SoldCount,
        bool HasRecordedCoverage);

    private static DateOnly[] ExpandDateRange(DateOnly? start, DateOnly? end)
    {
        if (start is not { } first || end is not { } last || first > last) return [];
        return Enumerable.Range(0, last.DayNumber - first.DayNumber + 1).Select(offset => first.AddDays(offset)).ToArray();
    }

    private static async Task<Evidence> LoadEvidenceAsync(
        AppDbContext db, string brokerUserId, DateOnly month, DateOnly[]? expectedOverride,
        DateOnly? coverageStartDate, DateOnly? coverageEndDate, CancellationToken token,
        bool explicitCoverageConfirmed = false)
    {
        var monthEnd = month.AddMonths(1).AddDays(-1);
        var schedules = await db.HrWorkSchedules.AsNoTracking()
            .Where(item => item.StaffUserId == brokerUserId && item.AttendanceDate >= month && item.AttendanceDate <= monthEnd)
            .Select(item => item.AttendanceDate).Distinct().ToArrayAsync(token);
        var attendance = await db.HrAttendanceRecords.AsNoTracking()
            .Where(item => item.StaffUserId == brokerUserId && item.AttendanceDate >= month && item.AttendanceDate <= monthEnd).ToListAsync(token);
        var leaves = await db.HrLeaveRequests.AsNoTracking()
            .Where(item => item.StaffUserId == brokerUserId && item.StartDate <= monthEnd && item.EndDate >= month).ToListAsync(token);
        var trips = await db.HrBusinessTrips.AsNoTracking()
            .Where(item => item.StaffUserId == brokerUserId && item.StartDate <= monthEnd && item.EndDate >= month).ToListAsync(token);
        var corrections = await db.HrAttendanceCorrections.AsNoTracking()
            .Where(item => item.StaffUserId == brokerUserId && item.AttendanceDate >= month && item.AttendanceDate <= monthEnd).ToListAsync(token);
        var holidays = await db.HrPublicHolidays.AsNoTracking()
            .Where(item => item.Date >= month && item.Date <= monthEnd && item.StateCode == "JHR").ToListAsync(token);
        var today = BusinessClock.Today();
        var elapsedEnd = monthEnd < today ? monthEnd : today;
        var fullElapsedMonth = month <= today ? ExpandDateRange(month, elapsedEnd) : [];
        var narrowedRange = ExpandDateRange(coverageStartDate, coverageEndDate);
        var expected = narrowedRange.Length > 0 ? narrowedRange : expectedOverride ?? fullElapsedMonth;
        expected = expected.Where(date => date >= month && date <= monthEnd && date <= today).Distinct().OrderBy(date => date).ToArray();
        var expectedSet = expected.ToHashSet();
        static bool OverlapsExpected(DateOnly start, DateOnly end, HashSet<DateOnly> dates) => dates.Any(date => start <= date && end >= date);
        var pending = leaves.Any(item => item.Status == HrLeaveStatus.Pending && OverlapsExpected(item.StartDate, item.EndDate, expectedSet))
            || trips.Any(item => item.Status == HrBusinessTripStatus.Pending && OverlapsExpected(item.StartDate, item.EndDate, expectedSet))
            || corrections.Any(item => item.Status == HrCorrectionStatus.Pending && expectedSet.Contains(item.AttendanceDate));
        var (details, quality) = BrokerRestDayRules.BuildDetails(expected, attendance,
            leaves.Where(item => item.Status == HrLeaveStatus.Approved).ToArray(),
            trips.Where(item => item.Status == HrBusinessTripStatus.Approved).ToArray(),
            corrections.Where(item => item.Status == HrCorrectionStatus.Approved).ToArray(), pending, holidays,
            explicitCoverageConfirmed, schedules.Any(expectedSet.Contains) || attendance.Any(item => expectedSet.Contains(item.AttendanceDate))
                || leaves.Any(item => item.Status == HrLeaveStatus.Approved && OverlapsExpected(item.StartDate, item.EndDate, expectedSet))
                || trips.Any(item => item.Status == HrBusinessTripStatus.Approved && OverlapsExpected(item.StartDate, item.EndDate, expectedSet))
                || corrections.Any(item => item.Status == HrCorrectionStatus.Approved && expectedSet.Contains(item.AttendanceDate)));
        var hasRecordedCoverage = schedules.Any(expectedSet.Contains) || attendance.Any(item => expectedSet.Contains(item.AttendanceDate))
            || leaves.Any(item => item.Status == HrLeaveStatus.Approved && OverlapsExpected(item.StartDate, item.EndDate, expectedSet))
            || trips.Any(item => item.Status == HrBusinessTripStatus.Approved && OverlapsExpected(item.StartDate, item.EndDate, expectedSet))
            || corrections.Any(item => item.Status == HrCorrectionStatus.Approved && expectedSet.Contains(item.AttendanceDate));
        return new(expected, details, quality, await SoldCountAsync(db, brokerUserId, month, token), hasRecordedCoverage);
    }

    public static async Task<BrokerMonthlyRestDayReviewResponse?> ReadAsync(
        AppDbContext db, UserManager<AppUser> userManager, string brokerUserId, DateOnly month,
        DateOnly? coverageStartDate, DateOnly? coverageEndDate, CancellationToken token)
    {
        var user = await userManager.FindByIdAsync(brokerUserId.ToString());
        if (user is null || !(await userManager.GetRolesAsync(user)).Contains("Sales", StringComparer.OrdinalIgnoreCase)) return null;
        var row = await db.BrokerMonthlyRestDayReviews.AsNoTracking()
            .SingleOrDefaultAsync(item => item.BrokerUserId == brokerUserId && item.Month == month, token);
        if (row is not null && row.Status == BrokerMonthlyRestDayReviewStatus.Confirmed)
            return ToResponse(row, user.DisplayName);
        var evidence = await LoadEvidenceAsync(db, brokerUserId, month,
            coverageStartDate is not null || coverageEndDate is not null ? null : row is null ? null : BrokerRestDayRules.ParseExpectedDates(row.ExpectedWorkDatesJson),
            coverageStartDate, coverageEndDate, token, !string.IsNullOrWhiteSpace(row?.ReviewNotes));
        var preview = BrokerMonthlyCompensation.ForMonth(month, evidence.SoldCount);
        return new BrokerMonthlyRestDayReviewResponse(
            row?.Id ?? Guid.Empty, brokerUserId, user.DisplayName, month.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            row?.Status ?? BrokerMonthlyRestDayReviewStatus.PendingReview, evidence.Quality, row?.Version ?? 0,
            evidence.ExpectedDates, evidence.Details.Count(item => item.Classification == "CandidateRestDay"), row?.ConfirmedRestDays,
            preview.BasicSalary, preview.TargetBonus, row?.RestDayDeduction, row?.NetBasicSalary, row?.ReviewNotes,
            row?.ReviewedByUserId, row?.ReviewedAt, row?.ConfirmedByUserId, row?.ConfirmedAt, evidence.Details,
            row?.Status == BrokerMonthlyRestDayReviewStatus.Confirmed ? "Rest-day deduction confirmed by BossAdmin." : evidence.Quality == BrokerRestDayDataQuality.Incomplete
                ? "Attendance coverage is incomplete or pending HR review; no deduction has been applied."
                : "Coverage is ready for HR review; no deduction has been applied.");
    }

    public static async Task<int> SoldCountAsync(AppDbContext db, string brokerUserId, DateOnly month, CancellationToken token) =>
        await db.BrokerVehicleDeals.AsNoTracking().CountAsync(item => item.BrokerUserId == brokerUserId && item.DealDate >= month && item.DealDate <= month.AddMonths(1).AddDays(-1), token);

    public static BrokerMonthlyRestDayReviewResponse ToResponse(BrokerMonthlyRestDayReview row, string brokerName)
    {
        var month = row.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return new(row.Id, row.BrokerUserId, brokerName, month, row.Status, row.DataQuality, row.Version,
            BrokerRestDayRules.ParseExpectedDates(row.ExpectedWorkDatesJson), row.CandidateRestDays, row.ConfirmedRestDays,
            row.BasicSalary, row.TargetBonus, row.RestDayDeduction, row.NetBasicSalary, row.ReviewNotes,
            row.ReviewedByUserId, row.ReviewedAt, row.ConfirmedByUserId, row.ConfirmedAt,
            BrokerRestDayRules.ParseDetails(row.DayDetailsJson), row.Status == BrokerMonthlyRestDayReviewStatus.Confirmed
                ? "Rest-day deduction confirmed by BossAdmin."
                : row.DataQuality == BrokerRestDayDataQuality.Incomplete
                    ? "Attendance evidence is incomplete or pending HR review; no deduction has been applied."
                    : "Awaiting BossAdmin confirmation; no deduction has been applied.");
    }

    public static async Task<IResult> ReviewAsync(
        AppDbContext db, UserManager<AppUser> userManager, HttpContext context, string brokerUserId, DateOnly month,
        BrokerMonthlyRestDayReviewRequest request, CancellationToken token)
    {
        var broker = await userManager.FindByIdAsync(brokerUserId);
        if (broker is null || !(await userManager.GetRolesAsync(broker)).Contains("Sales", StringComparer.OrdinalIgnoreCase)) return Results.BadRequest(new ApiError("Select an active Sales broker."));
        if (month >= BrokerRestDayRules.FirstOfMonth(BusinessClock.Today())) return Results.BadRequest(new ApiError("The current month is preview-only; review a fully ended month."));
        if (!BrokerRestDayRules.ValidCoverage(month, request.CoverageStartDate, request.CoverageEndDate))
            return Results.BadRequest(new ApiError("Select a continuous employment period inside the reviewed month."));
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var existing = await db.BrokerMonthlyRestDayReviews.SingleOrDefaultAsync(item => item.BrokerUserId == brokerUserId && item.Month == month, token);
        if (existing is not null && existing.Status == BrokerMonthlyRestDayReviewStatus.Confirmed) return Results.Conflict(new ApiError("Confirmed rest-day history is locked."));
        if (existing is not null && request.Version != existing.Version) return Results.Conflict(new ApiError("The review changed before it was saved; reload and try again."));
        var expectedOverride = request.CoverageStartDate is null && existing is not null ? BrokerRestDayRules.ParseExpectedDates(existing.ExpectedWorkDatesJson) : null;
        var evidence = await LoadEvidenceAsync(db, brokerUserId, month, expectedOverride,
            request.CoverageStartDate, request.CoverageEndDate, token, !string.IsNullOrWhiteSpace(request.ReviewNotes));
        if ((!evidence.HasRecordedCoverage || request.CoverageStartDate.HasValue || request.CoverageEndDate.HasValue) && string.IsNullOrWhiteSpace(request.ReviewNotes))
            return Results.BadRequest(new ApiError("Record the employment period or explain how HR verified attendance coverage."));
        var calculation = BrokerMonthlyCompensation.CalculateWithRestDays(evidence.SoldCount, evidence.Details.Count(item => item.Classification == "CandidateRestDay"));
        var actor = StaffIdentity.CurrentUserId(context);
        if (string.IsNullOrWhiteSpace(actor)) return Results.Unauthorized();
        var saved = new BrokerMonthlyRestDayReview
        {
            Id = existing?.Id ?? Guid.NewGuid(), BrokerUserId = brokerUserId, Month = month,
            Status = evidence.Quality == BrokerRestDayDataQuality.ReadyForReview ? BrokerMonthlyRestDayReviewStatus.HrReviewed : BrokerMonthlyRestDayReviewStatus.PendingReview,
            DataQuality = evidence.Quality, ExpectedWorkDatesJson = BrokerRestDayRules.Serialize(evidence.ExpectedDates), DayDetailsJson = BrokerRestDayRules.Serialize(evidence.Details),
            CandidateRestDays = evidence.Details.Count(item => item.Classification == "CandidateRestDay"), SoldCount = evidence.SoldCount, BasicSalary = calculation.BasicSalary, TargetBonus = calculation.TargetBonus,
            ReviewNotes = request.ReviewNotes, ReviewedByUserId = actor, ReviewedAt = DateTime.UtcNow, Version = (existing?.Version ?? 0) + 1, UpdatedAt = DateTime.UtcNow
        };
        if (existing is null) db.BrokerMonthlyRestDayReviews.Add(saved); else db.Entry(existing).CurrentValues.SetValues(saved);
        ApiAudit.Add(db, context.User, "brokerRestDay.reviewed", nameof(BrokerMonthlyRestDayReview), saved.Id);
        try
        {
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
        }
        catch (DbUpdateException exception) when (FinanceApi.IsUniqueViolation(exception, "UX_BrokerMonthlyRestDayReviews_Broker_Month") || exception.InnerException is Npgsql.PostgresException { SqlState: "40001" })
        {
            return Results.Conflict(new ApiError("The broker rest-day review changed concurrently; reload and try again."));
        }
        return Results.Ok(ToResponse(saved, broker.DisplayName));
    }

    public static async Task<IResult> ConfirmAsync(AppDbContext db, UserManager<AppUser> userManager, HttpContext context, Guid id, BrokerMonthlyRestDayConfirmRequest request, CancellationToken token)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var row = await db.BrokerMonthlyRestDayReviews.SingleOrDefaultAsync(item => item.Id == id, token);
        if (row is null) return Results.NotFound();
        if (row.Status == BrokerMonthlyRestDayReviewStatus.Confirmed) return Results.Ok(ToResponse(row, (await userManager.FindByIdAsync(row.BrokerUserId))?.DisplayName ?? row.BrokerUserId));
        if (row.Month.AddMonths(1).AddDays(-1) >= BrokerRestDayRules.FirstOfMonth(BusinessClock.Today())) return Results.Conflict(new ApiError("Only a fully ended month can be confirmed."));
        if (row.Status != BrokerMonthlyRestDayReviewStatus.HrReviewed || row.DataQuality != BrokerRestDayDataQuality.ReadyForReview) return Results.Conflict(new ApiError("HR must complete a review with reliable attendance evidence before confirmation."));
        if (request.Version != row.Version) return Results.Conflict(new ApiError("The review changed before confirmation; reload and try again."));
        var expected = BrokerRestDayRules.ParseExpectedDates(row.ExpectedWorkDatesJson);
        var liveEvidence = await LoadEvidenceAsync(db, row.BrokerUserId, row.Month, expected, null, null, token, !string.IsNullOrWhiteSpace(row.ReviewNotes));
        if (liveEvidence.Quality != row.DataQuality || BrokerRestDayRules.Serialize(liveEvidence.Details) != row.DayDetailsJson || liveEvidence.SoldCount != row.SoldCount)
            return Results.Conflict(new ApiError("Attendance, holiday, approval, or deal evidence changed; HR must review the month again."));
        var calculation = BrokerMonthlyCompensation.CalculateWithRestDays(row.SoldCount, row.CandidateRestDays ?? 0);
        var actor = StaffIdentity.CurrentUserId(context);
        if (string.IsNullOrWhiteSpace(actor)) return Results.Unauthorized();
        var updated = row with { Status = BrokerMonthlyRestDayReviewStatus.Confirmed, ConfirmedRestDays = row.CandidateRestDays ?? 0, RestDayDeduction = calculation.RestDayDeduction, NetBasicSalary = calculation.NetBasicSalary, ConfirmedByUserId = actor, ConfirmedAt = DateTime.UtcNow, Version = row.Version + 1, UpdatedAt = DateTime.UtcNow };
        db.Entry(row).CurrentValues.SetValues(updated);
        ApiAudit.Add(db, context.User, "brokerRestDay.confirmed", nameof(BrokerMonthlyRestDayReview), row.Id);
        try
        {
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { SqlState: "40001" })
        {
            return Results.Conflict(new ApiError("The broker rest-day review changed concurrently; reload and try again."));
        }
        return Results.Ok(ToResponse(updated, (await userManager.FindByIdAsync(row.BrokerUserId))?.DisplayName ?? row.BrokerUserId));
    }
}

public static class BrokerDealDates
{
    // Both writers hold the vehicle row lock. An admin entering the price never receives the seller's credit.
    public static async Task<IResult?> RecordAsync(AppDbContext db, HttpContext context, Vehicle vehicle, DateOnly? date, bool closingLead, bool requireDate = false)
    {
        if (date == DateOnly.MinValue || date > BusinessClock.Today())
            return Results.BadRequest(new ApiError("The actual deal date must be today or earlier."));
        var sale = await db.BrokerVehicleDeals.FindAsync(vehicle.Id);
        if (sale is null)
        {
            if (date is null)
                return requireDate ? Results.BadRequest(new ApiError("Enter the actual deal date to record a sale.")) : null;
            db.BrokerVehicleDeals.Add(new BrokerVehicleDeal { VehicleId = vehicle.Id, BrokerUserId = vehicle.SalesAgentUserId, DealDate = date.Value });
        }
        else
        {
            if (date.HasValue && sale.DealDate != date && closingLead)
                return Results.Conflict(new ApiError("A different deal date is already recorded. Check the date in Cars I’m Handling."));
            var updated = sale with { DealDate = date ?? sale.DealDate, BrokerUserId = sale.BrokerUserId ?? vehicle.SalesAgentUserId };
            if (updated == sale) return null;
            if (sale.BrokerUserId is not null && sale.BrokerUserId != vehicle.SalesAgentUserId && !context.User.IsInRole("BossAdmin"))
                return Results.Forbid();
            db.Entry(sale).CurrentValues.SetValues(updated);
        }
        ApiAudit.Add(db, context.User, "brokerDeal.dateRecorded", nameof(BrokerVehicleDeal), vehicle.Id);
        return null;
    }
}
