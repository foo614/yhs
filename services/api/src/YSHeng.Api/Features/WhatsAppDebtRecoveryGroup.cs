using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

public sealed class WhatsAppDebtRecoveryGroupOptions
{
    public bool Enabled { get; init; }
    public string Id { get; init; } = "";
    public WhatsAppApprovedTemplate Template { get; init; } = new();

    internal bool Configured => Enabled && IsGroupId(Id) &&
        Template.Key == WhatsAppDebtRecoveryGroup.TemplateKey && Template.Valid;

    // Meta treats group IDs as opaque strings. Reject pasted phone numbers, native app IDs and invite links.
    private static bool IsGroupId(string value) =>
        value.Length is > 0 and <= 256 && !value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) &&
        !value.Contains("://", StringComparison.Ordinal) && !value.EndsWith("@g.us", StringComparison.OrdinalIgnoreCase) &&
        !Regex.IsMatch(value, @"\A[+]?[1-9][0-9]{7,14}\z");
}

public static class WhatsAppDebtRecoveryGroup
{
    public const string Audience = "StaffGroup";
    public const string EventKind = "debt-recovery.monthly-reminder";
    public const string TemplateKey = "staff_debt_recovery_monthly_v1";
    public const string BodyText = "Internal repayment follow-up for vehicle {{1}} ({{2}}). Paid this month: {{3}}. Remaining balance: {{4}}. Review the case in YS Heng Hub.";

    private const string Language = "en_US";
    private const int LocalReminderMinute = 9 * 60;

    internal static bool ValidManifest(WhatsAppApprovedTemplate template) =>
        template.Key == TemplateKey && template.Name == TemplateKey && template.Language == Language &&
        template.BodyText == BodyText && template.HeaderFormat.Length == 0 && template.PortalUrl.Length == 0;

    internal static bool Supports(WhatsAppOutbox item) =>
        item.Audience == Audience && item.EventKind == EventKind && item.TemplateVersion == TemplateKey &&
        item.Language == Language && Guid.TryParseExact(item.BusinessReference, "D", out _);

    internal static bool Matches(WhatsAppDebtRecoveryGroupOptions options, WhatsAppOutbox item) =>
        Supports(item) && item.Recipient == options.Id;

    internal static async Task EnqueueAsync(AppDbContext db, WhatsAppDispatchOptions options, long now, CancellationToken ct = default)
    {
        var instant = DateTimeOffset.FromUnixTimeSeconds(now);
        var day = BusinessClock.SingaporeDate(instant);
        if (!options.DebtRecoveryGroupConfigured || day.Day != 25) return;

        var scheduledAt = WhatsAppStaffNotifications.LocalDayDueAt(day, LocalReminderMinute);
        if (now < scheduledAt) return;
        var expiresAt = WhatsAppStaffNotifications.LocalDayDueAt(day.AddDays(1), 0);
        var existing = (await db.WhatsAppOutbox.AsNoTracking().Where(row => row.Audience == Audience && row.ScheduledAt == scheduledAt)
            .Select(row => row.BusinessReference).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        foreach (var reminder in await DebtRecoveryReminderQuery.LoadAsync(db, day, instant, ct))
        {
            var caseId = reminder.DebtRecoveryId.ToString("D");
            if (existing.Contains(caseId)) continue;

            // Keyed by case and local month alone, even if the configured group changes.
            var key = WhatsAppStaffBindings.Hash($"{EventKind}:{day.ToString("yyyy-MM", CultureInfo.InvariantCulture)}:{caseId}");
            var row = new WhatsAppOutbox
            {
                Audience = Audience, Recipient = options.DebtRecoveryGroup.Id, EventKind = EventKind,
                BusinessReference = caseId, IdempotencyKey = key, TemplateVersion = TemplateKey,
                TemplateReference = TemplateKey, Language = Language, CreatedAt = now,
                ScheduledAt = scheduledAt, NextAttemptAt = now, ExpiresAt = expiresAt
            };
            db.WhatsAppOutbox.Add(row);
            db.AuditLogs.Add(new AuditLog { Actor = "whatsapp-dispatch", Action = "whatsapp.staff_group.queued",
                EntityName = nameof(WhatsAppOutbox), EntityId = row.Id });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                if (!await db.WhatsAppOutbox.AnyAsync(item => item.IdempotencyKey == key, ct)) throw;
            }
        }
    }

    internal static async Task<WhatsAppOutbox?> RefreshAsync(AppDbContext db, WhatsAppDispatchOptions options,
        WhatsAppOutbox item, long now, CancellationToken ct)
    {
        var instant = DateTimeOffset.FromUnixTimeSeconds(now);
        var day = BusinessClock.SingaporeDate(instant);
        if (!options.DebtRecoveryGroupReady || !Matches(options.DebtRecoveryGroup, item) ||
            day.Day != 25 || item.ExpiresAt <= now || item.ScheduledAt > now ||
            item.ScheduledAt != WhatsAppStaffNotifications.LocalDayDueAt(day, LocalReminderMinute))
            return null;

        var reminders = await DebtRecoveryReminderQuery.LoadAsync(db, day, instant, ct, caseId: Guid.Parse(item.BusinessReference));
        var reminder = reminders.SingleOrDefault();
        if (reminder is null) return null;

        var plate = new string((reminder.VehiclePlate ?? "").Where(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-').Take(24).ToArray()).Trim();
        var month = day.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        var paid = reminder.MonthlyRepaidAmount is { } amount ? Money(amount) : "Unavailable";
        var parameters = new[] { plate.Length > 0 ? plate : "Unavailable", month, paid, Money(reminder.OutstandingAmount) };
        return item with { Body = JsonSerializer.Serialize(parameters) };
    }

    internal static string[]? Parameters(WhatsAppOutbox item)
    {
        try
        {
            var values = JsonSerializer.Deserialize<string[]>(item.Body);
            return values is { Length: 4 } && values.All(value => !string.IsNullOrWhiteSpace(value) &&
                value.Length <= 40 && !value.Any(char.IsControl)) ? values : null;
        }
        catch (JsonException) { return null; }
    }

    private static string Money(decimal amount) => "RM" + amount.ToString("N2", CultureInfo.InvariantCulture);
}
