using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

internal static class AttendanceMinutes
{
    internal sealed record Request(string Action, int Version, string? Reason = null,
        DateTime? BreakStart = null, DateTime? BreakEnd = null, int? Minutes = null);

    private static int Minutes(DateTime start, DateTime end) => (int)(end - start).TotalMinutes;
    private static DateTime Finish(HrAttendanceRecord punch) =>
        punch.ScheduledEndAt ?? HrWorkflowRules.ScheduledFinish(punch.AttendanceDate, punch.EmploymentCategory!);

    private static bool Eligible(HrAttendanceRecord punch) =>
        punch.EmploymentCategory is "OfficeAdmin" or "GeneralWorker" &&
        punch.CheckInAt <= Finish(punch) && punch.CheckOutAt >= Finish(punch).AddMinutes(1) &&
        punch.Notes?.Contains("System auto-checkout", StringComparison.Ordinal) != true;

    private static bool BreakOverlaps(HrTimeReview review, DateTime finish, int minutes) =>
        review.BreakStatus != "Rejected" && review.BreakStart < finish.AddMinutes(minutes)
        && (review.BreakEnd is null || review.BreakEnd > finish);

    private static int? BreakLength(HrTimeReview? item) =>
        item?.BreakStart is DateTime start && item.BreakEnd is DateTime end ? Minutes(start, end) : null;

    private static int ExtraLate(HrTimeReview? item) =>
        item?.BreakStatus == "Counted" && BreakLength(item) is int length && length > 75 ? length - 60 : 0;

