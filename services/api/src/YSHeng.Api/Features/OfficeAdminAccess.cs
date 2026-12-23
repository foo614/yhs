namespace YSHeng.Api.Features;

// Office Admin can use the staff self-service endpoints. HR manager actions and
// other operational APIs retain their existing department policies.
public static class OfficeAdminAccess
{
    public static bool Allows(string method, string? route) => (method, route?.TrimEnd('/')) switch
    {
        ("GET", "/api/hr/attendance-minutes" or "/api/hr/attendance" or "/api/hr/attendance/check-out-preview" or "/api/hr/attendance/check-in-preview" or
            "/api/hr/availability-calendar" or "/api/hr/work-schedules" or "/api/hr/weekly-schedules" or
            "/api/hr/public-holidays" or "/api/hr/leave-requests" or "/api/hr/leave-balances" or
            "/api/hr/leave-requests/{id:guid}/mc/content" or "/api/hr/office-admin-duty" or "/api/insurance/identity") => true,
        ("PATCH", "/api/insurance/identity/{id:guid}") => true,
        ("POST", "/api/hr/attendance-minutes/{attendanceId:guid}" or "/api/hr/attendance/check-in" or "/api/hr/attendance/check-out" or
            "/api/hr/attendance/qr/redeem" or "/api/hr/leave-requests" or
            "/api/hr/leave-requests/preview" or "/api/hr/leave-requests/{id:guid}/mc") => true,
        ("PUT", "/api/hr/leave-requests/{id:guid}/cancel" or
            "/api/hr/office-admin-duty/duties/{id:guid}/rest-day") => true,
        _ => false
    };
}
