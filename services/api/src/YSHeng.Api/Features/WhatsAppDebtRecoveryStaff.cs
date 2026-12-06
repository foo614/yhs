using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Features;

internal static class WhatsAppDebtRecoveryStaff
{
    internal const string MessageKind = "DebtRecoveryMonthly";

    internal static bool AllowedRole(string role) => role is "BossAdmin" or "Loan";

    private static long DueAt(DebtRecoveryReminderSchedule schedule, DateOnly day) =>
        WhatsAppStaffNotifications.LocalDayDueAt(DebtRecoveryReminderScheduleStore.DueDate(schedule, day), schedule.LocalMinuteOfDay);

    internal static async Task EnqueueAsync(AppDbContext db, WhatsAppDispatchOptions options, WhatsAppAssistantOptions assistant,
        long now, CancellationToken ct)
    {
        if (!assistant.Ready || !options.StaffCaptureEnabled || !options.StaffSendingEnabled || !options.TransportConfigured ||
            options.TemplateFor("staff_notice_v1", "en_US") is null || options.PhoneNumberId != assistant.PhoneNumberId) return;

        var day = WhatsAppStaffNotifications.LocalDate(now);
        var schedule = await DebtRecoveryReminderScheduleStore.ForMonthAsync(db, day, ct);
        if (day != DebtRecoveryReminderScheduleStore.DueDate(schedule, day) || now < DueAt(schedule, day)) return;

        await using var transaction = await DebtRecoveryReminderScheduleStore.LockAsync(db, ct);
        schedule = await DebtRecoveryReminderScheduleStore.ForMonthAsync(db, day, ct);
        var scheduledAt = DueAt(schedule, day);
        if (day != DebtRecoveryReminderScheduleStore.DueDate(schedule, day) || now < scheduledAt) return;
        var instant = DateTimeOffset.FromUnixTimeSeconds(now);
        var reminders = await DebtRecoveryReminderQuery.LoadAsync(db, day, instant, ct, schedule: schedule);
        if (reminders.Count == 0) return;

        var end = WhatsAppStaffNotifications.LocalDayDueAt(day.AddDays(1), 0);
        var month = day.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var staged = await db.WhatsAppOutbox.AsNoTracking().Where(row => row.Audience == "Staff" &&
            row.MessageKind == MessageKind && row.BusinessEventKey == month)
            .Select(row => new { row.IdempotencyKey, row.StaffBindingId }).ToDictionaryAsync(row => row.IdempotencyKey, ct);
        var bindingIds = await db.WhatsAppStaffBindings.AsNoTracking().Where(row =>
            row.VerifiedAt > 0 && row.RevokedAt == null && row.PhoneNumberId == options.PhoneNumberId)
            .Select(row => row.Id).ToListAsync(ct);
        foreach (var id in bindingIds)
        {
            var staff = await WhatsAppStaffBindings.ResolveAsync(db, assistant, id, now, ct);
            if (staff is null) continue;
            var role = staff.Value.Roles.Contains("BossAdmin") ? "BossAdmin" : staff.Value.Roles.FirstOrDefault(AllowedRole);
            if (role is null) continue;
            var binding = staff.Value.Binding;
            foreach (var reminder in reminders)
            {
                var caseId = reminder.DebtRecoveryId.ToString("D");
                var key = WhatsAppStaffBindings.Hash($"{MessageKind}:{month}:{caseId}:{binding.StaffUserId}");
                if (staged.TryGetValue(key, out var existing))
                {
                    if (existing.StaffBindingId != binding.Id)
                        await db.WhatsAppOutbox.Where(row => row.IdempotencyKey == key && row.Attempts == 0 &&
                            row.StaffUserId == binding.StaffUserId && row.ProviderMessageId == null &&
                            (row.State == "Queued" || row.State == "Suppressed")).ExecuteUpdateAsync(set => set
                                .SetProperty(row => row.StaffBindingId, binding.Id).SetProperty(row => row.Recipient, binding.Recipient)
                                .SetProperty(row => row.RequiredStaffRole, role).SetProperty(row => row.State, "Queued")
                                .SetProperty(row => row.SuppressedAt, (long?)null).SetProperty(row => row.FailureReason, (string?)null), ct);
                    continue;
                }
                var body = Body(reminder);
                var row = new WhatsAppOutbox
                {
                    Audience = "Staff", StaffBindingId = id, StaffUserId = binding.StaffUserId, Recipient = binding.Recipient,
                    EventKind = "staff.notification", MessageKind = MessageKind, RequiredStaffRole = role,
                    TemplateVersion = "staff_notice_v1", Language = "en_US", BusinessReference = caseId,
                    BusinessEventKey = month, BusinessEventVersion = 1, IdempotencyKey = key,
                    Body = body, TemplateReference = body, CreatedAt = now, ScheduledAt = scheduledAt, NextAttemptAt = now, ExpiresAt = end
                };
                db.WhatsAppOutbox.Add(row);
                db.AuditLogs.Add(new AuditLog { Actor = "whatsapp-dispatch", Action = "whatsapp.staff.queued", EntityName = nameof(WhatsAppOutbox), EntityId = row.Id });
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    internal static async Task<string?> RefreshAsync(AppDbContext db, WhatsAppOutbox row, long now, CancellationToken ct)
    {
        if (row.Audience != "Staff" || row.EventKind != "staff.notification" || row.TemplateVersion != "staff_notice_v1" ||
            !AllowedRole(row.RequiredStaffRole) || !Guid.TryParseExact(row.BusinessReference, "D", out var caseId) ||
            row.ScheduledAt > now || row.ExpiresAt <= now) return null;
        var day = WhatsAppStaffNotifications.LocalDate(now);
        if (row.BusinessEventKey != day.ToString("yyyy-MM", CultureInfo.InvariantCulture)) return null;
        var schedule = await DebtRecoveryReminderScheduleStore.ForMonthAsync(db, day, ct);
        if (day != DebtRecoveryReminderScheduleStore.DueDate(schedule, day) || row.ScheduledAt != DueAt(schedule, day)) return null;
        var items = await DebtRecoveryReminderQuery.LoadAsync(db, day, DateTimeOffset.FromUnixTimeSeconds(now), ct, caseId, schedule);
        return items.SingleOrDefault() is { } reminder ? Body(reminder) : null;
    }

    private static string Body(DebtRecoveryMonthlyReminder reminder)
    {
        var plate = string.Concat(reminder.VehiclePlate.Where(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-').Take(24)).Trim();
        var paid = reminder.MonthlyRepaidAmount is { } amount ? amount.ToString("'RM'#,##0.00", CultureInfo.InvariantCulture) : "Unavailable";
        return FormattableString.Invariant($"Repayment follow-up for {(plate.Length == 0 ? "vehicle" : plate)} ({reminder.DueDate:MMM yyyy}). Paid this month: {paid}. Remaining balance: RM{reminder.OutstandingAmount:N2}.");
    }
}
