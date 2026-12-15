using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

internal static class HrOfficeAdminDutyEndpoints
{
    public sealed record MembershipRequest(bool? Included);
    public sealed record AssigneeRequest(string StaffUserId);
    public sealed record RestDayRequest(DateOnly RestDate);
    public sealed record ExchangeRequest(Guid OtherDutyId, string ExpectedStaffUserId, string ExpectedOtherStaffUserId);

    private sealed record Staff(string StaffUserId, string StaffDisplayName, bool IsActive);
    private sealed record Membership(string StaffUserId, string StaffDisplayName, DateOnly ActiveFrom, DateOnly? ActiveThrough, bool IsActive);
    private sealed record Duty(Guid Id, DateOnly SundayDate, string StaffUserId, string StaffDisplayName,
        DateOnly? RestDate, DateOnly[] EligibleRestDates, bool CanReassign, bool IsHoliday, bool AssignmentConflicts, bool RestDateConflicts);

    private sealed record UnavailablePeriod(string StaffUserId, DateOnly Start, DateOnly End);

    private sealed record CalendarInputs(
        Dictionary<string, string> StaffNames,
        HashSet<string> ActiveStaff,
        List<HrOfficeAdminMembership> Memberships,
        HashSet<DateOnly> Holidays,
        List<UnavailablePeriod> Unavailable,
        HashSet<string> AttendedToday,
        DateOnly Today)
    {
        public Staff Staff(string id) => new(id, StaffNames.GetValueOrDefault(id, "Staff"), ActiveStaff.Contains(id));

        public bool Includes(string id, DateOnly date) => Memberships.Any(item =>
            item.StaffUserId == id && item.ActiveFrom <= date && (item.ActiveThrough == null || item.ActiveThrough >= date));

        public bool IsUnavailable(string id, DateOnly date) =>
            Unavailable.Any(item => item.StaffUserId == id && item.Start <= date && item.End >= date);

        public bool CanAssign(string id, DateOnly date) =>
            ActiveStaff.Contains(id) && Includes(id, date) && !IsUnavailable(id, date)
            && (date != Today || !AttendedToday.Contains(id)) && EligibleRestDates(id, date).Any();

        public IEnumerable<DateOnly> EligibleRestDates(string id, DateOnly sunday) =>
            Enumerable.Range(2, 5).Select(offset => sunday.AddDays(offset))
                .Where(date => date >= Today && !Holidays.Contains(date) && !IsUnavailable(id, date)
                    && (date != Today || !AttendedToday.Contains(id)));
    }

    public static void MapOfficeAdminDuty(this RouteGroupBuilder hr)
    {
        // The HR group locks roster writes alongside HR schedules, leave decisions and holiday changes.
        var roster = hr.MapGroup("/office-admin-duty");
        roster.AddEndpointFilter(async (context, next) =>
        {
            if (!HttpMethods.IsGet(context.HttpContext.Request.Method))
                return Results.Conflict(new ApiError("Sunday rotation has been retired. Set a fixed rest day in Staff Calendar."));
            return await next(context);
        });
        roster.MapGet("", ReadAsync);
        roster.MapPut("/roster/{staffUserId}", UpdateMembershipAsync).RequireAuthorization("HrSalary");
        roster.MapPost("/generate", GenerateAsync).RequireAuthorization("HrSalary");
        roster.MapPut("/duties/{id:guid}/assignee", ReassignAsync).RequireAuthorization("HrSalary");
        roster.MapPut("/duties/{id:guid}/exchange", ExchangeAsync).RequireAuthorization("HrSalary");
        roster.MapPut("/duties/{id:guid}/rest-day", SetRestDayAsync);
    }

    internal sealed record SharedDay(Guid DutyId, string StaffUserId, DateOnly Date, bool IsRest, bool NeedsReview);

    internal static async Task<IReadOnlyList<SharedDay>> ReadSharedDaysAsync(
        DateOnly from, DateOnly to, AppDbContext db, CancellationToken ct)
    {
        var duties = await db.HrOfficeAdminDuties.AsNoTracking()
            .Where(item => (item.SundayDate >= from && item.SundayDate <= to) ||
                (item.RestDate >= from && item.RestDate <= to))
            .ToListAsync(ct);
        if (duties.Count == 0) return [];

        var today = HrBusinessClock.Today();
        var inputs = await ReadInputsAsync(db, duties.Min(item => item.SundayDate), to, today, ct);
        var days = new List<SharedDay>();
        foreach (var duty in duties)
        {
            var status = ToDuty(duty, inputs, today, false, "");
            if (status.IsHoliday || duty.SundayDate >= WeeklyHours.EffectiveFrom) continue;
            if (duty.SundayDate >= from)
                days.Add(new SharedDay(duty.Id, duty.StaffUserId, duty.SundayDate, false, status.AssignmentConflicts));
            if (duty.RestDate is { } rest && rest >= from && rest <= to && !inputs.Holidays.Contains(rest))
                days.Add(new SharedDay(duty.Id, duty.StaffUserId, rest, true, status.AssignmentConflicts || status.RestDateConflicts));
        }
        return days;
    }

