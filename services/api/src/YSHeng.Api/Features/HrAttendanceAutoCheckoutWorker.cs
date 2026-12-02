using Microsoft.EntityFrameworkCore;
using Npgsql;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

/// <summary>
/// Closes open attendance sessions at 23:59 Malaysia time. The calculation is
/// deliberately date-based so a service restart can catch up sessions from
/// previous days without inventing a new check-out time.
/// </summary>
public static class HrAttendanceAutoCheckoutPolicy
{
    private static readonly TimeZoneInfo MalaysiaTimeZone = FindMalaysiaTimeZone();
    private static readonly TimeOnly AutoCheckoutTime = new(23, 59);

    public static DateTime? GetCheckoutAtUtc(DateOnly attendanceDate, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("The current time must be UTC.", nameof(nowUtc));

        var localNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, MalaysiaTimeZone);
        if (attendanceDate > DateOnly.FromDateTime(localNow)) return null;
        if (attendanceDate == DateOnly.FromDateTime(localNow) && TimeOnly.FromDateTime(localNow) < AutoCheckoutTime) return null;

        return LocalDayEndUtc(attendanceDate);
    }

    public static DateTime LocalDayEndUtc(DateOnly attendanceDate)
    {
        var localCheckout = attendanceDate.ToDateTime(AutoCheckoutTime, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(localCheckout, MalaysiaTimeZone);
    }

    public static bool ShouldAutoCheckout(HrAttendanceRecord record, DateTime nowUtc)
    {
        if (record.CheckInAt is null || record.CheckOutAt is not null) return false;
        var checkoutAt = GetCheckoutAtUtc(record.AttendanceDate, nowUtc);
        return checkoutAt is not null && record.CheckInAt <= nowUtc;
    }

    public static DateTime AutoCheckoutAtUtc(HrAttendanceRecord record, DateTime nowUtc) =>
        MaxCheckOutAt(record, GetCheckoutAtUtc(record.AttendanceDate, nowUtc)
            ?? throw new InvalidOperationException("The attendance record is not due for auto check-out."));

    private static DateTime MaxCheckOutAt(HrAttendanceRecord record, DateTime checkoutAt) =>
        checkoutAt < record.CheckInAt ? record.CheckInAt.Value : checkoutAt;

    public static HrAttendanceRecord Apply(HrAttendanceRecord record, DateTime checkoutAtUtc) => record with
    {
        CheckOutAt = checkoutAtUtc,
        // Keep the original check-in verification source. The note and audit
        // event identify this system-generated check-out without rewriting it.
        Notes = AppendNote(record.Notes, "System auto-checkout at 23:59 Malaysia time")
    };

    private static TimeZoneInfo FindMalaysiaTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kuala_Lumpur"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Singapore Standard Time"); }
    }

    private static string AppendNote(string? existing, string note) =>
        string.IsNullOrWhiteSpace(existing) ? note : $"{existing.Trim()} | {note}";
}

public sealed class HrAttendanceAutoCheckoutWorker(IServiceScopeFactory scopeFactory, ILogger<HrAttendanceAutoCheckoutWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunOnce(stoppingToken);
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken)) await RunOnce(stoppingToken);
    }

    private async Task RunOnce(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (db.Database.IsNpgsql()) await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1772026)", cancellationToken);
            var openSessions = await db.HrAttendanceRecords
                .Where(record => record.CheckInAt != null && record.CheckOutAt == null)
                .ToListAsync(cancellationToken);
            var closedCount = 0;
            foreach (var record in openSessions)
            {
                if (!HrAttendanceAutoCheckoutPolicy.ShouldAutoCheckout(record, now)) continue;
                if (await HrWorkflowStore.HasLockedPayroll(db, record.StaffUserId, record.AttendanceDate))
                {
                    logger.LogWarning("Skipping automatic attendance check-out for {AttendanceId} because payroll is locked.", record.Id);
                    continue;
                }

                var checkoutAt = HrAttendanceAutoCheckoutPolicy.AutoCheckoutAtUtc(record, now);
                var updated = HrAttendanceAutoCheckoutPolicy.Apply(record, checkoutAt);
                db.Entry(record).CurrentValues.SetValues(updated);
                ApiAudit.Add(db, "system", "hr.attendance.autoCheckedOut", nameof(HrAttendanceRecord), record.Id);
                closedCount++;
            }

            if (closedCount > 0) await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            logger.LogWarning("Automatic attendance check-out is waiting for the database schema to be created.");
        }
        catch (PostgresException exception)
        {
            logger.LogWarning(exception, "Automatic attendance check-out will retry after a database error.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Automatic attendance check-out failed; the next scheduled scan will retry.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }
}
