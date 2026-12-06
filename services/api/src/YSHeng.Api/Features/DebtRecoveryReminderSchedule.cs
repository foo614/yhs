using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed record DebtRecoveryReminderScheduleInput(int? DayOfMonth, int? LocalMinuteOfDay);
public sealed record DebtRecoveryReminderScheduleView(int DayOfMonth, int LocalMinuteOfDay, string? EffectiveMonth);

public static class DebtRecoveryReminderScheduleStore
{
    private const string LockPeriod = "debt-recovery-schedule";
    private static readonly DebtRecoveryReminderSchedule Default = new();

    internal static DateOnly MonthStart(DateOnly date) => new(date.Year, date.Month, 1);

    internal static DateOnly DueDate(DebtRecoveryReminderSchedule schedule, DateOnly month) =>
        new(month.Year, month.Month, Math.Min(schedule.DayOfMonth, DateTime.DaysInMonth(month.Year, month.Month)));

    internal static async Task<DebtRecoveryReminderSchedule> ForMonthAsync(AppDbContext db, DateOnly month,
        CancellationToken ct = default)
    {
        var start = MonthStart(month);
        return await db.DebtRecoveryReminderSchedules.AsNoTracking().Where(row => row.EffectiveMonth <= start)
            .OrderByDescending(row => row.EffectiveMonth).FirstOrDefaultAsync(ct) ?? Default;
    }

    public static async Task<DebtRecoveryReminderScheduleView> ReadAsync(AppDbContext db, CancellationToken ct) =>
        View(await db.DebtRecoveryReminderSchedules.AsNoTracking()
            .OrderByDescending(row => row.EffectiveMonth).FirstOrDefaultAsync(ct) ?? Default);

    public static async Task<DebtRecoveryReminderScheduleView?> UpdateAsync(AppDbContext db,
        DebtRecoveryReminderScheduleInput input, string actor, DateTimeOffset now, CancellationToken ct)
    {
        if (input.DayOfMonth is not (>= 1 and <= 31) || input.LocalMinuteOfDay is not (>= 0 and < 1440))
            return null;

        await using var transaction = await LockAsync(db, ct);
        var latest = await db.DebtRecoveryReminderSchedules
            .OrderByDescending(row => row.EffectiveMonth).FirstOrDefaultAsync(ct);
        var previous = latest ?? Default;
        var proposed = previous with
        {
            DayOfMonth = input.DayOfMonth.Value,
            LocalMinuteOfDay = input.LocalMinuteOfDay.Value
        };

        if (proposed == previous)
        {
            await transaction.CommitAsync(ct);
            return View(previous);
        }

        var month = MonthStart(BusinessClock.SingaporeDate(now));
        var nextMonth = month.AddMonths(1);
        var monthStartAt = WhatsAppStaffNotifications.LocalDayDueAt(month, 0);
        var nextMonthStartAt = WhatsAppStaffNotifications.LocalDayDueAt(nextMonth, 0);
        var proposedAt = WhatsAppStaffNotifications.LocalDayDueAt(DueDate(proposed, month), proposed.LocalMinuteOfDay);
        // A queued cycle keeps its date and retry window. Moving the schedule to elapsed time would miss this run.
        var canApplyNow = proposedAt > now.ToUnixTimeSeconds() && !await db.WhatsAppOutbox.AnyAsync(row =>
            row.ScheduledAt >= monthStartAt && row.ScheduledAt < nextMonthStartAt &&
            ((row.Audience == WhatsAppDebtRecoveryGroup.Audience && row.EventKind == WhatsAppDebtRecoveryGroup.EventKind) ||
             (row.Audience == "Staff" && row.MessageKind == WhatsAppDebtRecoveryStaff.MessageKind)), ct);
        var effectiveMonth = canApplyNow ? month : nextMonth;

        if (canApplyNow && latest?.EffectiveMonth == nextMonth)
            db.DebtRecoveryReminderSchedules.Remove(latest);

        var existing = await db.DebtRecoveryReminderSchedules
            .SingleOrDefaultAsync(row => row.EffectiveMonth == effectiveMonth, ct);
        var saved = proposed with { Id = existing?.Id ?? Guid.NewGuid(), EffectiveMonth = effectiveMonth };
        if (existing is null) db.DebtRecoveryReminderSchedules.Add(saved);
        else db.Entry(existing).CurrentValues.SetValues(saved);
        db.AuditLogs.Add(new AuditLog
        {
            Actor = actor, Action = "debtRecovery.reminderSchedule.updated",
            EntityName = nameof(DebtRecoveryReminderSchedule), EntityId = saved.Id
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return View(saved);
    }

    internal static async Task<IDbContextTransaction> LockAsync(AppDbContext db, CancellationToken ct)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Serialize Settings writes with reminder enqueue across API and worker replicas.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "WhatsAppDispatchUsage" ("Period", "Attempts", "ReservedCostSen")
                VALUES ({LockPeriod}, 0, 0) ON CONFLICT ("Period") DO NOTHING;
                """, ct);
            await db.WhatsAppDispatchUsage.Where(row => row.Period == LockPeriod)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Attempts, row => row.Attempts), ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private static DebtRecoveryReminderScheduleView View(DebtRecoveryReminderSchedule schedule) =>
        new(schedule.DayOfMonth, schedule.LocalMinuteOfDay,
            schedule.EffectiveMonth == default ? null : schedule.EffectiveMonth.ToString("yyyy-MM", CultureInfo.InvariantCulture));
}
