using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record DebtRecoveryMonthlyReminder(
    Guid DebtRecoveryId,
    Guid VehicleId,
    string VehiclePlate,
    DateOnly DueDate,
    decimal? MonthlyRepaidAmount,
    decimal OutstandingAmount);

public static class DebtRecoveryReminderQuery
{
    public const string ReceivableLinkIndex = "UX_DebtRecoveryCases_PaymentRecordId";

    public static bool TryParseMonth(string? month, out DateOnly date) =>
        DateOnly.TryParseExact(month is { Length: 7 } ? month + "-01" : null, "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    public static string Availability(DateOnly dueDate, DateTimeOffset asOf)
    {
        var today = BusinessClock.SingaporeDate(asOf);
        if (today < dueDate) return "NotYetAvailable";
        return today == dueDate ? "Available" : "Unavailable";
    }

    public static async Task<IReadOnlyList<DebtRecoveryMonthlyReminder>> LoadAsync(
        AppDbContext db,
        DateOnly month,
        DateTimeOffset asOf,
        CancellationToken cancellationToken = default,
        Guid? caseId = null,
        DebtRecoveryReminderSchedule? schedule = null)
    {
        schedule ??= await DebtRecoveryReminderScheduleStore.ForMonthAsync(db, month, cancellationToken);
        var due = DebtRecoveryReminderScheduleStore.DueDate(schedule, month);
        if (Availability(due, asOf) != "Available") return [];

        var monthStart = BusinessClock.SingaporeDayStartUtc(DebtRecoveryReminderScheduleStore.MonthStart(month));
        var cutoff = asOf.UtcDateTime;
        var cases = db.DebtRecoveryCases.AsNoTracking()
            .Where(debt => debt.Status == DebtRecoveryStatus.Open || debt.Status == DebtRecoveryStatus.FollowedUp);
        if (caseId is { } id) cases = cases.Where(debt => debt.Id == id);

        var balances = await LoadBalancesAsync(db, cases, cutoff, monthStart, cancellationToken);
        return balances.Where(row => row.OutstandingAmount > 0)
            .OrderBy(row => row.VehiclePlate).ThenBy(row => row.Debt.Id)
            .Select(row => new DebtRecoveryMonthlyReminder(row.Debt.Id, row.Debt.VehicleId, row.VehiclePlate,
                due, row.MonthlyRepaidAmount, row.OutstandingAmount)).ToList();
    }

    public static async Task<IReadOnlyList<DebtRecoveryCase>> LoadCasesAsync(
        AppDbContext db, CancellationToken cancellationToken, Guid? caseId = null, DateTimeOffset? asOf = null)
    {
        var cases = db.DebtRecoveryCases.AsNoTracking();
        if (caseId is { } id) cases = cases.Where(debt => debt.Id == id);
        var balances = await LoadBalancesAsync(db, cases, (asOf ?? DateTimeOffset.UtcNow).UtcDateTime, null, cancellationToken);
        return balances.OrderBy(row => row.Debt.FollowUpDate).ThenBy(row => row.Debt.Id)
            .Select(row => row.Debt with { BalanceAmount = row.OutstandingAmount }).ToList();
    }

    private sealed record CaseBalance(DebtRecoveryCase Debt, string VehiclePlate, decimal? MonthlyRepaidAmount, decimal OutstandingAmount);

    private static async Task<IReadOnlyList<CaseBalance>> LoadBalancesAsync(
        AppDbContext db, IQueryable<DebtRecoveryCase> cases, DateTime cutoff, DateTime? monthStart,
        CancellationToken cancellationToken)
    {
        // Read the case, canonical source, and its collections in a single database snapshot.
        // Finance counts a reconciled collection even if the associated receipt is void.
        var posted = db.CollectionTransactions.AsNoTracking().Where(collection =>
            collection.Status == CollectionStatus.Reconciled &&
            (collection.ReconciledAt == null || collection.ReconciledAt <= cutoff));
        var rows = await (
            from debt in cases
            join vehicle in db.Vehicles.AsNoTracking() on debt.VehicleId equals vehicle.Id into matchedVehicles
            from vehicle in matchedVehicles.DefaultIfEmpty()
            join payment in db.PaymentRecords.AsNoTracking()
                on debt.PaymentRecordId equals (Guid?)payment.Id into matchedPayments
            from payment in matchedPayments.DefaultIfEmpty()
            join invoice in db.FinanceInvoices.AsNoTracking()
                on payment.Id equals invoice.PaymentRecordId into matchedInvoices
            from invoice in matchedInvoices.DefaultIfEmpty()
            join collection in posted on payment.Id equals collection.PaymentRecordId into matchedCollections
            from collection in matchedCollections.DefaultIfEmpty()
            select new
            {
                Debt = debt,
                VehiclePlate = vehicle != null ? vehicle.PlateNumber : "—",
                ValidLink = payment != null && invoice != null &&
                    payment.FinanceWorkflowVersion == 2 &&
                    payment.VehicleId == debt.VehicleId && payment.CustomerId == debt.CustomerId &&
                    invoice.VehicleId == debt.VehicleId && invoice.CustomerId == debt.CustomerId &&
                    invoice.Amount == payment.NettPrice && invoice.Amount > 0 && invoice.CreatedAt <= cutoff,
                Payment = payment,
                Collection = collection
            }).ToListAsync(cancellationToken);

        var results = new List<CaseBalance>();
        foreach (var group in rows.GroupBy(row => row.Debt.Id))
        {
            var source = group.First();
            var balance = source.Debt.BalanceAmount;
            decimal? monthlyRepaid = null;
            if (source.ValidLink)
            {
                var postedCollections = group.Select(row => row.Collection).OfType<CollectionTransaction>().ToList();
                balance = FinanceV2Rules.Balance(source.Payment, postedCollections);
                if (monthStart.HasValue && postedCollections.All(collection => collection.ReconciledAt.HasValue))
                    monthlyRepaid = FinanceV2Rules.CollectedAmount(postedCollections.Where(collection => collection.ReconciledAt >= monthStart));
            }
            results.Add(new CaseBalance(source.Debt, source.VehiclePlate, monthlyRepaid, balance));
        }

        return results;
    }

    public static async Task<ValidationError?> ValidateLinkAsync(
        AppDbContext db, DebtRecoveryCase debt, CancellationToken cancellationToken)
    {
        if (debt.PaymentRecordId is not { } paymentId) return null;

        var valid = await (
            from payment in db.PaymentRecords.AsNoTracking()
            join invoice in db.FinanceInvoices.AsNoTracking() on payment.Id equals invoice.PaymentRecordId
            where payment.Id == paymentId && payment.FinanceWorkflowVersion == 2 &&
                payment.VehicleId == debt.VehicleId && payment.CustomerId == debt.CustomerId &&
                invoice.VehicleId == debt.VehicleId && invoice.CustomerId == debt.CustomerId &&
                invoice.Amount == payment.NettPrice && invoice.Amount > 0
            select payment.Id).AnyAsync(cancellationToken);

        if (!valid)
            return new ValidationError("debt_receivable_mismatch", "Choose an invoiced Finance V2 receivable for this vehicle and customer.");

        return await db.DebtRecoveryCases.AnyAsync(item => item.Id != debt.Id && item.PaymentRecordId == paymentId, cancellationToken)
            ? new ValidationError("debt_receivable_already_linked", "This receivable is already linked to a debt recovery case.")
            : null;
    }
}
