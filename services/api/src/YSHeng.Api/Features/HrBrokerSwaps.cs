using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public static class HrBrokerSwaps
{
    public static IQueryable<AppUser> Rotation(AppDbContext db) =>
        Members(db).Where(user => user.LockoutEnd == null || user.LockoutEnd <= DateTimeOffset.UtcNow);

    public static IQueryable<AppUser> Members(AppDbContext db) =>
        from user in db.Users
        join membership in db.UserRoles on user.Id equals membership.UserId
        join role in db.Roles on membership.RoleId equals role.Id
        where role.Name == "Sales" && (user.WorkSchedule == null || user.WorkSchedule == "BrokerRotation")
        select user;

    private static DateTime DisplayStart(DateTime original)
    {
        var day = HrWorkflowRules.LocalDate(original);
        return day >= WeeklyHours.EffectiveFrom ? WeeklyHours.Start(day) : original;
    }

    public sealed record Choice(Guid ShiftId, string StaffName, DateTime StartAt);
    public sealed record Request(Guid OwnShiftId, Guid PeerShiftId);
    public sealed record Item(Guid Id, string PeerName, DateTime OwnStartAt, DateTime PeerStartAt, bool Incoming, HrBrokerSwapStatus Status);

    public static async Task<IResult> ListAsync(AppDbContext db, HttpContext context)
    {
        if (!context.User.IsInRole("Sales")) return Results.Forbid();
        var actor = StaffIdentity.CurrentUserId(context);
        var rows = await db.HrBrokerSwapRequests.AsNoTracking()
            .Where(item => item.RequesterId == actor || item.PeerId == actor)
            .OrderByDescending(item => item.CreatedAt).Take(100).ToListAsync();
        return Results.Ok(rows.Select(item => item.RequesterId == actor
            ? new Item(item.Id, item.PeerName, DisplayStart(item.RequesterStartAt), DisplayStart(item.PeerStartAt), false, item.Status)
            : new Item(item.Id, item.RequesterName, DisplayStart(item.PeerStartAt), DisplayStart(item.RequesterStartAt), true, item.Status)));
    }

    public static async Task<IResult> OptionsAsync(Guid shiftId, AppDbContext db, UserManager<AppUser> users, HttpContext context)
    {
        if (!context.User.IsInRole("Sales")) return Results.Forbid();
        var actor = StaffIdentity.CurrentUserId(context);
        var now = DateTime.UtcNow;
        var first = await db.HrWorkSchedules.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == shiftId && item.StaffUserId == actor && item.AttendanceDate >= HrWorkflowRules.LocalDate(now));
        if (first is null || DisplayStart(first.StartAt) <= now) return Results.Ok(Array.Empty<Choice>());
        var names = (await users.GetUsersInRoleAsync("Sales")).Where(item => Active(item) && item.Id != actor)
            .ToDictionary(item => item.Id, item => item.DisplayName);
        var ids = names.Keys.ToArray();
        var peers = await db.HrWorkSchedules.AsNoTracking()
            .Where(item => ids.Contains(item.StaffUserId) && item.AttendanceDate >= HrWorkflowRules.LocalDate(now) && item.AttendanceDate != first.AttendanceDate)
            .OrderBy(item => item.StartAt).ToListAsync();
        var choices = new List<Choice>();
        foreach (var peer in peers)
        {
            if (await ConflictAsync(db, first, peer, now) is null && !await HasPendingAsync(db, first.Id, peer.Id))
                choices.Add(new Choice(peer.Id, names[peer.StaffUserId], DisplayStart(peer.StartAt)));
        }
        return Results.Ok(choices);
    }

    public static async Task<IResult> RequestAsync(Request request, AppDbContext db, UserManager<AppUser> users, HttpContext context)
    {
        if (!context.User.IsInRole("Sales")) return Results.Forbid();
        var actor = StaffIdentity.CurrentUserId(context);
        var first = await db.HrWorkSchedules.FindAsync(request.OwnShiftId);
        var second = await db.HrWorkSchedules.FindAsync(request.PeerShiftId);
        if (first is null || first.StaffUserId != actor) return Results.NotFound();
        var requester = await users.FindByIdAsync(actor);
        var peer = second is null ? null : await users.FindByIdAsync(second.StaffUserId);
        if (requester is null || second is null || peer is null || !Active(peer) || !await users.IsInRoleAsync(peer, "Sales"))
            return Unavailable();
        if (await ConflictAsync(db, first, second, DateTime.UtcNow) is not null || await HasPendingAsync(db, first.Id, second.Id))
            return Unavailable();

        var item = new HrBrokerSwapRequest
        {
            RequesterId = actor, RequesterName = requester.DisplayName, RequesterShiftId = first.Id,
            RequesterStartAt = first.StartAt, RequesterEndAt = first.EndAt,
            PeerId = peer.Id, PeerName = peer.DisplayName, PeerShiftId = second.Id,
            PeerStartAt = second.StartAt, PeerEndAt = second.EndAt
        };
        db.HrBrokerSwapRequests.Add(item);
        Notify(db, peer.Id, $"Broker shift swap requested by {requester.DisplayName}. Review it in HR Work schedule.");
        ApiAudit.Add(db, context.User, "hr.schedule.swap.requested", nameof(HrBrokerSwapRequest), item.Id);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    public static async Task<IResult> DecideAsync(Guid id, bool accept, AppDbContext db, UserManager<AppUser> users, HttpContext context)
    {
        if (!context.User.IsInRole("Sales")) return Results.Forbid();
        var actor = StaffIdentity.CurrentUserId(context);
        var item = await db.HrBrokerSwapRequests.SingleOrDefaultAsync(row => row.Id == id && row.PeerId == actor);
        if (item is null) return Results.NotFound();
        if (item.Status != HrBrokerSwapStatus.Pending) return Results.Conflict(new ApiError("This swap request has already been decided."));

        if (accept)
        {
            var first = await db.HrWorkSchedules.FindAsync(item.RequesterShiftId);
            var second = await db.HrWorkSchedules.FindAsync(item.PeerShiftId);
            var requester = await users.FindByIdAsync(item.RequesterId);
            if (first is null || second is null || first.StaffUserId != item.RequesterId || second.StaffUserId != actor
                || first.StartAt != item.RequesterStartAt || first.EndAt != item.RequesterEndAt
                || second.StartAt != item.PeerStartAt || second.EndAt != item.PeerEndAt
                || requester is null || !Active(requester) || !await users.IsInRoleAsync(requester, "Sales")
                || await ConflictAsync(db, first, second, DateTime.UtcNow) is not null)
                return Unavailable();

            db.Entry(first).CurrentValues.SetValues(first with { StaffUserId = item.PeerId });
            db.Entry(second).CurrentValues.SetValues(second with { StaffUserId = item.RequesterId });
            foreach (var boss in (await users.GetUsersInRoleAsync("BossAdmin")).Where(Active))
                Notify(db, boss.Id, $"Broker shift swap accepted: {item.RequesterName} takes {second.AttendanceDate:dd MMM yyyy}; {item.PeerName} takes {first.AttendanceDate:dd MMM yyyy}.");
        }

        var status = accept ? HrBrokerSwapStatus.Accepted : HrBrokerSwapStatus.Declined;
        db.Entry(item).CurrentValues.SetValues(item with { Status = status });
        Notify(db, item.RequesterId, $"{item.PeerName} {(accept ? "accepted" : "declined")} your Broker shift swap request.");
        ApiAudit.Add(db, context.User, $"hr.schedule.swap.{(accept ? "accepted" : "declined")}", nameof(HrBrokerSwapRequest), id);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    public static async Task<string?> ConflictAsync(AppDbContext db, HrWorkSchedule first, HrWorkSchedule second, DateTime now)
    {
        if (first.StaffUserId == second.StaffUserId || first.AttendanceDate == second.AttendanceDate || DisplayStart(first.StartAt) <= now || DisplayStart(second.StartAt) <= now)
            return "Choose two different staff members with future shifts on different dates.";
        if (await Rotation(db).CountAsync(user => user.Id == first.StaffUserId || user.Id == second.StaffUserId) != 2)
            return "Only active staff on Broker rotation can swap shifts.";
        var firstId = first.StaffUserId;
        var secondId = second.StaffUserId;
        var firstDate = first.AttendanceDate;
        var secondDate = second.AttendanceDate;
        if (await db.HrWorkSchedules.AnyAsync(item =>
            (item.StaffUserId == firstId && item.Id != first.Id && (item.AttendanceDate == secondDate || item.StartAt < second.EndAt && item.EndAt > second.StartAt))
            || (item.StaffUserId == secondId && item.Id != second.Id && (item.AttendanceDate == firstDate || item.StartAt < first.EndAt && item.EndAt > first.StartAt))))
            return "A receiving staff member already has a conflicting shift.";
        if (await db.HrAttendanceRecords.AnyAsync(item => (item.StaffUserId == firstId || item.StaffUserId == secondId)
            && (item.AttendanceDate == firstDate || item.AttendanceDate == secondDate)))
            return "Attendance is already recorded for one of the affected staff dates.";
        var firstEndDate = HrWorkflowRules.LocalDate(first.EndAt.AddTicks(-1));
        var secondEndDate = HrWorkflowRules.LocalDate(second.EndAt.AddTicks(-1));
        if (await db.HrLeaveRequests.AnyAsync(item => item.Status == HrLeaveStatus.Approved
            && (item.StaffUserId == firstId || item.StaffUserId == secondId)
            && ((item.StartDate <= firstEndDate && item.EndDate >= firstDate)
                || (item.StartDate <= secondEndDate && item.EndDate >= secondDate))))
            return "An affected staff member has approved leave on one of the shift dates.";
        return null;
    }

    private static Task<bool> HasPendingAsync(AppDbContext db, Guid first, Guid second) => db.HrBrokerSwapRequests.AnyAsync(item =>
        item.Status == HrBrokerSwapStatus.Pending &&
        ((item.RequesterShiftId == first && item.PeerShiftId == second) || (item.RequesterShiftId == second && item.PeerShiftId == first)));

    private static bool Active(AppUser user) => user.LockoutEnd is null || user.LockoutEnd <= DateTimeOffset.UtcNow;

    private static IResult Unavailable() => Results.Conflict(new ApiError("This shift swap is unavailable. Liaise with HR or Boss Admin."));

    private static void Notify(AppDbContext db, string staffId, string message) => db.HrAttendanceNotifications.Add(new HrAttendanceNotification
    {
        StaffUserId = staffId, Type = HrAttendanceReminderType.BrokerShiftSwap, Message = message
    });
}
