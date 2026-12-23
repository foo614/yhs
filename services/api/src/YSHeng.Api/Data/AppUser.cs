using Microsoft.AspNetCore.Identity;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Data;

public sealed class AppUser : IdentityUser
{
    public string DisplayName { get; set; } = "";
    public string? EmploymentCategory { get; set; }
    public string CategoryFor(bool broker) => EmploymentCategory ?? (broker ? "Broker" : "OfficeAdmin");
    public static bool ValidCategory(string? category) => category is null or "OfficeAdmin" or "GeneralWorker" or "Broker";
    public string? WorkSchedule { get; set; }
    public string? ScheduleHistoryJson { get; set; }
    public string ScheduleFor(bool broker) => broker && WorkSchedule is null or "BrokerRotation"
        ? "BrokerRotation" : WorkSchedule == "SaturdayOff" ? "SaturdayOff" : "SundayOff";
    public static bool ValidSchedule(string? value, bool broker) =>
        value is null or "SaturdayOff" or "SundayOff" || (broker && value == "BrokerRotation");
    public BrokerGrade? BrokerGrade { get; set; }
}
