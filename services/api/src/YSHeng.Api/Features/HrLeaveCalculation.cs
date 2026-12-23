using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record HrLeaveCalculation(
    decimal Days,
    IReadOnlyList<DateOnly> ScheduledDates,
    IReadOnlyList<DateOnly> HolidayDates);

internal static class WeeklyHours
{
    // Malaysia business date when the fixed-week policy replaced Sunday rotation.
    public static readonly DateOnly EffectiveFrom = new(2026, 12, 15);
    public static DateTime Start(DateOnly date) => date.ToDateTime(new TimeOnly(1, 30), DateTimeKind.Utc);
    public static DayOfWeek RestDay(string? schedule) => schedule == "SaturdayOff" ? DayOfWeek.Saturday : DayOfWeek.Sunday;

    private static SortedDictionary<DateOnly, string> History(string? json) =>
        json is null ? new() : JsonSerializer.Deserialize<SortedDictionary<DateOnly, string>>(json) ?? new();

    public static void SetSchedule(AppUser user, string previous, string next, DateOnly effective)
    {
        if (previous != next)
        {
            var history = History(user.ScheduleHistoryJson);
            history.TryAdd(EffectiveFrom, previous);
            history[effective] = next;
            user.ScheduleHistoryJson = JsonSerializer.Serialize(history);
        }
        user.WorkSchedule = next;
    }

    public static List<DateOnly> WorkingDates(DateOnly start, DateOnly end, List<DateOnly> roster,
        string current, string? json, IReadOnlyCollection<DateOnly?> earned)
    {
        var history = History(json);
        var shifts = roster.ToHashSet();
        var legacyShifts = shifts.Any(day => day < EffectiveFrom);
        var dates = new List<DateOnly>();
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            var schedule = day < EffectiveFrom ? "Legacy" : history.LastOrDefault(pair => pair.Key <= day).Value ?? current;
            if (schedule is "BrokerRotation" or "Legacy")
            {
                var useWeekdays = schedule == "Legacy" ? !legacyShifts : shifts.Count == 0;
                if (useWeekdays ? day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) : shifts.Contains(day))
                    dates.Add(day);
            }
            else if (day.DayOfWeek != RestDay(schedule) && !earned.Contains(day)) dates.Add(day);
            if (day == end) break;
        }
        return dates;
    }

    public static async Task ApplyTodayAsync(AppDbContext db, List<HrWorkSchedule> schedules, DateOnly today,
        string? onlyStaff = null, CancellationToken token = default)
    {
        var rotation = HrBrokerSwaps.Members(db).Select(user => user.Id);
        var staff = await db.Users.AsNoTracking().Where(user => onlyStaff == null || user.Id == onlyStaff)
            .Select(user => new { user.Id, user.LockoutEnd, user.WorkSchedule, user.EmploymentCategory, Rotates = rotation.Contains(user.Id) }).ToListAsync(token);
        var assigned = schedules.Where(item => item.AttendanceDate == today).Select(item => item.StaffUserId).ToHashSet();
        schedules.RemoveAll(item => item.AttendanceDate == today);
        var earnedRest = await db.HrOfficeAdminDuties.Where(item => item.SundayDate < EffectiveFrom && item.RestDate == today)
            .Select(item => item.StaffUserId).ToListAsync(token);
        var holiday = await db.HrPublicHolidays.AnyAsync(item => item.StateCode == "JHR" && item.Date == today, token);
        foreach (var user in staff)
        {
            if (user.LockoutEnd > DateTimeOffset.UtcNow || earnedRest.Contains(user.Id)) continue;
            if (user.Rotates ? !assigned.Contains(user.Id) : holiday || today.DayOfWeek == RestDay(user.WorkSchedule)) continue;
            schedules.Add(new HrWorkSchedule { StaffUserId = user.Id, AttendanceDate = today,
                StartAt = user.EmploymentCategory == "GeneralWorker" ? Start(today).AddMinutes(-30) : Start(today),
                EndAt = HrWorkflowRules.ScheduledFinish(today, user.EmploymentCategory ?? "OfficeAdmin") });
        }
    }
}

public static class HrLeaveCalculationService
{
    public static async Task<HrLeaveCalculation> CalculateAsync(
        AppDbContext db,
        string staffUserId,
        DateOnly startDate,
        DateOnly endDate,
        string startSession,
        string endSession,
        CancellationToken cancellationToken = default)
    {
        var explicitSchedule = false;
        var scheduledDates = await db.HrWorkSchedules.AsNoTracking()
            .Where(item => item.StaffUserId == staffUserId && item.AttendanceDate >= startDate && item.AttendanceDate <= endDate)
            .Select(item => item.AttendanceDate)
            .OrderBy(item => item)
            .ToListAsync(cancellationToken);
        if (endDate >= WeeklyHours.EffectiveFrom && endDate >= startDate)
        {
            var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == staffUserId, cancellationToken);
            var rotates = await HrBrokerSwaps.Members(db).AnyAsync(member => member.Id == staffUserId, cancellationToken);
            if (user is not null && (!rotates || user.ScheduleHistoryJson is not null))
            {
                var earned = await db.HrOfficeAdminDuties.Where(item => item.StaffUserId == staffUserId &&
                    item.SundayDate < WeeklyHours.EffectiveFrom && item.RestDate >= startDate && item.RestDate <= endDate)
                    .Select(item => item.RestDate).ToListAsync(cancellationToken);
                explicitSchedule = true;
                scheduledDates = WeeklyHours.WorkingDates(startDate, endDate, scheduledDates, user.ScheduleFor(rotates), user.ScheduleHistoryJson, earned);
            }
        }
        var holidayDates = await db.HrPublicHolidays.AsNoTracking()
            .Where(item => item.StateCode == "JHR" && item.Date >= startDate && item.Date <= endDate)
            .Select(item => item.Date)
            .Distinct()
            .OrderBy(item => item)
            .ToListAsync(cancellationToken);
        var days = explicitSchedule && scheduledDates.Count == 0 ? 0m : HrRules.CalculateLeaveDays(startDate, endDate, startSession, endSession, scheduledDates, holidayDates);
        return new HrLeaveCalculation(days, scheduledDates, holidayDates);
    }
}