    private static async Task<IResult> ReadAsync(DateOnly from, DateOnly to, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        if (!ValidRange(from, to)) return BadRange();
        var today = HrBusinessClock.Today();
        var manager = DepartmentAccess.IsHrManager(context.User);
        var actor = StaffIdentity.CurrentUserId(context);
        var earliestSunday = from.AddDays(-6);
        var duties = await db.HrOfficeAdminDuties.AsNoTracking()
            .Where(item => item.SundayDate >= earliestSunday && item.SundayDate <= to)
            .OrderBy(item => item.SundayDate).ToListAsync(ct);
        var inputs = await ReadInputsAsync(db, earliestSunday, to.AddDays(6), today, ct);
        var nextPersonalAssignment = await db.HrOfficeAdminDuties.AsNoTracking()
            .Where(item => item.StaffUserId == actor && item.SundayDate >= today
                && !db.HrPublicHolidays.Any(holiday => holiday.StateCode == "JHR" && holiday.Date == item.SundayDate))
            .OrderBy(item => item.SundayDate).FirstOrDefaultAsync(ct);
        Duty? nextPersonalDuty = null;
        if (nextPersonalAssignment is not null)
        {
            var personalInputs = nextPersonalAssignment.SundayDate >= earliestSunday && nextPersonalAssignment.SundayDate <= to
                ? inputs
                : await ReadInputsAsync(db, nextPersonalAssignment.SundayDate, nextPersonalAssignment.SundayDate.AddDays(6), today, ct);
            nextPersonalDuty = ToDuty(nextPersonalAssignment, personalInputs, today, manager, actor);
        }
        var memberships = inputs.Memberships
            .Where(item => item.ActiveFrom <= to && (item.ActiveThrough == null || item.ActiveThrough >= from))
            .Select(item => new Membership(item.StaffUserId, inputs.Staff(item.StaffUserId).StaffDisplayName, item.ActiveFrom, item.ActiveThrough, inputs.ActiveStaff.Contains(item.StaffUserId)))
            .OrderBy(item => item.StaffDisplayName).ThenBy(item => item.ActiveFrom);
        var roster = inputs.Memberships.Select(item => item.StaffUserId).Distinct()
            .Where(id => inputs.Includes(id, today) && (manager || inputs.ActiveStaff.Contains(id))).Select(inputs.Staff)
            .OrderBy(item => item.StaffDisplayName).ThenBy(item => item.StaffUserId);
        Staff[] candidates = manager
            ? inputs.ActiveStaff.Select(inputs.Staff).OrderBy(item => item.StaffDisplayName).ThenBy(item => item.StaffUserId).ToArray()
            : [];
        return Results.Ok(new
        {
            today,
            roster,
            memberships,
            rosterCandidates = candidates,
            nextPersonalDuty,
            duties = duties.Select(item => ToDuty(item, inputs, today, manager, actor))
                .Where(item => item.SundayDate >= from || item.RestDate is { } rest && rest >= from && rest <= to
                    || item.EligibleRestDates.Any(date => date >= from && date <= to)),
            holidayDates = inputs.Holidays.Where(date => date >= from && date <= to).Order()
        });
    }

