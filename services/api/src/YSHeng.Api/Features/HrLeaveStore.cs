using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

internal static class HrLeaveStore
{
    public const string ActiveOverlapMessage = "The selected dates and sessions overlap an existing pending or approved leave request for this staff member.";
    public const string ApprovalOverlapMessage = "This request overlaps approved leave. Reject or cancel the pending request to resolve the conflict.";

    public static Task<bool> HasOverlapAsync(AppDbContext db, string staffUserId, DateOnly startDate, DateOnly endDate,
        string startSession, string endSession, bool includePending, CancellationToken cancellationToken)
    {
        var startsAfternoon = string.Equals(startSession, "PM", StringComparison.OrdinalIgnoreCase);
        var endsMorning = string.Equals(endSession, "AM", StringComparison.OrdinalIgnoreCase);

        // Date boundaries are inclusive unless the two requests cover opposite sessions on that day.
        return db.HrLeaveRequests.AnyAsync(leave =>
            leave.StaffUserId == staffUserId &&
            (leave.Status == HrLeaveStatus.Approved || (includePending && leave.Status == HrLeaveStatus.Pending)) &&
            (leave.StartDate < endDate || (leave.StartDate == endDate && (!endsMorning || leave.StartSession.ToUpper() != "PM"))) &&
            (leave.EndDate > startDate || (leave.EndDate == startDate && (!startsAfternoon || leave.EndSession.ToUpper() != "AM"))),
            cancellationToken);
    }
}
