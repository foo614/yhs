using Microsoft.AspNetCore.Identity;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Data;

public sealed class AppUser : IdentityUser
{
    public string DisplayName { get; set; } = "";
    public BrokerGrade? BrokerGrade { get; set; }
}