    private static async Task<IResult> UpdateMembershipAsync(
        string staffUserId, MembershipRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        if (request.Included is not { } included)
            return Results.BadRequest(new ApiError("Specify whether to include this member."));

        var today = HrBusinessClock.Today();
        var current = await db.HrOfficeAdminMemberships.SingleOrDefaultAsync(
            item => item.StaffUserId == staffUserId && item.ActiveThrough == null, ct);
        if (included)
        {
            if (!await ActiveStaffQuery(db).AnyAsync(user => user.Id == staffUserId, ct))
                return Results.BadRequest(new ApiError("Select an active back-office staff member."));
            if (current is not null) return Results.NoContent();

            var previous = await db.HrOfficeAdminMemberships.SingleOrDefaultAsync(
                item => item.StaffUserId == staffUserId && item.ActiveThrough == today.AddDays(-1), ct);
            if (previous is null)
            {
                current = new HrOfficeAdminMembership { StaffUserId = staffUserId, ActiveFrom = today };
                db.HrOfficeAdminMemberships.Add(current);
            }
            else
            {
                current = previous with { ActiveThrough = null };
                db.Entry(previous).CurrentValues.SetValues(current);
            }
        }
        else
        {
            if (current is null) return Results.NoContent();
            if (current.ActiveFrom == today)
                db.HrOfficeAdminMemberships.Remove(current);
            else
                db.Entry(current).CurrentValues.SetValues(current with { ActiveThrough = today.AddDays(-1) });
        }

        ApiAudit.Add(db, context.User, included ? "hr.officeAdminRoster.joined" : "hr.officeAdminRoster.left",
            nameof(HrOfficeAdminMembership), current.Id);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GenerateAsync(
        HrWorkScheduleGenerationRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        if (!ValidRange(request.StartDate, request.EndDate)) return BadRange();
        var today = HrBusinessClock.Today();
        if (request.StartDate < today)
            return Results.BadRequest(new ApiError("Generate Office Admin duty from today onward."));

        var inputs = await ReadInputsAsync(db, request.StartDate, request.EndDate.AddDays(6), today, ct);
        var existing = await db.HrOfficeAdminDuties.AsNoTracking()
            .Select(item => new { item.SundayDate, item.StaffUserId,
                IsHoliday = db.HrPublicHolidays.Any(holiday => holiday.StateCode == "JHR" && holiday.Date == item.SundayDate) })
            .OrderBy(item => item.SundayDate).ToListAsync(ct);
        var occupiedDates = existing.Select(item => item.SundayDate).ToHashSet();
        var lastAssigned = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        var nextExisting = 0;
        var created = 0;
        var skippedHolidayDates = new List<DateOnly>();
        var uncoveredDates = new List<DateOnly>();
        for (var date = request.StartDate; date <= request.EndDate; date = date.AddDays(1))
        {
            if (date.DayOfWeek != DayOfWeek.Sunday) continue;
            if (inputs.Holidays.Contains(date))
            {
                skippedHolidayDates.Add(date);
                continue;
            }

            if (occupiedDates.Contains(date)) continue;
            // Rotate from past assignments and use the next booked duty only to break ties during backfills.
            while (nextExisting < existing.Count && existing[nextExisting].SundayDate < date)
            {
                var duty = existing[nextExisting++];
                if (!duty.IsHoliday) lastAssigned[duty.StaffUserId] = duty.SundayDate;
            }

            var nextAssignee = existing.Skip(nextExisting).FirstOrDefault(duty => !duty.IsHoliday)?.StaffUserId;
            var assignee = inputs.ActiveStaff.Where(id => inputs.CanAssign(id, date))
                .OrderBy(id => lastAssigned.GetValueOrDefault(id))
                .ThenBy(id => id == nextAssignee)
                .ThenBy(id => inputs.StaffNames.GetValueOrDefault(id), StringComparer.OrdinalIgnoreCase)
                .ThenBy(id => id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (assignee is null)
            {
                uncoveredDates.Add(date);
                continue;
            }
            var createdDuty = new HrOfficeAdminDuty { SundayDate = date, StaffUserId = assignee };
            lastAssigned[assignee] = date;
            db.HrOfficeAdminDuties.Add(createdDuty);
            ApiAudit.Add(db, context.User, "hr.officeAdminDuty.generated", nameof(HrOfficeAdminDuty), createdDuty.Id);
            created++;
        }

        if (created > 0) await db.SaveChangesAsync(ct);
        return Results.Ok(new { created, skippedHolidayDates, uncoveredDates });
    }

    private static async Task<IResult> ReassignAsync(
        Guid id, AssigneeRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var current = await db.HrOfficeAdminDuties.FindAsync([id], ct);
        if (current is null) return Results.NotFound();
        var today = HrBusinessClock.Today();
        var inputs = await ReadInputsAsync(db, current.SundayDate, current.SundayDate.AddDays(6), today, ct);
        if (!CanReassign(current, today, inputs))
            return Results.Conflict(new ApiError("Reassign an upcoming non-holiday Sunday duty before the assignee records attendance."));
        if (string.IsNullOrWhiteSpace(request.StaffUserId) || !inputs.CanAssign(request.StaffUserId, current.SundayDate))
            return Results.Conflict(new ApiError("Select an available Office Admin roster member who can take a rest day the following week."));
        if (current.StaffUserId == request.StaffUserId)
            return Results.Ok(ToDuty(current, inputs, today, true, StaffIdentity.CurrentUserId(context)));

        var updated = current with { StaffUserId = request.StaffUserId, RestDate = null };
        SaveDutyChange(db, context, current, updated, "hr.officeAdminDuty.reassigned");
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDuty(updated, inputs, today, true, StaffIdentity.CurrentUserId(context)));
    }

    private static async Task<IResult> ExchangeAsync(
        Guid id, ExchangeRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        if (id == request.OtherDutyId || string.IsNullOrWhiteSpace(request.ExpectedStaffUserId)
            || string.IsNullOrWhiteSpace(request.ExpectedOtherStaffUserId) || request.ExpectedStaffUserId == request.ExpectedOtherStaffUserId)
            return Results.BadRequest(new ApiError("Select two different Sunday duties assigned to different staff."));

        var first = await db.HrOfficeAdminDuties.FindAsync([id], ct);
        var second = await db.HrOfficeAdminDuties.FindAsync([request.OtherDutyId], ct);
        if (first is null || second is null) return Results.NotFound();

        var today = HrBusinessClock.Today();
        var inputs = await ReadInputsAsync(db, first.SundayDate, first.SundayDate.AddDays(6), today, ct);
        var secondInputs = await ReadInputsAsync(db, second.SundayDate, second.SundayDate.AddDays(6), today, ct);
        var actor = StaffIdentity.CurrentUserId(context);
        if (first.StaffUserId == request.ExpectedOtherStaffUserId && second.StaffUserId == request.ExpectedStaffUserId)
            return Results.Ok(new[] { ToDuty(first, inputs, today, true, actor), ToDuty(second, secondInputs, today, true, actor) });
        if (first.StaffUserId != request.ExpectedStaffUserId || second.StaffUserId != request.ExpectedOtherStaffUserId)
            return Results.Conflict(new ApiError("Assignments changed. Refresh the calendar before exchanging duties."));
        if (!CanReassign(first, today, inputs) || !CanReassign(second, today, secondInputs))
            return Results.Conflict(new ApiError("Exchange upcoming non-holiday Sunday duties before either assignee records attendance."));
        if (!inputs.CanAssign(second.StaffUserId, first.SundayDate) || !secondInputs.CanAssign(first.StaffUserId, second.SundayDate))
            return Results.Conflict(new ApiError("Both staff must be available roster members with an eligible rest day after the exchanged duty."));

        var firstUpdated = first with { StaffUserId = second.StaffUserId, RestDate = null };
        var secondUpdated = second with { StaffUserId = first.StaffUserId, RestDate = null };
        SaveDutyChange(db, context, first, firstUpdated, "hr.officeAdminDuty.exchanged");
        SaveDutyChange(db, context, second, secondUpdated, "hr.officeAdminDuty.exchanged");
        await db.SaveChangesAsync(ct);
        return Results.Ok(new[] { ToDuty(firstUpdated, inputs, today, true, actor), ToDuty(secondUpdated, secondInputs, today, true, actor) });
    }

    private static async Task<IResult> SetRestDayAsync(
        Guid id, RestDayRequest request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var duty = await db.HrOfficeAdminDuties.FindAsync([id], ct);
        if (duty is null) return Results.NotFound();
        if (!DepartmentAccess.CanAccessHrStaff(context.User, duty.StaffUserId)) return Results.Forbid();

        var today = HrBusinessClock.Today();
        var inputs = await ReadInputsAsync(db, duty.SundayDate, duty.SundayDate.AddDays(6), today, ct);
        var manager = DepartmentAccess.IsHrManager(context.User);
        var actor = StaffIdentity.CurrentUserId(context);
        var current = ToDuty(duty, inputs, today, manager, actor);
        if (!current.EligibleRestDates.Contains(request.RestDate))
            return Results.Conflict(new ApiError("Choose an available Tuesday to Saturday after the Sunday duty."));
        if (duty.RestDate == request.RestDate) return Results.Ok(current);

        var updated = duty with { RestDate = request.RestDate };
        SaveDutyChange(db, context, duty, updated, "hr.officeAdminDuty.restDaySet");
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToDuty(updated, inputs, today, manager, actor));
    }