    public static async Task<IResult> ReadAsync(string month, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
            || start.Year is < 1900 or > 9998)
            return Results.BadRequest(new ApiError("Choose a valid month."));
        var end = start.AddMonths(1);
        var actor = StaffIdentity.CurrentUserId(context);
        var current = await db.Users.AsNoTracking().SingleAsync(user => user.Id == actor, ct);
        var sales = await (from membership in db.UserRoles join role in db.Roles on membership.RoleId equals role.Id
                           where membership.UserId == actor && role.Name == "Sales" select role.Id).AnyAsync(ct);
        var boss = context.User.IsInRole("BossAdmin");
        var records = await (from punch in db.HrAttendanceRecords.AsNoTracking()
                             join user in db.Users on punch.StaffUserId equals user.Id
                             join data in db.HrTimeReviews.AsNoTracking() on punch.Id equals data.Id into optional
                             from review in optional.DefaultIfEmpty()
                             where punch.EmploymentCategory != null && punch.CheckInAt != null && punch.Status != HrAttendanceStatus.Absent
                                && ((punch.StaffUserId == actor && punch.AttendanceDate >= start && punch.AttendanceDate < end)
                                    || (boss && punch.StaffUserId != actor && (review.BreakStatus == "Pending" || review.OtStatus == "Pending")))
                             orderby punch.CheckInAt descending
                             select new { punch, review, user.DisplayName }).ToListAsync(ct);
        var first = records.Where(item => item.punch.StaffUserId == actor).GroupBy(item => item.punch.AttendanceDate)
            .Select(group => group.Last().punch.Id).ToHashSet();
        var projected = records.Select(item =>
        {
            var punch = item.punch;
            var review = item.review;
            var mine = punch.StaffUserId == actor;
            var late = first.Contains(punch.Id) ? HrWorkflowRules.LateMinutes(punch.CheckInAt!.Value, punch.EmploymentCategory!) : 0;
            return new
            {
                Mine = mine, AttendanceId = punch.Id, StaffName = item.DisplayName, Date = punch.AttendanceDate,
                Category = punch.EmploymentCategory, punch.CheckInAt, punch.CheckOutAt, ScheduledEndAt = Finish(punch),
                LateMinutes = late + ExtraLate(review), BreakStart = review?.BreakStart, BreakEnd = review?.BreakEnd,
                BreakMinutes = BreakLength(review), BreakStatus = review?.BreakStatus,
                BreakReason = mine || review?.BreakStatus == "Pending" ? review?.BreakReason : null,
                OtMinutes = review?.OtMinutes, OtStatus = review?.OtStatus,
                OtReason = mine || review?.OtStatus == "Pending" ? review?.OtReason : null,
                Version = review?.Version ?? 0, CanClaimOt = Eligible(punch) && review?.OtStatus is null or "Rejected"
            };
        }).ToArray();
        var rows = projected.Where(row => row.Mine).ToArray();
        return Results.Ok(new
        {
            Category = current.CategoryFor(sales), Rows = rows, Pending = projected.Where(row => !row.Mine),
            LateMinutes = rows.Sum(row => row.LateMinutes),
            ApprovedOtMinutes = rows.Where(row => row.OtStatus == "Approved").Sum(row => row.OtMinutes ?? 0),
            PendingOtMinutes = rows.Where(row => row.OtStatus == "Pending").Sum(row => row.OtMinutes ?? 0)
        });
    }

    internal static async Task<int> FirstLateAsync(AppDbContext db, string staff, DateTime now, string category, Guid? except = null)
    {
        var date = HrWorkflowRules.LocalDate(now);
        return await db.HrAttendanceRecords.AnyAsync(row => row.StaffUserId == staff && row.AttendanceDate == date &&
            row.Id != except && row.CheckInAt <= now && row.Status != HrAttendanceStatus.Absent)
            ? 0 : HrWorkflowRules.LateMinutes(now, category);
    }

    internal static async Task<bool> CanCheckOutAsync(AppDbContext db, HrAttendanceRecord punch)
    {
        if (punch.EmploymentCategory == null) return true; // Sessions opened before rollout.
        await ForUpdate(db, punch.Id).SingleAsync();
        var review = await db.HrTimeReviews.FindAsync(punch.Id);
        return review?.BreakStatus == "NoBreak" && !string.IsNullOrWhiteSpace(review.BreakReason)
            || review?.BreakEnd != null && review.BreakStatus != "Rejected";
    }

    internal static bool Compatible(HrAttendanceRecord punch, HrTimeReview review) =>
        (review.BreakStatus == "Rejected" || review.BreakStart == null ||
            (review.BreakStart >= punch.CheckInAt && (punch.CheckOutAt == null || review.BreakEnd <= punch.CheckOutAt))) &&
        (review.OtStatus is not ("Pending" or "Approved") ||
            (Eligible(punch) && review.OtMinutes <= Minutes(Finish(punch), punch.CheckOutAt!.Value)));

    internal static IQueryable<HrAttendanceRecord> ForUpdate(AppDbContext db, Guid id) =>
        db.Database.IsNpgsql()
            ? db.HrAttendanceRecords.FromSqlInterpolated($"SELECT * FROM \"HrAttendanceRecords\" WHERE \"Id\" = {id} FOR UPDATE")
            : db.HrAttendanceRecords.Where(punch => punch.Id == id);

    public static async Task<IResult> ApplyAsync(Guid attendanceId, Request request, AppDbContext db, HttpContext context, CancellationToken ct)
    {
        var actor = StaffIdentity.CurrentUserId(context);
        var decision = request.Action is "ApproveOt" or "RejectOt" or "ApproveBreak" or "WaiveBreak" or "RejectBreak";
        if (decision && !context.User.IsInRole("BossAdmin")) return Results.Forbid();
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var punch = await ForUpdate(db, attendanceId).SingleOrDefaultAsync(ct);
        if (punch?.CheckInAt is not DateTime start || punch.EmploymentCategory is null || punch.Status == HrAttendanceStatus.Absent)
            return Results.NotFound();
        if (decision == (actor == punch.StaffUserId)) return Results.Forbid();
        var review = await db.HrTimeReviews.FindAsync([attendanceId], ct) ?? new HrTimeReview { Id = attendanceId };
        if (request.Version != review.Version) return Results.Conflict(new ApiError("This record changed. Refresh and try again."));
        var now = DateTime.UtcNow;
        var reason = request.Reason?.Trim();
        if (reason?.Length > 1000) return Results.BadRequest(new ApiError("Enter up to 1,000 characters."));
        var finish = Finish(punch);
        switch (request.Action)
        {
            case "NoBreak":
                if (review.BreakStart != null || string.IsNullOrWhiteSpace(reason))
                    return Results.BadRequest(new ApiError("Give a reason for no break, or complete the recorded break."));
                review.BreakStatus = "NoBreak";
                review.BreakReason = reason;
                break;
            case "StartBreak":
                if (punch.CheckOutAt != null || now < start || review.BreakStart != null || punch.AttendanceDate != HrBusinessClock.Today())
                    return Results.Conflict(new ApiError("Start a break once during today's open shift."));
                review.BreakStatus = null;
                review.BreakReason = null;
                review.BreakStart = now;
                break;
            case "EndBreak":
                if (punch.CheckOutAt != null || review.BreakStart is not DateTime began || review.BreakEnd != null || began >= now)
                    return Results.Conflict(new ApiError("No open break on this shift."));
                var over = Minutes(began, now) > 75;
                if (over && string.IsNullOrWhiteSpace(reason)) return Results.BadRequest(new ApiError("Give a reason for a break over 75 minutes."));
                review.BreakEnd = now;
                review.BreakReason = reason;
                review.BreakStatus = over ? "Pending" : "Recorded";
                break;
            case "ManualBreak":
                if (review.BreakEnd != null && review.BreakStatus != "Rejected")
                    return Results.Conflict(new ApiError("Break already recorded."));
                var actualStart = review.BreakEnd == null ? review.BreakStart : null;
                if ((actualStart ?? request.BreakStart) is not DateTime from || request.BreakEnd is not DateTime to ||
                    from.Kind != DateTimeKind.Utc || to.Kind != DateTimeKind.Utc || from < start || to > (punch.CheckOutAt ?? now)
                    || to > now || Minutes(from, to) < 1 || string.IsNullOrWhiteSpace(reason))
                    return Results.BadRequest(new ApiError("Enter a completed break within the attendance session and give a reason."));
                review.BreakStart = from;
                review.BreakEnd = to;
                review.BreakStatus = "Pending";
                if (review.OtStatus is "Pending" or "Approved" && BreakOverlaps(review, finish, review.OtMinutes!.Value))
                    return Results.Conflict(new ApiError("Break overlaps claimed overtime."));
                review.BreakReason = reason;
                review.BreakReviewer = null;
                review.BreakReviewedAt = null;
                break;
            case "ApproveBreak":
            case "WaiveBreak":
            case "RejectBreak":
                if (review.BreakStatus != "Pending") return Results.Conflict(new ApiError("No pending break review."));
                if (request.Action == "ApproveBreak" && (punch.EmploymentCategory == "Broker" || BreakLength(review) is not > 75))
                    return Results.BadRequest(new ApiError("This break is exempt from lateness."));
                review.BreakStatus = request.Action switch { "ApproveBreak" => "Counted", "WaiveBreak" => "Waived", _ => "Rejected" };
                review.BreakReviewer = actor;
                review.BreakReviewedAt = now;
                break;
            case "ClaimOt":
                if (review.OtStatus is "Pending" or "Approved") return Results.Conflict(new ApiError("Overtime already submitted."));
                if (!Eligible(punch) || request.Minutes is not > 0 || request.Minutes > Minutes(finish, punch.CheckOutAt!.Value)
                    || string.IsNullOrWhiteSpace(reason) || BreakOverlaps(review, finish, request.Minutes.Value))
                    return Results.BadRequest(new ApiError("Claim whole minutes from scheduled finish to actual checkout, excluding breaks, with a reason."));
                review.OtStatus = "Pending";
                review.OtMinutes = request.Minutes;
                review.OtReason = reason;
                review.OtReviewer = null;
                review.OtReviewedAt = null;
                break;
            case "ApproveOt":
            case "RejectOt":
                if (review.OtStatus != "Pending") return Results.Conflict(new ApiError("No pending OT request."));
                if (request.Action == "ApproveOt" && (!Eligible(punch) || review.OtMinutes > Minutes(finish, punch.CheckOutAt!.Value)
                    || BreakOverlaps(review, finish, review.OtMinutes!.Value)))
                    return Results.Conflict(new ApiError("Attendance no longer supports these minutes."));
                review.OtStatus = request.Action == "ApproveOt" ? "Approved" : "Rejected";
                review.OtReviewer = actor;
                review.OtReviewedAt = now;
                break;
            default:
                return Results.BadRequest(new ApiError("Unknown attendance action."));
        }

        if (review.Version == 0) db.HrTimeReviews.Add(review);
        review.Version++;
        ApiAudit.Add(db, context.User, $"hr.minutes.{request.Action} version={review.Version} break={BreakLength(review)} ot={review.OtMinutes}", nameof(HrTimeReview), attendanceId);
        await db.SaveChangesAsync(ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return Results.NoContent();
    }
}
