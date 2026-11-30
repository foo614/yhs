using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record BrokerCommissionClaimRequest(Guid VehicleId, DateOnly DeliveryDate, decimal Amount);
public sealed record BrokerCommissionMetadataUpdateRequest(DateOnly? DueDate, bool Cp58Required, bool Cp58Prepared);
public sealed record UpdateBrokerGradeRequest(string? BrokerGrade);

public sealed record CommissionEstimate(
    BrokerGrade? Grade,
    decimal? MarkupAmount,
    decimal? BaseCommission,
    decimal? MarkupCommission,
    decimal? Total);

public sealed record BrokerCommissionClaimVehicleOption(
    Guid VehicleId,
    string PlateNumber,
    string VehicleLabel,
    decimal? BossSellingPrice,
    decimal? ActualDealPrice,
    DateOnly? DeliveryDate,
    DateOnly? DealDate,
    CommissionEstimate CommissionEstimate);

public sealed record SalesCommissionClaimResponse(
    Guid Id,
    Guid VehicleId,
    string? BrokerUserId,
    string? BrokerName,
    string PlateNumber,
    string VehicleLabel,
    DateOnly DeliveryDate,
    DateOnly? DealDate,
    decimal? BossSellingPrice,
    decimal? ActualDealPrice,
    decimal Amount,
    string Status,
    string? ApprovedBy,
    DateTime? ApprovedAt,
    string? PaidBy,
    DateTime? PaidAt,
    BrokerGrade? BrokerGrade,
    CommissionEstimate CommissionEstimate);

public static class BrokerCommissionRules
{
    public static CommissionEstimate Calculate(BrokerGrade? grade, decimal? bossSellingPrice, decimal? actualDealPrice)
    {
        decimal? markupAmount = null;
        if (bossSellingPrice is { } boss && boss > 0m && actualDealPrice is { } actual && actual > 0m)
            markupAmount = Round(Math.Max(actual - boss, 0m));

        decimal? baseCommission = null;
        decimal? markupCommission = null;
        if (grade is { } knownGrade && bossSellingPrice is { } basePrice && basePrice > 0m)
        {
            baseCommission = CalculateBaseCommission(knownGrade, basePrice);
            if (markupAmount is { } markup)
                markupCommission = Round(markup * (knownGrade == BrokerGrade.SuperJunior ? 0.30m : 0.50m));
        }

        var total = baseCommission is { } baseAmount && markupCommission is { } markupAmountValue
            ? Round(baseAmount + markupAmountValue)
            : (decimal?)null;
        return new(grade, markupAmount, baseCommission, markupCommission, total);
    }

    private static decimal? CalculateBaseCommission(BrokerGrade grade, decimal bossSellingPrice) => grade switch
    {
        BrokerGrade.Senior when bossSellingPrice >= 50_000m => 1_000m,
        BrokerGrade.Senior when bossSellingPrice >= 40_000m => 800m,
        BrokerGrade.Senior when bossSellingPrice >= 30_000m => 600m,
        BrokerGrade.Senior => 400m,
        BrokerGrade.Junior when bossSellingPrice >= 40_000m => 600m,
        BrokerGrade.Junior when bossSellingPrice >= 30_000m => 500m,
        BrokerGrade.Junior => 400m,
        BrokerGrade.SuperJunior => 400m,
        _ => null
    };

    private static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
}

public static class BrokerCommissionClaimRules
{
    public static ValidationResult Validate(BrokerCommissionClaimRequest request, Vehicle? vehicle, BrokerDealPrice? actualPrice)
    {
        var errors = new List<ValidationError>();
        if (vehicle is null)
            errors.Add(new("vehicle_not_found", "Commission claim must be linked to an existing vehicle."));
        if (request.DeliveryDate == default)
            errors.Add(new("delivery_date_required", "Delivery date is required."));
        if (request.Amount <= 0 || request.Amount > 10_000_000m || decimal.Round(request.Amount, 2) != request.Amount)
            errors.Add(new("invalid_broker_commission_amount", "Commission amount must be greater than zero, use no more than two decimal places, and be no more than RM10,000,000."));
        if (actualPrice is null || actualPrice.Amount <= 0)
            errors.Add(new("actual_price_required", "Record the actual selling price before submitting a commission claim."));
        return new(errors);
    }

    public static bool IsFinanciallyEffective(BrokerCommission commission) =>
        commission.ClaimStatus is null or BrokerCommissionClaimStatus.Approved or BrokerCommissionClaimStatus.Paid;

    public static bool IsNewClaim(BrokerCommission commission) =>
        commission.BrokerUserId is not null && commission.ClaimStatus is not null;
}

public static class BrokerCommissionResponseRules
{
    public static async Task<BrokerCommission> WithDealDateAsync(AppDbContext db, BrokerCommission commission, CancellationToken cancellationToken)
    {
        var dealDate = await db.BrokerVehicleDeals.AsNoTracking()
            .Where(deal => deal.VehicleId == commission.VehicleId)
            .Select(deal => (DateOnly?)deal.DealDate)
            .SingleOrDefaultAsync(cancellationToken);
        return commission with { DealDate = dealDate };
    }
}