    private static void SaveDutyChange(AppDbContext db, HttpContext context,
        HrOfficeAdminDuty current, HrOfficeAdminDuty updated, string action)
    {
        db.Entry(current).CurrentValues.SetValues(updated);
        ApiAudit.Add(db, context.User, action, nameof(HrOfficeAdminDuty), current.Id);
    }

    private static Duty ToDuty(HrOfficeAdminDuty duty, CalendarInputs inputs, DateOnly today, bool manager, string actor)
    {
        var holiday = inputs.Holidays.Contains(duty.SundayDate);
        var assignmentConflicts = !inputs.Includes(duty.StaffUserId, duty.SundayDate)
            || inputs.IsUnavailable(duty.StaffUserId, duty.SundayDate)
            || duty.SundayDate >= today && !inputs.ActiveStaff.Contains(duty.StaffUserId);
        var restConflicts = duty.RestDate is { } restDate
            && (inputs.Holidays.Contains(restDate) || inputs.IsUnavailable(duty.StaffUserId, restDate)
                || restDate == today && inputs.AttendedToday.Contains(duty.StaffUserId));
        var canEditRest = (manager || duty.StaffUserId == actor && inputs.ActiveStaff.Contains(actor)) && !holiday && !assignmentConflicts
            && (duty.RestDate == null || duty.RestDate >= today);
        DateOnly[] eligibleRestDates = canEditRest
            ? inputs.EligibleRestDates(duty.StaffUserId, duty.SundayDate).ToArray()
            : [];
        return new Duty(duty.Id, duty.SundayDate, duty.StaffUserId, inputs.Staff(duty.StaffUserId).StaffDisplayName,
            duty.RestDate, eligibleRestDates, manager && CanReassign(duty, today, inputs), holiday, assignmentConflicts, restConflicts);
    }

