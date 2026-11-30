using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record BrokerMonthlyCompensation(string Month, int SoldCount, decimal BasicSalary, decimal TargetBonus)
{
    public static BrokerMonthlyCompensation ForMonth(DateOnly month, int soldCount) => new(
        month.ToString("yyyy-MM", CultureInfo.InvariantCulture), soldCount,
        soldCount >= 3 ? 1700m : 0m,
        soldCount >= 8 ? 1000m : soldCount >= 5 ? 500m : 0m);

    public static async Task<IResult> ReadAsync(AppDbContext db, string brokerUserId, string? month, CancellationToken token)
    {
        var today = BusinessClock.Today();
        var first = new DateOnly(today.Year, today.Month, 1);
        if (month is not null && !DateOnly.TryParseExact($"{month}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out first))
            return Results.BadRequest(new ApiError("Enter a deal month as YYYY-MM."));
        var last = new DateOnly(first.Year, first.Month, DateTime.DaysInMonth(first.Year, first.Month));
        var count = await db.BrokerVehicleDeals.AsNoTracking().CountAsync(
            sale => sale.BrokerUserId == brokerUserId && sale.DealDate >= first && sale.DealDate <= last, token);
        return Results.Ok(ForMonth(first, count));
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
