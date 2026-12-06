using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class FinanceLegacyPersistenceTests
{
    // Exercise the real EF read projection: lost/duplicated partial balances or date proxies
    // would make the Dashboard drill-down disagree with its existing financial headline.
    [Fact]
    public async Task Collection_ageing_read_reconciles_with_headline_without_inventing_due_dates()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var commands = new RecordingCommandInterceptor();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).AddInterceptors(commands).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var today = new DateOnly(2026, 10, 25);
        var sharedVehicle = Guid.NewGuid();
        PaymentRecord[] payments = [
            new() { VehicleId = sharedVehicle, FinanceWorkflowVersion = 2, NettPrice = 100.25m, BankFollowUpDate = today.AddDays(-40) },
            new() { VehicleId = sharedVehicle, NettPrice = 50.50m, Status = PaymentStatus.Pending, CreatedAt = DateTime.UtcNow.AddYears(-1) },
            new() { NettPrice = 80m, Status = PaymentStatus.Reconciled },
            new() { FinanceWorkflowVersion = 2, NettPrice = 20m },
            new() { NettPrice = 0m }
        ];
        CollectionTransaction[] collections = [
            new() { PaymentRecordId = payments[0].Id, IdempotencyKey = Guid.NewGuid(), Amount = 30.10m, Status = CollectionStatus.Reconciled },
            new() { PaymentRecordId = payments[0].Id, IdempotencyKey = Guid.NewGuid(), Amount = 15m, Status = CollectionStatus.Pending },
            new() { PaymentRecordId = payments[0].Id, IdempotencyKey = Guid.NewGuid(), Amount = 12m, Status = CollectionStatus.Reversed },
            new() { PaymentRecordId = payments[3].Id, IdempotencyKey = Guid.NewGuid(), Amount = 25m, Status = CollectionStatus.Reconciled }
        ];
        DebtRecoveryCase[] debts = [
            new() { VehicleId = sharedVehicle, BalanceAmount = 10.20m, FollowUpDate = today.AddDays(-60) },
            new() { BalanceAmount = 11m, Status = DebtRecoveryStatus.FollowedUp, FollowUpDate = today.AddDays(1) },
            new() { BalanceAmount = 90m, Status = DebtRecoveryStatus.Closed },
            new() { VehicleId = sharedVehicle, PaymentRecordId = payments[0].Id, BalanceAmount = 70.15m }
        ];
        db.PaymentRecords.AddRange(payments);
        db.CollectionTransactions.AddRange(collections);
        db.DebtRecoveryCases.AddRange(debts);
        await db.SaveChangesAsync();
        commands.Clear();

        var records = await CollectionAgeingQueries.ReadAsync(db, CancellationToken.None);
        var ageing = CollectionAgeingRules.Summarize(records, today);
        var headline = DashboardMetrics.Create([], [], [], payments, [], [], [], [], [], [], debts, [], today, collections: collections);
        Assert.Equal(141.85m, ageing.TotalAmount);
        Assert.Equal(headline.OutstandingCollection, ageing.TotalAmount);
        Assert.Equal(ageing.TotalAmount, ageing.Buckets.Sum(bucket => bucket.Amount));
        Assert.Equal(4, ageing.TotalCount);
        Assert.Equal(4, records.Select(record => (record.SourceType, record.SourceId)).Distinct().Count());
        Assert.All(records, record => Assert.Null(record.DueDate));
        Assert.Equal(3, commands.CommandTexts.Count);
        Assert.All(commands.CommandTexts, command => Assert.StartsWith("SELECT", command));
        Assert.DoesNotContain(commands.CommandTexts, command => command.Contains("Content", StringComparison.Ordinal));
        Assert.Equal(4, ageing.Buckets.Single(bucket => bucket.Key == "UnknownDueDate").Count);
        Assert.All(ageing.Buckets.Where(bucket => bucket.Key != "UnknownDueDate"), bucket => Assert.Equal(0m, bucket.Amount));
        Assert.Equal("Asia/Singapore", ageing.TimeZone);
        Assert.Equal(today, ageing.AsOfDate);
        Assert.DoesNotContain(records, record => record.SourceId == payments[2].Id || record.SourceId == payments[3].Id ||
            record.SourceId == debts[2].Id || record.SourceId == debts[3].Id);
    }

    // A schedule edit must preserve the cycle already queued for delivery and the Dashboard history it represents.
    [Fact]
    public async Task Monthly_debt_schedule_clamps_short_months_and_defers_changes_after_staff_queueing()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var february = new DateOnly(2027, 2, 1);
        var ct = CancellationToken.None;
        var editAt = new DateTimeOffset(2027, 2, 1, 2, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DebtRecoveryReminderScheduleView(25, 540, null), await DebtRecoveryReminderScheduleStore.ReadAsync(db, ct));
        Assert.Null(await DebtRecoveryReminderScheduleStore.UpdateAsync(db, new(31, null), "Synthetic Admin", editAt, ct));

        // Even the same local day must start next month once the selected minute has elapsed.
        var elapsed = await DebtRecoveryReminderScheduleStore.UpdateAsync(db, new(1, 0), "Synthetic Admin", editAt, ct);
        Assert.Equal(new DebtRecoveryReminderScheduleView(1, 0, "2027-03"), elapsed);
        var configured = await DebtRecoveryReminderScheduleStore.UpdateAsync(db, new(31, 650), "Synthetic Admin", editAt, ct);
        Assert.Equal(new DebtRecoveryReminderScheduleView(31, 650, "2027-02"), configured);
        var march = await DebtRecoveryReminderScheduleStore.ForMonthAsync(db, february.AddMonths(1), ct);
        Assert.Equal(31, march.DayOfMonth);

        var due = new DateOnly(2027, 2, 28);
        var dueAt = DateTimeOffset.FromUnixTimeSeconds(WhatsAppStaffNotifications.LocalDayDueAt(due, 650));
        Assert.Equal(new DateTimeOffset(2027, 2, 28, 2, 50, 0, TimeSpan.Zero), dueAt);
        var car = new Vehicle { PlateNumber = "TEST123" };
        var debt = new DebtRecoveryCase { VehicleId = car.Id, BalanceAmount = 100m };
        db.AddRange(car, debt);
        await db.SaveChangesAsync(ct);

        Assert.Empty(await DebtRecoveryReminderQuery.LoadAsync(db, february, dueAt.AddDays(-1), ct));
        var reminder = Assert.Single(await DebtRecoveryReminderQuery.LoadAsync(db, february, dueAt, ct));
        Assert.Equal(debt.Id, reminder.DebtRecoveryId);
        Assert.Equal(due, reminder.DueDate);
        db.WhatsAppOutbox.Add(new WhatsAppOutbox
        {
            Audience = "Staff", MessageKind = WhatsAppDebtRecoveryStaff.MessageKind, ScheduledAt = dueAt.ToUnixTimeSeconds()
        });
        await db.SaveChangesAsync(ct);

        var deferred = await DebtRecoveryReminderScheduleStore.UpdateAsync(db, new(28, 720), "Synthetic Admin", dueAt, ct);
        Assert.Equal(new DebtRecoveryReminderScheduleView(28, 720, "2027-03"), deferred);
        await using var reload = new AppDbContext(options);
        Assert.Equal(deferred, await DebtRecoveryReminderScheduleStore.ReadAsync(reload, ct));
        var original = await DebtRecoveryReminderScheduleStore.ForMonthAsync(reload, february, ct);
        Assert.Equal(650, original.LocalMinuteOfDay);
        Assert.Equal(due, DebtRecoveryReminderScheduleStore.DueDate(original, february));
        var changed = await DebtRecoveryReminderScheduleStore.ForMonthAsync(reload, february.AddMonths(1), ct);
        Assert.Equal(28, changed.DayOfMonth);
        Assert.Equal(720, changed.LocalMinuteOfDay);
    }

    [Fact]
    public async Task Debt_reminder_reads_only_case_linked_posted_money_through_Malaysia_day_25()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var month = new DateOnly(2026, 10, 1);
        var dueDate = new DateOnly(2026, 10, 25);
        var justBeforeDay25 = new DateTimeOffset(2026, 10, 24, 15, 59, 59, TimeSpan.Zero);
        var onDay25 = justBeforeDay25.AddSeconds(2);
        var nextLocalDay = new DateTimeOffset(2026, 10, 25, 16, 0, 0, TimeSpan.Zero);
        var customer = new Customer();
        var car = new Vehicle { PlateNumber = "TEST001", CustomerId = customer.Id };
        var otherCar = new Vehicle { PlateNumber = "TEST002", CustomerId = customer.Id };
        var invoiceCreatedAt = new DateTime(2026, 9, 30, 14, 0, 0, DateTimeKind.Utc);
        var receivable = new PaymentRecord { VehicleId = car.Id, CustomerId = customer.Id, FinanceWorkflowVersion = 2, NettPrice = 1_000m };
        var otherReceivable = receivable with { Id = Guid.NewGuid(), VehicleId = otherCar.Id, NettPrice = 200m };
        var linked = new DebtRecoveryCase { VehicleId = car.Id, CustomerId = customer.Id, PaymentRecordId = receivable.Id, BalanceAmount = 500m };
        var unlinked = linked with { Id = Guid.NewGuid(), PaymentRecordId = null, BalanceAmount = 120m };
        var closed = unlinked with { Id = Guid.NewGuid(), Status = DebtRecoveryStatus.Closed };
        var invalid = unlinked with { Id = Guid.NewGuid(), Status = (DebtRecoveryStatus)99 };
        var paid = linked with { Id = Guid.NewGuid(), VehicleId = otherCar.Id, PaymentRecordId = otherReceivable.Id };
        var invoice = new FinanceInvoice
        {
            InvoiceNumber = "SI-DEBT-TEST-1", VehicleId = car.Id, CustomerId = customer.Id,
            PaymentRecordId = receivable.Id, Amount = receivable.NettPrice, CreatedAt = invoiceCreatedAt
        };

        db.Customers.Add(customer);
        db.Vehicles.AddRange(car, otherCar);
        // The issued invoice identifies the sale even after the inventory buyer changes.
        var laterBuyer = new Customer { Name = "Later inventory buyer" };
        db.Customers.Add(laterBuyer);
        db.Entry(car).Property(vehicle => vehicle.CustomerId).CurrentValue = laterBuyer.Id;
        db.PaymentRecords.AddRange(receivable, otherReceivable);
        db.FinanceInvoices.AddRange(invoice, invoice with
        {
            Id = Guid.NewGuid(), InvoiceNumber = "SI-DEBT-TEST-2", VehicleId = otherCar.Id,
            PaymentRecordId = otherReceivable.Id, Amount = otherReceivable.NettPrice
        });
        db.DebtRecoveryCases.AddRange(linked, unlinked, closed, invalid, paid);
        var actual = new CollectionTransaction
        {
            PaymentRecordId = receivable.Id, Amount = 100m, Status = CollectionStatus.Reconciled,
            ReceivedDate = new DateOnly(2026, 9, 30),
            ReconciledAt = BusinessClock.SingaporeDayStartUtc(month)
        };
        var receiptVoided = actual with { Id = Guid.NewGuid(), IdempotencyKey = Guid.NewGuid(), Amount = 300m, OfficialReceiptVoided = true };
        db.CollectionTransactions.AddRange(
            actual,
            actual with { Id = Guid.NewGuid(), IdempotencyKey = Guid.NewGuid(), Amount = 150m, Status = CollectionStatus.Pending },
            actual with { Id = Guid.NewGuid(), IdempotencyKey = Guid.NewGuid(), Amount = 200m, Status = CollectionStatus.Reversed, OfficialReceiptVoided = true },
            receiptVoided,
            actual with { Id = Guid.NewGuid(), IdempotencyKey = Guid.NewGuid(), Amount = 25m, ReconciledAt = nextLocalDay.UtcDateTime },
            actual with { Id = Guid.NewGuid(), IdempotencyKey = Guid.NewGuid(), PaymentRecordId = otherReceivable.Id, Amount = 200m, ReconciledAt = actual.ReconciledAt!.Value.AddTicks(-10) });
        await db.SaveChangesAsync();

        Assert.Equal("NotYetAvailable", DebtRecoveryReminderQuery.Availability(dueDate, justBeforeDay25));
        Assert.Empty(await DebtRecoveryReminderQuery.LoadAsync(db, month, justBeforeDay25));
        Assert.Equal("Unavailable", DebtRecoveryReminderQuery.Availability(dueDate, nextLocalDay.AddDays(7)));
        var reminders = await DebtRecoveryReminderQuery.LoadAsync(db, month, onDay25);
        Assert.Equal(2, reminders.Count);
        var reminder = Assert.Single(reminders, item => item.DebtRecoveryId == linked.Id);
        Assert.Equal(400m, reminder.MonthlyRepaidAmount);
        Assert.Equal(FinanceV2Rules.Balance(receivable, [actual, receiptVoided]), reminder.OutstandingAmount);
        Assert.Equal(new DateOnly(2026, 10, 25), reminder.DueDate);
        var manual = Assert.Single(reminders, item => item.DebtRecoveryId == unlinked.Id);
        Assert.Null(manual.MonthlyRepaidAmount);
        Assert.Equal(120m, manual.OutstandingAmount);
        Assert.Equal(reminder, Assert.Single(await DebtRecoveryReminderQuery.LoadAsync(db, month, onDay25, caseId: linked.Id)));
        Assert.Equal("Unavailable", DebtRecoveryReminderQuery.Availability(dueDate, nextLocalDay));
        Assert.Empty(await DebtRecoveryReminderQuery.LoadAsync(db, month, nextLocalDay, caseId: linked.Id));

        var savedCases = await DebtRecoveryReminderQuery.LoadCasesAsync(db, CancellationToken.None, asOf: nextLocalDay);
        Assert.Equal(575m, savedCases.Single(item => item.Id == linked.Id).BalanceAmount);
        Assert.Equal(0m, savedCases.Single(item => item.Id == paid.Id).BalanceAmount);
        var duplicateLink = await DebtRecoveryReminderQuery.ValidateLinkAsync(db, unlinked with { PaymentRecordId = receivable.Id }, CancellationToken.None);
        Assert.Equal("debt_receivable_already_linked", duplicateLink?.Code);
        var mismatchedLink = await DebtRecoveryReminderQuery.ValidateLinkAsync(db, unlinked with { PaymentRecordId = otherReceivable.Id }, CancellationToken.None);
        Assert.Equal("debt_receivable_mismatch", mismatchedLink?.Code);
        Assert.Null(await DebtRecoveryReminderQuery.ValidateLinkAsync(db, linked, CancellationToken.None));
        Assert.Contains(FinanceRules.ValidateDebtRecovery(invalid, [car], [customer]).Errors,
            error => error.Code == "invalid_debt_status");
    }

    [Fact]
    public void Create_and_legacy_update_persist_all_retained_autocount_columns()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var commands = new RecordingCommandInterceptor();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(commands)
            .Options;

        using (var setup = new AppDbContext(options))
        {
            setup.Database.EnsureCreated();
        }

        var vehicle = new Vehicle { Id = Guid.NewGuid(), SellingPrice = 150_000m, BossConfirmed = true };
        var request = new FinanceSaleRequest(vehicle.Id, 150_000m, 0, 0, 0, null, null, "sales-1");
        var created = FinanceV2Rules.CreatePayment(request, vehicle, Guid.NewGuid(), "finance-1", DateTime.UtcNow);

        commands.Clear();
        using (var insertDb = new AppDbContext(options))
        {
            insertDb.PaymentRecords.Add(created);
            insertDb.SaveChanges();
        }

        Assert.Contains(commands.CommandTexts, command => IsPaymentWrite(command, "INSERT") && HasLegacyColumns(command));
        using (var readDb = new AppDbContext(options))
        {
            var stored = readDb.PaymentRecords.AsNoTracking().Single(payment => payment.Id == created.Id);
            Assert.False(stored.InvoiceGenerated);
            Assert.False(stored.AutoCountKeyed);
            Assert.Equal(0, stored.ExternalSyncStatus);
        }

        PaymentRecord existing;
        using (var seedLegacyDb = new AppDbContext(options))
        {
            var tracked = seedLegacyDb.PaymentRecords.Single(payment => payment.Id == created.Id);
            existing = tracked with
            {
                InvoiceGenerated = true,
                AutoCountKeyed = true,
                ExternalSyncStatus = 2
            };
            seedLegacyDb.Entry(tracked).CurrentValues.SetValues(existing);
            seedLegacyDb.SaveChanges();
        }

        var preserved = FinanceV2Rules.PreserveServerOwnedFields(existing, existing with
        {
            InvoiceGenerated = false,
            AutoCountKeyed = false,
            ExternalSyncStatus = 0
        });

        commands.Clear();
        using (var updateDb = new AppDbContext(options))
        {
            updateDb.PaymentRecords.Update(preserved);
            updateDb.SaveChanges();
        }

        Assert.Contains(commands.CommandTexts, command => IsPaymentWrite(command, "UPDATE") && HasLegacyColumns(command));
        using var verifyDb = new AppDbContext(options);
        var updated = verifyDb.PaymentRecords.AsNoTracking().Single(payment => payment.Id == created.Id);
        Assert.True(updated.InvoiceGenerated);
        Assert.True(updated.AutoCountKeyed);
        Assert.Equal(2, updated.ExternalSyncStatus);
    }

    private static bool IsPaymentWrite(string command, string operation) =>
        command.Contains(operation, StringComparison.OrdinalIgnoreCase)
        && command.Contains("PaymentRecords", StringComparison.OrdinalIgnoreCase);

    private static bool HasLegacyColumns(string command) =>
        command.Contains("InvoiceGenerated", StringComparison.Ordinal)
        && command.Contains("AutoCountKeyed", StringComparison.Ordinal)
        && command.Contains("ExternalSyncStatus", StringComparison.Ordinal);

    private sealed class RecordingCommandInterceptor : DbCommandInterceptor
    {
        public List<string> CommandTexts { get; } = [];

        public void Clear() => CommandTexts.Clear();

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            CommandTexts.Add(command.CommandText);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            CommandTexts.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            CommandTexts.Add(command.CommandText);
            return result;
        }
    }
}