    private static bool CanReassign(HrOfficeAdminDuty duty, DateOnly today, CalendarInputs inputs) =>
        duty.SundayDate >= today && !inputs.Holidays.Contains(duty.SundayDate)
        && (duty.SundayDate != today || !inputs.AttendedToday.Contains(duty.StaffUserId));

    private static bool ValidRange(DateOnly from, DateOnly to) =>
        from.Year >= 2000 && to.Year <= 2100 && to >= from && to.DayNumber - from.DayNumber <= 365;

    private static IResult BadRange() =>
        Results.BadRequest(new ApiError("Choose a valid Office Admin calendar range of up to 366 days within 2000–2100."));

    private static IQueryable<AppUser> ActiveStaffQuery(AppDbContext db)
    {
        var now = DateTimeOffset.UtcNow;
        return db.Users.Where(user => (user.LockoutEnd == null || user.LockoutEnd <= now)
            && (from membership in db.UserRoles
                join role in db.Roles on membership.RoleId equals role.Id
                where membership.UserId == user.Id && role.Name != null && SeedData.Roles.Contains(role.Name)
                select membership).Any());
    }

    private static async Task<CalendarInputs> ReadInputsAsync(AppDbContext db, DateOnly from, DateOnly to, DateOnly today, CancellationToken ct)
    {
        var names = await db.Users.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.DisplayName, ct);
        var activeStaff = (await ActiveStaffQuery(db).Select(item => item.Id).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        // Include open memberships so management choices stay current when browsing another month.
        var memberships = await db.HrOfficeAdminMemberships.AsNoTracking()
            .Where(item => item.ActiveThrough == null || item.ActiveFrom <= to && item.ActiveThrough >= from)
            .ToListAsync(ct);
        var holidays = (await db.HrPublicHolidays.AsNoTracking()
            .Where(item => item.StateCode == "JHR" && item.Date >= from && item.Date <= to)
            .Select(item => item.Date).Distinct().ToListAsync(ct)).ToHashSet();
        var unavailable = await db.HrLeaveRequests.AsNoTracking()
            .Where(item => item.Status == HrLeaveStatus.Approved && item.StartDate <= to && item.EndDate >= from)
            .Select(item => new UnavailablePeriod(item.StaffUserId, item.StartDate, item.EndDate)).ToListAsync(ct);
        unavailable.AddRange(await db.HrBusinessTrips.AsNoTracking()
            .Where(item => item.Status == HrBusinessTripStatus.Approved && item.StartDate <= to && item.EndDate >= from)
            .Select(item => new UnavailablePeriod(item.StaffUserId, item.StartDate, item.EndDate)).ToListAsync(ct));
        unavailable.AddRange(await db.HrWorkSchedules.AsNoTracking()
            .Where(item => item.AttendanceDate >= from && item.AttendanceDate <= to)
            .Select(item => new UnavailablePeriod(item.StaffUserId, item.AttendanceDate, item.AttendanceDate)).ToListAsync(ct));
        HashSet<string> attendedToday = today >= from && today <= to
            ? (await db.HrAttendanceRecords.AsNoTracking()
                .Where(item => item.AttendanceDate == today && (item.CheckInAt != null || item.CheckOutAt != null))
                .Select(item => item.StaffUserId).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal)
            : [];
        return new CalendarInputs(names, activeStaff, memberships, holidays, unavailable, attendedToday, today);
    }
}
