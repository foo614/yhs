using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;
using System.Security.Claims;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using UglyToad.PdfPig.Writer;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;
using Xunit;

namespace YSHeng.Api.Tests;

public sealed class BusinessRulesTests
{
    [Theory]
    [InlineData(8, 21)]
    [InlineData(12, 24)]
    public void HrRoster_FillsCoverageAndDistributesWeeklyTargets(int staffCount, int perWeek)
    {
        var monday = new DateOnly(2026, 11, 23);
        var staff = Enumerable.Range(1, staffCount).Select(item => $"broker-{item:D2}").ToArray();
        var result = HrRosterRules.Generate(monday, monday.AddDays(13), staff,
            new HashSet<(string, DateOnly)>(), (_, _) => true);

        Assert.Empty(result.UncoveredDates);
        Assert.Equal(perWeek * 2, result.Generated.Count);
        Assert.All(result.Generated.GroupBy(item => item.Date), day => Assert.True(day.Count() >= 3));
        Assert.All(result.Generated.GroupBy(item => (item.StaffId, Week: HrRosterRules.WeekStart(item.Date))),
            week => Assert.InRange(week.Count(), 2, 3));
        Assert.All(staff, id => Assert.InRange(result.Generated.Count(item => item.StaffId == id),
            perWeek == 21 ? 5 : 4, perWeek == 21 ? 6 : 4));
        Assert.Equal(result.Generated.Count, result.Generated.Distinct().Count());
    }

    [Fact]
    public void HrRoster_PartialWeeksFillDailyGapsWithoutToppingUpEveryBroker()
    {
        var saturday = new DateOnly(2026, 12, 12);
        var end = new DateOnly(2027, 1, 2);
        var staff = Enumerable.Range(1, 10).Select(i => $"broker-{i}").ToArray();
        var existing = new HashSet<(string, DateOnly)> { (staff[0], saturday.AddDays(-1)) };
        var result = HrRosterRules.Generate(saturday, end, staff, existing, (_, _) => true);

        Assert.Empty(result.UncoveredDates);
        for (var day = saturday; day <= end; day = day.AddDays(1))
            Assert.Equal(3, result.Generated.Count(shift => shift.Date == day));

        var weekend = result.Generated.Where(shift => shift.Date <= saturday.AddDays(1)).ToList();
        Assert.Equal(6, weekend.Select(shift => shift.StaffId).Distinct().Count());
        Assert.DoesNotContain(weekend, shift => shift.StaffId == staff[0]);

        existing.UnionWith(result.Generated);
        Assert.Empty(HrRosterRules.Generate(saturday, end, staff, existing, (_, _) => true).Generated);
    }

    [Fact]
    public void HrRoster_PreservesCurrentShiftsAndReportsUncoveredDates()
    {
        var monday = new DateOnly(2026, 11, 23);
        var result = HrRosterRules.Generate(monday, monday.AddDays(1), ["a", "b", "c"],
            new HashSet<(string, DateOnly)> { ("a", monday) },
            (id, date) => !(id == "a" && date == monday) && !(id == "c" && date == monday.AddDays(1)));

        Assert.DoesNotContain(("a", monday), result.Generated);
        Assert.DoesNotContain(("c", monday.AddDays(1)), result.Generated);
        Assert.Equal([monday.AddDays(1)], result.UncoveredDates);
    }

    [Fact]
    public void RepairReview_DoesNotCountLinkedReceiptAndRepairTwice()
    {
        var vehicle = new Vehicle { PlateNumber = "TEST123" };
        var repair = new RepairJob { VehicleId = vehicle.Id, Cost = 120m, ApprovalStatus = RepairApprovalStatus.Approved };
        var invoice = new SupplierInvoice { VehicleId = vehicle.Id, SupplierName = "Test supplier", InvoiceNumber = "R1", Amount = 120m, InvoiceDate = new DateOnly(2026, 11, 1) };
        var receipt = new RepairReceipt { RepairJobId = repair.Id, SupplierName = "Test supplier", InvoiceNumber = "R1", TotalAmount = 120m };
        var rows = RepairReviewRules.Build([repair], [invoice], [receipt], [vehicle]);
        var row = Assert.Single(rows);
        Assert.Equal(120m, rows.Sum(item => item.Amount));
        Assert.Equal(repair.Id, row.RepairId);
        Assert.Equal("Approved", row.Status);
        Assert.Equal(invoice.InvoiceDate, row.ReceiptDate);
        var second = invoice with { Id = Guid.NewGuid(), InvoiceNumber = "R2", Amount = 80m };
        var secondReceipt = receipt with { Id = Guid.NewGuid(), InvoiceNumber = "R2", TotalAmount = 80m };
        var split = RepairReviewRules.Build([repair with { Cost = 200m }], [invoice, second], [receipt, secondReceipt], [vehicle]);
        Assert.Equal(200m, split.Sum(item => item.Amount));
        Assert.All(split, item => Assert.False(item.NeedsReview));
    }

    [Fact]
    public void RepairReview_DoesNotAttachAnAmbiguousReceiptToAnApprovedRepair()
    {
        var vehicle = new Vehicle { PlateNumber = "TEST123" };
        var repairs = new[] { new RepairJob { VehicleId = vehicle.Id }, new RepairJob { VehicleId = vehicle.Id } };
        var invoice = new SupplierInvoice { VehicleId = vehicle.Id, SupplierName = "Test supplier", InvoiceNumber = "R1", Amount = 120m };
        var receipts = repairs.Select(repair => new RepairReceipt { RepairJobId = repair.Id, SupplierName = "Test supplier", InvoiceNumber = "R1" }).ToArray();
        var rows = RepairReviewRules.Build(repairs, [invoice], receipts, [vehicle]);
        var row = rows.Single(item => item.SupplierInvoiceId == invoice.Id);
        Assert.All(rows, item => Assert.True(item.NeedsReview));
        Assert.Null(row.RepairId);
        Assert.Equal("Submitted", row.Status);
    }

    [Fact]
    public void RepairReview_UnlinkedRepairNeedsReviewBeforeApproval()
    {
        var vehicle = new Vehicle { PlateNumber = "TEST123" };
        var repair = new RepairJob { VehicleId = vehicle.Id, Cost = 120m, ApprovalStatus = RepairApprovalStatus.Pending };

        var row = Assert.Single(RepairReviewRules.Build([repair], [], [], [vehicle]));

        Assert.Equal(repair.Id, row.RepairId);
        Assert.Null(row.SupplierInvoiceId);
        Assert.True(row.NeedsReview);
    }

    [Fact]
    public void RepairReview_MismatchedAmountOrDuplicateInvoiceCannotBePaidAsApproved()
    {
        var vehicle = new Vehicle { PlateNumber = "TEST123" };
        var repair = new RepairJob { VehicleId = vehicle.Id, Cost = 120m, ApprovalStatus = RepairApprovalStatus.Approved };
        var invoice = new SupplierInvoice { VehicleId = vehicle.Id, SupplierName = "Test supplier", InvoiceNumber = "R1", Amount = 150m };
        var receipt = new RepairReceipt { RepairJobId = repair.Id, SupplierName = "Test supplier", InvoiceNumber = "R1", TotalAmount = 120m };
        Assert.True(RepairReviewRules.Build([repair], [invoice], [receipt], [vehicle]).Single().NeedsReview);
        var duplicate = invoice with { Id = Guid.NewGuid(), Amount = 120m };
        var rows = RepairReviewRules.Build([repair], [invoice, duplicate], [receipt], [vehicle]);
        Assert.All(rows.Where(row => row.SupplierInvoiceId.HasValue), row => { Assert.True(row.NeedsReview); Assert.Null(row.RepairId); });
        Assert.True(RepairReviewRules.HasPaidReceipt(repair, [invoice with { PaidAt = new DateOnly(2026, 11, 17) }], [receipt]));
    }

    [Fact]
    public void Dashboard_updates_keep_personal_reminders_and_loan_documents_scoped()
    {
        var today = new DateOnly(2026, 11, 14);
        var mine = new Vehicle { PlateNumber = "OWN1", SalesAgentUserId = "broker-a", Status = VehicleStatus.Sold,
            CustomerId = Guid.NewGuid(), IntakeDate = today, PurchasePrice = 987654m, ModifiedPurchasePrice = 876543m };
        var other = mine with { Id = Guid.NewGuid(), PlateNumber = "OTHER2", SalesAgentUserId = "broker-b" };
        var approvedLoan = new LoanApplication { VehicleId = mine.Id, Status = LoanStatus.Approved, LouApproved = true,
            SubmittedAt = today.AddDays(-3), DecisionAt = today.ToDateTime(TimeOnly.MinValue) };
        var pendingLoan = approvedLoan with { Id = Guid.NewGuid(), Status = LoanStatus.Pending, LouApproved = false,
            SubmittedAt = today.AddDays(-2), DecisionAt = null };
        var otherLoan = approvedLoan with { Id = Guid.NewGuid(), VehicleId = other.Id };
        var document = new DashboardLoanDocument(Guid.NewGuid(), approvedLoan.Id, mine.Id);
        var tasks = new[] { new CalendarTask { AssignedToUserId = "broker-a", Title = "Mine" },
            new CalendarTask { AssignedToUserId = "broker-b", Title = "Private other task" } };
        var result = DashboardUpdates.Create("broker-a", "broker-a", ["Sales"], today,
            [mine, other], [], [approvedLoan, pendingLoan, otherLoan], [], [], [], tasks, [], [document]);
        Assert.Contains(result.Reminders, x => x.Kind == "MissingDealPrice" && x.VehicleId == mine.Id);
        Assert.Contains(result.Reminders, x => x.Id == $"loan:{pendingLoan.Id}" && x.DaysOpen == 2);
        Assert.DoesNotContain(result.Reminders, x => x.Id == $"loan:{approvedLoan.Id}");
        Assert.DoesNotContain(result.Reminders, x => x.VehicleId == other.Id || x.Title == "Private other task");
        Assert.All(result.News, x => Assert.Null(x.LouDocumentId));
        var json = JsonSerializer.Serialize(result);
        Assert.DoesNotContain("987654", json);
        Assert.DoesNotContain("876543", json);
        Assert.DoesNotContain(mine.CustomerId.Value.ToString(), json);
        var boss = DashboardUpdates.Create("boss", "boss", ["BossAdmin"], today,
            [mine, other], [], [approvedLoan, pendingLoan, otherLoan], [], [], [], tasks, [], [document]);
        Assert.Contains(boss.News, x => x.Id == $"approved:{approvedLoan.Id}" && x.LouDocumentId == document.Id);
    }

    [Fact]
    public void Dashboard_updates_remove_finished_work_and_respect_durable_broker_assignment()
    {
        var today = new DateOnly(2026, 11, 14);
        var vehicle = new Vehicle { SalesAgentUserId = "new-broker", IntakeDate = today,
            Status = VehicleStatus.Sold, CustomerId = Guid.NewGuid() };
        var lead = new Lead { VehicleId = vehicle.Id, TakenByUserId = "old-broker", Status = LeadStatus.Contacted };
        var result = DashboardUpdates.Create("old-broker", "old-broker", ["Sales"], today,
            [vehicle], [lead], [new LoanApplication { VehicleId = vehicle.Id, Status = LoanStatus.Done }],
            [new DeliverySchedule { VehicleId = vehicle.Id, PicUserId = "old-broker", Status = DeliveryStatus.Cancelled }],
            [], [new BrokerDealPrice { VehicleId = vehicle.Id, Amount = 50000, BrokerUserId = "new-broker" }],
            [new CalendarTask { AssignedToUserId = "old-broker", Status = CalendarTaskStatus.Done }], [], []);
        Assert.Empty(result.Reminders);
        Assert.DoesNotContain(result.News, x => x.Kind == "Delivery");
        var legacy = vehicle with { SalesAgentUserId = null };
        var oldSale = lead with { Status = LeadStatus.Closed, ClosureOutcome = LeadClosureOutcome.Sold, TakenAt = DateTime.UtcNow.AddDays(-2) };
        var currentSale = oldSale with { Id = Guid.NewGuid(), TakenByUserId = "new-broker", TakenAt = DateTime.UtcNow };
        var oldBroker = DashboardUpdates.Create("old-broker", "old-broker", ["Sales"], today,
            [legacy], [oldSale, currentSale], [], [], [], [], [], [], []);
        Assert.Empty(oldBroker.Reminders);
    }

    [Fact]
    public void WhatsApp_hr_attendance_uses_mutually_exclusive_known_scheduled_categories()
    {
        var today = new DateOnly(2026, 10, 7);
        var scheduled = new[] { "checked", "leave", "trip", "partial", "partial-checked", "unclear", "missing", "inactive" }
            .Select(id => new HrWorkSchedule { StaffUserId = id, AttendanceDate = today }).ToArray();
        var facts = new WhatsAppAttendanceFacts(scheduled,
            [new HrAttendanceRecord { StaffUserId = "checked", AttendanceDate = today, CheckInAt = DateTime.UtcNow },
                new HrAttendanceRecord { StaffUserId = "unscheduled", AttendanceDate = today, CheckInAt = DateTime.UtcNow },
                new HrAttendanceRecord { StaffUserId = "partial-checked", AttendanceDate = today, CheckInAt = DateTime.UtcNow },
                new HrAttendanceRecord { StaffUserId = "inactive", AttendanceDate = today, CheckInAt = DateTime.UtcNow }],
            [new HrLeaveRequest { StaffUserId = "checked", Status = HrLeaveStatus.Approved,
                StartDate = today, EndDate = today, Days = 1 },
                new HrLeaveRequest { StaffUserId = "leave", Status = HrLeaveStatus.Approved,
                    StartDate = today, EndDate = today, Days = 1 },
                new HrLeaveRequest { StaffUserId = "partial", Status = HrLeaveStatus.Approved,
                    StartDate = today, EndDate = today, Days = 0.5m },
                new HrLeaveRequest { StaffUserId = "partial-checked", Status = HrLeaveStatus.Approved,
                    StartDate = today, EndDate = today, Days = 0.5m },
                new HrLeaveRequest { StaffUserId = "unclear", Status = HrLeaveStatus.Approved,
                    StartDate = today, EndDate = today.AddDays(1), Days = 1.5m }],
            [new HrBusinessTrip { StaffUserId = "checked", Status = HrBusinessTripStatus.Approved,
                StartDate = today, EndDate = today },
                new HrBusinessTrip { StaffUserId = "trip", Status = HrBusinessTripStatus.Approved,
                    StartDate = today, EndDate = today }],
            ["checked", "leave", "trip", "partial", "partial-checked", "unclear", "missing", "unscheduled"]);
        var result = WhatsAppHrNotifications.ProjectAttendance(facts, today, "en_US");
        Assert.Equal(7, result.Scheduled);
        Assert.Equal(2, result.CheckedIn);
        Assert.Equal(1, result.FullDayLeave);
        Assert.Equal(1, result.Outstation);
        Assert.Equal(2, result.PartialLeaveUnknown);
        Assert.Equal(2, result.ConfirmedFullDayLeave);
        Assert.Equal(2, result.ConfirmedPartialLeave);
        Assert.Equal(2, result.ApprovedOutstation);
        Assert.Equal(1, result.ScheduledWithoutCheckIn);
        Assert.Equal(1, result.UnscheduledCheckIns);
        Assert.Contains("Schedule coverage unverified", result.Body);
        Assert.Contains("not an absence decision", result.Body);
        Assert.DoesNotContain("inactive", result.Body);
        Assert.Contains("Liputan jadual tidak disahkan", WhatsAppHrNotifications.ProjectAttendance(facts, today, "ms").Body);
    }

    [Fact]
    public void WhatsApp_hr_leave_only_shows_other_pending_requests_without_private_details()
    {
        var today = new DateOnly(2026, 10, 7);
        var request = new HrLeaveRequest { StaffUserId = "worker", Status = HrLeaveStatus.Pending,
            StartDate = today.AddDays(1), EndDate = today.AddDays(2), Days = 2,
            Reason = "PRIVATE MEDICAL REASON", MedicalCertificateDocumentId = Guid.NewGuid() };
        var own = request with { Id = Guid.NewGuid(), StaffUserId = "approver" };
        var resolved = request with { Id = Guid.NewGuid(), Status = HrLeaveStatus.Approved };
        Assert.Null(WhatsAppHrNotifications.ProjectPendingLeave([request], "sales", "Sales", today, "en_US"));
        var result = WhatsAppHrNotifications.ProjectPendingLeave([request, own, resolved], "approver",
            "HrSalary", today, "en_US", new Dictionary<string, string> { ["worker"] = "Synthetic Worker" });
        Assert.NotNull(result);
        Assert.Equal(1, result.Count);
        Assert.Contains("Synthetic Worker", result.Body);
        Assert.DoesNotContain("PRIVATE", result.Body);
        Assert.DoesNotContain("MEDICAL", result.Body);
        Assert.DoesNotContain(request.MedicalCertificateDocumentId!.Value.ToString(), result.Body);
        Assert.Null(WhatsAppHrNotifications.ProjectPendingLeave([resolved, own], "approver", "BossAdmin", today, "en_US"));
    }

    [Fact]
    public async Task WhatsApp_hr_daily_staging_respects_local_times_roles_resolution_and_rebind_dedup()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var today = new DateOnly(2026, 10, 7);
        var nine = WhatsAppStaffNotifications.LocalDayDueAt(today, 540);
        var ten = WhatsAppStaffNotifications.LocalDayDueAt(today, 600);
        var options = new WhatsAppAssistantOptions { Enabled = true, WebhookEnabled = true,
            TestMode = false, PhoneNumberId = "123", BusinessAccountId = "456", GraphApiVersion = "v25.0",
            AppSecret = new string('s', 32), VerifyToken = new string('v', 32), AccessToken = "synthetic-token" };
        db.Roles.AddRange(new IdentityRole("BossAdmin") { Id = "boss-role", NormalizedName = "BOSSADMIN" },
            new IdentityRole("HrSalary") { Id = "hr-role", NormalizedName = "HRSALARY" },
            new IdentityRole("Sales") { Id = "sales-role", NormalizedName = "SALES" });
        foreach (var (id, role, phone) in new[] { ("boss", "boss-role", "60123456789"),
            ("hr", "hr-role", "60123456780"), ("worker", "sales-role", "60123456781") })
        {
            const string stamp = "synthetic-stamp";
            db.Users.Add(new AppUser { Id = id, UserName = id, DisplayName = id, SecurityStamp = stamp });
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = id, RoleId = role });
            db.WhatsAppStaffBindings.Add(new WhatsAppStaffBinding { StaffUserId = id, Recipient = phone,
                PhoneNumberId = "123", SecurityStampHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp))),
                Language = id == "hr" ? "ms" : "en_US", VerifiedAt = nine - 100 });
        }
        var leave = new HrLeaveRequest { StaffUserId = "worker", Status = HrLeaveStatus.Pending,
            StartDate = today.AddDays(1), EndDate = today.AddDays(1), Days = 1, Reason = "PRIVATE" };
        db.HrLeaveRequests.Add(leave);
        db.HrWorkSchedules.Add(new HrWorkSchedule { StaffUserId = "worker", AttendanceDate = today });
        db.WhatsAppStaffNotificationPolicies.AddRange(
            new WhatsAppStaffNotificationPolicy { Category = "LeaveApproval", Enabled = true, LocalMinuteOfDay = 540 },
            new WhatsAppStaffNotificationPolicy { Category = "AttendanceSummary", Enabled = true, LocalMinuteOfDay = 600 });
        await db.SaveChangesAsync();
        Assert.Equal(0, await WhatsAppHrNotifications.EnqueueCurrentDayAsync(db, options, nine - 1, "test"));
        Assert.Equal(2, await WhatsAppHrNotifications.EnqueueCurrentDayAsync(db, options, nine, "test"));
        var staged = await db.WhatsAppOutbox.AsNoTracking().ToListAsync();
        Assert.Equal(["BossAdmin", "HrSalary"], staged.Select(item => item.RequiredStaffRole).Order().ToArray());
        Assert.DoesNotContain(staged, item => item.StaffUserId == "worker" || item.Body.Contains("PRIVATE"));
        Assert.Equal(3, await WhatsAppHrNotifications.EnqueueCurrentDayAsync(db, options, ten, "test"));
        Assert.Equal(3, await db.WhatsAppOutbox.CountAsync());
        var attendance = await db.WhatsAppOutbox.SingleAsync(item => item.MessageKind == "AttendanceSummary");
        Assert.Equal("BossAdmin", attendance.RequiredStaffRole);
        Assert.Equal(ten, attendance.ScheduledAt);
        var first = await db.WhatsAppStaffBindings.SingleAsync(item => item.StaffUserId == "boss");
        db.Entry(first).CurrentValues.SetValues(first with { RevokedAt = ten + 1 });
        db.WhatsAppStaffBindings.Add(first with { Id = Guid.NewGuid(), RevokedAt = null, VerifiedAt = ten + 1 });
        await db.SaveChangesAsync();
        await WhatsAppHrNotifications.EnqueueCurrentDayAsync(db, options, ten + 2, "test");
        Assert.Equal(3, await db.WhatsAppOutbox.CountAsync());
        await db.HrLeaveRequests.Where(item => item.Id == leave.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.Status, HrLeaveStatus.Approved));
        var hrRow = staged.Single(item => item.RequiredStaffRole == "HrSalary");
        Assert.Null(await WhatsAppHrNotifications.RefreshForDispatchAsync(db, hrRow, ten + 3));
    }
    [Fact]
    public void WhatsApp_due_digest_includes_d_minus_three_and_overdue_but_never_sales_finance()
    {
        var today = new DateOnly(2026, 10, 7);
        var bossVehicle = new Vehicle { PlateNumber = "BOSS123", SalesAgentUserId = "other" };
        var salesVehicle = new Vehicle { PlateNumber = "SALE123", SalesAgentUserId = "sales" };
        var sources = new WhatsAppDueDigestSources(
            [
                new SettlementReminder { VehicleId = bossVehicle.Id, Deadline = today.AddDays(-1), Amount = 100,
                    Direction = SettlementDirection.PaySeller },
                new SettlementReminder { VehicleId = bossVehicle.Id, Deadline = today, Amount = 200,
                    Direction = SettlementDirection.CollectFromSeller },
                new SettlementReminder { VehicleId = bossVehicle.Id, Deadline = today.AddDays(4), Amount = 300,
                    Direction = SettlementDirection.PaySeller },
                new SettlementReminder { VehicleId = bossVehicle.Id, Deadline = today, Amount = 400,
                    Direction = SettlementDirection.InternalOffset },
                new SettlementReminder { VehicleId = bossVehicle.Id, Deadline = today, Amount = 500,
                    Direction = SettlementDirection.PaySeller, IsPaid = true }
            ],
            [new DailySpend { DueDate = today.AddDays(3), Amount = 50 },
                new DailySpend { DueDate = today, Amount = 75, IsPaid = true }],
            [new PaymentRecord { VehicleId = bossVehicle.Id, BankFollowUpDate = today.AddDays(1), Status = PaymentStatus.Pending },
                new PaymentRecord { VehicleId = bossVehicle.Id, BankFollowUpDate = today, Status = PaymentStatus.Reconciled }],
            [new DebtRecoveryCase { VehicleId = bossVehicle.Id, FollowUpDate = today.AddDays(2), BalanceAmount = 30 },
                new DebtRecoveryCase { VehicleId = bossVehicle.Id, FollowUpDate = today, BalanceAmount = 30,
                    Status = DebtRecoveryStatus.Closed }],
            [new DeliverySchedule { VehicleId = salesVehicle.Id, ScheduledDate = today.AddDays(3), Status = DeliveryStatus.Scheduled },
                new DeliverySchedule { VehicleId = bossVehicle.Id, ScheduledDate = today.AddDays(4), Status = DeliveryStatus.Scheduled },
                new DeliverySchedule { VehicleId = salesVehicle.Id, ScheduledDate = today, Status = DeliveryStatus.Released },
                new DeliverySchedule { VehicleId = salesVehicle.Id, ScheduledDate = today, Status = DeliveryStatus.BookingInspection }],
            [bossVehicle, salesVehicle]);

        var boss = WhatsAppDueDigest.Project(sources, today, 3, "boss", "BossAdmin");
        Assert.NotNull(boss);
        Assert.Equal(["Settlement", "Settlement", "BankFollowUp", "DebtFollowUp", "DailySpend", "Delivery"],
            boss.Items.Select(item => item.Kind));
        Assert.Contains("Pay seller", boss.Body);
        Assert.Contains("Collect from seller", boss.Body);
        Assert.DoesNotContain("RM300", boss.Body);
        Assert.True(boss.Body.Length <= 1024);
        Assert.DoesNotContain('\n', boss.Body);

        var sales = WhatsAppDueDigest.Project(sources, today, 3, "sales", "Sales");
        Assert.NotNull(sales);
        Assert.Single(sales.Items);
        Assert.Equal("Delivery", sales.Items[0].Kind);
        Assert.DoesNotContain("RM", sales.Body);
        Assert.DoesNotContain("Debt", sales.Body);
        Assert.Null(WhatsAppDueDigest.Project(sources, today, 3, "unassigned", "Sales"));
        var malay = WhatsAppDueDigest.Project(sources, today, 3, "sales", "Sales", language: "ms");
        Assert.Contains("Persediaan penghantaran", malay!.Body);
        Assert.DoesNotContain("Delivery preparation", malay.Body);
    }

    [Fact]
    public async Task WhatsApp_due_digest_refresh_uses_paid_state_and_current_canonical_assignment()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var today = new DateOnly(2026, 10, 7);
        var now = WhatsAppStaffNotifications.LocalDayDueAt(today, 540);
        var vehicle = new Vehicle { PlateNumber = "DUE123", SalesAgentUserId = "sales" };
        var delivery = new DeliverySchedule { VehicleId = vehicle.Id, ScheduledDate = today.AddDays(2), Status = DeliveryStatus.Scheduled };
        var settlement = new SettlementReminder { VehicleId = vehicle.Id, Deadline = today.AddDays(1), Amount = 100,
            Direction = SettlementDirection.PaySeller };
        db.Vehicles.Add(vehicle);
        db.DeliverySchedules.Add(delivery);
        db.SettlementReminders.Add(settlement);
        db.WhatsAppStaffNotificationPolicies.Add(new WhatsAppStaffNotificationPolicy
            { Category = "OutstandingDigest", Enabled = true, LocalMinuteOfDay = 540, LeadDays = 3 });
        await db.SaveChangesAsync();
        var bossRow = new WhatsAppOutbox { Audience = "Staff", StaffUserId = "boss", RequiredStaffRole = "BossAdmin",
            MessageKind = "OutstandingDigest", BusinessEventKey = today.ToString("yyyy-MM-dd"),
            ScheduledAt = now, ExpiresAt = WhatsAppStaffNotifications.LocalDayDueAt(today.AddDays(1), 0) };
        var salesRow = bossRow with { StaffUserId = "sales", RequiredStaffRole = "Sales" };
        Assert.Contains("Pay seller", (await WhatsAppDueDigest.RefreshForDispatchAsync(db, bossRow, now))!.Body);
        Assert.Contains("Delivery preparation", (await WhatsAppDueDigest.RefreshForDispatchAsync(db, salesRow, now))!.Body);

        await db.SettlementReminders.Where(item => item.Id == settlement.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.IsPaid, true));
        Assert.DoesNotContain("Pay seller", (await WhatsAppDueDigest.RefreshForDispatchAsync(db, bossRow, now))!.Body);
        await db.Vehicles.Where(item => item.Id == vehicle.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.SalesAgentUserId, "other"));
        Assert.Null(await WhatsAppDueDigest.RefreshForDispatchAsync(db, salesRow, now));
        await db.DeliverySchedules.Where(item => item.Id == delivery.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.ScheduledDate, today.AddDays(4)));
        Assert.Null(await WhatsAppDueDigest.RefreshForDispatchAsync(db, bossRow, now));
    }

    [Fact]
    public async Task WhatsApp_due_digest_stages_once_after_nine_and_skips_empty_days()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await using var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var today = new DateOnly(2026, 10, 7);
        var nine = WhatsAppStaffNotifications.LocalDayDueAt(today, 540);
        var vehicle = new Vehicle { PlateNumber = "DUE456" };
        var settlement = new SettlementReminder { VehicleId = vehicle.Id, Deadline = today.AddDays(3), Amount = 100,
            Direction = SettlementDirection.PaySeller };
        db.Users.Add(new AppUser { Id = "digest-boss", UserName = "digest-boss", SecurityStamp = "synthetic-stamp" });
        db.Roles.Add(new IdentityRole("BossAdmin") { Id = "digest-boss-role", NormalizedName = "BOSSADMIN" });
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = "digest-boss", RoleId = "digest-boss-role" });
        db.Vehicles.Add(vehicle);
        db.SettlementReminders.Add(settlement);
        db.WhatsAppStaffNotificationPolicies.Add(new WhatsAppStaffNotificationPolicy
            { Category = "OutstandingDigest", Enabled = true, LocalMinuteOfDay = 540, LeadDays = 3 });
        await db.SaveChangesAsync();
        var assistant = new WhatsAppAssistantOptions
        {
            Enabled = true, WebhookEnabled = true, TestMode = true, TestRecipient = "60123456789",
            PhoneNumberId = "123", BusinessAccountId = "456", GraphApiVersion = "v25.0",
            AppSecret = new string('s', 32), VerifyToken = new string('v', 32), AccessToken = "synthetic-token"
        };
        var issue = await WhatsAppStaffBindings.IssueAsync(db, assistant, "digest-boss",
            new("60123456789", "ms", true), "synthetic-boss", nine - 60);
        Assert.True(await WhatsAppStaffBindings.VerifyAsync(db, assistant, "60123456789", issue.Command[5..],
            "digest-link", nine - 60));
        var binding = await db.WhatsAppStaffBindings.AsNoTracking().SingleAsync();
        Assert.Null(await WhatsAppDueDigest.EnqueueCurrentDayAsync(db, assistant, binding.Id, nine - 1, "digest-worker"));
        var first = await WhatsAppDueDigest.EnqueueCurrentDayAsync(db, assistant, binding.Id, nine, "digest-worker");
        Assert.NotNull(first);
        await using var restarted = new AppDbContext(options);
        var second = await WhatsAppDueDigest.EnqueueCurrentDayAsync(restarted, assistant, binding.Id, nine + 60, "digest-worker");
        Assert.Equal(first.Id, second!.Id);
        Assert.Equal(1, await restarted.WhatsAppOutbox.CountAsync());
        Assert.Equal(nine, second.ScheduledAt);
        Assert.Equal(WhatsAppStaffNotifications.LocalDayDueAt(today.AddDays(1), 0), second.ExpiresAt);
        await restarted.SettlementReminders.Where(item => item.Id == settlement.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.IsPaid, true));
        Assert.Null(await WhatsAppDueDigest.RefreshForDispatchAsync(restarted, second, nine + 120));
    }

    [Fact]
    public async Task WhatsApp_commission_due_date_roundtrips_and_only_unpaid_in_window_reaches_boss()
    {
        // Protect legacy nullable dates, payment state and Sales/finance privacy.
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var today = new DateOnly(2026, 10, 7);
        var vehicle = new Vehicle { PlateNumber = "COMM123", SalesAgentUserId = "sales" };
        var dated = new BrokerCommission { VehicleId = vehicle.Id, BrokerName = "Synthetic", Amount = 250, DueDate = today.AddDays(3) };
        var legacy = dated with { Id = Guid.NewGuid(), DueDate = null };
        db.Vehicles.Add(vehicle);
        db.BrokerCommissions.AddRange(dated, legacy, dated with { Id = Guid.NewGuid(), IsPaid = true },
            dated with { Id = Guid.NewGuid(), DueDate = today.AddDays(4) });
        await db.SaveChangesAsync();
        Assert.Null((await db.BrokerCommissions.AsNoTracking().SingleAsync(row => row.Id == legacy.Id)).DueDate);
        var sources = await WhatsAppDueDigest.LoadAsync(db, today, 3);
        var boss = WhatsAppDueDigest.Project(sources, today, 3, "boss", "BossAdmin");
        Assert.Equal(dated.Id, Assert.Single(boss!.Items).SourceId);
        Assert.Null(WhatsAppDueDigest.Project(sources, today, 3, "sales", "Sales"));
        Assert.Equal(1, (await WhatsAppDueDigest.DiagnosticsAsync(db)).MissingCommissionDate);
        await db.BrokerCommissions.Where(row => row.Id == dated.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.DueDate, today.AddDays(4)));
        Assert.Null(WhatsAppDueDigest.Project(await WhatsAppDueDigest.LoadAsync(db, today, 3), today, 3, "boss", "BossAdmin"));
        await db.BrokerCommissions.Where(row => row.Id == dated.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.DueDate, (DateOnly?)null));
        Assert.Null(WhatsAppDueDigest.Project(await WhatsAppDueDigest.LoadAsync(db, today, 3), today, 3, "boss", "BossAdmin"));
        Assert.Equal(2, (await WhatsAppDueDigest.DiagnosticsAsync(db)).MissingCommissionDate);
        await db.BrokerCommissions.Where(row => row.Id == dated.Id).ExecuteUpdateAsync(set => set.SetProperty(row => row.DueDate, today).SetProperty(row => row.IsPaid, true));
        Assert.Null(WhatsAppDueDigest.Project(await WhatsAppDueDigest.LoadAsync(db, today, 3), today, 3, "boss", "BossAdmin"));
    }

    [Fact]
    public async Task WhatsApp_due_digest_reports_missing_required_dates_and_assignments_without_guessing()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var vehicle = new Vehicle { PlateNumber = "NOASSIGN" };
        db.Vehicles.Add(vehicle);
        db.SettlementReminders.Add(new SettlementReminder { VehicleId = vehicle.Id, Amount = 10,
            Direction = SettlementDirection.PaySeller });
        db.DebtRecoveryCases.Add(new DebtRecoveryCase { VehicleId = vehicle.Id, BalanceAmount = 10 });
        db.PaymentRecords.Add(new PaymentRecord { VehicleId = vehicle.Id, Status = PaymentStatus.Pending });
        db.DeliverySchedules.AddRange(
            new DeliverySchedule { VehicleId = vehicle.Id, Status = DeliveryStatus.Scheduled,
                ScheduledDate = new DateOnly(2026, 10, 8) },
            new DeliverySchedule { VehicleId = vehicle.Id, Status = DeliveryStatus.Scheduled },
            new DeliverySchedule { VehicleId = vehicle.Id, Status = DeliveryStatus.BookingInspection });
        await db.SaveChangesAsync();
        var issues = await WhatsAppDueDigest.DiagnosticsAsync(db);
        Assert.Equal(3, issues.MissingRequiredDate);
        Assert.Equal(1, issues.UnassignedDelivery);
        var sources = await WhatsAppDueDigest.LoadAsync(db, new DateOnly(2026, 10, 7), 3);
        Assert.Null(WhatsAppDueDigest.Project(sources, new DateOnly(2026, 10, 7), 3, "sales", "Sales"));
    }

    [Theory]
    [InlineData("en_US")]
    [InlineData("ms")]
    public async Task WhatsApp_loan_progress_selects_current_buyer_and_keeps_private_history_out(string language)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var buyer = Guid.NewGuid();
        var vehicle = new Vehicle { PlateNumber = "TEST123", CustomerId = buyer };
        var loan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer, Status = LoanStatus.Approved };
        var oldLoan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = Guid.NewGuid(), Status = LoanStatus.Done };
        db.Vehicles.Add(vehicle);
        db.LoanApplications.AddRange(loan, oldLoan, new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer, Status = LoanStatus.Rejected, RejectionReason = "PRIVATE-REASON" });
        db.DocumentBlobs.AddRange(new DocumentBlob { VehicleId = vehicle.Id, CustomerId = oldLoan.CustomerId, LoanApplicationId = oldLoan.Id, Category = FileCategory.Voc, FileName = "PRIVATE-FILE" },
            new DocumentBlob { VehicleId = vehicle.Id, CustomerId = buyer, LoanApplicationId = loan.Id, Category = FileCategory.LoanDocument });
        await db.SaveChangesAsync();
        var reply = await WhatsAppStaffProgressQueries.ReplyLoanAsync(db, vehicle.Id, language, default);
        Assert.Contains(language == "ms" ? "Diluluskan" : "Approved", reply);
        Assert.DoesNotContain("PRIVATE", reply);
        Assert.DoesNotContain(buyer.ToString(), reply);
        db.LoanApplications.Add(new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer, Status = LoanStatus.Pending });
        await db.SaveChangesAsync();
        reply = await WhatsAppStaffProgressQueries.ReplyLoanAsync(db, vehicle.Id, language, default);
        Assert.Contains(language == "ms" ? "Beberapa rekod" : "Multiple loan records", reply);
        Assert.DoesNotContain("Approved", reply);
    }

    [Fact]
    public async Task WhatsApp_loan_progress_does_not_treat_an_old_buyers_loan_as_current()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var vehicle = new Vehicle { PlateNumber = "TEST456", CustomerId = Guid.NewGuid() };
        db.Vehicles.Add(vehicle);
        db.LoanApplications.Add(new LoanApplication { VehicleId = vehicle.Id, CustomerId = Guid.NewGuid(), Status = LoanStatus.Done });
        await db.SaveChangesAsync();
        Assert.Contains("No loan record for the current buyer", await WhatsAppStaffProgressQueries.ReplyLoanAsync(db, vehicle.Id, "en_US", default));
        db.Entry(vehicle).CurrentValues.SetValues(vehicle with { CustomerId = null });
        await db.SaveChangesAsync();
        Assert.Contains("Current buyer not confirmed", await WhatsAppStaffProgressQueries.ReplyLoanAsync(db, vehicle.Id, "en_US", default));
    }

    [Theory]
    [InlineData("en_US")]
    [InlineData("ms")]
    public async Task WhatsApp_delivery_preparation_checks_owned_documents_and_current_expiry_without_approving_release(string language)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var today = new DateOnly(2026, 9, 29);
        var vehicle = new Vehicle { PlateNumber = "TEST789", CustomerId = Guid.NewGuid() };
        var delivery = new DeliverySchedule { VehicleId = vehicle.Id, CustomerId = vehicle.CustomerId, Status = DeliveryStatus.ReadyForRelease,
            ScheduledDate = today.AddDays(-2), InsuranceExpiryDate = today.AddDays(1), RoadTaxExpiryDate = today.AddDays(1),
            InspectionDone = true, DocumentsPrepared = true, PolishDone = true, TintedDone = true, WashDone = true,
            InsuranceHandled = true, RoadTaxHandled = true, TwoDayNoticeSent = true, CustomerAcknowledged = true, FinalChecklistConfirmed = true,
            DeliveryAddress = "PRIVATE-ADDRESS", InsurancePolicyReference = "PRIVATE-POLICY", Pic = "PRIVATE-NAME" };
        db.Vehicles.Add(vehicle); db.DeliverySchedules.Add(delivery);
        foreach (var category in new[] { FileCategory.DeliveryDocument, FileCategory.InspectionReport, FileCategory.HandoverPhoto, FileCategory.SignedHandover, FileCategory.Policy, FileCategory.RoadTaxReceipt })
            db.DocumentBlobs.Add(new DocumentBlob { VehicleId = vehicle.Id, CustomerId = vehicle.CustomerId, DeliveryScheduleId = delivery.Id, Category = category, FileName = "PRIVATE-FILE" });
        await db.SaveChangesAsync();
        var now = new DateTimeOffset(2026, 9, 29, 4, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        var reply = await WhatsAppStaffProgressQueries.ReplyDeliveryAsync(db, vehicle.Id, language, now, default);
        Assert.Contains(language == "ms" ? "persediaan lengkap" : "Preparation checklist complete", reply);
        Assert.Contains(language == "ms" ? "tidak meluluskan" : "does not approve release", reply);
        Assert.DoesNotContain("PRIVATE", reply);
        db.Entry(delivery).CurrentValues.SetValues(delivery with { InsuranceExpiryDate = today.AddDays(-1) });
        var document = await db.DocumentBlobs.FirstAsync(item => item.Category == FileCategory.DeliveryDocument);
        db.Entry(document).CurrentValues.SetValues(document with { DeliveryScheduleId = Guid.NewGuid() });
        await db.SaveChangesAsync();
        reply = await WhatsAppStaffProgressQueries.ReplyDeliveryAsync(db, vehicle.Id, language, now, default);
        Assert.Contains(language == "ms" ? "Persediaan belum lengkap" : "Preparation incomplete", reply);
        Assert.Contains(language == "ms" ? "dokumen penyerahan" : "delivery document", reply);
        Assert.Contains(language == "ms" ? "kesahan" : "validity", reply);
        db.Entry(vehicle).CurrentValues.SetValues(vehicle with { CustomerId = Guid.NewGuid() });
        await db.SaveChangesAsync();
        reply = await WhatsAppStaffProgressQueries.ReplyDeliveryAsync(db, vehicle.Id, language, now, default);
        Assert.Contains(language == "ms" ? "pembeli semasa" : "current buyer", reply);
        Assert.DoesNotContain(language == "ms" ? "persediaan lengkap" : "checklist complete", reply);
    }

    [Fact]
    public async Task Hr_worker_reviewed_days_are_required_and_source_changes_invalidate_payroll()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var period = new HrPayPeriod { Name = "September 2025", StartDate = new(2025, 9, 1), EndDate = new(2025, 9, 30), WorkingDays = 22 };
        var profile = new HrPayrollProfile { StaffUserId = "worker", MonthlyBaseSalary = 2600m, MonthlyPayrollMethod = HrMonthlyPayrollMethod.Worker26 };
        var leave = new HrLeaveRequest { StaffUserId = "worker", StartDate = period.StartDate, EndDate = period.StartDate, Days = 1, Type = HrLeaveType.UnpaidLeave, Status = HrLeaveStatus.Approved };
        db.Users.Add(new AppUser { Id = "worker", UserName = "worker", DisplayName = "Worker" });
        db.AddRange(period, profile, leave); await db.SaveChangesAsync();
        var blocked = Assert.Single(await HrWorkflowStore.BuildPreview(db, period));
        Assert.Contains("review credited days", blocked.BlockingReason);
        var review = new HrPayrollDayReview { StaffUserId = "worker", PayPeriodId = period.Id, CreditedDays = 25, Notes = "Attendance and leave checked",
            SourceHash = await HrWorkflowStore.DayReviewSourceHashAsync(db, period, "worker", await db.HrLeaveRequests.AsNoTracking().ToListAsync(), []) };
        db.HrPayrollDayReviews.Add(review); await db.SaveChangesAsync();
        var candidate = Assert.Single(await HrWorkflowStore.BuildPreview(db, period));
        Assert.NotNull(candidate.Draft);
        Assert.Equal(86.67m, candidate.Draft!.WorkerDayDeduction);
        Assert.Equal(0m, candidate.Draft.UnpaidLeaveDeduction);
        Assert.Equal(2513.33m, candidate.Draft.NetPay);
        var statutory = HrWorkflowRules.ApplyStatutory(candidate.Draft, new(0, 100m, 0m, 0m, 0m, 0m, 0m, 0m, "Assessment"), "hr");
        Assert.Equal(2413.33m, statutory.NetPay);
        db.HrAttendanceRecords.Add(new HrAttendanceRecord { StaffUserId = "worker", AttendanceDate = period.StartDate, CheckInAt = new DateTime(2025, 9, 1, 1, 0, 0, DateTimeKind.Utc), CheckOutAt = new DateTime(2025, 9, 1, 9, 0, 0, DateTimeKind.Utc) });
        await db.SaveChangesAsync();
        Assert.Contains("review credited days", Assert.Single(await HrWorkflowStore.BuildPreview(db, period)).BlockingReason);
        Assert.NotNull(await HrWorkflowStore.ValidateDraftSource(db, candidate.Draft));
    }

    [Fact]
    public void Hr_worker_and_clerical_methods_use_reviewed_days_and_calendar_divisor()
    {
        var period = new HrPayPeriod { StartDate = new(2024, 2, 1), EndDate = new(2024, 2, 29), WorkingDays = 20 };
        var profile = new HrPayrollProfile { StaffUserId = "worker", MonthlyBaseSalary = 2600m, MonthlyPayrollMethod = HrMonthlyPayrollMethod.Worker26 };
        var leave = new HrLeaveRequest { StaffUserId = "worker", Type = HrLeaveType.UnpaidLeave, Status = HrLeaveStatus.Approved, StartDate = period.StartDate, EndDate = period.StartDate, Days = 1 };
        HrPayslip Worker(decimal days) => HrRules.GeneratePayslip(profile, period, [leave], [], dayReview: new HrPayrollDayReview { CreditedDays = days });
        Assert.Equal(2600m, Worker(26).NetPay);
        Assert.Equal(2510.34m, Worker(25).NetPay);
        Assert.Equal(2800m, Worker(28).NetPay);
        Assert.Equal(268.97m, Worker(0).NetPay);
        var clerical = HrRules.GeneratePayslip(profile with { MonthlyPayrollMethod = HrMonthlyPayrollMethod.ClericalCalendar, MonthlyBaseSalary = 2900m }, period, [leave]);
        Assert.Equal(29, clerical.WorkingDays);
        Assert.Equal(100m, clerical.UnpaidLeaveDeduction);
        Assert.Equal(2800m, clerical.NetPay);
        var fullUnpaid = HrRules.GeneratePayslip(profile with { MonthlyPayrollMethod = HrMonthlyPayrollMethod.ClericalCalendar },
            period, [leave with { EndDate = period.EndDate, Days = 29 }]);
        Assert.Equal(0m, fullUnpaid.NetPay);
    }

    [Theory]
    [InlineData(4, 130)]
    [InlineData(5, 125.81)]
    public void Worker_short_days_follow_the_payslip_workbook_month(int month, double expectedDeduction)
    {
        var start = new DateOnly(2026, month, 1);
        var period = new HrPayPeriod { StartDate = start, EndDate = start.AddMonths(1).AddDays(-1), WorkingDays = 26 };
        var profile = new HrPayrollProfile { MonthlyBaseSalary = 1950m, MonthlyPayrollMethod = HrMonthlyPayrollMethod.Worker26 };
        var slip = HrRules.GeneratePayslip(profile, period, [], [], dayReview: new HrPayrollDayReview { CreditedDays = 24 });
        Assert.Equal((decimal)expectedDeduction, slip.WorkerDayDeduction);
    }

    [Fact]
    public async Task Hr_payroll_persistence_blocks_incomplete_hours_and_locked_regeneration()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new AppUser { Id = "worker", UserName = "worker", DisplayName = "Test Worker" });
        var period = new HrPayPeriod { Name = "September 2025", StartDate = new(2025, 9, 1), EndDate = new(2025, 9, 30), WorkingDays = 22 };
        var profile = new HrPayrollProfile { StaffUserId = "worker", EmploymentType = HrEmploymentType.Hourly, HourlyRate = 10m };
        var attendance = new HrAttendanceRecord { StaffUserId = "worker", AttendanceDate = new(2025, 9, 1), CheckInAt = new DateTime(2025, 9, 1, 1, 0, 0, DateTimeKind.Utc) };
        db.HrPayPeriods.Add(period); db.HrPayrollProfiles.Add(profile); db.HrAttendanceRecords.Add(attendance);
        await db.SaveChangesAsync();
        Assert.Contains("incomplete", (await PrepareReviewedPayroll(db, period)).Error!);
        db.Entry(attendance).CurrentValues.SetValues(attendance with { CheckOutAt = attendance.CheckInAt!.Value.AddHours(8) });
        await db.SaveChangesAsync();
        var (drafts, error) = await PrepareReviewedPayroll(db, period);
        Assert.Null(error); Assert.Equal(80m, Assert.Single(drafts).GrossPay);
        db.HrPayslips.Add(drafts[0]); await db.SaveChangesAsync();
        Assert.False(await HrWorkflowStore.HasLockedPayroll(db, "worker", period.StartDate));
        Assert.Null(await HrWorkflowStore.ValidateDraftSource(db, drafts[0]));
        db.Entry(period).CurrentValues.SetValues(period with { EndDate = HrWorkflowRules.LocalDate(DateTime.UtcNow).AddDays(1) }); await db.SaveChangesAsync();
        Assert.Contains("pay period has ended", await HrWorkflowStore.ValidateDraftSource(db, drafts[0]));
        db.Entry(period).CurrentValues.SetValues(period with { EndDate = new DateOnly(2025, 9, 30) }); await db.SaveChangesAsync();
        db.Entry(profile).CurrentValues.SetValues(profile with { HourlyRate = 20m }); await db.SaveChangesAsync();
        Assert.Contains("inputs changed", await HrWorkflowStore.ValidateDraftSource(db, drafts[0]));
        db.Entry(drafts[0]).CurrentValues.SetValues(drafts[0] with { Status = HrPayslipStatus.PendingFinance }); await db.SaveChangesAsync();
        Assert.True(await HrWorkflowStore.HasLockedPayroll(db, "worker", period.StartDate));
        Assert.False(await HrWorkflowStore.HasLockedPayroll(db, "other", period.StartDate));
        Assert.False(await HrWorkflowStore.HasLockedPayroll(db, "worker", period.EndDate.AddDays(1)));
        Assert.NotNull((await PrepareReviewedPayroll(db, period)).Error);
    }

    [Fact]
    public async Task Hr_legacy_generated_payroll_reopens_only_active_or_premature_periods()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        db.Users.Add(new AppUser { Id = "worker", UserName = "worker", DisplayName = "Test Worker" });
        var today = HrWorkflowRules.LocalDate(DateTime.UtcNow);
        var activePeriod = new HrPayPeriod { Name = "Active", StartDate = today.AddDays(-1), EndDate = today.AddDays(1), WorkingDays = 3 };
        var prematurePeriod = new HrPayPeriod { Name = "Premature", StartDate = new(2025, 9, 1), EndDate = new(2025, 9, 30), WorkingDays = 22 };
        var finalizedPeriod = new HrPayPeriod { Name = "Finalized", StartDate = new(2025, 10, 1), EndDate = new(2025, 10, 31), WorkingDays = 23 };
        db.HrPayPeriods.AddRange(activePeriod, prematurePeriod, finalizedPeriod);
        db.HrPayrollProfiles.Add(new HrPayrollProfile { StaffUserId = "worker", EmploymentType = HrEmploymentType.Monthly });
        db.HrPayslips.AddRange(
            new HrPayslip { StaffUserId = "worker", PayPeriodId = activePeriod.Id, Status = HrPayslipStatus.Generated, GeneratedAt = DateTime.UtcNow.AddDays(-1) },
            new HrPayslip { StaffUserId = "worker", PayPeriodId = prematurePeriod.Id, Status = HrPayslipStatus.Generated, GeneratedAt = new DateTime(2025, 9, 30, 15, 0, 0, DateTimeKind.Utc) },
            new HrPayslip { StaffUserId = "worker", PayPeriodId = finalizedPeriod.Id, Status = HrPayslipStatus.Generated, GeneratedAt = new DateTime(2025, 11, 1, 1, 0, 0, DateTimeKind.Utc) });
        await db.SaveChangesAsync();

        Assert.False(await HrWorkflowStore.HasLockedPayroll(db, "worker", activePeriod.StartDate));
        Assert.False(await HrWorkflowStore.HasLockedPayroll(db, "worker", prematurePeriod.StartDate));
        Assert.True(await HrWorkflowStore.HasLockedPayroll(db, "worker", finalizedPeriod.StartDate));

        var (activeDrafts, activeError) = await PrepareReviewedPayroll(db, activePeriod);
        Assert.Null(activeError);
        Assert.Equal(HrPayslipStatus.Draft, Assert.Single(activeDrafts).Status);

        var (prematureDrafts, prematureError) = await PrepareReviewedPayroll(db, prematurePeriod);
        Assert.Null(prematureError);
        Assert.Equal(HrPayslipStatus.Draft, Assert.Single(prematureDrafts).Status);

        var (finalizedDrafts, finalizedError) = await PrepareReviewedPayroll(db, finalizedPeriod);
        Assert.Empty(finalizedDrafts);
        Assert.Contains("locked", finalizedError);
    }

    private static async Task<(List<HrPayslip> Drafts, string? Error)> PrepareReviewedPayroll(AppDbContext db, HrPayPeriod period)
    {
        var candidate = Assert.Single(await HrWorkflowStore.BuildPreview(db, period));
        return await HrWorkflowStore.BuildDrafts(db, period, new([new(candidate.StaffUserId, candidate.Action ?? "Prepare", candidate.PreviewToken ?? "blocked")]));
    }

    [Fact]
    public async Task Hr_payroll_prepares_only_selected_staff_and_requires_explicit_recalculation()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var period = new HrPayPeriod { Name = "September 2025", StartDate = new(2025, 9, 1), EndDate = new(2025, 9, 30), WorkingDays = 22 };
        db.HrPayPeriods.Add(period);
        foreach (var id in new[] { "selected", "existing", "blocked" })
        {
            db.Users.Add(new AppUser { Id = id, UserName = id, DisplayName = $"Test {id}" });
            db.HrPayrollProfiles.Add(new HrPayrollProfile { StaffUserId = id, MonthlyBaseSalary = 2200m });
        }
        var original = HrWorkflowRules.ApplyStatutory(new HrPayslip { StaffUserId = "existing", PayPeriodId = period.Id, Status = HrPayslipStatus.Draft, GrossPay = 2000m }, new(0, 100m, 200m, 10m, 20m, 1m, 2m, 0m, "Synthetic review"), "hr");
        db.HrPayslips.Add(original);
        db.HrAttendanceCorrections.Add(new HrAttendanceCorrection { StaffUserId = "blocked", AttendanceDate = period.StartDate, Status = HrCorrectionStatus.Pending });
        await db.SaveChangesAsync();
        var preview = await HrWorkflowStore.BuildPreview(db, period);
        Assert.Equal(3, preview.Count);
        var selected = preview.Single(item => item.StaffUserId == "selected");
        var existing = preview.Single(item => item.StaffUserId == "existing");
        Assert.Equal("Prepare", selected.Action);
        Assert.Equal("Recalculate", existing.Action);
        Assert.Contains("corrections", preview.Single(item => item.StaffUserId == "blocked").BlockingReason);
        var selection = new HrPayrollSelection("selected", "Prepare", selected.PreviewToken!);
        var (drafts, error) = await HrWorkflowStore.BuildDrafts(db, period, new([selection]));
        Assert.Null(error);
        Assert.Equal("selected", Assert.Single(drafts).StaffUserId);
        Assert.Equal(original, await db.HrPayslips.AsNoTracking().SingleAsync());
        Assert.NotNull((await HrWorkflowStore.BuildDrafts(db, period, new([]))).Error);
        Assert.NotNull((await HrWorkflowStore.BuildDrafts(db, period, new(null))).Error);
        Assert.NotNull((await HrWorkflowStore.BuildDrafts(db, period, new([selection, selection]))).Error);
        Assert.NotNull((await HrWorkflowStore.BuildDrafts(db, period, new([selection with { StaffUserId = "unknown" }]))).Error);
        Assert.NotNull((await HrWorkflowStore.BuildDrafts(db, period, new([new("existing", "Prepare", existing.PreviewToken!)]))).Error);
        var (recalculated, recalculationError) = await HrWorkflowStore.BuildDrafts(db, period, new([new("existing", "Recalculate", existing.PreviewToken!)]));
        Assert.Null(recalculationError);
        var replacement = Assert.Single(recalculated);
        Assert.Equal(original.Id, replacement.Id);
        Assert.Equal(original.Version + 1, replacement.Version);
        Assert.Equal(2200m, replacement.GrossPay);
        Assert.Null(replacement.EmployeeEpf);
        Assert.Null(replacement.EmployerEpf);
        Assert.Null(replacement.StatutoryReference);
        Assert.Equal(original, await db.HrPayslips.AsNoTracking().SingleAsync());

        db.HrPayslips.AddRange(drafts);
        await db.SaveChangesAsync();
        var repeated = await HrWorkflowStore.BuildDrafts(db, period, new([selection]));
        Assert.Empty(repeated.Drafts);
        Assert.Contains("changed after preview", repeated.Error);
    }

    [Theory]
    [InlineData("salary")]
    [InlineData("attendance")]
    [InlineData("leave")]
    [InlineData("statutory")]
    [InlineData("status")]
    [InlineData("period")]
    [InlineData("staffName")]
    public async Task Hr_payroll_rejects_the_entire_selection_when_preview_inputs_change(string change)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var period = new HrPayPeriod { Name = "September 2025", StartDate = new(2025, 9, 1), EndDate = new(2025, 9, 30), WorkingDays = 22 };
        db.HrPayPeriods.Add(period);
        foreach (var id in new[] { "unchanged", "changed" })
        {
            db.Users.Add(new AppUser { Id = id, UserName = id, DisplayName = $"Test {id}" });
            db.HrPayrollProfiles.Add(new HrPayrollProfile { StaffUserId = id, MonthlyBaseSalary = 2200m });
            db.HrPayslips.Add(new HrPayslip { StaffUserId = id, PayPeriodId = period.Id, Status = HrPayslipStatus.Draft, GrossPay = 2200m, NetPay = 2200m, Version = 1 });
        }
        await db.SaveChangesAsync();
        var preview = await HrWorkflowStore.BuildPreview(db, period);
        var selections = preview.OrderByDescending(item => item.StaffUserId).Select(item => new HrPayrollSelection(item.StaffUserId, item.Action!, item.PreviewToken!)).ToList();
        var slip = await db.HrPayslips.SingleAsync(item => item.StaffUserId == "changed");
        switch (change)
        {
            case "salary":
                var profile = await db.HrPayrollProfiles.SingleAsync(item => item.StaffUserId == "changed");
                db.Entry(profile).CurrentValues.SetValues(profile with { MonthlyBaseSalary = 2400m });
                break;
            case "attendance":
                db.HrAttendanceRecords.Add(new HrAttendanceRecord { StaffUserId = "changed", AttendanceDate = period.StartDate });
                break;
            case "leave":
                db.HrLeaveRequests.Add(new HrLeaveRequest { StaffUserId = "changed", StartDate = period.StartDate, EndDate = period.StartDate, Type = HrLeaveType.UnpaidLeave, Status = HrLeaveStatus.Approved, Days = 1m });
                break;
            case "statutory":
                db.Entry(slip).CurrentValues.SetValues(HrWorkflowRules.ApplyStatutory(slip, new(1, 100m, 200m, 0m, 0m, 0m, 0m, 0m, "Synthetic"), "hr"));
                break;
            case "status":
                db.Entry(slip).CurrentValues.SetValues(slip with { Status = HrPayslipStatus.PendingFinance, Version = 2 });
                break;
            case "period":
                db.Entry(period).CurrentValues.SetValues(period with { WorkingDays = 21 });
                break;
            case "staffName":
                (await db.Users.SingleAsync(item => item.Id == "changed")).DisplayName = "Updated synthetic name";
                break;
        }
        await db.SaveChangesAsync();
        var before = await db.HrPayslips.AsNoTracking().OrderBy(item => item.StaffUserId).ToListAsync();
        var result = await HrWorkflowStore.BuildDrafts(db, await db.HrPayPeriods.AsNoTracking().SingleAsync(), new(selections));
        Assert.NotNull(result.Error);
        Assert.Empty(result.Drafts);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(before, await db.HrPayslips.AsNoTracking().OrderBy(item => item.StaffUserId).ToListAsync());
    }

    [Fact]
    public void Hr_statutory_inputs_require_explicit_amounts_and_do_not_deduct_employer_shares()
    {
        var input = new HrStatutoryInput(1, 330m, 390m, 14.75m, 51.65m, 5.90m, 5.90m, 25m, "Official assessment September 2026");
        Assert.Null(HrWorkflowRules.ValidateStatutory(input));
        Assert.NotNull(HrWorkflowRules.ValidateStatutory(input with { Pcb = null }));
        Assert.NotNull(HrWorkflowRules.ValidateStatutory(input with { EmployeeEpf = -1 }));
        Assert.NotNull(HrWorkflowRules.ValidateStatutory(input with { EmployerEpf = 1.001m }));
        Assert.NotNull(HrWorkflowRules.ValidateStatutory(input with { Reference = " " }));
        var slip = HrWorkflowRules.ApplyStatutory(new HrPayslip { GrossPay = 3000m, ManualDeductions = 20m, UnpaidLeaveDeduction = 100m, Version = 1 }, input, "hr");
        Assert.Equal(2504.35m, slip.NetPay);
        var revised = HrWorkflowRules.WithBonus(HrWorkflowRules.WithBonus(slip, 100m), 125m);
        Assert.Equal(3125m, revised.GrossPay);
        Assert.Equal(2629.35m, revised.NetPay);
        Assert.Equal(revised.NetPay, HrWorkflowRules.ApplyStatutory(revised, input, "hr").NetPay);
        Assert.Equal(390m, slip.EmployerEpf);
        Assert.Equal(2, slip.Version);
    }

    [Fact]
    public void Hr_payroll_requires_separate_finance_then_boss_and_blocks_stale_or_self_approval()
    {
        static ClaimsPrincipal User(string role) => new(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"));
        var hr = User("HrSalary"); var finance = User("Finance"); var boss = User("BossAdmin");
        var draft = HrWorkflowRules.ApplyStatutory(new HrPayslip { StaffUserId = "worker", Status = HrPayslipStatus.Draft, GrossPay = 3000m }, new(0, 0, 0, 0, 0, 0, 0, 0, "Verified exemptions"), "hr");
        Assert.NotNull(HrWorkflowRules.ValidateDecision(draft, new(draft.Version, "BossApprove", null), boss, "boss"));
        var submit = new HrPayrollDecision(draft.Version, "Submit", null);
        Assert.Null(HrWorkflowRules.ValidateDecision(draft, submit, hr, "hr"));
        var pending = HrWorkflowRules.Decide(draft, submit, "second-hr", DateTime.UtcNow);
        Assert.Equal("hr", pending.PreparedBy);
        Assert.Equal("second-hr", pending.SubmittedBy);
        var check = new HrPayrollDecision(pending.Version, "FinanceApprove", null);
        Assert.NotNull(HrWorkflowRules.ValidateDecision(pending, check, finance, "hr"));
        Assert.NotNull(HrWorkflowRules.ValidateDecision(pending, check, finance, "second-hr"));
        Assert.NotNull(HrWorkflowRules.ValidateDecision(pending, check, finance, "worker"));
        Assert.NotNull(HrWorkflowRules.ValidateDecision(pending, check with { Version = 0 }, finance, "finance"));
        Assert.Null(HrWorkflowRules.ValidateDecision(pending, check, finance, "finance"));
        var checkedSlip = HrWorkflowRules.Decide(pending, check, "finance", DateTime.UtcNow);
        var final = new HrPayrollDecision(checkedSlip.Version, "BossApprove", null);
        Assert.NotNull(HrWorkflowRules.ValidateDecision(checkedSlip, final, boss, "finance"));
        Assert.Null(HrWorkflowRules.ValidateDecision(checkedSlip, final, boss, "boss"));
        var published = HrWorkflowRules.Decide(checkedSlip, final, "boss", DateTime.UtcNow);
        Assert.Equal(HrPayslipStatus.Published, published.Status);
        Assert.True(HrWorkflowRules.IsLocked(published));
        Assert.NotNull(HrWorkflowRules.ValidateDecision(published, new(published.Version, "Return", "change"), boss, "boss"));
    }

    [Fact]
    public void Hr_payroll_return_requires_reason_and_clears_prior_approval()
    {
        var slip = new HrPayslip { Status = HrPayslipStatus.PendingBoss, FinanceApprovedBy = "finance", FinanceApprovedAt = DateTime.UtcNow, Version = 3 };
        var boss = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "BossAdmin")], "test"));
        Assert.NotNull(HrWorkflowRules.ValidateDecision(slip, new(3, "Return", " "), boss, "boss"));
        var returned = HrWorkflowRules.Decide(slip, new(3, "Return", "Check amounts"), "boss", DateTime.UtcNow);
        Assert.Equal(HrPayslipStatus.Draft, returned.Status);
        Assert.Null(returned.FinanceApprovedBy);
        Assert.Equal("Check amounts", returned.ReviewNotes);
    }

    [Fact]
    public void Hr_attendance_requires_reasons_outside_fifteen_minute_grace()
    {
        var date = new DateOnly(2026, 9, 20);
        var record = new HrAttendanceRecord { AttendanceDate = date };
        var lateBoundary = new DateTime(2026, 9, 20, 2, 1, 0, DateTimeKind.Utc);
        var earlyBoundary = new DateTime(2026, 9, 20, 10, 15, 0, DateTimeKind.Utc);
        Assert.Equal(1, HrWorkflowRules.LateMinutes(new DateTime(2026, 9, 20, 1, 31, 0, DateTimeKind.Utc), "OfficeAdmin"));
        Assert.Equal(31, HrWorkflowRules.LateMinutes(new DateTime(2026, 9, 20, 1, 31, 0, DateTimeKind.Utc), "GeneralWorker"));
        Assert.Equal(0, HrWorkflowRules.LateMinutes(lateBoundary, "Broker"));
        Assert.Null(HrWorkflowRules.ValidateLateCheckIn(lateBoundary.AddSeconds(-1), null));
        Assert.NotNull(HrWorkflowRules.ValidateLateCheckIn(lateBoundary, null));
        Assert.NotNull(HrWorkflowRules.ValidateLateCheckIn(lateBoundary, " "));
        Assert.Null(HrWorkflowRules.ValidateLateCheckIn(lateBoundary, "Traffic"));
        Assert.NotNull(HrWorkflowRules.ValidateEarlyCheckOut(record, earlyBoundary.AddSeconds(-1), null));
        Assert.NotNull(HrWorkflowRules.ValidateEarlyCheckOut(record, earlyBoundary.AddSeconds(-1), new(true, " ")));
        Assert.Null(HrWorkflowRules.ValidateEarlyCheckOut(record, earlyBoundary.AddSeconds(-1), new(true, "Appointment")));
        Assert.Null(HrWorkflowRules.ValidateEarlyCheckOut(record, earlyBoundary, null));
    }

    [Fact]
    public void Hr_auto_checkout_uses_malaysia_2359_and_catches_up_after_restart()
    {
        var date = new DateOnly(2026, 12, 1);
        var beforeMidnight = new DateTime(2026, 12, 1, 15, 58, 0, DateTimeKind.Utc);
        var atMidnight = new DateTime(2026, 12, 1, 15, 59, 0, DateTimeKind.Utc);
        var open = new HrAttendanceRecord
        {
            AttendanceDate = date,
            CheckInAt = new DateTime(2026, 12, 1, 1, 0, 0, DateTimeKind.Utc)
        };

        Assert.False(HrAttendanceAutoCheckoutPolicy.ShouldAutoCheckout(open, beforeMidnight));
        Assert.True(HrAttendanceAutoCheckoutPolicy.ShouldAutoCheckout(open, atMidnight));
        Assert.Equal(new DateTime(2026, 12, 1, 15, 59, 0, DateTimeKind.Utc), HrAttendanceAutoCheckoutPolicy.AutoCheckoutAtUtc(open, atMidnight));
        Assert.True(HrAttendanceAutoCheckoutPolicy.ShouldAutoCheckout(open, new DateTime(2026, 12, 2, 0, 1, 0, DateTimeKind.Utc)));
        Assert.False(HrAttendanceAutoCheckoutPolicy.ShouldAutoCheckout(open with { CheckOutAt = atMidnight }, atMidnight));

        var lastMinuteCheckIn = open with { CheckInAt = atMidnight };
        Assert.True(HrAttendanceAutoCheckoutPolicy.ShouldAutoCheckout(lastMinuteCheckIn, atMidnight));
        Assert.Equal(atMidnight, HrAttendanceAutoCheckoutPolicy.AutoCheckoutAtUtc(lastMinuteCheckIn, atMidnight));
        var afterTargetCheckIn = open with { CheckInAt = atMidnight.AddSeconds(30) };
        Assert.True(HrAttendanceAutoCheckoutPolicy.ShouldAutoCheckout(afterTargetCheckIn, atMidnight.AddSeconds(30)));
        Assert.Equal(afterTargetCheckIn.CheckInAt, HrAttendanceAutoCheckoutPolicy.AutoCheckoutAtUtc(afterTargetCheckIn, atMidnight.AddSeconds(30)));

        var applied = HrAttendanceAutoCheckoutPolicy.Apply(open with { VerificationMethod = HrAttendanceVerificationMethod.OfficeQr }, atMidnight);
        Assert.Equal(HrAttendanceVerificationMethod.OfficeQr, applied.VerificationMethod);
        Assert.Equal("System auto-checkout at 23:59 Malaysia time", applied.Notes);
    }

    [Fact]
    public void Hr_correction_times_use_Malaysian_date_and_reject_future_or_invalid_sessions()
    {
        var start = new DateTime(2026, 9, 19, 23, 0, 0, DateTimeKind.Utc);
        var date = new DateOnly(2026, 9, 20);
        Assert.Equal(date, HrWorkflowRules.LocalDate(start));
        Assert.Null(HrWorkflowRules.ValidateTimes(date, start, start.AddHours(8), start.AddHours(9)));
        Assert.NotNull(HrWorkflowRules.ValidateTimes(date.AddDays(-1), start, start.AddHours(8), start.AddHours(9)));
        Assert.NotNull(HrWorkflowRules.ValidateTimes(date, start, start.AddHours(-1), start.AddHours(9)));
        Assert.NotNull(HrWorkflowRules.ValidateTimes(date, start, start.AddHours(10), start.AddHours(9)));
        Assert.NotNull(HrWorkflowRules.ValidateTimes(date, start, start.AddHours(25), start.AddHours(26)));
    }

    [Fact]
    public void Hr_correction_can_request_check_in_without_checkout_for_auto_checkout()
    {
        var start = new DateTime(2026, 9, 20, 1, 0, 0, DateTimeKind.Utc);
        var date = new DateOnly(2026, 9, 20);
        Assert.Null(HrWorkflowRules.ValidateTimes(date, start, null, start.AddHours(8)));
        Assert.Equal("Manual attendance correction needs review: 2026-09-20", HrWorkflowRules.CorrectionPendingMessage(date));
        Assert.Equal("Manual attendance correction approved: 2026-09-20", HrWorkflowRules.CorrectionDecisionMessage(date, HrCorrectionStatus.Approved));
    }

    [Fact]
    public async Task Hr_attendance_notification_inbox_is_staff_scoped_and_readable()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var pending = new HrAttendanceNotification { StaffUserId = "hr", Type = HrAttendanceReminderType.ManualCorrectionPending, Message = "needs review" };
        db.HrAttendanceNotifications.AddRange(pending, new HrAttendanceNotification { StaffUserId = "employee", Type = HrAttendanceReminderType.ManualCorrectionDecision, Message = "approved" });
        await db.SaveChangesAsync();

        var inbox = await db.HrAttendanceNotifications.Where(item => item.StaffUserId == "hr").ToListAsync();
        var notification = Assert.Single(inbox);
        Assert.Equal("needs review", notification.Message);
        db.Entry(notification).CurrentValues.SetValues(notification with { ReadAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        Assert.NotNull((await db.HrAttendanceNotifications.SingleAsync(item => item.Id == pending.Id)).ReadAt);
        Assert.Null((await db.HrAttendanceNotifications.SingleAsync(item => item.StaffUserId == "employee")).ReadAt);
    }

    [Fact]
    public void Hr_payslip_pdf_includes_statutory_deductions_and_employer_contributions()
    {
        var slip = new HrPayslip { StaffName = "Original Staff", Status = HrPayslipStatus.Published, GrossPay = 3000m, NetPay = 2600m, EmployeeEpf = 330m, EmployerEpf = 390m, EmployeeSocso = 14.75m, EmployerSocso = 51.65m, EmployeeEis = 5.90m, EmployerEis = 5.90m, Pcb = 25m };
        var content = Encoding.ASCII.GetString(HrPayslipPdfFactory.Create(slip, new HrPayPeriod { StartDate = new DateOnly(2026, 9, 1) }, "Test Staff", "Test Company").Content);
        Assert.Contains("Employee EPF", content); Assert.Contains("Employee SOCSO", content); Assert.Contains("Employee EIS", content); Assert.Contains("PCB", content);
        Assert.Contains("Employer EPF", content); Assert.Contains("Employer SOCSO", content); Assert.Contains("Employer EIS", content);
        Assert.DoesNotContain("DRAFT - NOT APPROVED", content);
        Assert.Contains("Original Staff", content);
        Assert.DoesNotContain("Test Staff", content);
        Assert.Contains("NET SALARY", content);
        var incomplete = Encoding.ASCII.GetString(HrPayslipPdfFactory.Create(slip with { EmployerEpf = null }, new HrPayPeriod { StartDate = new DateOnly(2026, 9, 1) }, "Test Staff", "Test Company").Content);
        Assert.Contains("PROVISIONAL PAY", incomplete);
        Assert.DoesNotContain("NET SALARY", incomplete);
    }

    [Fact]
    public void Operations_calendar_customer_context_obeys_customer_read_access()
    {
        var customer = new Customer { Name = "Ali Tan", Phone = "0123456789" };

        Assert.Equal(new OperationsCalendarCustomerContext("Ali Tan", "0123456789", "Full"), OperationsCalendarPrivacy.CustomerContext(customer, ["Sales"]));
        Assert.Equal(new OperationsCalendarCustomerContext("Customer linked", null, "Hidden"), OperationsCalendarPrivacy.CustomerContext(customer, ["Repair"]));
        Assert.Equal(new OperationsCalendarCustomerContext("No customer linked", null, "NotLinked"), OperationsCalendarPrivacy.CustomerContext(null, ["Sales"]));
    }

    [Fact]
    public void Ai_usage_limit_validation_allows_zero_as_a_hard_stop_and_rejects_invalid_limits()
    {
        Assert.Empty(AiUsageLimitRules.Validate(new UpdateAiServiceLimitRequest(true, 0, 0)));

        var errors = AiUsageLimitRules.Validate(new UpdateAiServiceLimitRequest(true, -1, 10_001));

        Assert.Equal(2, errors.Length);
    }

    [Fact]
    public void Security_headers_apply_defensive_api_defaults()
    {
        var headers = new HeaderDictionary();

        SecurityHeaders.Apply(headers);

        Assert.Equal("nosniff", headers["X-Content-Type-Options"]);
        Assert.Equal("DENY", headers["X-Frame-Options"]);
        Assert.Equal("no-referrer", headers["Referrer-Policy"]);
        Assert.Equal("camera=(), microphone=(), geolocation=()", headers["Permissions-Policy"]);
    }

    [Fact]
    public void Public_inventory_only_includes_visible_available_vehicles()
    {
        var vehicles = new[]
        {
            VehicleSeed.Available(publicVisible: true),
            VehicleSeed.Available(publicVisible: true) with { BossConfirmed = false },
            VehicleSeed.Available(publicVisible: false),
            VehicleSeed.Sold(publicVisible: true),
            VehicleSeed.LoanProcessing(publicVisible: true)
        };

        var result = PublicInventory.Filter(vehicles).ToList();

        Assert.Single(result);
        Assert.Equal(VehicleStatus.Available, result[0].Status);
        Assert.True(result[0].IsPublic);
    }

    [Fact]
    public void Vehicle_approval_can_only_change_for_boss_admin_and_unapproved_stock_is_private()
    {
        var pending = VehicleSeed.Available(publicVisible: true) with { BossConfirmed = false };
        var approved = pending with { BossConfirmed = true };

        var salesCreate = VehicleApprovalRules.ValidateCreate(approved, canApprove: false);
        var salesUpdate = VehicleApprovalRules.ValidateUpdate(pending, approved, canApprove: false);
        var adminUpdate = VehicleApprovalRules.ValidateUpdate(pending, approved, canApprove: true);
        var gated = VehicleApprovalRules.EnforceVisibility(pending);

        Assert.Contains(salesCreate.Errors, error => error.Code == "vehicle_approval_admin_required");
        Assert.Contains(salesUpdate.Errors, error => error.Code == "vehicle_approval_admin_required");
        Assert.True(adminUpdate.IsValid);
        Assert.False(gated.IsPublic);
    }

    [Fact]
    public void Repricing_always_revokes_approval_and_public_visibility_until_a_later_approval_action()
    {
        var approved = VehicleSeed.Available(publicVisible: true) with { SellingPrice = 15_000m, BossConfirmed = true };
        var sameRequestReapproval = approved with { SellingPrice = 10_000m, BossConfirmed = true, IsPublic = true };

        Assert.Contains(
            VehicleApprovalRules.ValidateUpdate(approved, sameRequestReapproval, canApprove: false).Errors,
            error => error.Code == "vehicle_repricing_admin_required");
        Assert.True(VehicleApprovalRules.ValidateUpdate(approved, sameRequestReapproval, canApprove: true).IsValid);
        var repriced = VehicleApprovalRules.EnforceRepricingApproval(approved, sameRequestReapproval);
        repriced = VehicleApprovalRules.EnforceVisibility(repriced);

        Assert.Equal(10_000m, repriced.SellingPrice);
        Assert.False(repriced.BossConfirmed);
        Assert.False(repriced.IsPublic);

        var laterApproval = repriced with { BossConfirmed = true, IsPublic = true };
        Assert.True(VehicleApprovalRules.ValidateUpdate(repriced, laterApproval, canApprove: true).IsValid);
        Assert.Equal(laterApproval, VehicleApprovalRules.EnforceRepricingApproval(repriced, laterApproval));
        Assert.True(VehicleApprovalRules.ValidateUpdate(repriced, repriced with { SellingPrice = 11_000m }, canApprove: false).IsValid);
    }

    [Fact]
    public void Existing_receivable_locks_selling_price_but_not_other_vehicle_details()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with { SellingPrice = 15_000m };
        var payment = new PaymentRecord { VehicleId = vehicle.Id, NettPrice = 15_000m };

        Assert.Contains(
            VehicleApprovalRules.ValidateRepricingReceivableLock(vehicle, vehicle with { SellingPrice = 10_000m }, [payment]).Errors,
            error => error.Code == "vehicle_selling_price_locked_by_receivable");
        Assert.True(VehicleApprovalRules.ValidateRepricingReceivableLock(vehicle, vehicle with { StockLocation = "Lot B" }, [payment]).IsValid);
        Assert.True(VehicleApprovalRules.ValidateRepricingReceivableLock(vehicle, vehicle with { SellingPrice = 10_000m }, []).IsValid);
    }

    [Fact]
    public void Vehicle_crud_cannot_claim_workflow_owned_statuses()
    {
        var existing = VehicleSeed.Available(publicVisible: false);
        var create = VehicleWorkflowRules.ValidateCreate(existing with { Status = VehicleStatus.LoanProcessing });
        var update = VehicleWorkflowRules.ValidateUpdate(existing, existing with { Status = VehicleStatus.Sold });

        Assert.Contains(create.Errors, error => error.Code == "vehicle_status_workflow_owned");
        Assert.Contains(update.Errors, error => error.Code == "vehicle_status_workflow_owned");
    }

    [Fact]
    public void Vehicle_catalog_normalizes_and_rejects_duplicate_make_model_pairs()
    {
        var existing = new VehicleCatalogModel { Make = "Toyota", Model = "Vios" };
        var incoming = VehicleCatalogRules.Create(new VehicleCatalogModelRequest(" toyota ", " vios "));

        var validation = VehicleCatalogRules.Validate(incoming);

        Assert.True(validation.IsValid);
        Assert.Equal("toyota", incoming.Make);
        Assert.Equal("vios", incoming.Model);
        Assert.True(VehicleCatalogRules.IsDuplicate(incoming, [existing]));
    }

    [Fact]
    public void Vehicle_catalog_selection_resolves_active_canonical_pair_and_rejects_raw_bypass()
    {
        var civic = new VehicleCatalogModel { Make = "Honda", Model = "Civic", IsActive = true };
        var inactive = new VehicleCatalogModel { Make = "Honda", Model = "City", IsActive = false };

        var caseOnly = VehicleCatalogRules.FindActiveSelection(" honda ", "civic", [civic, inactive]);
        var wrongMake = VehicleCatalogRules.FindActiveSelection("Nissan", "Civic", [civic, inactive]);
        var detailedRaw = VehicleCatalogRules.FindActiveSelection("Honda", "Civic 1.5L V", [civic, inactive]);

        Assert.Same(civic, caseOnly);
        Assert.Null(wrongMake);
        Assert.Null(detailedRaw);
        Assert.Contains(VehicleCatalogRules.ValidateSelection(detailedRaw).Errors, error => error.Code == "vehicle_catalog_selection_required");
        var canonicalVehicle = VehicleCatalogRules.ApplyCanonicalSelection(
            VehicleSeed.Available(publicVisible: false) with { Make = "HONDA", Model = "CIVIC" }, caseOnly!);
        Assert.Equal("Honda", canonicalVehicle.Make);
        Assert.Equal("Civic", canonicalVehicle.Model);
    }

    [Fact]
    public void Explicitly_created_catalog_pair_becomes_a_valid_vehicle_selection()
    {
        var created = VehicleCatalogRules.Create(new VehicleCatalogModelRequest(" New Make ", " New Model "));

        Assert.True(VehicleCatalogRules.Validate(created).IsValid);
        Assert.Same(created, VehicleCatalogRules.FindActiveSelection("new make", "new model", [created]));
    }

    [Fact]
    public void Unchanged_legacy_catalog_pair_remains_editable_but_pair_changes_require_validation()
    {
        var existing = VehicleSeed.Available(publicVisible: false) with { Make = "Legacy Make", Model = "Legacy Model" };

        Assert.False(VehicleCatalogRules.HasSelectionChanged(existing, existing with { StockLocation = "Showroom" }));
        Assert.True(VehicleCatalogRules.HasSelectionChanged(existing, existing with { Model = "Different Model" }));
        Assert.True(VehicleCatalogRules.HasSelectionChanged(existing, existing with { Make = "legacy make" }));
    }

    [Fact]
    public void Vehicle_catalog_public_response_excludes_internal_status()
    {
        var item = new VehicleCatalogModel { Make = "Honda", Model = "City", IsActive = false };

        var response = VehicleCatalogRules.ToPublicResponse(item);

        Assert.Equal("Honda", response.Make);
        Assert.Equal("City", response.Model);
        Assert.DoesNotContain(response.GetType().GetProperties(), property => property.Name == "IsActive");
    }

    [Fact]
    public void Malaysia_vehicle_catalog_seed_is_clean_and_contains_common_local_models()
    {
        var keys = MalaysiaVehicleCatalog.Models
            .Select(item => MalaysiaVehicleCatalog.Key(item.Make, item.Model))
            .ToList();

        Assert.Equal(198, MalaysiaVehicleCatalog.Models.Count);
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(MalaysiaVehicleCatalog.Models, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Make));
            Assert.False(string.IsNullOrWhiteSpace(item.Model));
        });
        Assert.Contains(("Perodua", "Myvi"), MalaysiaVehicleCatalog.Models);
        Assert.Contains(("Proton", "Saga"), MalaysiaVehicleCatalog.Models);
        Assert.Contains(("Toyota", "Vios"), MalaysiaVehicleCatalog.Models);
        Assert.Contains(("Honda", "City"), MalaysiaVehicleCatalog.Models);
    }

    [Fact]
    public void Public_vehicle_response_excludes_internal_pricing_fields()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            CustomerId = Guid.NewGuid(),
            PurchasePrice = 42000m,
            AdditionalCharges = 600m,
            RefurbishmentTotal = 3500m,
            CommissionTotal = 1200m,
            SellingPrice = 58000m
        };

        var result = PublicInventory.ToResponse(vehicle);

        Assert.Equal(vehicle.Id, result.Id);
        Assert.Equal(vehicle.PlateNumber, result.PlateNumber);
        Assert.Equal(vehicle.SellingPrice, result.SellingPrice);
        Assert.DoesNotContain(result.GetType().GetProperties(), property => property.Name is "PurchasePrice" or "AdditionalCharges" or "RefurbishmentTotal" or "CommissionTotal" or "IsPublic");
    }

    [Fact]
    public void Public_vehicle_detail_response_includes_only_the_marketing_description()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            PublicDescriptionMarkdown = "## Ready stock\n\n- Reverse camera",
            PurchasePrice = 42000m,
            CommissionTotal = 1200m
        };

        var result = PublicInventory.ToDetailResponse(vehicle);

        Assert.Equal(vehicle.PublicDescriptionMarkdown, result.DescriptionMarkdown);
        Assert.DoesNotContain(result.GetType().GetProperties(), property => property.Name is "PurchasePrice" or "CommissionTotal" or "IsPublic");
    }

    [Fact]
    public void Backoffice_vehicle_lookup_includes_invoice_prefill_but_excludes_cost_and_margin_fields()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            PurchasePrice = 42000m,
            AdditionalCharges = 600m,
            RefurbishmentTotal = 3500m,
            CommissionTotal = 1200m,
            SellingPrice = 58000m
        };

        var result = BackOfficeVehicleLookup.ToResponse(vehicle);

        Assert.Equal(vehicle.Id, result.Id);
        Assert.Equal(vehicle.PlateNumber, result.PlateNumber);
        Assert.Equal(vehicle.Make, result.Make);
        Assert.Equal(vehicle.Model, result.Model);
        Assert.Equal(vehicle.Year, result.Year);
        Assert.Equal(vehicle.Status, result.Status);
        Assert.Equal(vehicle.CustomerId, result.CustomerId);
        Assert.Equal(vehicle.SellingPrice, result.SellingPrice);
        Assert.Equal(vehicle.AdditionalCharges, result.AdditionalCharges);
        Assert.DoesNotContain(result.GetType().GetProperties(), property => property.Name is "PurchasePrice" or "RefurbishmentTotal" or "CommissionTotal" or "IsPublic");
    }

    [Fact]
    public void Finance_settlement_draft_includes_only_the_intake_values_needed_for_review()
    {
        var ownerId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            OwnerId = ownerId,
            PurchasePrice = 42000m,
            SellingPrice = 58000m,
            CommissionTotal = 1200m
        };

        var result = FinanceSettlementDraft.ToResponse(vehicle);

        Assert.Equal(vehicle.Id, result.VehicleId);
        Assert.Equal(ownerId, result.OwnerId);
        Assert.Equal(42000m, result.PurchasePrice);
        Assert.DoesNotContain(result.GetType().GetProperties(), property => property.Name is "SellingPrice" or "CommissionTotal" or "CustomerId");
    }

    [Fact]
    public void Customer_profile_uses_the_canonical_customer_id_and_scopes_sensitive_sections_by_role()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789", IcNumber = "900101-01-1234", Email = "ali@example.test", Address = "Demo address" };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = customer.Id, PlateNumber = "WXY1234" };
        var loan = new LoanApplication { CustomerId = customer.Id, VehicleId = vehicle.Id, Status = LoanStatus.Pending };
        var delivery = new DeliverySchedule { VehicleId = vehicle.Id, CustomerId = customer.Id, Pic = "Delivery Team", ScheduledDate = new DateOnly(2026, 8, 20), Status = DeliveryStatus.Scheduled, InsuranceHandled = true };
        var payment = new PaymentRecord { VehicleId = vehicle.Id, NettPrice = 55000m, Status = PaymentStatus.Approved, ReceiptNumber = "R-100" };
        var invoice = new FinanceInvoice { CustomerId = customer.Id, VehicleId = vehicle.Id, PaymentRecordId = payment.Id, InvoiceNumber = "INV-100", Amount = 55000m };
        var handover = new CashHandover { CustomerId = customer.Id, VehicleId = vehicle.Id, PaymentRecordId = payment.Id, Amount = 55000m, CollectedByUserId = "sales-1" };
        var receipt = new OfficialReceipt { CashHandoverId = handover.Id, PaymentRecordId = payment.Id, ReceiptNumber = "YSR-100", Amount = 55000m };
        var documents = new[]
        {
            new DocumentBlob { VehicleId = vehicle.Id, Category = FileCategory.IdentityCard, FileName = "ic.png", MimeType = "image/png", Checksum = "ic" },
            new DocumentBlob { VehicleId = vehicle.Id, CustomerId = customer.Id, OwnershipType = DocumentOwnershipType.Buyer, Category = FileCategory.LoanOriginalDocument, FileName = "loan-original.pdf", MimeType = "application/pdf", Checksum = "loan-original" },
            new DocumentBlob { VehicleId = vehicle.Id, CustomerId = customer.Id, DeliveryScheduleId = delivery.Id, OwnershipType = DocumentOwnershipType.Buyer, Category = FileCategory.Policy, FileName = "policy.pdf", MimeType = "application/pdf", Checksum = "policy" }
        };
        var lead = new Lead { CustomerId = customer.Id, VehicleId = vehicle.Id, CustomerName = customer.Name, Phone = customer.Phone };

        var deliveryProfile = CustomerProfileFactory.Create(customer, ["Delivery"], [vehicle], [loan], [delivery], [payment], [invoice], [handover], [receipt], documents, [lead]);
        var financeProfile = CustomerProfileFactory.Create(customer, ["Finance"], [vehicle], [loan], [delivery], [payment], [invoice], [handover], [receipt], documents, [lead]);
        var salesProfile = CustomerProfileFactory.Create(customer, ["Sales"], [vehicle], [loan], [delivery], [payment], [invoice], [handover], [receipt], documents, [lead]);
        var loanProfile = CustomerProfileFactory.Create(customer, ["Loan"], [vehicle], [loan], [delivery], [payment], [invoice], [handover], [receipt], documents, [lead]);

        Assert.Equal(customer.Id, deliveryProfile.Contact.Id);
        Assert.Equal(customer.Name, deliveryProfile.Contact.Name);
        Assert.Equal(customer.Phone, deliveryProfile.Contact.Phone);
        Assert.Null(deliveryProfile.Contact.IcNumber);
        Assert.Null(deliveryProfile.Contact.Email);
        Assert.Empty(deliveryProfile.Loans);
        Assert.Single(deliveryProfile.Deliveries);
        Assert.Empty(deliveryProfile.Payments);
        Assert.Empty(deliveryProfile.Enquiries);
        Assert.Single(deliveryProfile.Documents);
        Assert.Equal(FileCategory.Policy, deliveryProfile.Documents[0].Category);
        Assert.Contains(deliveryProfile.MissingDocuments, item => item.Category == FileCategory.RoadTaxReceipt);

        Assert.Equal(customer.IcNumber, financeProfile.Contact.IcNumber);
        Assert.Single(financeProfile.Payments);
        Assert.Single(financeProfile.Invoices);
        Assert.Single(financeProfile.OfficialReceipts);
        Assert.Empty(financeProfile.Deliveries);
        Assert.Empty(financeProfile.Documents);
        Assert.Empty(financeProfile.Enquiries);
        Assert.Single(salesProfile.Loans);
        Assert.Contains(loanProfile.Documents, document => document.Category == FileCategory.LoanOriginalDocument);
        Assert.Equal("CurrentBuyer", Assert.Single(salesProfile.Vehicles).Relationship);
    }

    [Fact]
    public void Customer_profile_finance_and_missing_documents_keep_collection_and_workflow_provenance()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan" };
        var vehicle = VehicleSeed.Available(false) with { CustomerId = customer.Id };
        var payment = new PaymentRecord
        {
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            NettPrice = 100m,
            FinanceWorkflowVersion = 2
        };
        var invoice = new FinanceInvoice { PaymentRecordId = payment.Id, VehicleId = vehicle.Id, CustomerId = customer.Id, Amount = 100m };
        var collection = new CollectionTransaction { PaymentRecordId = payment.Id, Amount = 40m, Status = CollectionStatus.Reconciled };
        var pending = new CollectionTransaction { PaymentRecordId = payment.Id, Amount = 20m, Status = CollectionStatus.Pending };
        var collectionReceipt = new OfficialReceipt
        {
            CollectionTransactionId = collection.Id,
            PaymentRecordId = payment.Id,
            ReceiptNumber = "COL-1",
            Amount = 40m,
            IsVoided = true
        };
        var cashCollection = new CollectionTransaction { PaymentRecordId = payment.Id, Amount = 10m, Status = CollectionStatus.Reversed };
        var handover = new CashHandover { CustomerId = customer.Id, VehicleId = vehicle.Id, PaymentRecordId = payment.Id, CollectionTransactionId = cashCollection.Id, Amount = 10m };
        var legacyReceipt = new OfficialReceipt { CashHandoverId = handover.Id, PaymentRecordId = payment.Id, ReceiptNumber = "CASH-1", Amount = 10m };
        var rejectedLoan = new LoanApplication { CustomerId = customer.Id, VehicleId = vehicle.Id, Status = LoanStatus.Rejected };
        var activeLoan = new LoanApplication { CustomerId = customer.Id, VehicleId = vehicle.Id, Status = LoanStatus.Pending };
        var cancelledDelivery = new DeliverySchedule { CustomerId = customer.Id, VehicleId = vehicle.Id, Status = DeliveryStatus.Cancelled, Pic = "Delivery" };
        var activeDelivery = new DeliverySchedule { CustomerId = customer.Id, VehicleId = vehicle.Id, Status = DeliveryStatus.Scheduled, Pic = "Delivery" };

        var profile = CustomerProfileFactory.Create(
            customer,
            ["BossAdmin"],
            [vehicle],
            [rejectedLoan, activeLoan],
            [cancelledDelivery, activeDelivery],
            [payment],
            [invoice],
            [handover],
            [collectionReceipt, legacyReceipt],
            [],
            [],
            [collection, pending, cashCollection]);

        var paymentView = Assert.Single(profile.Payments);
        Assert.Equal(40m, paymentView.CollectedAmount);
        Assert.Equal(60m, paymentView.BalanceAmount);
        Assert.Equal(ReceivableStatus.PartiallyPaid, paymentView.ReceivableStatus);
        Assert.Equal(2, profile.OfficialReceipts.Count);
        Assert.Contains(profile.OfficialReceipts, receipt => receipt.CollectionTransactionId == collection.Id && receipt.CashHandoverId is null && receipt.IsVoided && receipt.CollectionStatus == CollectionStatus.Reconciled);
        Assert.Contains(profile.OfficialReceipts, receipt => receipt.CashHandoverId == handover.Id && receipt.CollectionTransactionId is null && receipt.CollectionStatus == CollectionStatus.Reversed);

        var rejectedLoanRequirements = profile.MissingDocuments.Where(item => item.SourceRecordId == rejectedLoan.Id && item.SourceModule == "Loans").ToList();
        Assert.NotEmpty(rejectedLoanRequirements);
        Assert.All(rejectedLoanRequirements, item => Assert.False(item.IsActiveBlocker));
        var activeLoanRequirements = profile.MissingDocuments.Where(item => item.SourceRecordId == activeLoan.Id && item.SourceModule == "Loans").ToList();
        Assert.NotEmpty(activeLoanRequirements);
        Assert.All(activeLoanRequirements, item => Assert.True(item.IsActiveBlocker));
        var cancelledDeliveryRequirements = profile.MissingDocuments.Where(item => item.SourceRecordId == cancelledDelivery.Id && item.SourceModule == "Delivery").ToList();
        Assert.NotEmpty(cancelledDeliveryRequirements);
        Assert.All(cancelledDeliveryRequirements, item => Assert.False(item.IsActiveBlocker));
        var activeDeliveryRequirements = profile.MissingDocuments.Where(item => item.SourceRecordId == activeDelivery.Id && item.SourceModule == "Delivery").ToList();
        Assert.NotEmpty(activeDeliveryRequirements);
        Assert.All(activeDeliveryRequirements, item => Assert.True(item.IsActiveBlocker));
        Assert.All(profile.MissingDocuments.Where(item => item.SourceModule == "Vehicles"), item => Assert.False(item.IsActiveBlocker));
    }

    [Fact]
    public void Customer_profile_keeps_customer_owned_legacy_handover_receipts_without_a_visible_payment()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan" };
        var otherCustomer = new Customer { Id = Guid.NewGuid(), Name = "Bea Lim" };
        var vehicle = VehicleSeed.Available(false) with { CustomerId = customer.Id };
        var customerHandover = new CashHandover
        {
            CustomerId = customer.Id,
            VehicleId = vehicle.Id,
            PaymentRecordId = Guid.NewGuid(),
            Amount = 10m
        };
        var otherHandover = customerHandover with
        {
            Id = Guid.NewGuid(),
            CustomerId = otherCustomer.Id,
            PaymentRecordId = Guid.NewGuid()
        };
        var customerReceipt = new OfficialReceipt
        {
            CashHandoverId = customerHandover.Id,
            PaymentRecordId = customerHandover.PaymentRecordId,
            ReceiptNumber = "CUST-LEGACY",
            Amount = 10m
        };
        var otherReceipt = new OfficialReceipt
        {
            CashHandoverId = otherHandover.Id,
            PaymentRecordId = otherHandover.PaymentRecordId,
            ReceiptNumber = "OTHER-LEGACY",
            Amount = 10m
        };

        var profile = CustomerProfileFactory.Create(
            customer,
            ["Finance"],
            [vehicle],
            [],
            [],
            [],
            [],
            [customerHandover, otherHandover],
            [customerReceipt, otherReceipt],
            [],
            []);

        var receipt = Assert.Single(profile.OfficialReceipts);
        Assert.Equal(customerReceipt.Id, receipt.Id);
        Assert.Equal(customerHandover.Id, receipt.CashHandoverId);
    }

    [Fact]
    public void Customer_profile_does_not_fallback_to_reassigned_vehicle_for_explicit_v2_payment_owner()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Current Buyer" };
        var previousCustomer = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(false) with { CustomerId = customer.Id };
        var payment = new PaymentRecord
        {
            VehicleId = vehicle.Id,
            CustomerId = previousCustomer,
            FinanceWorkflowVersion = 2,
            NettPrice = 100m
        };
        var collection = new CollectionTransaction { PaymentRecordId = payment.Id, Amount = 100m, Status = CollectionStatus.Reconciled };
        var receipt = new OfficialReceipt
        {
            CollectionTransactionId = collection.Id,
            PaymentRecordId = payment.Id,
            ReceiptNumber = "OLD-OWNER",
            Amount = 100m
        };

        var profile = CustomerProfileFactory.Create(
            customer,
            ["Finance"],
            [vehicle],
            [],
            [],
            [payment],
            [],
            [],
            [receipt],
            [],
            [],
            [collection]);

        Assert.Empty(profile.Payments);
        Assert.Empty(profile.OfficialReceipts);
    }

    [Fact]
    public void Customer_profile_keeps_owned_v2_payment_history_after_vehicle_reassignment()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Previous Buyer" };
        var currentCustomer = new Customer { Id = Guid.NewGuid(), Name = "Current Buyer" };
        var vehicle = VehicleSeed.Available(false) with { CustomerId = currentCustomer.Id };
        var payment = new PaymentRecord
        {
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            FinanceWorkflowVersion = 2,
            NettPrice = 100m
        };
        var invoice = new FinanceInvoice
        {
            PaymentRecordId = payment.Id,
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            Amount = 100m
        };
        var collection = new CollectionTransaction
        {
            PaymentRecordId = payment.Id,
            Amount = 40m,
            Status = CollectionStatus.Reconciled
        };
        var receipt = new OfficialReceipt
        {
            CollectionTransactionId = collection.Id,
            PaymentRecordId = payment.Id,
            ReceiptNumber = "REASSIGNED-1",
            Amount = 40m
        };

        var previousProfile = CustomerProfileFactory.Create(
            customer,
            ["Finance"],
            [vehicle],
            [],
            [],
            [payment],
            [invoice],
            [],
            [receipt],
            [],
            [],
            [collection]);
        var currentProfile = CustomerProfileFactory.Create(
            currentCustomer,
            ["Finance"],
            [vehicle],
            [],
            [],
            [payment],
            [invoice],
            [],
            [receipt],
            [],
            [],
            [collection]);

        var paymentView = Assert.Single(previousProfile.Payments);
        Assert.Equal(40m, paymentView.CollectedAmount);
        Assert.Equal(60m, paymentView.BalanceAmount);
        Assert.Single(previousProfile.OfficialReceipts);
        Assert.Empty(currentProfile.Payments);
        Assert.Empty(currentProfile.OfficialReceipts);
    }

    [Fact]
    public async Task Customer_profile_payment_candidate_query_keeps_owned_invoice_and_explicit_v2_owner_after_reassignment()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var customerId = Guid.NewGuid();
        var currentCustomerId = Guid.NewGuid();
        var reassignedVehicle = VehicleSeed.Available(false) with { CustomerId = currentCustomerId };
        var ownerOnlyVehicle = VehicleSeed.Available(false) with { CustomerId = null, PlateNumber = "OWNERONLY" };
        var unrelatedVehicle = VehicleSeed.Available(false) with { CustomerId = null, PlateNumber = "UNRELATED" };
        var invoicePayment = new PaymentRecord { VehicleId = reassignedVehicle.Id, CustomerId = customerId, FinanceWorkflowVersion = 2, NettPrice = 100m };
        var ownerOnlyPayment = new PaymentRecord { VehicleId = ownerOnlyVehicle.Id, CustomerId = customerId, FinanceWorkflowVersion = 2, NettPrice = 200m };
        var unrelatedPayment = new PaymentRecord { VehicleId = unrelatedVehicle.Id, CustomerId = Guid.NewGuid(), FinanceWorkflowVersion = 2, NettPrice = 300m };
        db.Vehicles.AddRange(reassignedVehicle, ownerOnlyVehicle, unrelatedVehicle);
        db.PaymentRecords.AddRange(invoicePayment, ownerOnlyPayment, unrelatedPayment);
        db.FinanceInvoices.Add(new FinanceInvoice { PaymentRecordId = invoicePayment.Id, VehicleId = reassignedVehicle.Id, CustomerId = customerId, Amount = 100m });
        await db.SaveChangesAsync();

        var customerCandidates = await CustomerProfileFinanceRules.QueryPaymentCandidates(
            db.PaymentRecords.AsNoTracking(),
            db.FinanceInvoices.AsNoTracking(),
            customerId,
            []).ToListAsync();
        var currentCustomerCandidates = await CustomerProfileFinanceRules.QueryPaymentCandidates(
            db.PaymentRecords.AsNoTracking(),
            db.FinanceInvoices.AsNoTracking(),
            currentCustomerId,
            [reassignedVehicle.Id]).ToListAsync();

        Assert.Equal(new[] { invoicePayment.Id, ownerOnlyPayment.Id }.Order(), customerCandidates.Select(payment => payment.Id).Order());
        Assert.Empty(currentCustomerCandidates);
    }

    [Fact]
    public void Customer_profile_includes_an_unassigned_vehicle_linked_by_loan_without_cross_linking_other_customers()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var otherCustomer = new Customer { Id = Guid.NewGuid(), Name = "Bea Lim", Phone = "0198765432" };
        var legacyVehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = null, PlateNumber = "WXY1234" };
        var otherVehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = otherCustomer.Id, PlateNumber = "ABC5678" };
        var legacyLoan = new LoanApplication { CustomerId = customer.Id, VehicleId = legacyVehicle.Id, Status = LoanStatus.Draft };
        var profile = CustomerProfileFactory.Create(
            customer,
            ["BossAdmin"],
            [legacyVehicle, otherVehicle],
            [legacyLoan],
            [new DeliverySchedule { VehicleId = legacyVehicle.Id, Pic = "Delivery", ScheduledDate = new DateOnly(2026, 8, 20) }, new DeliverySchedule { VehicleId = otherVehicle.Id, Pic = "Delivery", ScheduledDate = new DateOnly(2026, 8, 21) }],
            [new PaymentRecord { VehicleId = legacyVehicle.Id }, new PaymentRecord { VehicleId = otherVehicle.Id }],
            [],
            [],
            [],
            [new DocumentBlob { VehicleId = legacyVehicle.Id, Category = FileCategory.Voc }, new DocumentBlob { VehicleId = otherVehicle.Id, Category = FileCategory.Voc }],
            []);

        Assert.Equal([legacyVehicle.Id], profile.Vehicles.Select(vehicle => vehicle.Id));
        Assert.Equal("LegacyLoanInference", Assert.Single(profile.Vehicles).Relationship);
        Assert.Equal([legacyVehicle.Id], profile.Deliveries.Select(delivery => delivery.VehicleId));
        Assert.Equal("LegacyVehicleInference", Assert.Single(profile.Deliveries).Relationship);
        Assert.Empty(profile.Payments);
        Assert.Equal([legacyVehicle.Id], profile.Documents.Select(document => document.VehicleId));
    }

    [Fact]
    public void Customer_profile_excludes_an_unassigned_vehicle_with_loans_for_multiple_customers()
    {
        var firstCustomer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var secondCustomer = new Customer { Id = Guid.NewGuid(), Name = "Bea Lim", Phone = "0198765432" };
        var legacyVehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = null };
        var firstLoan = new LoanApplication { CustomerId = firstCustomer.Id, VehicleId = legacyVehicle.Id, Status = LoanStatus.Draft };
        var secondLoan = new LoanApplication { CustomerId = secondCustomer.Id, VehicleId = legacyVehicle.Id, Status = LoanStatus.Draft };

        var firstProfile = CustomerProfileFactory.Create(firstCustomer, ["BossAdmin"], [legacyVehicle], [firstLoan, secondLoan], [], [], [], [], [], [], []);
        var secondProfile = CustomerProfileFactory.Create(secondCustomer, ["BossAdmin"], [legacyVehicle], [firstLoan, secondLoan], [], [], [], [], [], [], []);

        Assert.Empty(firstProfile.Vehicles);
        Assert.Empty(firstProfile.Loans);
        Assert.Empty(secondProfile.Vehicles);
        Assert.Empty(secondProfile.Loans);
    }

    [Fact]
    public void Customer_profile_keeps_historical_delivery_but_isolates_payments_and_invoices_after_buyer_change()
    {
        var firstCustomer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var secondCustomer = new Customer { Id = Guid.NewGuid(), Name = "Bea Lim", Phone = "0198765432" };
        var vehicle = VehicleSeed.Available(false) with { CustomerId = secondCustomer.Id, PlateNumber = "HISTORY1" };
        var historicalDelivery = new DeliverySchedule
        {
            VehicleId = vehicle.Id,
            CustomerId = firstCustomer.Id,
            Pic = "Delivery One",
            Status = DeliveryStatus.Released,
            ScheduledDate = new DateOnly(2026, 8, 20)
        };
        var firstPayment = new PaymentRecord { VehicleId = vehicle.Id, InvoiceNumber = "A-100" };
        var secondPayment = new PaymentRecord { Id = Guid.NewGuid(), VehicleId = vehicle.Id, InvoiceNumber = "B-100" };
        var secondOrphanPayment = new PaymentRecord { Id = Guid.NewGuid(), VehicleId = vehicle.Id };
        var firstInvoice = new FinanceInvoice { CustomerId = firstCustomer.Id, VehicleId = vehicle.Id, PaymentRecordId = firstPayment.Id, InvoiceNumber = "A-100" };
        var secondInvoice = new FinanceInvoice { CustomerId = secondCustomer.Id, VehicleId = vehicle.Id, PaymentRecordId = secondPayment.Id, InvoiceNumber = "B-100" };
        var firstEvidence = new DocumentBlob
        {
            VehicleId = vehicle.Id,
            CustomerId = firstCustomer.Id,
            DeliveryScheduleId = historicalDelivery.Id,
            OwnershipType = DocumentOwnershipType.Buyer,
            Category = FileCategory.Policy
        };

        var firstProfile = CustomerProfileFactory.Create(
            firstCustomer,
            ["BossAdmin"],
            [vehicle],
            [],
            [historicalDelivery],
            [firstPayment, secondPayment, secondOrphanPayment],
            [firstInvoice, secondInvoice],
            [],
            [],
            [firstEvidence],
            []);
        var secondProfile = CustomerProfileFactory.Create(
            secondCustomer,
            ["BossAdmin"],
            [vehicle],
            [],
            [historicalDelivery],
            [firstPayment, secondPayment, secondOrphanPayment],
            [firstInvoice, secondInvoice],
            [],
            [],
            [firstEvidence],
            []);

        Assert.Equal([vehicle.Id], firstProfile.Vehicles.Select(item => item.Id));
        Assert.Equal("DeliveryHistory", Assert.Single(firstProfile.Vehicles).Relationship);
        Assert.Equal([historicalDelivery.Id], firstProfile.Deliveries.Select(item => item.Id));
        Assert.Equal("ConfirmedCustomer", Assert.Single(firstProfile.Deliveries).Relationship);
        Assert.Equal([firstPayment.Id], firstProfile.Payments.Select(item => item.Id));
        Assert.Equal("InvoiceOwner", Assert.Single(firstProfile.Payments).Relationship);
        Assert.Equal([firstInvoice.Id], firstProfile.Invoices.Select(item => item.Id));
        Assert.Equal([firstEvidence.Id], firstProfile.Documents.Select(item => item.Id));
        Assert.Equal(new[] { secondPayment.Id, secondOrphanPayment.Id }.Order(), secondProfile.Payments.Select(item => item.Id).Order());
        Assert.Equal("InvoiceOwner", secondProfile.Payments.Single(item => item.Id == secondPayment.Id).Relationship);
        Assert.Equal("VehicleHistoryInference", secondProfile.Payments.Single(item => item.Id == secondOrphanPayment.Id).Relationship);
        Assert.Equal([secondInvoice.Id], secondProfile.Invoices.Select(item => item.Id));
        Assert.Empty(secondProfile.Deliveries);
        Assert.Empty(secondProfile.Documents);
    }

    [Fact]
    public void Customer_profile_scopes_voc_reminders_to_each_linked_vehicle()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var vehicleWithVoc = VehicleSeed.Available(publicVisible: false) with { CustomerId = customer.Id, PlateNumber = "WXY1234" };
        var vehicleMissingVoc = VehicleSeed.Available(publicVisible: false) with { CustomerId = customer.Id, PlateNumber = "ABC5678" };

        var profile = CustomerProfileFactory.Create(
            customer,
            ["Sales"],
            [vehicleWithVoc, vehicleMissingVoc],
            [],
            [],
            [],
            [],
            [],
            [],
            [new DocumentBlob { VehicleId = vehicleWithVoc.Id, Category = FileCategory.Voc }],
            []);

        var vocReminders = profile.MissingDocuments.Where(item => item.Category == FileCategory.Voc).ToList();
        var reminder = Assert.Single(vocReminders);
        Assert.Equal(vehicleMissingVoc.Id, reminder.VehicleId);
    }

    [Fact]
    public void Customer_profile_options_keep_duplicate_names_distinct_by_id()
    {
        var first = new Customer { Id = Guid.NewGuid(), Name = "Alex Lim", Phone = "0111111111" };
        var second = new Customer { Id = Guid.NewGuid(), Name = "Alex Lim", Phone = "0222222222" };

        var options = CustomerProfileFactory.CreateOptions([first, second]);

        Assert.Equal(2, options.Count);
        Assert.Contains(options, option => option.Id == first.Id && option.Name == "Alex Lim" && option.Phone == first.Phone);
        Assert.Contains(options, option => option.Id == second.Id && option.Name == "Alex Lim" && option.Phone == second.Phone);
    }

    [Fact]
    public void Lead_capture_requires_customer_contact_and_vehicle()
    {
        var request = new LeadRequest(Guid.NewGuid(), "Ali Tan", "0123456789", "Trade-in question", " /vehicles/abc?utm_source=fb ", " https://example.test/ad ", " utm_source=fb ");

        var lead = LeadCapture.Create(request);

        Assert.Equal(request.VehicleId, lead.VehicleId);
        Assert.Equal("Ali Tan", lead.CustomerName);
        Assert.Equal("0123456789", lead.Phone);
        Assert.Equal("/vehicles/abc?utm_source=fb", lead.SourcePage);
        Assert.Equal("https://example.test/ad", lead.SourceReferrer);
        Assert.Equal("utm_source=fb", lead.SourceCampaign);
        Assert.Equal(LeadStatus.New, lead.Status);
    }

    [Fact]
    public void Public_lead_validation_requires_visible_available_vehicle()
    {
        var vehicleId = Guid.NewGuid();
        var request = new LeadRequest(vehicleId, "Ali Tan", "0123456789", "Trade-in question");
        var vehicles = new[]
        {
            VehicleSeed.Available(publicVisible: false) with { Id = vehicleId },
            VehicleSeed.Available(publicVisible: true)
        };

        var result = WorkflowReferenceRules.ValidatePublicLead(request, vehicles);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_not_public");
    }

    [Fact]
    public void Public_lead_validation_rejects_unapproved_vehicle()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with { BossConfirmed = false };
        var request = new LeadRequest(vehicle.Id, "Ali Tan", "0123456789", "Trade-in question");

        var result = WorkflowReferenceRules.ValidatePublicLead(request, [vehicle]);

        Assert.Contains(result.Errors, error => error.Code == "vehicle_not_public");
    }

    [Fact]
    public void Public_lead_validation_requires_customer_name_and_phone()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var request = new LeadRequest(vehicle.Id, " ", "", "Trade-in question");

        var result = WorkflowReferenceRules.ValidatePublicLead(request, [vehicle]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "customer_name_required");
        Assert.Contains(result.Errors, error => error.Code == "phone_required");
    }

    [Fact]
    public void Public_contact_enquiry_requires_customer_contact_and_message()
    {
        var request = new ContactEnquiryRequest(" Ali Tan ", " 0123456789 ", " Trade-in question ", " /contact ");

        var validation = WorkflowReferenceRules.ValidatePublicContactEnquiry(request);
        var lead = LeadCapture.CreateContactEnquiry(request);

        Assert.True(validation.IsValid);
        Assert.Equal(Guid.Empty, lead.VehicleId);
        Assert.Equal("Ali Tan", lead.CustomerName);
        Assert.Equal("0123456789", lead.Phone);
        Assert.Equal("Trade-in question", lead.Message);
        Assert.Equal("/contact", lead.SourcePage);
    }

    [Fact]
    public void Public_contact_enquiry_validation_requires_customer_contact_and_message()
    {
        var result = WorkflowReferenceRules.ValidatePublicContactEnquiry(new ContactEnquiryRequest(" ", "", " "));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "customer_name_required");
        Assert.Contains(result.Errors, error => error.Code == "phone_required");
        Assert.Contains(result.Errors, error => error.Code == "message_required");
    }

    [Fact]
    public void Showroom_enquiry_captures_a_general_lead_with_a_server_owned_qr_source()
    {
        var request = new ShowroomEnquiryRequest(" SUV ", " Toyota ", " Harrier ", " RM50k–RM80k ", " Ali Tan ", " 0123456789 ", " ali@example.com ");

        var validation = WorkflowReferenceRules.ValidateShowroomEnquiry(request);
        var lead = LeadCapture.CreateShowroomEnquiry(request);

        Assert.True(validation.IsValid);
        Assert.Equal(Guid.Empty, lead.VehicleId);
        Assert.Equal("Ali Tan", lead.CustomerName);
        Assert.Equal("0123456789", lead.Phone);
        Assert.Equal("in-store-qr", lead.SourceCampaign);
        Assert.Equal("/showroom-enquiry", lead.SourcePage);
        Assert.Contains("Vehicle type: SUV", lead.Message);
        Assert.Contains("Email: ali@example.com", lead.Message);
    }

    [Fact]
    public void Showroom_enquiry_rejects_invalid_choices_and_contact_details()
    {
        var result = WorkflowReferenceRules.ValidateShowroomEnquiry(new ShowroomEnquiryRequest("Coupe", "", "", "Any budget", "", "", "not-an-email"));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_type_invalid");
        Assert.Contains(result.Errors, error => error.Code == "budget_range_invalid");
        Assert.Contains(result.Errors, error => error.Code == "customer_name_required");
        Assert.Contains(result.Errors, error => error.Code == "phone_required");
        Assert.Contains(result.Errors, error => error.Code == "email_invalid");
    }

    [Fact]
    public void Public_contact_enquiry_message_is_limited_to_2000_characters()
    {
        var result = WorkflowReferenceRules.ValidatePublicContactEnquiry(new ContactEnquiryRequest("Ali Tan", "0123456789", new string('x', 2001)));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "message_too_long");
    }

    [Fact]
    public void Backoffice_lead_validation_requires_customer_name_phone_and_vehicle()
    {
        var lead = new Lead
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            CustomerName = " ",
            Phone = "",
            Status = LeadStatus.Contacted
        };

        var result = LeadRules.ValidateBackOfficeLead(lead, [VehicleSeed.Available(publicVisible: true)], []);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "customer_name_required");
        Assert.Contains(result.Errors, error => error.Code == "phone_required");
        Assert.Contains(result.Errors, error => error.Code == "vehicle_not_found");
    }

    [Fact]
    public void Backoffice_lead_validation_rejects_unknown_customer_link()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var lead = new Lead
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicle.Id,
            CustomerId = Guid.NewGuid(),
            CustomerName = "Ali Tan",
            Phone = "0123456789",
            Status = LeadStatus.Contacted
        };

        var result = LeadRules.ValidateBackOfficeLead(lead, [vehicle], []);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "customer_not_found");
    }

    [Fact]
    public void Sold_lead_requires_the_confirmed_vehicle_buyer_before_sales_attribution()
    {
        var buyer = new Customer { Id = Guid.NewGuid(), Name = "Confirmed buyer", Phone = "0000000000" };
        var otherBuyer = new Customer { Id = Guid.NewGuid(), Name = "Other enquiry", Phone = "0000000001" };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = buyer.Id };
        var lead = new Lead
        {
            Id = Guid.NewGuid(), VehicleId = vehicle.Id, CustomerId = buyer.Id,
            CustomerName = buyer.Name, Phone = buyer.Phone, Status = LeadStatus.Closed,
            ClosureOutcome = LeadClosureOutcome.Sold, TakenByUserId = "sales-1"
        };

        Assert.True(LeadRules.ValidateBackOfficeLead(lead, [vehicle], [buyer, otherBuyer]).IsValid);
        foreach (var invalid in new[] { lead with { CustomerId = otherBuyer.Id }, lead with { CustomerId = null } })
        {
            var result = LeadRules.ValidateBackOfficeLead(invalid, [vehicle], [buyer, otherBuyer]);
            Assert.Contains(result.Errors, error => error.Code == "lead_buyer_mismatch");
        }
        var unassigned = LeadRules.ValidateBackOfficeLead(lead, [vehicle with { CustomerId = null }], [buyer]);
        Assert.Contains(unassigned.Errors, error => error.Code == "lead_buyer_mismatch");
        Assert.True(LeadRules.ValidateBackOfficeLead(lead with { CustomerId = otherBuyer.Id, ClosureOutcome = LeadClosureOutcome.Lost }, [vehicle], [buyer, otherBuyer]).IsValid);
    }

    [Fact]
    public void Backoffice_lead_status_change_requires_original_taker()
    {
        var existing = new Lead
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            CustomerName = "Ali Tan",
            Phone = "0123456789",
            Status = LeadStatus.Contacted,
            TakenByUserId = "staff-1",
            TakenByName = "Jason Tan",
            TakenAt = DateTime.UtcNow.AddHours(-1)
        };
        var incoming = existing with { Status = LeadStatus.Closed };

        var result = LeadRules.ValidateStatusOwner(existing, incoming, "staff-2");

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "lead_assignee_required");
    }

    [Fact]
    public void Backoffice_lead_status_change_allows_original_taker()
    {
        var existing = new Lead
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            CustomerName = "Ali Tan",
            Phone = "0123456789",
            Status = LeadStatus.Contacted,
            TakenByUserId = "staff-1",
            TakenByName = "Jason Tan",
            TakenAt = DateTime.UtcNow.AddHours(-1)
        };
        var incoming = existing with { Status = LeadStatus.Closed };

        var result = LeadRules.ValidateStatusOwner(existing, incoming, "staff-1");

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Backoffice_lead_update_assigns_first_taker_on_status_change()
    {
        var createdAt = DateTime.UtcNow.AddDays(-2);
        var existing = new Lead
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            CustomerName = "Ali Tan",
            Phone = "0123456789",
            Status = LeadStatus.New,
            CreatedAt = createdAt,
            SourcePage = "/vehicles/vehicle-1",
            SourceReferrer = "https://example.test/",
            SourceCampaign = "utm_source=facebook",
            VehicleBudget = 48000,
            BudgetSearchDate = new DateOnly(2026, 11, 18)
        };
        var incoming = existing with { Status = LeadStatus.Contacted, VehicleBudget = null, BudgetSearchDate = null };
        var takenAt = DateTime.UtcNow;

        var result = LeadRules.ApplyBackOfficeUpdate(existing, incoming, "staff-1", "Jason Tan", takenAt);

        Assert.Equal(LeadStatus.Contacted, result.Status);
        Assert.Equal(createdAt, result.CreatedAt);
        Assert.Equal("/vehicles/vehicle-1", result.SourcePage);
        Assert.Equal("https://example.test/", result.SourceReferrer);
        Assert.Equal("utm_source=facebook", result.SourceCampaign);
        Assert.Equal(48000, result.VehicleBudget);
        Assert.Equal(new DateOnly(2026, 11, 18), result.BudgetSearchDate);
        Assert.Equal("staff-1", result.TakenByUserId);
        Assert.Equal("Jason Tan", result.TakenByName);
        Assert.Equal(takenAt, result.TakenAt);
    }

    [Fact]
    public void Backoffice_lead_update_clears_taker_when_released_to_new()
    {
        var existing = new Lead
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            CustomerName = "Ali Tan",
            Phone = "0123456789",
            Status = LeadStatus.Contacted,
            TakenByUserId = "staff-1",
            TakenByName = "Jason Tan",
            TakenAt = DateTime.UtcNow.AddHours(-1)
        };
        var incoming = existing with { Status = LeadStatus.New };

        var result = LeadRules.ApplyBackOfficeUpdate(existing, incoming, "staff-1", "Jason Tan", DateTime.UtcNow);

        Assert.Equal(LeadStatus.New, result.Status);
        Assert.Null(result.TakenByUserId);
        Assert.Null(result.TakenByName);
        Assert.Null(result.TakenAt);
    }

    [Fact]
    public void Customer_validation_requires_name_and_phone()
    {
        var customer = new Customer { Name = " ", Phone = "" };

        var result = ContactRules.ValidateCustomer(customer);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "customer_name_required");
        Assert.Contains(result.Errors, error => error.Code == "customer_phone_required");
    }

    [Fact]
    public void Customer_validation_rejects_duplicate_phone()
    {
        var existing = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var incoming = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan 2", Phone = " 012-345 6789 " };

        var result = ContactRules.ValidateUniqueCustomerPhone(incoming, [existing]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "duplicate_customer_phone");
    }

    [Fact]
    public void Customer_validation_allows_update_with_same_phone_on_same_record()
    {
        var customerId = Guid.NewGuid();
        var existing = new Customer { Id = customerId, Name = "Ali Tan", Phone = "0123456789" };
        var incoming = existing with { Name = "Ali Tan Updated", Phone = " 012-345 6789 " };

        var result = ContactRules.ValidateUniqueCustomerPhone(incoming, [existing]);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Customer_validation_rejects_duplicate_ic_regardless_of_separators()
    {
        var existing = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789", IcNumber = "900101-01-1234" };
        var incoming = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan 2", Phone = "0198765432", IcNumber = "900101011234" };

        var result = ContactRules.ValidateUniqueCustomerIcNumber(incoming, [existing]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "duplicate_customer_ic");
    }

    [Fact]
    public void Owner_validation_requires_name_and_phone()
    {
        var owner = new Owner { Name = "", Phone = " " };

        var result = ContactRules.ValidateOwner(owner);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "owner_name_required");
        Assert.Contains(result.Errors, error => error.Code == "owner_phone_required");
    }

    [Fact]
    public void Owner_validation_rejects_duplicate_phone()
    {
        var existing = new Owner { Id = Guid.NewGuid(), Name = "Mr Tan", Phone = "0123456789" };
        var incoming = new Owner { Id = Guid.NewGuid(), Name = "Mr Tan 2", Phone = " 012-345 6789 " };

        var result = ContactRules.ValidateUniqueOwnerPhone(incoming, [existing]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "duplicate_owner_phone");
    }

    [Fact]
    public void Owner_validation_allows_update_with_same_phone_on_same_record()
    {
        var ownerId = Guid.NewGuid();
        var existing = new Owner { Id = ownerId, Name = "Mr Tan", Phone = "0123456789" };
        var incoming = existing with { Name = "Mr Tan Updated", Phone = " 012-345 6789 " };

        var result = ContactRules.ValidateUniqueOwnerPhone(incoming, [existing]);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Hr_payslip_uses_working_days_for_daily_salary_and_unpaid_leave()
    {
        var profile = new HrPayrollProfile
        {
            StaffUserId = "staff-1",
            MonthlyBaseSalary = 2200m,
            OvertimeHours = 2m,
            OvertimeRate = 15m,
            Allowances = 100m,
            ManualDeductions = 20m
        };
        var period = new HrPayPeriod
        {
            Id = Guid.NewGuid(),
            Name = "June 2026",
            StartDate = new DateOnly(2026, 6, 1),
            EndDate = new DateOnly(2026, 6, 30),
            WorkingDays = 22
        };
        var leave = new HrLeaveRequest
        {
            StaffUserId = "staff-1",
            Type = HrLeaveType.UnpaidLeave,
            Status = HrLeaveStatus.Approved,
            StartDate = new DateOnly(2026, 6, 10),
            EndDate = new DateOnly(2026, 6, 10),
            Days = 1m
        };

        var payslip = HrRules.GeneratePayslip(profile, period, [leave]);

        Assert.Equal(100m, payslip.DailySalary);
        Assert.Equal(100m, payslip.UnpaidLeaveDeduction);
        Assert.Equal(2330m, payslip.GrossPay);
        Assert.Equal(2210m, payslip.NetPay);

        var current = HrRules.GeneratePayslip(profile, period with { StartDate = new(2027, 1, 1), EndDate = new(2027, 1, 31) }, []);
        Assert.Equal(0m, current.OvertimePay);
        Assert.Equal(2300m, current.GrossPay);
        Assert.Equal(2280m, current.NetPay);
    }

    [Fact]
    public void Hr_hourly_payslip_uses_completed_eligible_attendance_with_allowances_and_deductions()
    {
        var profile = new HrPayrollProfile
        {
            StaffUserId = "daily-worker",
            EmploymentType = HrEmploymentType.Hourly,
            HourlyRate = 10m,
            Allowances = 5m,
            ManualDeductions = 3m
        };
        var period = new HrPayPeriod
        {
            Id = Guid.NewGuid(),
            Name = "June 2026",
            StartDate = new DateOnly(2026, 6, 1),
            EndDate = new DateOnly(2026, 6, 30),
            WorkingDays = 22
        };
        var attendance = new[]
        {
            new HrAttendanceRecord { StaffUserId = "daily-worker", AttendanceDate = new DateOnly(2026, 6, 2), Status = HrAttendanceStatus.Present, CheckInAt = new DateTime(2026, 6, 2, 9, 0, 0, DateTimeKind.Utc), CheckOutAt = new DateTime(2026, 6, 2, 17, 0, 0, DateTimeKind.Utc) },
            new HrAttendanceRecord { StaffUserId = "daily-worker", AttendanceDate = new DateOnly(2026, 6, 3), Status = HrAttendanceStatus.Late, CheckInAt = new DateTime(2026, 6, 3, 10, 0, 0, DateTimeKind.Utc), CheckOutAt = new DateTime(2026, 6, 3, 14, 0, 0, DateTimeKind.Utc) },
            new HrAttendanceRecord { StaffUserId = "daily-worker", AttendanceDate = new DateOnly(2026, 6, 4), Status = HrAttendanceStatus.Absent, CheckInAt = new DateTime(2026, 6, 4, 9, 0, 0, DateTimeKind.Utc), CheckOutAt = new DateTime(2026, 6, 4, 18, 0, 0, DateTimeKind.Utc) },
            new HrAttendanceRecord { StaffUserId = "daily-worker", AttendanceDate = new DateOnly(2026, 7, 1), Status = HrAttendanceStatus.Present, CheckInAt = new DateTime(2026, 7, 1, 9, 0, 0, DateTimeKind.Utc), CheckOutAt = new DateTime(2026, 7, 1, 13, 0, 0, DateTimeKind.Utc) }
        };

        var payslip = HrRules.GeneratePayslip(profile, period, [], attendance);

        Assert.Equal(HrEmploymentType.Hourly, payslip.EmploymentType);
        Assert.Equal(12m, payslip.WorkedHours);
        Assert.Equal(120m, payslip.AttendancePay);
        Assert.Equal(125m, payslip.GrossPay);
        Assert.Equal(122m, payslip.NetPay);
    }

    [Fact]
    public void Hr_attendance_network_matches_active_cidr_without_accepting_other_ranges()
    {
        var networks = new[]
        {
            new HrAttendanceNetwork { Label = "Showroom", Cidr = "203.0.113.0/24", IsActive = true },
            new HrAttendanceNetwork { Label = "Old office", Cidr = "198.51.100.0/24", IsActive = false }
        };

        Assert.Equal("Showroom", HrRules.FindMatchingAttendanceNetwork(IPAddress.Parse("203.0.113.42"), networks)?.Label);
        Assert.Null(HrRules.FindMatchingAttendanceNetwork(IPAddress.Parse("198.51.100.42"), networks));
        Assert.Null(HrRules.FindMatchingAttendanceNetwork(IPAddress.Parse("192.0.2.42"), networks));
        Assert.False(HrRules.ValidateAttendanceNetwork(new HrAttendanceNetwork { Label = "Bad", Cidr = "203.0.113.0/99" }).IsValid);
    }

    [Fact]
    public void Hr_attendance_dashboard_counts_people_once_and_only_flags_due_schedules()
    {
        var today = new DateOnly(2026, 11, 23);
        var now = new DateTime(2026, 11, 23, 3, 0, 0, DateTimeKind.Utc);
        var attendance = new[]
        {
            new HrAttendanceRecord { StaffUserId = "checked-in", AttendanceDate = today, CheckInAt = now.AddHours(-2), CheckOutAt = now.AddHours(-1) },
            new HrAttendanceRecord { StaffUserId = "checked-in", AttendanceDate = today, CheckInAt = now.AddMinutes(-30) }
        };
        var schedules = new[]
        {
            new HrWorkSchedule { StaffUserId = "review", AttendanceDate = today, StartAt = now.AddHours(-1), EndAt = now.AddHours(7) },
            new HrWorkSchedule { StaffUserId = "not-due", AttendanceDate = today, StartAt = now.AddHours(1), EndAt = now.AddHours(9) },
            new HrWorkSchedule { StaffUserId = "full-leave", AttendanceDate = today, StartAt = now.AddHours(-1), EndAt = now.AddHours(7) }
        };
        var leaves = new[]
        {
            new HrLeaveRequest { StaffUserId = "full-leave", Status = HrLeaveStatus.Approved, StartDate = today, EndDate = today, StartSession = "AM", EndSession = "PM" },
            new HrLeaveRequest { StaffUserId = "half-leave", Status = HrLeaveStatus.Approved, StartDate = today, EndDate = today, StartSession = "PM", EndSession = "PM" }
        };
        var trips = new[]
        {
            new HrBusinessTrip { StaffUserId = "outstation", Status = HrBusinessTripStatus.Approved, StartDate = today, EndDate = today }
        };

        var result = HrAttendanceAnalytics.BuildDay(today, today, now, attendance, schedules, leaves, trips, new Dictionary<string, string>());

        Assert.Equal(1, result.CheckedIn);
        Assert.Equal(1, result.FullDayLeave);
        Assert.Equal(1, result.Outstation);
        Assert.Equal(1, result.ScheduledReview);
        Assert.True(result.People.Single(person => person.StaffUserId == "review").NeedsCheckInReview);
        Assert.False(result.People.Single(person => person.StaffUserId == "not-due").NeedsCheckInReview);
        Assert.False(result.People.Single(person => person.StaffUserId == "full-leave").NeedsCheckInReview);
        Assert.DoesNotContain(result.People, person => person.StaffUserId == "unscheduled");
    }

    [Fact]
    public void Hr_leave_approval_updates_al_and_mc_balances_only()
    {
        var balance = new HrLeaveBalance { StaffUserId = "staff-1", AnnualLeaveDays = 8m, MedicalLeaveDays = 14m };

        var annual = HrRules.ApplyApprovedLeave(balance, new HrLeaveRequest { StaffUserId = "staff-1", Type = HrLeaveType.AnnualLeave, Status = HrLeaveStatus.Approved, Days = 2m });
        var medical = HrRules.ApplyApprovedLeave(annual, new HrLeaveRequest { StaffUserId = "staff-1", Type = HrLeaveType.MedicalLeave, Status = HrLeaveStatus.Approved, Days = 1m });
        var unpaid = HrRules.ApplyApprovedLeave(medical, new HrLeaveRequest { StaffUserId = "staff-1", Type = HrLeaveType.UnpaidLeave, Status = HrLeaveStatus.Approved, Days = 1m });

        Assert.Equal(6m, unpaid.AnnualLeaveDays);
        Assert.Equal(13m, unpaid.MedicalLeaveDays);
    }

    // Prevent charging MC balances or undercharging payroll when an approved medical request has no MC.
    [Theory]
    [InlineData(3, false, HrLeaveStatus.Approved, HrLeaveType.AnnualLeave, 1, 14, 0)]
    [InlineData(2, false, HrLeaveStatus.Approved, HrLeaveType.AnnualLeave, 0, 14, 0)]
    [InlineData(1.5, false, HrLeaveStatus.Approved, HrLeaveType.UnpaidLeave, 1.5, 14, 200)]
    [InlineData(0, false, HrLeaveStatus.Approved, HrLeaveType.UnpaidLeave, 0, 14, 200)]
    [InlineData(3, true, HrLeaveStatus.Approved, HrLeaveType.MedicalLeave, 3, 12, 0)]
    [InlineData(3, false, HrLeaveStatus.Rejected, HrLeaveType.MedicalLeave, 3, 14, 0)]
    public void Hr_missing_mc_approval_uses_full_annual_balance_or_full_unpaid_leave(
        decimal annual, bool hasMc, HrLeaveStatus status, HrLeaveType expectedType, decimal remainingAnnual, decimal remainingMedical, decimal payrollDeduction)
    {
        var date = new DateOnly(2026, 6, 8);
        var balance = new HrLeaveBalance { StaffUserId = "staff-1", AnnualLeaveDays = annual, MedicalLeaveDays = 14 };
        var request = new HrLeaveRequest { StaffUserId = "staff-1", Type = HrLeaveType.MedicalLeave,
            Status = status, Days = 2, StartDate = date, EndDate = date.AddDays(1), DecisionNotes = "Reviewed" };

        var decided = HrRules.ResolveMedicalLeaveApproval(request, balance, hasMc);
        var updated = HrRules.ApplyApprovedLeave(balance, decided);
        var slip = HrRules.GeneratePayslip(new HrPayrollProfile { StaffUserId = "staff-1", MonthlyBaseSalary = 2000 },
            new HrPayPeriod { StartDate = date, EndDate = date.AddDays(20), WorkingDays = 20 }, [decided]);

        Assert.Equal(expectedType, decided.Type);
        Assert.Equal(remainingAnnual, updated.AnnualLeaveDays);
        Assert.Equal(remainingMedical, updated.MedicalLeaveDays);
        Assert.Equal(payrollDeduction, slip.UnpaidLeaveDeduction);
        Assert.StartsWith("Reviewed", decided.DecisionNotes);
        if (expectedType != HrLeaveType.MedicalLeave) Assert.Contains("without an MC", decided.DecisionNotes);
        Assert.False(HrRules.ValidateLeaveDecision(decided, HrLeaveStatus.Approved).IsValid);
    }

    [Fact]
    public void Hr_missing_mc_without_balance_is_unpaid_and_half_days_use_exact_balance()
    {
        var request = new HrLeaveRequest { StaffUserId = "staff-1", Type = HrLeaveType.MedicalLeave, Status = HrLeaveStatus.Approved, Days = 0.5m };
        Assert.Equal(HrLeaveType.UnpaidLeave, HrRules.ResolveMedicalLeaveApproval(request, null, false).Type);
        var balance = new HrLeaveBalance { StaffUserId = "staff-1", AnnualLeaveDays = 0.5m };
        var decided = HrRules.ResolveMedicalLeaveApproval(request, balance, false);
        Assert.Equal(HrLeaveType.AnnualLeave, decided.Type);
        Assert.Equal(0m, HrRules.ApplyApprovedLeave(balance, decided).AnnualLeaveDays);
    }

    [Theory]
    [InlineData(HrBusinessTripStatus.Pending, -1, false)]
    [InlineData(HrBusinessTripStatus.Approved, -1, false)]
    [InlineData(HrBusinessTripStatus.Pending, 0, true)]
    [InlineData(HrBusinessTripStatus.Approved, 0, true)]
    [InlineData(HrBusinessTripStatus.Pending, 1, true)]
    [InlineData(HrBusinessTripStatus.Approved, 1, true)]
    [InlineData(HrBusinessTripStatus.Rejected, 1, false)]
    [InlineData(HrBusinessTripStatus.Cancelled, 1, false)]
    public void Hr_business_trip_cancellation_preserves_past_and_terminal_records(HrBusinessTripStatus status, int endOffset, bool allowed)
    {
        var today = new DateOnly(2026, 9, 20);
        var trip = new HrBusinessTrip { Status = status, StartDate = today.AddDays(-2), EndDate = today.AddDays(endOffset) };

        var result = HrRules.ValidateBusinessTripCancellation(trip, today);

        Assert.Equal(allowed, result.IsValid);
        if (!allowed) Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Hr_leave_cancellation_only_allows_pending_requests()
    {
        var pending = HrRules.ValidateLeaveCancellation(new HrLeaveRequest { StaffUserId = "staff-1", Status = HrLeaveStatus.Pending, StartDate = new DateOnly(2026, 6, 10), EndDate = new DateOnly(2026, 6, 10), Days = 1m });
        var approved = HrRules.ValidateLeaveCancellation(new HrLeaveRequest { StaffUserId = "staff-1", Status = HrLeaveStatus.Approved, StartDate = new DateOnly(2026, 6, 10), EndDate = new DateOnly(2026, 6, 10), Days = 1m });

        Assert.True(pending.IsValid);
        Assert.False(approved.IsValid);
    }

    [Fact]
    public void Hr_leave_days_use_personal_schedule_and_skip_johor_holidays()
    {
        var start = new DateOnly(2026, 2, 1);
        var scheduled = new[] { start, start.AddDays(1), start.AddDays(2) };
        var holidays = new[] { start.AddDays(1) };

        var days = HrRules.CalculateLeaveDays(start, start.AddDays(2), "AM", "PM", scheduled, holidays);

        Assert.Equal(2m, days);
    }

    [Fact]
    public void Hr_leave_days_fall_back_to_weekdays_when_no_personal_schedule_exists()
    {
        var days = HrRules.CalculateLeaveDays(new DateOnly(2026, 2, 6), new DateOnly(2026, 2, 9), "AM", "PM", [], [new DateOnly(2026, 2, 9)]);

        Assert.Equal(1m, days);
    }

    [Fact]
    public void Hr_public_holiday_requires_johor_source_and_matching_year()
    {
        var valid = HrRules.ValidatePublicHoliday(new HrPublicHoliday
        {
            StateCode = "JHR",
            Year = 2026,
            Date = new DateOnly(2026, 2, 17),
            Name = "Tahun Baru Cina",
            SourceTitle = "Cuti Umum Johor 2026",
            SourceUrl = "https://www.johor.gov.my/rakyat/cuti-umum-2"
        });
        var invalid = HrRules.ValidatePublicHoliday(new HrPublicHoliday
        {
            StateCode = "KDH",
            Year = 2025,
            Date = new DateOnly(2026, 2, 17),
            Name = "Holiday",
            SourceUrl = "not-a-url"
        });

        Assert.True(valid.IsValid);
        Assert.False(invalid.IsValid);
    }

    [Fact]
    public void Hr_attendance_rejects_check_in_when_session_is_open()
    {
        var openSession = new HrAttendanceRecord
        {
            StaffUserId = "staff-1",
            AttendanceDate = new DateOnly(2026, 6, 7),
            CheckInAt = new DateTime(2026, 6, 7, 9, 0, 0, DateTimeKind.Utc)
        };

        var result = HrRules.ValidateCheckIn(openSession);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "attendance_open_session_exists");
    }

    [Fact]
    public void Hr_attendance_allows_check_in_after_previous_session_closed()
    {
        var result = HrRules.ValidateCheckIn(null);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Hr_attendance_requires_check_in_before_check_out()
    {
        var result = HrRules.ValidateCheckOut(null);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "attendance_open_session_required");
    }

    [Fact]
    public void Hr_attendance_allows_check_out_for_open_session()
    {
        var openSession = new HrAttendanceRecord
        {
            StaffUserId = "staff-1",
            AttendanceDate = new DateOnly(2026, 6, 7),
            CheckInAt = new DateTime(2026, 6, 7, 9, 0, 0, DateTimeKind.Utc)
        };

        var result = HrRules.ValidateCheckOut(openSession);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Hr_attendance_qr_validation_requires_a_token_and_valid_action()
    {
        var result = HrRules.ValidateAttendanceQrRedemption(new HrAttendanceQrRedemptionRequest("", (HrAttendanceAction)99));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "attendance_qr_token_required");
        Assert.Contains(result.Errors, error => error.Code == "attendance_qr_action_invalid");
    }

    [Fact]
    public void Hr_attendance_qr_hash_is_deterministic_without_exposing_the_token()
    {
        const string token = "test-office-token";

        var first = HrRules.HashAttendanceQrToken(token);
        var second = HrRules.HashAttendanceQrToken(token);

        Assert.Equal(first, second);
        Assert.NotEqual(token, first);
        Assert.DoesNotContain("/", first);
    }

    [Fact]
    public void Hr_leave_decision_rejects_already_decided_request()
    {
        var existing = new HrLeaveRequest
        {
            StaffUserId = "staff-1",
            Type = HrLeaveType.AnnualLeave,
            Status = HrLeaveStatus.Approved,
            StartDate = new DateOnly(2026, 6, 8),
            EndDate = new DateOnly(2026, 6, 8),
            Days = 1m
        };

        var result = HrRules.ValidateLeaveDecision(existing);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "leave_already_decided");
    }

    [Fact]
    public void Hr_medical_certificate_upload_requires_medical_leave()
    {
        var existing = new HrLeaveRequest
        {
            StaffUserId = "staff-1",
            Type = HrLeaveType.AnnualLeave,
            Status = HrLeaveStatus.Pending,
            StartDate = new DateOnly(2026, 6, 8),
            EndDate = new DateOnly(2026, 6, 8),
            Days = 1m
        };

        var result = HrRules.ValidateMedicalCertificateUpload(existing);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "mc_only_for_medical_leave");
    }

    [Fact]
    public void Hr_access_allows_owner_or_hr_manager_only()
    {
        var owner = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1")], "Test"));
        var otherStaff = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-2")], "Test"));
        var hr = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "hr-1"), new Claim(ClaimTypes.Role, "HrSalary")], "Test"));

        Assert.True(DepartmentAccess.CanAccessHrStaff(owner, "staff-1"));
        Assert.False(DepartmentAccess.CanAccessHrStaff(otherStaff, "staff-1"));
        Assert.True(DepartmentAccess.CanAccessHrStaff(hr, "staff-1"));
    }

    [Fact]
    public void Vehicle_contact_links_reject_unknown_customer_or_owner()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            CustomerId = Guid.NewGuid(),
            OwnerId = Guid.NewGuid()
        };

        var result = VehicleRules.ValidateContactLinks(vehicle, [], []);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "customer_not_found");
        Assert.Contains(result.Errors, error => error.Code == "owner_not_found");
    }

    [Fact]
    public void Vehicle_customer_reassignment_rejects_conflicting_existing_loan()
    {
        var loanCustomer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var differentCustomer = new Customer { Id = Guid.NewGuid(), Name = "Bea Lim", Phone = "0198765432" };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = differentCustomer.Id };
        var loan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = loanCustomer.Id, Status = LoanStatus.Pending };

        var result = VehicleRules.ValidateContactLinks(vehicle, [loanCustomer, differentCustomer], [], [loan]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_customer_loan_mismatch");
    }

    [Fact]
    public void Vehicle_customer_cannot_be_cleared_while_an_active_loan_exists()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = null };
        var loan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = customer.Id, Status = LoanStatus.Pending };

        var result = VehicleRules.ValidateContactLinks(vehicle, [customer], [], [loan]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_customer_active_loan_required");
    }

    [Fact]
    public void Rejected_loan_does_not_block_vehicle_customer_reassignment()
    {
        var formerCustomer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var newCustomer = new Customer { Id = Guid.NewGuid(), Name = "Bea Lim", Phone = "0198765432" };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = newCustomer.Id };
        var rejectedLoan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = formerCustomer.Id, Status = LoanStatus.Rejected };

        var result = VehicleRules.ValidateContactLinks(vehicle, [formerCustomer, newCustomer], [], [rejectedLoan]);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Loan_validation_requires_existing_vehicle_and_customer()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var loan = new LoanApplication
        {
            VehicleId = vehicle.Id,
            CustomerId = Guid.NewGuid(),
            Status = LoanStatus.Pending
        };

        var result = WorkflowReferenceRules.ValidateLoan(loan, [vehicle], [customer]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "customer_not_found");
        Assert.DoesNotContain(result.Errors, error => error.Code == "vehicle_not_found");
    }

    [Fact]
    public void Loan_validation_rejects_a_vehicle_assigned_to_another_customer_but_allows_an_unassigned_legacy_vehicle()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var otherCustomer = new Customer { Id = Guid.NewGuid(), Name = "Bea Lim", Phone = "0198765432" };
        var assignedVehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = otherCustomer.Id };
        var unassignedVehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = null };
        var mismatchedLoan = new LoanApplication { VehicleId = assignedVehicle.Id, CustomerId = customer.Id };
        var legacyLoan = new LoanApplication { VehicleId = unassignedVehicle.Id, CustomerId = customer.Id };

        var mismatchResult = WorkflowReferenceRules.ValidateLoan(mismatchedLoan, [assignedVehicle, unassignedVehicle], [customer, otherCustomer]);
        var legacyResult = WorkflowReferenceRules.ValidateLoan(legacyLoan, [assignedVehicle, unassignedVehicle], [customer, otherCustomer]);

        Assert.Contains(mismatchResult.Errors, error => error.Code == "vehicle_customer_mismatch");
        Assert.True(legacyResult.IsValid);
    }

    [Fact]
    public void Loan_validation_rejects_a_second_customer_for_an_unassigned_vehicle()
    {
        var firstCustomer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var secondCustomer = new Customer { Id = Guid.NewGuid(), Name = "Bea Lim", Phone = "0198765432" };
        var legacyVehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = null };
        var firstLoan = new LoanApplication { CustomerId = firstCustomer.Id, VehicleId = legacyVehicle.Id, Status = LoanStatus.Pending };
        var secondLoan = new LoanApplication { CustomerId = secondCustomer.Id, VehicleId = legacyVehicle.Id };

        var result = WorkflowReferenceRules.ValidateLoan(secondLoan, [legacyVehicle], [firstCustomer, secondCustomer], [firstLoan]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "legacy_vehicle_customer_conflict");
    }

    [Fact]
    public void Buyer_intake_vehicle_options_exclude_active_loans_and_enforce_sales_assignment()
    {
        const string brokerId = "broker-1";
        var pendingVehicle = VehicleSeed.Available(publicVisible: false) with { SalesAgentUserId = brokerId };
        var submittedVehicle = VehicleSeed.Available(publicVisible: false) with { SalesAgentUserId = brokerId };
        var approvedVehicle = VehicleSeed.Available(publicVisible: false) with { SalesAgentUserId = brokerId };
        var doneVehicle = VehicleSeed.Available(publicVisible: false) with { SalesAgentUserId = brokerId };
        var assignedEligible = VehicleSeed.Available(publicVisible: false) with { PlateNumber = "BKR1234", SalesAgentUserId = brokerId };
        var otherBrokerEligible = VehicleSeed.Available(publicVisible: false) with { PlateNumber = "OTH5678", SalesAgentUserId = "broker-2" };
        var soldVehicle = VehicleSeed.Available(publicVisible: false) with { Status = VehicleStatus.Sold, SalesAgentUserId = brokerId };
        var loans = new[]
        {
            new LoanApplication { VehicleId = pendingVehicle.Id, Status = LoanStatus.Pending },
            new LoanApplication { VehicleId = submittedVehicle.Id, Status = LoanStatus.Submitted },
            new LoanApplication { VehicleId = approvedVehicle.Id, Status = LoanStatus.Approved },
            new LoanApplication { VehicleId = doneVehicle.Id, Status = LoanStatus.Done }
        };
        var vehicles = new[] { pendingVehicle, submittedVehicle, approvedVehicle, doneVehicle, assignedEligible, otherBrokerEligible, soldVehicle };

        var brokerOptions = LoanBuyerIntake.EligibleVehicleOptions(vehicles, loans, false, brokerId);
        var adminOptions = LoanBuyerIntake.EligibleVehicleOptions(vehicles, loans, true, "admin");

        var brokerOption = Assert.Single(brokerOptions);
        Assert.Equal(assignedEligible.Id, brokerOption.Id);
        Assert.Equal(assignedEligible.PlateNumber, brokerOption.PlateNumber);
        Assert.Equal(assignedEligible.Year, brokerOption.Year);
        Assert.Equal(assignedEligible.Make, brokerOption.Make);
        Assert.Equal(assignedEligible.Model, brokerOption.Model);
        Assert.Equal([assignedEligible.Id, otherBrokerEligible.Id], adminOptions.Select(option => option.Id));
    }

    [Fact]
    public void Rejected_loan_does_not_reserve_an_unassigned_vehicle_for_its_old_customer()
    {
        var firstCustomer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var secondCustomer = new Customer { Id = Guid.NewGuid(), Name = "Bea Lim", Phone = "0198765432" };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = null };
        var rejectedLoan = new LoanApplication { CustomerId = firstCustomer.Id, VehicleId = vehicle.Id, Status = LoanStatus.Rejected };
        var newLoan = new LoanApplication { CustomerId = secondCustomer.Id, VehicleId = vehicle.Id, Status = LoanStatus.Pending, SubmittedAt = new DateOnly(2026, 8, 19) };

        var result = WorkflowReferenceRules.ValidateLoan(newLoan, [vehicle], [firstCustomer, secondCustomer], [rejectedLoan]);

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Owner_validation_rejects_duplicate_normalized_ic_number()
    {
        var existing = new Owner { Id = Guid.NewGuid(), Name = "Mr Tan", Phone = "0123456789", IcNumber = "900101-01-1234" };
        var incoming = new Owner { Id = Guid.NewGuid(), Name = "Mr Tan Duplicate", Phone = "0199998888", IcNumber = "900101011234" };

        var result = ContactRules.ValidateUniqueOwnerIcNumber(incoming, [existing]);

        Assert.Contains(result.Errors, error => error.Code == "duplicate_owner_ic");
        Assert.Equal(existing.Id, ContactRules.FindOwnerByIcNumber("900101 01 1234", [existing])?.Id);
    }

    [Fact]
    public void Vehicle_intake_new_owner_must_match_vehicle_and_include_identity_details()
    {
        var owner = new Owner { Id = Guid.NewGuid(), Name = "Lim Owner", Phone = "0198887777", IcNumber = "900101-01-1234" };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = Guid.NewGuid() };

        var mismatch = VehicleIntakeOwnerRules.Validate(vehicle, owner, []);
        var accepted = VehicleIntakeOwnerRules.Validate(vehicle with { OwnerId = owner.Id }, owner, []);
        var incompleteIc = VehicleIntakeOwnerRules.Validate(vehicle with { OwnerId = owner.Id }, owner with { IcNumber = "900101" }, []);

        Assert.Contains(mismatch.Errors, error => error.Code == "intake_owner_mismatch");
        Assert.Contains(incompleteIc.Errors, error => error.Code == "owner_ic_invalid");
        Assert.True(accepted.IsValid);
    }

    [Fact]
    public void Loan_approved_bank_summary_excludes_other_cases_and_unapproved_banks()
    {
        var loan = new LoanApplication { Status = LoanStatus.Approved, LoanBank = "Unverified legacy name" };
        var approved = new LoanBankOption { LoanApplicationId = loan.Id, BankName = "Approved Alpha", Status = LoanBankOptionStatus.Approved };
        var selected = approved with { Id = Guid.NewGuid(), BankName = "Selected Beta", IsSelected = true };
        var result = LoanDecisionRules.WithApprovedBanks(loan, [approved, selected,
            approved with { Id = Guid.NewGuid(), LoanApplicationId = Guid.NewGuid() },
            approved with { Id = Guid.NewGuid(), Status = LoanBankOptionStatus.Submitted },
            approved with { Id = Guid.NewGuid(), Status = LoanBankOptionStatus.Rejected, IsSelected = true }]);
        Assert.Equal(new[] { selected.Id, approved.Id }, result.ApprovedBanks.Select(bank => bank.Id));
        Assert.True(result.ApprovedBanks[0].IsSelected);
        Assert.False(result.ApprovedBanks[1].IsSelected);
        Assert.Equal("Selected Beta", result.ApprovedBanks[0].BankName);
        Assert.Empty(LoanDecisionRules.WithApprovedBanks(loan, []).ApprovedBanks);
    }

    [Fact]
    public void Loan_creation_history_uses_only_the_recorded_creation_event()
    {
        var loan = new LoanApplication { TakenByName = "Processor", SubmittedAt = new DateOnly(2026, 11, 1), CreatedBy = "Untrusted", CreatedAt = DateTime.UtcNow };
        var createdAt = new DateTime(2026, 11, 1, 2, 0, 0, DateTimeKind.Utc);
        var unrelated = new[]
        {
            new AuditLog { EntityName = nameof(LoanApplication), EntityId = loan.Id, Action = "loan.updated", Actor = "Editor", CreatedAt = createdAt.AddDays(-1) },
            new AuditLog { EntityName = nameof(LoanApplication), EntityId = Guid.NewGuid(), Action = "loan.created", Actor = "Other creator", CreatedAt = createdAt },
            new AuditLog { EntityName = nameof(Customer), EntityId = loan.Id, Action = "loan.created", Actor = "Wrong entity", CreatedAt = createdAt }
        };
        var missing = LoanDecisionRules.WithCreationHistory(loan, unrelated);
        Assert.Null(missing.CreatedBy);
        Assert.Null(missing.CreatedAt);

        foreach (var action in new[] { "loan.created", "loan.buyerIntakeCreated" })
        {
            var recorded = LoanDecisionRules.WithCreationHistory(loan, unrelated.Append(new AuditLog
            {
                EntityName = nameof(LoanApplication), EntityId = loan.Id, Action = action,
                Actor = "Recorded creator", CreatedAt = createdAt
            }));
            Assert.Equal("Recorded creator", recorded.CreatedBy);
            Assert.Equal(createdAt, recorded.CreatedAt);
            Assert.Equal("Processor", recorded.TakenByName);
        }
    }

    [Fact]
    public void Loan_rejection_requires_a_pending_or_submitted_application_and_a_reason()
    {
        var pending = new LoanApplication { Status = LoanStatus.Pending };
        var approved = pending with { Status = LoanStatus.Approved, LouApproved = true };
        var submitted = pending with { Status = LoanStatus.Submitted };

        var missingReason = LoanDecisionRules.ValidateDecision(pending, new LoanDecisionRequest(LoanStatus.Rejected, " "));
        var submittedRejection = LoanDecisionRules.ValidateDecision(submitted, new LoanDecisionRequest(LoanStatus.Rejected, "Bank declined"));
        var wrongSourceState = LoanDecisionRules.ValidateDecision(approved, new LoanDecisionRequest(LoanStatus.Rejected, "Bank declined"));
        var wrongTargetState = LoanDecisionRules.ValidateDecision(pending, new LoanDecisionRequest(LoanStatus.Done, null));

        Assert.Contains(missingReason.Errors, error => error.Code == "loan_rejection_reason_required");
        Assert.True(submittedRejection.IsValid);
        Assert.Contains(wrongSourceState.Errors, error => error.Code == "loan_decision_pending_required");
        Assert.Contains(wrongTargetState.Errors, error => error.Code == "loan_decision_status_invalid");
    }

    [Fact]
    public void Loan_decision_records_server_owned_actor_time_and_normalizes_lou_state()
    {
        var decidedAt = new DateTime(2026, 8, 31, 9, 30, 0, DateTimeKind.Utc);
        var pending = new LoanApplication
        {
            Status = LoanStatus.Pending,
            LouApproved = true,
            LouDone = true,
            DecisionBy = "untrusted-client",
            DecisionAt = decidedAt.AddDays(-1)
        };

        var rejected = LoanDecisionRules.ApplyDecision(
            pending,
            new LoanDecisionRequest(LoanStatus.Rejected, "  Bank declined  "),
            "loan@ysheng.local",
            decidedAt);

        Assert.Equal(LoanStatus.Rejected, rejected.Status);
        Assert.False(rejected.LouApproved);
        Assert.False(rejected.LouDone);
        Assert.Equal("Bank declined", rejected.RejectionReason);
        Assert.Equal("loan@ysheng.local", rejected.DecisionBy);
        Assert.Equal(decidedAt, rejected.DecisionAt);
    }

    [Fact]
    public void Loan_general_update_cannot_bypass_decision_action_or_forge_decision_metadata()
    {
        var decidedAt = new DateTime(2026, 8, 31, 9, 30, 0, DateTimeKind.Utc);
        var pending = new LoanApplication { Status = LoanStatus.Pending };
        var rejected = new LoanApplication
        {
            Status = LoanStatus.Rejected,
            DecisionBy = "loan@ysheng.local",
            DecisionAt = decidedAt,
            RejectionReason = "Bank declined"
        };

        var bypass = LoanDecisionRules.ValidateGenericUpdate(pending, pending with { Status = LoanStatus.Approved, LouApproved = true });
        var skipDecision = LoanDecisionRules.ValidateGenericUpdate(pending, pending with { Status = LoanStatus.Done, LouApproved = true, LouDone = true });
        var reopen = LoanDecisionRules.ValidateGenericUpdate(rejected, rejected with { Status = LoanStatus.Pending });
        var mutateRejected = LoanDecisionRules.ValidateGenericUpdate(rejected, rejected with { CustomerId = Guid.NewGuid(), LouApproved = true });
        var preserved = LoanDecisionRules.PreserveDecisionMetadata(rejected, rejected with
        {
            DecisionBy = "untrusted-client",
            DecisionAt = decidedAt.AddDays(1),
            RejectionReason = "Changed"
        });

        Assert.Contains(bypass.Errors, error => error.Code == "loan_decision_action_required");
        Assert.Contains(skipDecision.Errors, error => error.Code == "loan_status_transition_invalid");
        Assert.Contains(reopen.Errors, error => error.Code == "loan_terminal_status_locked");
        Assert.Contains(mutateRejected.Errors, error => error.Code == "loan_terminal_status_locked");
        Assert.Equal("loan@ysheng.local", preserved.DecisionBy);
        Assert.Equal(decidedAt, preserved.DecisionAt);
        Assert.Equal("Bank declined", preserved.RejectionReason);
    }

    [Fact]
    public void Loan_processing_requires_the_persisted_take_owner_and_preserves_it_on_update()
    {
        var loan = new LoanApplication { Status = LoanStatus.Pending, TakenByUserId = "loan-1", TakenByName = "Loan One" };
        var owner = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Loan")]));
        var other = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Loan")]));
        var boss = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "BossAdmin")]));

        Assert.True(LoanDecisionRules.CanProcess(loan, owner, "loan-1"));
        Assert.False(LoanDecisionRules.CanProcess(loan, other, "loan-2"));
        Assert.True(LoanDecisionRules.CanProcess(loan, boss, "admin-1"));

        var preserved = LoanDecisionRules.PreserveDecisionMetadata(loan, loan with { TakenByUserId = "forged" });
        Assert.Equal("loan-1", preserved.TakenByUserId);
        Assert.Equal("Loan One", preserved.TakenByName);
    }

    [Fact]
    public void Broker_can_edit_only_the_owned_active_loan_and_cannot_approve_it()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { SalesAgentUserId = "broker-1", CustomerId = Guid.NewGuid() };
        var loan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = vehicle.CustomerId!.Value, Status = LoanStatus.Pending };
        var broker = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Sales")]));
        var otherBroker = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Sales")]));

        Assert.True(LoanDecisionRules.CanBrokerEdit(loan, vehicle, broker, "broker-1"));
        Assert.False(LoanDecisionRules.CanBrokerEdit(loan, vehicle, otherBroker, "broker-2"));
        Assert.False(LoanDecisionRules.CanProcess(loan, broker, "broker-1"));
    }

    [Fact]
    public void Broker_create_ignores_privileged_workflow_fields_and_sets_server_pending_state()
    {
        var supplied = new LoanApplication
        {
            Status = LoanStatus.Done,
            SubmittedAt = new DateOnly(2000, 1, 1),
            TakenByUserId = "forged-loan-user",
            TakenByName = "Forged owner",
            TakenAt = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            LouApproved = true,
            LouDone = true,
            LoanAmount = 88_000m,
            FinalSellingPrice = 99_000m,
            DecisionBy = "forged-admin",
            DecisionAt = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            RejectionReason = "forged"
        };

        var prepared = LoanDecisionRules.PrepareBrokerCreate(supplied, new DateOnly(2026, 11, 17));

        Assert.Equal(LoanStatus.Pending, prepared.Status);
        Assert.Equal(new DateOnly(2026, 11, 17), prepared.SubmittedAt);
        Assert.Null(prepared.TakenByUserId);
        Assert.Null(prepared.TakenByName);
        Assert.Null(prepared.TakenAt);
        Assert.False(prepared.LouApproved);
        Assert.False(prepared.LouDone);
        Assert.Null(prepared.LoanAmount);
        Assert.Null(prepared.FinalSellingPrice);
        Assert.Null(prepared.DecisionBy);
        Assert.Null(prepared.DecisionAt);
        Assert.Null(prepared.RejectionReason);
    }

    [Fact]
    public void Loan_approval_requires_a_selected_bank_and_canonical_lou_terms()
    {
        var loan = new LoanApplication { Status = LoanStatus.Pending };
        var missing = LoanDecisionRules.ValidateApprovalEvidence(loan, []);
        var complete = LoanDecisionRules.ValidateApprovalEvidence(loan with
        {
            LoanAmount = 50000m,
            LoanBank = "Maybank",
            InterestRate = 3.2m,
            LoanTenureMonths = 84
        }, [new LoanBankOption { LoanApplicationId = loan.Id, BankName = "Maybank", LoanAmount = 50000m, InterestRate = 3.2m, TenureMonths = 84, IsSelected = true }]);

        Assert.Contains(missing.Errors, error => error.Code == "loan_selected_bank_required");
        Assert.False(missing.IsValid);
        Assert.True(complete.IsValid);
    }

    [Fact]
    public void Delivery_requires_done_loan_for_financed_buyer_but_allows_cash_buyer()
    {
        var customerId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = customerId };
        var pending = new LoanApplication { VehicleId = vehicle.Id, CustomerId = customerId, Status = LoanStatus.Pending };

        Assert.Contains(LoanDeliveryEligibilityRules.ValidateForCreate(vehicle, [pending]).Errors,
            error => error.Code == "delivery_sale_not_ready");
        Assert.True(LoanDeliveryEligibilityRules.ValidateForCreate(vehicle, [pending with { Status = LoanStatus.Done }]).IsValid);
        Assert.False(LoanDeliveryEligibilityRules.ValidateForCreate(vehicle, []).IsValid);
        Assert.True(LoanDeliveryEligibilityRules.ValidateForCreate(vehicle with { SaleKind = "Cash", SaleKindCustomerId = customerId }, []).IsValid);
        Assert.False(LoanDeliveryEligibilityRules.ValidateForCreate(vehicle with { SaleKind = "Cash", SaleKindCustomerId = Guid.NewGuid() }, []).IsValid);
        Assert.False(LoanDeliveryEligibilityRules.ValidateForCreate(vehicle, [pending with { Status = LoanStatus.Done }, pending]).IsValid);
    }

    [Fact]
    public void Sale_identification_and_signing_require_the_confirmed_buyer_and_current_loan()
    {
        var buyer = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = buyer };
        var today = new DateOnly(2026, 12, 7);
        var loan = new LoanApplication { VehicleId = vehicle.Id, CustomerId = buyer, Status = LoanStatus.Submitted };
        Assert.False(SaleIdentificationRules.Identify(vehicle, buyer, [], true).Validation.IsValid);
        Assert.Equal("Cash", SaleIdentificationRules.Identify(vehicle with { SaleKind = "Cash", SaleKindCustomerId = buyer }, buyer, [], true).Kind);
        Assert.False(SaleIdentificationRules.Identify(vehicle with { SaleKind = "Cash", SaleKindCustomerId = buyer }, buyer, [loan], true).Validation.IsValid);
        Assert.False(SaleIdentificationRules.Identify(vehicle, buyer, [loan with { CustomerId = Guid.NewGuid() }], true).Validation.IsValid);
        Assert.Equal("Financed", SaleIdentificationRules.Identify(vehicle, buyer, [loan], true).Kind);
        Assert.False(SaleIdentificationRules.ValidateSigning([loan], vehicle.Id, buyer, today).IsValid);
        Assert.False(SaleIdentificationRules.ValidateSigning([loan with { AgreementSignedAt = today.AddDays(1) }], vehicle.Id, buyer, today).IsValid);
        Assert.True(SaleIdentificationRules.ValidateSigning([loan with { AgreementSignedAt = today }], vehicle.Id, buyer, today).IsValid);
    }

    [Fact]
    public void Manual_rejected_loan_requires_a_reason_and_uses_server_decision_metadata()
    {
        var decidedAt = new DateTime(2026, 8, 31, 9, 30, 0, DateTimeKind.Utc);
        var rejected = new LoanApplication
        {
            Status = LoanStatus.Rejected,
            RejectionReason = "  Bank policy  ",
            DecisionBy = "untrusted-client"
        };

        Assert.Contains(
            LoanDecisionRules.ValidateCreate(rejected with { RejectionReason = null }).Errors,
            error => error.Code == "loan_rejection_reason_required");

        var prepared = LoanDecisionRules.PrepareForCreate(rejected, "admin@ysheng.local", decidedAt);

        Assert.Equal(LoanStatus.Rejected, prepared.Status);
        Assert.Equal("Bank policy", prepared.RejectionReason);
        Assert.Equal("admin@ysheng.local", prepared.DecisionBy);
        Assert.Equal(decidedAt, prepared.DecisionAt);
        Assert.Equal(DateOnly.FromDateTime(decidedAt), prepared.SubmittedAt);
        Assert.False(prepared.LouApproved);
        Assert.False(prepared.LouDone);
    }

    [Fact]
    public void Loan_validation_requires_submitted_date_for_active_follow_up_status()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var loan = new LoanApplication
        {
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            Status = LoanStatus.Pending,
            SubmittedAt = null
        };

        var result = WorkflowReferenceRules.ValidateLoan(loan, [vehicle], [customer]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "loan_submitted_date_required");
    }

    [Fact]
    public void Loan_validation_requires_lou_approval_before_lou_done()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var loan = new LoanApplication
        {
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            Status = LoanStatus.Done,
            SubmittedAt = new DateOnly(2026, 5, 30),
            LouApproved = false,
            LouDone = true
        };

        var result = WorkflowReferenceRules.ValidateLoan(loan, [vehicle], [customer]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "lou_approval_required");
    }

    [Fact]
    public void Loan_validation_requires_lou_approval_for_approved_status()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var loan = new LoanApplication
        {
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            Status = LoanStatus.Approved,
            SubmittedAt = new DateOnly(2026, 5, 30),
            LouApproved = false
        };

        var result = WorkflowReferenceRules.ValidateLoan(loan, [vehicle], [customer]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "lou_approval_required");
    }

    [Fact]
    public void Loan_validation_requires_lou_done_for_done_status()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var loan = new LoanApplication
        {
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            Status = LoanStatus.Done,
            SubmittedAt = new DateOnly(2026, 5, 30),
            LouApproved = true,
            LouDone = false
        };

        var result = WorkflowReferenceRules.ValidateLoan(loan, [vehicle], [customer]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "lou_done_required");
    }

    [Fact]
    public void Vehicle_link_validation_rejects_unknown_vehicle()
    {
        var result = WorkflowReferenceRules.ValidateVehicleLink(Guid.NewGuid(), [VehicleSeed.Available(publicVisible: true)]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_not_found");
    }

    [Fact]
    public void Vehicle_intake_validation_requires_identity_fields()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            PlateNumber = " ",
            Make = "",
            Model = "",
            Year = 1800
        };

        var result = VehicleRules.ValidateIntake(vehicle);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "plate_required");
        Assert.Contains(result.Errors, error => error.Code == "make_required");
        Assert.Contains(result.Errors, error => error.Code == "model_required");
        Assert.Contains(result.Errors, error => error.Code == "invalid_year");
    }

    [Fact]
    public void Vehicle_create_validation_requires_chassis_and_engine_numbers()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with
        {
            ChassisNumber = "MMBXY12345678901",
            EngineNumber = "4B11T123456"
        };

        var missingBoth = VehicleRules.ValidateCreate(vehicle with { ChassisNumber = null, EngineNumber = null });
        var missingChassis = VehicleRules.ValidateCreate(vehicle with { ChassisNumber = "   " });
        var missingEngine = VehicleRules.ValidateCreate(vehicle with { EngineNumber = "\t" });
        var valid = VehicleRules.ValidateCreate(vehicle);

        Assert.Contains(missingBoth.Errors, error => error.Code == "chassis_number_required");
        Assert.Contains(missingBoth.Errors, error => error.Code == "engine_number_required");
        Assert.Contains(missingChassis.Errors, error => error.Code == "chassis_number_required");
        Assert.DoesNotContain(missingChassis.Errors, error => error.Code == "engine_number_required");
        Assert.Contains(missingEngine.Errors, error => error.Code == "engine_number_required");
        Assert.DoesNotContain(missingEngine.Errors, error => error.Code == "chassis_number_required");
        Assert.True(valid.IsValid);
    }

    [Theory]
    [InlineData("BKC3003")]
    [InlineData("SAA1234A")]
    [InlineData("MALAYSIA1")]
    [InlineData("M_M1")]
    [InlineData("12-34-DC")]
    public void Vehicle_intake_validation_accepts_supported_malaysia_registration_formats(string plateNumber)
    {
        var result = VehicleRules.ValidateIntake(VehicleSeed.Available(publicVisible: true) with { PlateNumber = plateNumber });

        Assert.DoesNotContain(result.Errors, error => error.Code == "invalid_plate_format");
    }

    [Theory]
    [InlineData("123ABC")]
    [InlineData("BKC0123")]
    [InlineData("BKC10000")]
    [InlineData("BKC@123")]
    public void Vehicle_intake_validation_rejects_invalid_malaysia_registration_formats(string plateNumber)
    {
        var result = VehicleRules.ValidateIntake(VehicleSeed.Available(publicVisible: true) with { PlateNumber = plateNumber });

        Assert.Contains(result.Errors, error => error.Code == "invalid_plate_format");
    }

    [Fact]
    public void Vehicle_normalization_uppercases_and_compacts_registration_numbers()
    {
        var standard = VehicleRules.NormalizeDateTimes(VehicleSeed.Available(publicVisible: true) with { PlateNumber = " bkc 3003 " });
        var special = VehicleRules.NormalizeDateTimes(VehicleSeed.Available(publicVisible: true) with { PlateNumber = " m_m 1 " });
        var diplomatic = VehicleRules.NormalizeDateTimes(VehicleSeed.Available(publicVisible: true) with { PlateNumber = " 12 - 34 - dc " });

        Assert.Equal("BKC3003", standard.PlateNumber);
        Assert.Equal("M_M1", special.PlateNumber);
        Assert.Equal("12-34-DC", diplomatic.PlateNumber);
    }

    [Fact]
    public void Vehicle_intake_validation_requires_sane_prices()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            PurchasePrice = -1m,
            ModifiedPurchasePrice = -1m,
            SellingPrice = 0m,
            AdditionalCharges = -1m,
            RefurbishmentTotal = -1m,
            CommissionTotal = -1m,
            ContraRangePrice = -1m
        };

        var result = VehicleRules.ValidateIntake(vehicle);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "invalid_purchase_price");
        Assert.Contains(result.Errors, error => error.Code == "invalid_modified_purchase_price");
        Assert.Contains(result.Errors, error => error.Code == "invalid_selling_price");
        Assert.Contains(result.Errors, error => error.Code == "invalid_additional_charges");
        Assert.Contains(result.Errors, error => error.Code == "invalid_refurbishment_total");
        Assert.Contains(result.Errors, error => error.Code == "invalid_commission_total");
        Assert.Contains(result.Errors, error => error.Code == "invalid_contra_range_price");
    }

    [Fact]
    public void Vehicle_intake_validation_rejects_negative_outstation_pickup_allowance()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            OutstationPickupAllowance = -1m,
            OutstationPickupScheduledAt = new DateTime(2026, 6, 3, 10, 30, 0, DateTimeKind.Utc),
            OutstationPickupBookingSlip = "BOOK-1001"
        };

        var result = VehicleRules.ValidateIntake(vehicle);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "invalid_outstation_pickup_allowance");
    }

    [Fact]
    public void Vehicle_intake_validation_limits_public_marketing_description_length()
    {
        var result = VehicleRules.ValidateIntake(VehicleSeed.Available(publicVisible: true) with
        {
            PublicDescriptionMarkdown = new string('x', 6001)
        });

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "public_description_too_long");
    }

    [Fact]
    public void Vehicle_outstation_pickup_schedule_normalization_treats_unspecified_times_as_utc()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            OutstationPickupScheduledAt = new DateTime(2026, 6, 3, 10, 30, 0, DateTimeKind.Unspecified)
        };

        var result = VehicleRules.NormalizeDateTimes(vehicle);

        Assert.Equal(DateTimeKind.Utc, result.OutstationPickupScheduledAt?.Kind);
        Assert.Equal(new DateTime(2026, 6, 3, 10, 30, 0, DateTimeKind.Utc), result.OutstationPickupScheduledAt);
    }

    [Fact]
    public void Vehicle_intake_timestamp_normalization_uses_utc_and_singapore_intake_date()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            IntakeAt = new DateTime(2026, 6, 3, 17, 30, 0, DateTimeKind.Unspecified)
        };

        var result = VehicleRules.NormalizeDateTimes(vehicle);

        Assert.Equal(DateTimeKind.Utc, result.IntakeAt?.Kind);
        Assert.Equal(new DateTime(2026, 6, 3, 17, 30, 0, DateTimeKind.Utc), result.IntakeAt);
        Assert.Equal(new DateOnly(2026, 6, 4), result.IntakeDate);
    }

    [Fact]
    public void Vehicle_intake_validation_rejects_duplicate_plate_number()
    {
        var existing = VehicleSeed.Available(publicVisible: true) with
        {
            Id = Guid.NewGuid(),
            PlateNumber = "VPK1234"
        };
        var incoming = VehicleSeed.Available(publicVisible: true) with
        {
            Id = Guid.NewGuid(),
            PlateNumber = " vpk1234 "
        };

        var result = VehicleRules.ValidateUniquePlate(incoming, [existing]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "duplicate_plate");
    }

    [Fact]
    public void Loan_workflow_hides_vehicle_from_public_inventory()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var loan = new LoanApplication
        {
            VehicleId = vehicle.Id,
            CustomerId = Guid.NewGuid(),
            Status = LoanStatus.Pending
        };

        var result = WorkflowStatusRules.ApplyLoanStatus(vehicle, loan);

        Assert.Equal(VehicleStatus.LoanProcessing, result.Status);
        Assert.False(result.IsPublic);
        Assert.Equal(loan.CustomerId, result.CustomerId);
    }

    [Fact]
    public void Loan_vehicle_identity_is_immutable_after_create_and_uses_the_shared_vehicle_lock_key()
    {
        var vehicleId = Guid.NewGuid();
        var loan = new LoanApplication { VehicleId = vehicleId, CustomerId = Guid.NewGuid() };

        Assert.True(LoanMutationRules.ValidateIdentity(loan, loan with { Status = LoanStatus.Approved }).IsValid);
        Assert.Contains(
            LoanMutationRules.ValidateIdentity(loan, loan with { VehicleId = Guid.NewGuid() }).Errors,
            error => error.Code == "loan_vehicle_locked");
        Assert.Equal($"delivery-vehicle:{vehicleId:N}", DeliveryMutationRules.VehicleAdvisoryLockKey(loan.VehicleId));
    }

    [Fact]
    public void Delivery_and_reconciliation_require_a_canonical_existing_buyer()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = null };

        var missingBuyer = WorkflowReferenceRules.ValidateCanonicalBuyer(vehicle.Id, [vehicle], [customer], "Delivery");
        var unknownBuyer = WorkflowReferenceRules.ValidateCanonicalBuyer(vehicle.Id, [vehicle with { CustomerId = Guid.NewGuid() }], [customer], "Payment reconciliation");
        var validBuyer = WorkflowReferenceRules.ValidateCanonicalBuyer(vehicle.Id, [vehicle with { CustomerId = customer.Id }], [customer], "Delivery");

        Assert.Contains(missingBuyer.Errors, error => error.Code == "vehicle_customer_required");
        Assert.Contains(unknownBuyer.Errors, error => error.Code == "customer_not_found");
        Assert.True(validBuyer.IsValid);
    }

    [Fact]
    public void Vehicle_is_sold_only_after_finance_reconciliation_and_delivery_release()
    {
        var vehicle = VehicleSeed.LoanProcessing(publicVisible: false);
        var payment = new PaymentRecord
        {
            VehicleId = vehicle.Id,
            NettPrice = 58000m,
            Status = PaymentStatus.Reconciled
        };

        var financeOnly = WorkflowStatusRules.ApplyPaymentStatus(vehicle, payment);
        var releasedDelivery = new DeliverySchedule
        {
            VehicleId = vehicle.Id,
            Status = DeliveryStatus.Released,
            ScheduledDate = new DateOnly(2026, 6, 3)
        };
        var result = WorkflowStatusRules.ApplyPaymentStatus(vehicle, payment, [releasedDelivery]);

        Assert.Equal(VehicleStatus.LoanProcessing, financeOnly.Status);
        Assert.Equal(VehicleStatus.Sold, result.Status);
        Assert.False(result.IsPublic);
    }

    [Fact]
    public void Finance_reversal_and_reclear_preserve_the_original_release_month_sale_timestamp()
    {
        var releaseTime = new DateTime(2026, 8, 31, 10, 0, 0, DateTimeKind.Utc);
        var vehicle = VehicleSeed.LoanProcessing(false);
        var releasedDelivery = new DeliverySchedule
        {
            VehicleId = vehicle.Id,
            Status = DeliveryStatus.Released,
            ReleasedAt = releaseTime
        };
        var reconciled = new PaymentRecord { VehicleId = vehicle.Id, Status = PaymentStatus.Reconciled, NettPrice = 58000m };
        var corrected = reconciled with { Status = PaymentStatus.Disbursed };

        var soldInAugust = WorkflowStatusRules.ApplyWorkflowStatus(vehicle, [], [reconciled], [releasedDelivery]);
        var temporarilyNotSold = WorkflowStatusRules.ApplyWorkflowStatus(soldInAugust, [], [corrected], [releasedDelivery]);
        var soldAgainInSeptember = WorkflowStatusRules.ApplyWorkflowStatus(temporarilyNotSold, [], [reconciled], [releasedDelivery]);

        Assert.Equal(VehicleStatus.Sold, soldInAugust.Status);
        Assert.Equal(releaseTime, soldInAugust.SoldAt);
        Assert.NotEqual(VehicleStatus.Sold, temporarilyNotSold.Status);
        Assert.Equal(releaseTime, temporarilyNotSold.SoldAt);
        Assert.Equal(VehicleStatus.Sold, soldAgainInSeptember.Status);
        Assert.Equal(releaseTime, soldAgainInSeptember.SoldAt);
        var loanStatusCopy = WorkflowStatusRules.ApplyLoanStatus(
            soldInAugust,
            new LoanApplication { VehicleId = vehicle.Id, CustomerId = Guid.NewGuid(), Status = LoanStatus.Pending });
        Assert.Equal(releaseTime, loanStatusCopy.SoldAt);

        var attributed = soldAgainInSeptember with { SalesAgentUserId = "agent-1", SalesAgentName = "Agent One" };
        var augustWorkboard = SalesWorkboardRules.Create(["agent-1"], new DateOnly(2026, 8, 31), [attributed], [], [], [], [releasedDelivery], [reconciled], []);
        var septemberWorkboard = SalesWorkboardRules.Create(["agent-1"], new DateOnly(2026, 9, 2), [attributed], [], [], [], [releasedDelivery], [reconciled], []);
        Assert.Equal(1, augustWorkboard.SoldThisMonth);
        Assert.Equal(0, septemberWorkboard.SoldThisMonth);
    }

    [Fact]
    public void Reversing_final_reconciled_payment_returns_sold_vehicle_to_loan_processing()
    {
        var vehicle = VehicleSeed.Sold(publicVisible: false);
        var payment = new PaymentRecord
        {
            VehicleId = vehicle.Id,
            NettPrice = 58000m,
            Status = PaymentStatus.Disbursed
        };

        var result = WorkflowStatusRules.ApplyPaymentStatus(vehicle, [payment]);

        Assert.Equal(VehicleStatus.LoanProcessing, result.Status);
        Assert.False(result.IsPublic);
    }

    [Fact]
    public void Payment_validation_rejects_non_positive_nett_price()
    {
        var payment = new PaymentRecord
        {
            VehicleId = Guid.NewGuid(),
            NettPrice = 0m,
            Status = PaymentStatus.Pending
        };

        var result = FinanceRules.ValidatePayment(payment);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "invalid_nett_price");
    }

    [Fact]
    public void Payment_validation_rejects_negative_invoice_detail_amounts()
    {
        var payment = new PaymentRecord
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            NettPrice = 58000m,
            Status = PaymentStatus.Pending,
            SalesPrice = -1m,
            InterestAdditionalCharges = -1m,
            NcdAmount = -1m,
            WindscreenCharges = -1m
        };

        var result = FinanceRules.ValidatePayment(payment);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "invalid_sales_price");
        Assert.Contains(result.Errors, error => error.Code == "invalid_interest_additional_charges");
        Assert.Contains(result.Errors, error => error.Code == "invalid_ncd_amount");
        Assert.Contains(result.Errors, error => error.Code == "invalid_windscreen_charges");
    }

    [Fact]
    public void Reconciled_payment_requires_receipt_and_invoice_references()
    {
        var payment = new PaymentRecord
        {
            VehicleId = Guid.NewGuid(),
            NettPrice = 58000m,
            Status = PaymentStatus.Reconciled,
            BossChecked = true,
            DocumentsPrepared = true,
            ChecklistValidated = true,
            ReceiptNumber = " ",
            InvoiceNumber = ""
        };

        var result = FinanceRules.ValidatePayment(payment);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "receipt_number_required");
        Assert.Contains(result.Errors, error => error.Code == "payment_invoice_number_required");
    }

    [Fact]
    public void Reconciled_payment_requires_boss_check()
    {
        var payment = new PaymentRecord
        {
            VehicleId = Guid.NewGuid(),
            NettPrice = 58000m,
            Status = PaymentStatus.Reconciled,
            ReceiptNumber = "RCPT-1001",
            InvoiceNumber = "INV-1001",
            DocumentsPrepared = true,
            ChecklistValidated = true,
            BossChecked = false
        };

        var result = FinanceRules.ValidatePayment(payment);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "payment_boss_check_required");
    }

    [Fact]
    public void Payment_management_review_is_server_owned_and_material_edits_invalidate_it()
    {
        var payment = new PaymentRecord
        {
            VehicleId = Guid.NewGuid(),
            NettPrice = 58000m,
            BossChecked = true,
            ReceiptNumber = "RCPT-1001",
            InvoiceNumber = "INV-1001"
        };

        var created = PaymentManagementReviewRules.PrepareForCreate(payment);
        var unchanged = PaymentManagementReviewRules.PrepareForUpdate(payment, payment with { BossChecked = false });
        var changedCreatedAt = PaymentManagementReviewRules.PrepareForUpdate(payment, payment with { CreatedAt = payment.CreatedAt.AddDays(7), BossChecked = true });
        var editedAmount = PaymentManagementReviewRules.PrepareForUpdate(payment, payment with { NettPrice = 59000m, BossChecked = true });
        var editedDocuments = PaymentManagementReviewRules.PrepareForUpdate(payment, payment with { DocumentsPrepared = true, BossChecked = true });
        var editedChecklist = PaymentManagementReviewRules.PrepareForUpdate(payment, payment with { ChecklistValidated = true, BossChecked = true });
        var editedBank = PaymentManagementReviewRules.PrepareForUpdate(payment, payment with { BankName = "DBS", BossChecked = true });
        var editedInvoice = PaymentManagementReviewRules.PrepareForUpdate(payment, payment with { InvoiceNumber = "INV-1002", BossChecked = true });
        var reviewed = PaymentManagementReviewRules.ApplyManagementReview(payment with { BossChecked = false });

        Assert.False(created.BossChecked);
        Assert.True(unchanged.BossChecked);
        Assert.Equal(payment.CreatedAt, changedCreatedAt.CreatedAt);
        Assert.True(changedCreatedAt.BossChecked);
        Assert.False(editedAmount.BossChecked);
        Assert.False(editedDocuments.BossChecked);
        Assert.False(editedChecklist.BossChecked);
        Assert.False(PaymentManagementReviewRules.HasInvoiceRelatedChanges(payment, editedBank));
        Assert.False(PaymentManagementReviewRules.HasInvoiceRelatedChanges(payment, editedDocuments));
        Assert.False(PaymentManagementReviewRules.HasInvoiceRelatedChanges(payment, editedChecklist));
        Assert.True(PaymentManagementReviewRules.HasInvoiceRelatedChanges(payment, editedInvoice));
        Assert.True(PaymentManagementReviewRules.HasInvoiceRelatedChanges(payment, editedAmount));
        Assert.Equal(payment with { BossChecked = true }, reviewed);
    }

    [Fact]
    public void Payment_vehicle_identity_is_immutable_after_create()
    {
        var payment = new PaymentRecord { VehicleId = Guid.NewGuid(), NettPrice = 58000m };

        Assert.True(PaymentManagementReviewRules.ValidateIdentity(payment, payment with { NettPrice = 59000m }).IsValid);
        Assert.Contains(
            PaymentManagementReviewRules.ValidateIdentity(payment, payment with { VehicleId = Guid.NewGuid() }).Errors,
            error => error.Code == "payment_vehicle_locked");
    }

    [Fact]
    public void Reconciled_payment_requires_finance_checklist_steps()
    {
        var payment = new PaymentRecord
        {
            VehicleId = Guid.NewGuid(),
            NettPrice = 58000m,
            Status = PaymentStatus.Reconciled,
            ReceiptNumber = "RCPT-1001",
            InvoiceNumber = "INV-1001",
            BossChecked = true
        };

        var result = FinanceRules.ValidatePayment(payment);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "payment_documents_prepared_required");
        Assert.Contains(result.Errors, error => error.Code == "payment_checklist_validated_required");
    }

    [Fact]
    public void Reconciled_payment_does_not_require_accounting_system_sync()
    {
        var payment = new PaymentRecord
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            NettPrice = 58000m,
            Status = PaymentStatus.Reconciled,
            ReceiptNumber = "RCPT-1001",
            InvoiceNumber = "INV-1001",
            BossChecked = true,
            DocumentsPrepared = true,
            ChecklistValidated = true
        };

        Assert.True(FinanceRules.ValidatePayment(payment).IsValid);
    }

    [Fact]
    public void Reconciled_payment_rejects_duplicate_receipt_and_invoice_references()
    {
        var existing = new[]
        {
            new PaymentRecord
            {
                Id = Guid.NewGuid(),
                VehicleId = Guid.NewGuid(),
                NettPrice = 58000m,
                Status = PaymentStatus.Reconciled,
                ReceiptNumber = "RCPT-1001",
                InvoiceNumber = "INV-1001",
                BossChecked = true,
                DocumentsPrepared = true,
                ChecklistValidated = true
            }
        };
        var payment = new PaymentRecord
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            NettPrice = 58000m,
            Status = PaymentStatus.Reconciled,
            ReceiptNumber = " rcpt-1001 ",
            InvoiceNumber = " inv-1001 ",
            BossChecked = true,
            DocumentsPrepared = true,
            ChecklistValidated = true
        };

        var result = FinanceRules.ValidatePayment(payment, existing);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "duplicate_receipt_number");
        Assert.Contains(result.Errors, error => error.Code == "duplicate_payment_invoice_number");
    }

    [Fact]
    public void Finance_csv_exports_sensitive_payment_rows_with_escaping()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false);
        var payment = new PaymentRecord
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicle.Id,
            NettPrice = 58000m,
            Status = PaymentStatus.Disbursed,
            ReceiptNumber = "RCPT-1001",
            InvoiceNumber = "INV-1001",
            BankName = "Maybank, Kluang"
        };

        var csv = FinanceCsv.ExportPayments([payment], [vehicle]);

        Assert.Contains("PaymentId,CarPlate,Status,NettPrice", csv);
        Assert.Contains("\"Maybank, Kluang\"", csv);
        Assert.Contains(vehicle.PlateNumber, csv);
    }

    [Fact]
    public void Loan_follow_up_is_due_after_two_days_in_pending_status()
    {
        var loan = new LoanApplication
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            Status = LoanStatus.Pending,
            SubmittedAt = new DateOnly(2026, 5, 20)
        };

        Assert.True(ReminderRules.IsLoanFollowUpDue(loan, new DateOnly(2026, 5, 22)));
        Assert.True(ReminderRules.IsLoanFollowUpDue(loan with { Status = LoanStatus.Submitted }, new DateOnly(2026, 5, 22)));
        Assert.False(ReminderRules.IsLoanFollowUpDue(loan, new DateOnly(2026, 5, 21)));
    }

    [Fact]
    public void Settlement_reminder_is_due_on_or_before_deadline_when_unpaid()
    {
        var settlement = new SettlementReminder
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            Amount = 25000m,
            Deadline = new DateOnly(2026, 6, 1),
            IsPaid = false
        };

        Assert.True(ReminderRules.IsSettlementDue(settlement, new DateOnly(2026, 6, 1)));
        Assert.False(ReminderRules.IsSettlementDue(settlement with { IsPaid = true }, new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void Settlement_validation_rejects_non_positive_amount()
    {
        var settlement = new SettlementReminder
        {
            VehicleId = Guid.NewGuid(),
            Amount = -1m,
            Deadline = new DateOnly(2026, 6, 1),
            IsPaid = false
        };

        var result = FinanceRules.ValidateSettlement(settlement);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "invalid_settlement_amount");
    }

    [Fact]
    public void Settlement_validation_rejects_missing_deadline()
    {
        var settlement = new SettlementReminder
        {
            VehicleId = Guid.NewGuid(),
            Amount = 25000m,
            Deadline = default,
            IsPaid = false
        };

        var result = FinanceRules.ValidateSettlement(settlement);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "settlement_deadline_required");
    }

    [Fact]
    public void Settlement_validation_rejects_unknown_owner_link()
    {
        var settlement = new SettlementReminder
        {
            VehicleId = Guid.NewGuid(),
            OwnerId = Guid.NewGuid(),
            Amount = 25000m,
            Deadline = new DateOnly(2026, 6, 1),
            IsPaid = false
        };

        var result = FinanceRules.ValidateSettlement(settlement, []);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "unknown_settlement_owner");
    }

    [Fact]
    public void Settlement_calculation_derives_pay_collect_and_internal_offset_from_canonical_purchase_price()
    {
        var ownerId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = ownerId, PurchasePrice = 50_000m };
        var deadline = new DateOnly(2026, 9, 7);

        var paySeller = SettlementRules.Create(vehicle, 20_000m, deadline);
        var collectSeller = SettlementRules.Create(vehicle, 60_000m, deadline);
        var internalOffset = SettlementRules.Create(vehicle, 50_000m, deadline);

        Assert.Equal(SettlementDirection.PaySeller, paySeller.Direction);
        Assert.Equal(30_000m, paySeller.Amount);
        Assert.Equal(SettlementDirection.CollectFromSeller, collectSeller.Direction);
        Assert.Equal(10_000m, collectSeller.Amount);
        Assert.Equal(SettlementDirection.InternalOffset, internalOffset.Direction);
        Assert.Equal(0m, internalOffset.Amount);
        Assert.Equal(50_000m, internalOffset.PurchasePriceSnapshot);
        Assert.Equal(50_000m, internalOffset.BankDebtAmount);
        Assert.False(internalOffset.IsPaid);
        Assert.True(FinanceRules.ValidateSettlement(internalOffset, [new Owner { Id = ownerId, Name = "Owner", Phone = "0123456789" }]).IsValid);
    }

    [Fact]
    public void Settlement_creation_rejects_a_missing_purchase_price_changed_preview_or_negative_bank_debt()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = Guid.NewGuid(), PurchasePrice = 50_000m };

        var missingPurchasePrice = SettlementRules.ValidateCreate(vehicle with { PurchasePrice = 0m }, 0m, 0m);
        var stalePreview = SettlementRules.ValidateCreate(vehicle, 20_000m, 49_999m);
        var negativeDebt = SettlementRules.ValidateCreate(vehicle, -1m, 50_000m);

        Assert.Contains(missingPurchasePrice.Errors, error => error.Code == "settlement_purchase_price_required");
        Assert.Contains(stalePreview.Errors, error => error.Code == "settlement_purchase_price_changed");
        Assert.Contains(negativeDebt.Errors, error => error.Code == "settlement_bank_debt_invalid");
    }

    [Fact]
    public void Internal_offset_never_creates_a_reminder_but_requires_explicit_completion()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = Guid.NewGuid(), PurchasePrice = 50_000m };
        var offset = SettlementRules.Create(vehicle, 50_000m, new DateOnly(2026, 9, 7));

        Assert.False(ReminderRules.IsSettlementDue(offset, new DateOnly(2026, 9, 7)));
        Assert.Equal(0m, SettlementRules.SignedAmount(offset));
        Assert.False(offset.IsPaid);
        Assert.True(SettlementRules.Complete(offset).IsPaid);
    }

    [Fact]
    public void Completed_settlement_can_only_reopen_with_unchanged_server_owned_calculation_and_deadline()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = Guid.NewGuid(), PurchasePrice = 50_000m };
        var closed = SettlementRules.Complete(SettlementRules.Create(vehicle, 20_000m, new DateOnly(2026, 9, 7)));
        var reopened = closed with { IsPaid = false };

        Assert.True(SettlementRules.CanUpdateClosedWithoutRecalculation(closed, null, null));
        Assert.True(SettlementRules.CanUpdateClosedWithoutRecalculation(closed, 20_000m, closed.Deadline));
        Assert.False(SettlementRules.CanUpdateClosedWithoutRecalculation(closed, 20_001m, closed.Deadline));
        Assert.False(SettlementRules.CanUpdateClosedWithoutRecalculation(closed, 20_000m, closed.Deadline.AddDays(1)));
        Assert.Equal("settlementReminder.reopened", SettlementRules.UpdateAuditAction(closed, reopened));

        var offset = SettlementRules.Create(vehicle, 50_000m, new DateOnly(2026, 9, 7));
        Assert.Equal("settlementReminder.internalOffsetCompleted", SettlementRules.UpdateAuditAction(offset, SettlementRules.Complete(offset)));
    }

    [Fact]
    public void Settlement_status_transition_requires_the_complete_current_snapshot()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = Guid.NewGuid(), PurchasePrice = 50_000m };
        var current = SettlementRules.Create(vehicle, 20_000m, new DateOnly(2026, 9, 7));

        Assert.True(SettlementRules.MatchesExpectedSnapshot(
            current,
            expectedAmount: 30_000m,
            expectedDirection: SettlementDirection.PaySeller,
            expectedBankDebtAmount: 20_000m,
            expectedDeadline: new DateOnly(2026, 9, 7),
            expectedIsPaid: false));
        Assert.False(SettlementRules.MatchesExpectedSnapshot(
            current with { BankDebtAmount = 19_000m, Amount = 31_000m },
            expectedAmount: 30_000m,
            expectedDirection: SettlementDirection.PaySeller,
            expectedBankDebtAmount: 20_000m,
            expectedDeadline: new DateOnly(2026, 9, 7),
            expectedIsPaid: false));
        Assert.False(SettlementRules.MatchesExpectedSnapshot(
            current with { IsPaid = true },
            expectedAmount: 30_000m,
            expectedDirection: SettlementDirection.PaySeller,
            expectedBankDebtAmount: 20_000m,
            expectedDeadline: new DateOnly(2026, 9, 7),
            expectedIsPaid: false));
    }

    [Fact]
    public void Calculated_nonzero_settlement_requires_a_deadline_and_collection_uses_a_distinct_reminder()
    {
        var ownerId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = ownerId, PurchasePrice = 50_000m };
        var collection = SettlementRules.Create(vehicle, 60_000m, default);
        var owner = new Owner { Id = ownerId, Name = "Owner", Phone = "0123456789" };

        var validation = FinanceRules.ValidateSettlement(collection, [owner]);

        Assert.Contains(validation.Errors, error => error.Code == "settlement_deadline_required");
        Assert.True(ReminderRules.IsSettlementDue(collection with { Deadline = new DateOnly(2026, 9, 7) }, new DateOnly(2026, 9, 7)));
        var reminders = ReminderInbox.Create([], [], [collection with { Deadline = new DateOnly(2026, 9, 7) }], [], [], [], [], [vehicle], new DateOnly(2026, 9, 7));
        Assert.Contains(reminders, reminder => reminder.Type == "SettlementCollectionDue" && reminder.Title == "Seller collection deadline due");
    }

    [Fact]
    public void Vehicle_intake_settlement_must_match_the_new_vehicle_and_previous_owner_and_remain_unpaid()
    {
        var ownerId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = ownerId };
        var settlement = new SettlementReminder
        {
            VehicleId = Guid.NewGuid(),
            OwnerId = Guid.NewGuid(),
            Amount = 42000m,
            Deadline = new DateOnly(2026, 9, 1),
            IsPaid = true
        };

        var result = VehicleIntakeSettlementRules.Validate(vehicle, settlement);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "settlement_vehicle_mismatch");
        Assert.Contains(result.Errors, error => error.Code == "settlement_owner_mismatch");
        Assert.Contains(result.Errors, error => error.Code == "settlement_paid_during_intake");
    }

    [Fact]
    public void Vehicle_intake_settlement_accepts_a_matching_unpaid_reminder()
    {
        var ownerId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = ownerId };
        var settlement = new SettlementReminder
        {
            VehicleId = vehicle.Id,
            OwnerId = ownerId,
            Amount = 42000m,
            Deadline = new DateOnly(2026, 9, 1),
            IsPaid = false
        };

        Assert.True(VehicleIntakeSettlementRules.Validate(vehicle, settlement).IsValid);
    }

    [Fact]
    public void Reminder_inbox_combines_loan_settlement_and_delivery_alerts()
    {
        var vehicleId = Guid.NewGuid();
        var sourceIds = Enumerable.Range(0, 7).Select(_ => Guid.NewGuid()).ToArray();
        var today = new DateOnly(2026, 6, 1);
        var reminders = ReminderInbox.Create(
            [new LoanApplication { Id = sourceIds[0], VehicleId = vehicleId, CustomerId = Guid.NewGuid(), Status = LoanStatus.Pending, SubmittedAt = today.AddDays(-3) }],
            [new DeliverySchedule { Id = sourceIds[1], VehicleId = vehicleId, Pic = "Ah Ming", Status = DeliveryStatus.Scheduled, ScheduledDate = today.AddDays(2) }],
            [new SettlementReminder { Id = sourceIds[2], VehicleId = vehicleId, Amount = 25000m, Deadline = today, IsPaid = false }],
            [new PaymentRecord { Id = sourceIds[3], VehicleId = vehicleId, NettPrice = 58000m, Status = PaymentStatus.Disbursed, BankName = "Maybank", BankFollowUpDate = today, CreatedAt = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc) }],
            [new DailySpend { Id = sourceIds[4], Description = "Electric Bill", Amount = 480m, DueDate = today, IsPaid = false }],
            [new DebtRecoveryCase { Id = sourceIds[5], VehicleId = vehicleId, CustomerId = Guid.NewGuid(), BalanceAmount = 3200m, Status = DebtRecoveryStatus.Open, FollowUpDate = today }],
            [new PaymentVoucher { Id = sourceIds[6], VehicleId = vehicleId, PayeeName = "Driver", Amount = 180m, Purpose = "Outstation Pickup Allowance", IssuedDate = today, Status = PaymentVoucherStatus.Pending }],
            [VehicleSeed.Available(publicVisible: true) with { Id = vehicleId, PlateNumber = "VPK1234" }],
            today);

        Assert.Equal(7, reminders.Count);
        var expectedSources = new Dictionary<string, (string Type, Guid Id)>
        {
            ["LoanFollowUp"] = (nameof(LoanApplication), sourceIds[0]),
            ["SettlementDue"] = (nameof(SettlementReminder), sourceIds[2]),
            ["PaymentBankFollowUp"] = (nameof(PaymentRecord), sourceIds[3]),
            ["PaymentStatusFollowUp"] = (nameof(PaymentRecord), sourceIds[3]),
            ["DailySpendDue"] = (nameof(DailySpend), sourceIds[4]),
            ["DebtRecoveryFollowUp"] = (nameof(DebtRecoveryCase), sourceIds[5]),
            ["PaymentVoucherFollowUp"] = (nameof(PaymentVoucher), sourceIds[6])
        };
        Assert.All(reminders, reminder =>
        {
            Assert.Equal(expectedSources[reminder.Type].Type, reminder.SourceType);
            Assert.Equal(expectedSources[reminder.Type].Id, reminder.SourceId);
        });
        Assert.Contains(reminders, reminder => reminder.Type == "LoanFollowUp" && reminder.VehiclePlate == "VPK1234");
        Assert.Contains(reminders, reminder => reminder.Type == "SettlementDue" && reminder.Amount == 25000m);
        Assert.Contains(reminders, reminder => reminder.Type == "PaymentBankFollowUp" && reminder.DueDate == today && reminder.Amount == 58000m);
        Assert.Contains(reminders, reminder => reminder.Type == "PaymentStatusFollowUp" && reminder.DueDate == today && reminder.Amount == 58000m);
        Assert.Contains(reminders, reminder => reminder.Type == "DailySpendDue" && reminder.VehiclePlate == "General" && reminder.Amount == 480m);
        Assert.Contains(reminders, reminder => reminder.Type == "DebtRecoveryFollowUp" && reminder.VehiclePlate == "VPK1234" && reminder.Amount == 3200m);
        Assert.Contains(reminders, reminder => reminder.Type == "PaymentVoucherFollowUp" && reminder.VehiclePlate == "VPK1234" && reminder.Amount == 180m);
    }

    [Fact]
    public void Daily_spend_reminders_include_only_unpaid_items_due_within_ten_calendar_days()
    {
        var today = new DateOnly(2026, 6, 1);
        var reminders = ReminderInbox.Create(
            [], [], [], [],
            [
                new DailySpend { Description = "Overdue", Amount = 100m, DueDate = today.AddDays(-1), IsPaid = false },
                new DailySpend { Description = "Today", Amount = 200m, DueDate = today, IsPaid = false },
                new DailySpend { Description = "Day ten", Amount = 300m, DueDate = today.AddDays(10), IsPaid = false },
                new DailySpend { Description = "Day eleven", Amount = 400m, DueDate = today.AddDays(11), IsPaid = false },
                new DailySpend { Description = "Paid", Amount = 500m, DueDate = today.AddDays(5), IsPaid = true }
            ],
            [], [], [], today);

        Assert.Equal(3, reminders.Count);
        Assert.Contains(reminders, reminder => reminder.Title == "Daily spend due: Overdue" && reminder.DueDate == today.AddDays(-1));
        Assert.Contains(reminders, reminder => reminder.Title == "Daily spend due: Today" && reminder.DueDate == today);
        Assert.Contains(reminders, reminder => reminder.Title == "Daily spend due: Day ten" && reminder.DueDate == today.AddDays(10));
        Assert.DoesNotContain(reminders, reminder => reminder.Title.Contains("Day eleven") || reminder.Title.Contains("Paid"));
        Assert.Equal(["Daily spend due: Day ten"], ReminderInbox.Filter(reminders, "DailySpendDue", "DueSoon", today).Select(reminder => reminder.Title));
        Assert.Equal(["Daily spend due: Overdue"], ReminderInbox.Filter(reminders, "DailySpendDue", "Overdue", today).Select(reminder => reminder.Title));
        Assert.Equal(["Daily spend due: Today"], ReminderInbox.Filter(reminders, "DailySpendDue", "DueToday", today).Select(reminder => reminder.Title));
    }

    [Fact]
    public void Reminder_inbox_filters_by_type_and_due_bucket()
    {
        var vehicleId = Guid.NewGuid();
        var today = new DateOnly(2026, 6, 1);
        var reminders = new[]
        {
            new ReminderItem("LoanFollowUp", "Loan", "VPK1234", vehicleId, today.AddDays(-1), null),
            new ReminderItem("SettlementDue", "Settlement", "VPK1234", vehicleId, today, 25000m),
            new ReminderItem("DeliveryPreparation", "Delivery", "VPK1234", vehicleId, today.AddDays(2), null)
        };

        Assert.Equal(["Loan"], ReminderInbox.Filter(reminders, "LoanFollowUp", "Overdue", today).Select(reminder => reminder.Title));
        Assert.Equal(["Settlement"], ReminderInbox.Filter(reminders, "All", "DueToday", today).Select(reminder => reminder.Title));
        Assert.Equal(["Delivery"], ReminderInbox.Filter(reminders, null, "Upcoming", today).Select(reminder => reminder.Title));
        Assert.Empty(ReminderInbox.Filter(reminders, "SettlementDue", "Overdue", today));
        Assert.True(ReminderInbox.IsValidDueFilter("DueToday"));
        Assert.True(ReminderInbox.IsValidDueFilter("DueSoon"));
        Assert.False(ReminderInbox.IsValidDueFilter("Soon"));
    }

    [Fact]
    public void Priority_actions_only_include_the_signed_in_roles_work_queue()
    {
        var today = new DateOnly(2026, 6, 1);
        var vehicle = new Vehicle { Id = Guid.NewGuid(), PlateNumber = "VPK1234" };
        var actions = PriorityActionQueue.Create(
            ["Loan", "HrSalary"],
            [new LoanApplication { VehicleId = vehicle.Id, CustomerId = Guid.NewGuid(), Status = LoanStatus.Pending, SubmittedAt = today.AddDays(-3) }],
            [new DeliverySchedule { VehicleId = vehicle.Id, Pic = "Delivery", Status = DeliveryStatus.Scheduled, ScheduledDate = today.AddDays(2) }],
            [new SettlementReminder { VehicleId = vehicle.Id, Amount = 10m, Deadline = today, IsPaid = false }],
            [], [], [], [],
            [],
            [new Lead { VehicleId = vehicle.Id, CustomerName = "New lead", Phone = "0123456789", Status = LeadStatus.New }],
            [new HrLeaveRequest { StaffUserId = "staff-1", Status = HrLeaveStatus.Pending, StartDate = today, EndDate = today, Days = 1m }],
            [vehicle],
            today);

        Assert.Contains(actions, action => action.Type == "LoanFollowUp" && action.Target == "Loans");
        Assert.Contains(actions, action => action.Type == "LeaveApproval" && action.Target == "HrSalary");
        Assert.DoesNotContain(actions, action => action.Target is "Delivery" or "Finance" or "Leads" or "Repairs");
    }

    [Fact]
    public void Priority_actions_preserve_source_identity_for_similar_records_without_expanding_roles()
    {
        var today = new DateOnly(2026, 6, 1);
        var vehicle = new Vehicle { Id = Guid.NewGuid(), PlateNumber = "TEST1" };
        var loans = Enumerable.Range(0, 2).Select(_ => new LoanApplication
        {
            Id = Guid.NewGuid(), VehicleId = vehicle.Id, CustomerId = Guid.NewGuid(),
            Status = LoanStatus.Pending, SubmittedAt = today.AddDays(-3)
        }).ToArray();
        var leaves = Enumerable.Range(0, 2).Select(_ => new HrLeaveRequest
        {
            Id = Guid.NewGuid(), StaffUserId = "private-staff", Reason = "Private reason",
            Status = HrLeaveStatus.Pending, StartDate = today, EndDate = today, Days = 1m
        }).ToArray();
        var actions = PriorityActionQueue.Create(["Loan", "HrSalary"], loans, [], [], [], [], [], [], [], [], leaves, [vehicle], today);
        var reminders = ReminderInbox.Create(loans, [], [], [], [], [], [], [vehicle], today);

        Assert.Equal(4, actions.Count);
        Assert.Equal(4, actions.Select(action => (action.Type, action.SourceType, action.SourceId)).Distinct().Count());
        Assert.All(reminders, reminder => Assert.Contains(actions, action =>
            action.Type == reminder.Type && action.SourceType == reminder.SourceType && action.SourceId == reminder.SourceId && action.VehicleId == vehicle.Id));
        Assert.All(actions.Where(action => action.Type == "LeaveApproval"), action =>
        {
            Assert.Equal(nameof(HrLeaveRequest), action.SourceType);
            Assert.Equal(leaves[0].Type.ToString(), action.Subject);
            Assert.Null(action.VehicleId);
        });
        Assert.Empty(PriorityActionQueue.Create([], loans, [], [], [], [], [], [], [], [], leaves, [vehicle], today));
    }

    [Fact]
    public void Loan_priority_actions_are_scoped_to_the_taken_processor()
    {
        var today = new DateOnly(2026, 6, 1);
        var vehicle = new Vehicle { Id = Guid.NewGuid(), PlateNumber = "TAKER1" };
        var assigned = new LoanApplication
        {
            Id = Guid.NewGuid(), VehicleId = vehicle.Id, CustomerId = Guid.NewGuid(),
            Status = LoanStatus.Pending, SubmittedAt = today.AddDays(-3), TakenByUserId = "loan-1"
        };
        var other = assigned with { Id = Guid.NewGuid(), TakenByUserId = "loan-2" };

        var actions = PriorityActionQueue.Create(
            ["Loan"], [assigned, other], [], [], [], [], [], [], [], [], [], [vehicle], today, "loan-1");

        var loanActions = actions.Where(action => action.Type == "LoanFollowUp").ToList();
        Assert.Single(loanActions);
        Assert.Equal(assigned.Id, loanActions[0].SourceId);
    }

    [Fact]
    public void Finance_priority_actions_include_seller_collection_reminders()
    {
        var today = new DateOnly(2026, 9, 7);
        var vehicle = new Vehicle { Id = Guid.NewGuid(), PlateNumber = "COLLECT1" };
        var collection = new SettlementReminder
        {
            VehicleId = vehicle.Id,
            Direction = SettlementDirection.CollectFromSeller,
            PurchasePriceSnapshot = 50_000m,
            BankDebtAmount = 60_000m,
            Amount = 10_000m,
            Deadline = today
        };

        var actions = PriorityActionQueue.Create(["Finance"], [], [], [collection], [], [], [], [], [], [], [], [vehicle], today);

        Assert.Contains(actions, action => action.Type == "SettlementCollectionDue" && action.Target == "Finance" && action.Amount == 10_000m);
    }

    [Fact]
    public void Payment_voucher_follow_up_is_due_until_paid()
    {
        var voucher = new PaymentVoucher
        {
            VehicleId = Guid.NewGuid(),
            PayeeName = "Driver",
            Amount = 180m,
            Purpose = "Outstation Pickup Allowance",
            IssuedDate = new DateOnly(2026, 6, 1),
            Status = PaymentVoucherStatus.Approved
        };

        Assert.True(ReminderRules.IsPaymentVoucherFollowUpDue(voucher, new DateOnly(2026, 6, 1)));
        Assert.False(ReminderRules.IsPaymentVoucherFollowUpDue(voucher, new DateOnly(2026, 5, 31)));
        Assert.False(ReminderRules.IsPaymentVoucherFollowUpDue(voucher with { Status = PaymentVoucherStatus.Paid }, new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void Payment_voucher_pdf_is_stable_marks_pending_vouchers_as_draft_and_lists_standard_fields()
    {
        var voucher = new PaymentVoucher
        {
            Id = Guid.Parse("fedcba98-7654-4321-9876-abcdef123456"),
            VehicleId = Guid.NewGuid(),
            PayeeName = "Ah Ming",
            Amount = 180.50m,
            Purpose = "Outstation Pickup Allowance",
            Status = PaymentVoucherStatus.Pending,
            IssuedDate = new DateOnly(2026, 8, 27),
            Notes = "Booking slip BOOK-1001"
        };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { PlateNumber = "VPK1234" };
        var first = PaymentVoucherPdfFactory.Create(voucher, vehicle);
        var second = PaymentVoucherPdfFactory.Create(voucher, vehicle);
        var content = System.Text.Encoding.ASCII.GetString(first.Content);

        Assert.Equal(first.VoucherNumber, second.VoucherNumber);
        Assert.Equal("YSV-20260827-FEDCBA", first.VoucherNumber);
        Assert.StartsWith("%PDF-", content);
        Assert.Contains("PAYMENT VOUCHER", content);
        Assert.Contains("DRAFT", content);
        Assert.Contains("PAYEE", content);
        Assert.Contains("Ah Ming", content);
        Assert.Contains("VPK1234", content);
        Assert.Contains("0.96 0.97 0.98 rg 36 568 523 90 re f", content);
        Assert.Contains("RM 180.50", content);
        Assert.Contains("Ringgit Malaysia", content);
        Assert.Contains("Fifty Only", content);
        Assert.Contains("PREPARED BY", content);

        var approvedContent = System.Text.Encoding.ASCII.GetString(PaymentVoucherPdfFactory.Create(voucher with { Status = PaymentVoucherStatus.Approved }, vehicle).Content);
        Assert.Contains("STATUS: APPROVED", approvedContent);
        Assert.DoesNotContain("DRAFT", approvedContent);
    }

    [Fact]
    public void Hr_payslip_pdf_contains_configured_payroll_fields_without_statutory_fabrication()
    {
        var payslip = new HrPayslip { StaffUserId = "staff-1", PayPeriodId = Guid.NewGuid(), BaseSalary = 2200m, WorkingDays = 22, DailySalary = 100m, UnpaidLeaveDeduction = 100m, Allowances = 50m, ManualDeductions = 20m, GrossPay = 2250m, NetPay = 2130m };
        var period = new HrPayPeriod { Id = payslip.PayPeriodId, Name = "July 2026", StartDate = new DateOnly(2026, 7, 1), EndDate = new DateOnly(2026, 7, 31), WorkingDays = 22 };
        var content = Encoding.ASCII.GetString(HrPayslipPdfFactory.Create(payslip, period, "Example Staff", "YS HENG AUTOMOTIVE SDN BHD").Content);

        Assert.StartsWith("%PDF-", content);
        Assert.Contains("Monthly Payslip", content);
        Assert.Contains("Example Staff", content);
        Assert.Contains("RM 2,130.00", content);
        Assert.Contains("Manual deductions", content);
        Assert.Contains("EPF", content);
        Assert.Contains("Not recorded", content);
        Assert.Contains("SOCSO", content);
        Assert.Contains("PROVISIONAL PAY", content);
        Assert.DoesNotContain("NET SALARY", content);
        Assert.Contains("not final net salary", content);
    }

    [Fact]
    public void Daily_spend_validation_requires_description_amount_and_due_date()
    {
        var spend = new DailySpend
        {
            Description = " ",
            Amount = 0m,
            DueDate = default
        };

        var result = FinanceRules.ValidateDailySpend(spend);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "daily_spend_description_required");
        Assert.Contains(result.Errors, error => error.Code == "invalid_daily_spend_amount");
        Assert.Contains(result.Errors, error => error.Code == "daily_spend_due_date_required");
    }

    [Fact]
    public void Delivery_preparation_reminder_stops_after_two_day_notice_is_sent()
    {
        var delivery = new DeliverySchedule
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            Pic = "Ah Ming",
            Status = DeliveryStatus.Scheduled,
            ScheduledDate = new DateOnly(2026, 6, 3),
            TwoDayNoticeSent = true
        };

        Assert.False(ReminderRules.IsDeliveryPreparationDue(delivery, new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void Upload_policy_enforces_file_size_limits()
    {
        Assert.True(UploadPolicy.IsAllowed(FileCategory.VehiclePhoto, 3 * 1024 * 1024));
        Assert.False(UploadPolicy.IsAllowed(FileCategory.VehiclePhoto, 9 * 1024 * 1024));
        Assert.True(UploadPolicy.IsAllowed(FileCategory.LoanDocument, 8 * 1024 * 1024));
        Assert.False(UploadPolicy.IsAllowed(FileCategory.LoanDocument, 16 * 1024 * 1024));
        Assert.True(UploadPolicy.MultipartBodyLimit > UploadPolicy.DocumentLimit);
    }

    [Fact]
    public void Document_upload_validation_rejects_vehicle_photo_category()
    {
        var result = UploadPolicy.ValidateDocumentCategory(FileCategory.VehiclePhoto);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "invalid_document_category");
    }

    [Fact]
    public void Collection_evidence_requires_strict_pdf_content_and_matching_declared_type()
    {
        var invalidPdf = "%PDF-1.7\nnot a PDF document"u8.ToArray();
        var payment = new PaymentRecord { VehicleId = Guid.NewGuid(), CustomerId = Guid.NewGuid(), NettPrice = 100m, SalesPrice = 100m };
        var vehicle = new Vehicle { Id = payment.VehicleId, PlateNumber = "ABC1234", Make = "Toyota", Model = "Vios", Year = 2022, CustomerId = payment.CustomerId };
        var customer = new Customer { Id = payment.CustomerId!.Value, Name = "Ali", Phone = "0123" };
        var validPdf = FinanceInvoiceFactory.Create(payment, vehicle, customer, "YSH-INV-2026-000001", "finance-1", DateTime.UtcNow).Content;

        var invalid = UploadPolicy.ValidateCollectionEvidenceContent("receipt.pdf", "application/pdf", invalidPdf);
        var valid = UploadPolicy.ValidateCollectionEvidenceContent("receipt.pdf", "application/pdf", validPdf);
        var mimeMismatch = UploadPolicy.ValidateCollectionEvidenceContent("receipt.pdf", "image/png", validPdf);
        var extensionMismatch = UploadPolicy.ValidateCollectionEvidenceContent("receipt.png", "application/pdf", validPdf);

        Assert.False(invalid.Result.IsValid);
        Assert.Contains(invalid.Result.Errors, error => error.Code == "collection_evidence_content_invalid");
        Assert.True(valid.Result.IsValid);
        Assert.Equal("application/pdf", valid.MimeType);
        Assert.False(mimeMismatch.Result.IsValid);
        Assert.Contains(mimeMismatch.Result.Errors, error => error.Code == "collection_evidence_mime_mismatch");
        Assert.False(extensionMismatch.Result.IsValid);
        Assert.Contains(extensionMismatch.Result.Errors, error => error.Code == "collection_evidence_extension_mismatch");
    }

    [Fact]
    public void Vehicle_intake_voc_accepts_a_valid_pdf_and_rejects_invalid_page_counts_or_malformed_content()
    {
        var validPdf = BuildPdfWithPageCount(1);
        var zeroPagePdf = BuildPdfWithPageCount(0);
        var tooManyPagesPdf = BuildPdfWithPageCount(16);
        var malformedPdf = "%PDF-1.7\nnot a PDF document"u8.ToArray();

        var valid = UploadPolicy.ValidateVehicleIntakeVocContent("voc.pdf", "application/pdf", validPdf);
        var zeroPages = UploadPolicy.ValidateVehicleIntakeVocContent("voc.pdf", "application/pdf", zeroPagePdf);
        var tooManyPages = UploadPolicy.ValidateVehicleIntakeVocContent("voc.pdf", "application/pdf", tooManyPagesPdf);
        var malformed = UploadPolicy.ValidateVehicleIntakeVocContent("voc.pdf", "application/pdf", malformedPdf);
        var mimeMismatch = UploadPolicy.ValidateVehicleIntakeVocContent("voc.pdf", "image/png", validPdf);

        Assert.True(valid.Result.IsValid);
        Assert.Equal("application/pdf", valid.MimeType);
        Assert.Contains(zeroPages.Result.Errors, error => error.Code == "voc_pdf_page_count_invalid");
        Assert.Contains(tooManyPages.Result.Errors, error => error.Code == "voc_pdf_page_limit_exceeded");
        Assert.Contains(malformed.Result.Errors, error => error.Code == "voc_pdf_malformed");
        Assert.Contains(mimeMismatch.Result.Errors, error => error.Code == "voc_mime_mismatch");
    }

    [Fact]
    public void Document_ownership_validation_requires_one_compatible_workflow_record()
    {
        var repairId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        var conflict = DocumentOwnershipRules.Validate(FileCategory.RepairInvoice, repairId, paymentId);
        var invalidRepairCategory = DocumentOwnershipRules.Validate(FileCategory.PaymentReceipt, repairId, null);
        var invalidPaymentCategory = DocumentOwnershipRules.Validate(FileCategory.Voc, null, paymentId);
        var validRepair = DocumentOwnershipRules.Validate(FileCategory.RepairInvoice, repairId, null);
        var validPayment = DocumentOwnershipRules.Validate(FileCategory.PaymentReceipt, null, paymentId);

        Assert.False(conflict.IsValid);
        Assert.Contains(conflict.Errors, error => error.Code == "document_owner_conflict");
        Assert.Contains(invalidRepairCategory.Errors, error => error.Code == "repair_document_category_invalid");
        Assert.Contains(invalidPaymentCategory.Errors, error => error.Code == "payment_document_category_invalid");
        Assert.True(validRepair.IsValid);
        Assert.True(validPayment.IsValid);
    }

    [Fact]
    public void Vehicle_document_ownership_defaults_match_the_approved_categories()
    {
        Assert.Equal(DocumentOwnershipType.Buyer, DocumentOwnershipRules.DefaultFor(FileCategory.IdentityCard));
        Assert.Equal(DocumentOwnershipType.Seller, DocumentOwnershipRules.DefaultFor(FileCategory.PurchaseInvoice));
        Assert.Equal(DocumentOwnershipType.Seller, DocumentOwnershipRules.DefaultFor(FileCategory.Voc));
        Assert.Equal(DocumentOwnershipType.Seller, DocumentOwnershipRules.DefaultFor(FileCategory.ApDocument));
        Assert.Equal(DocumentOwnershipType.Vehicle, DocumentOwnershipRules.DefaultFor(FileCategory.StatusReceipt));
        Assert.Equal(DocumentOwnershipType.Buyer, DocumentOwnershipRules.DefaultFor(FileCategory.LoanDocument));
        Assert.Equal(DocumentOwnershipType.Buyer, DocumentOwnershipRules.DefaultFor(FileCategory.DeliveryDocument));
        Assert.Equal(DocumentOwnershipType.Buyer, DocumentOwnershipRules.DefaultFor(FileCategory.InspectionReport));
        Assert.Equal(DocumentOwnershipType.Buyer, DocumentOwnershipRules.DefaultFor(FileCategory.HandoverPhoto));
        Assert.Equal(DocumentOwnershipType.Buyer, DocumentOwnershipRules.DefaultFor(FileCategory.SignedHandover));
        Assert.Equal(DocumentOwnershipType.Buyer, DocumentOwnershipRules.DefaultFor(FileCategory.Policy));
        Assert.Equal(DocumentOwnershipType.Buyer, DocumentOwnershipRules.DefaultFor(FileCategory.RoadTaxReceipt));
        Assert.Equal(DocumentOwnershipType.Buyer, DocumentOwnershipRules.DefaultFor(FileCategory.WindscreenPolicy));
        Assert.Equal(DocumentOwnershipType.Vehicle, DocumentOwnershipRules.DefaultFor(FileCategory.RepairInvoice));
    }

    [Fact]
    public void Vehicle_document_ownership_validation_requires_the_matching_linked_person()
    {
        var sellerId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var validSeller = DocumentOwnershipRules.Validate(FileCategory.PurchaseInvoice, null, null, DocumentOwnershipType.Seller, null, sellerId);
        var missingBuyer = DocumentOwnershipRules.Validate(FileCategory.IdentityCard, null, null, DocumentOwnershipType.Buyer, null, null);
        var vehicleWithPerson = DocumentOwnershipRules.Validate(FileCategory.RepairInvoice, null, null, DocumentOwnershipType.Vehicle, buyerId, null);

        Assert.True(validSeller.IsValid);
        Assert.Contains(missingBuyer.Errors, error => error.Code == "document_buyer_required");
        Assert.Contains(vehicleWithPerson.Errors, error => error.Code == "document_vehicle_link_invalid");
    }

    [Fact]
    public void Cash_custody_requires_matching_amount_and_separation_of_duties()
    {
        var customerId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: false) with { CustomerId = customerId };
        var payment = new PaymentRecord { Id = Guid.NewGuid(), VehicleId = vehicle.Id, NettPrice = 58000m };
        var request = new CashHandoverCreateRequest(payment.Id, 58000m, "Customer paid cash at showroom");
        var handover = new CashHandover
        {
            PaymentRecordId = payment.Id,
            VehicleId = vehicle.Id,
            CustomerId = customerId,
            Amount = request.Amount,
            CollectedByUserId = "sales-1",
            Status = CashHandoverStatus.ReceivedBySales
        };

        Assert.True(CashCustodyRules.ValidateCreate(request, payment, vehicle).IsValid);
        Assert.Contains(CashCustodyRules.ValidateCreate(request with { Amount = 57000m }, payment, vehicle).Errors, error => error.Code == "cash_handover_amount_mismatch");
        Assert.Contains(CashCustodyRules.ValidateCreate(request with { Amount = 58000.001m }, payment, vehicle).Errors, error => error.Code == "cash_handover_amount_precision_invalid");
        Assert.True(CashCustodyRules.ValidateResponsibleSales(payment, "any-sales-user").IsValid);
        Assert.True(CashCustodyRules.ValidateRequestHandover(handover, "sales-1").IsValid);
        Assert.Contains(CashCustodyRules.ValidateHandOver(handover with { Status = CashHandoverStatus.PendingHandover }, "sales-1").Errors, error => error.Code == "cash_handover_self_approval_forbidden");
        Assert.True(CashCustodyRules.ValidateHandOver(handover with { Status = CashHandoverStatus.PendingHandover }, "finance-1").IsValid);
        var received = handover with { Status = CashHandoverStatus.HandedOver, HandedOverToUserId = "finance-1" };
        Assert.Contains(CashCustodyRules.ValidateAccept(received, "finance-1").Errors, error => error.Code == "cash_handover_checker_required");
        Assert.True(CashCustodyRules.ValidateAccept(received, "finance-2").IsValid);
        Assert.Contains(CashCustodyRules.ValidateReject(received, "finance-2", " ").Errors, error => error.Code == "cash_handover_rejection_reason_required");
        Assert.True(CashCustodyRules.ValidateRecordedTransaction(handover, payment, vehicle, null).IsValid);
    }

    [Fact]
    public void Finance_v2_cash_is_scoped_to_the_assigned_sales_user_and_mismatched_details_can_still_be_safely_rejected()
    {
        var paymentId = Guid.NewGuid();
        var collectionId = Guid.NewGuid();
        var payment = new PaymentRecord { Id = paymentId, FinanceWorkflowVersion = 2, SalesAgentUserId = "sales-1" };
        var handover = new CashHandover { PaymentRecordId = paymentId, CollectionTransactionId = collectionId, Amount = 500m };
        var collection = new CollectionTransaction
        {
            Id = collectionId,
            PaymentRecordId = paymentId,
            Method = CollectionMethod.Cash,
            Status = CollectionStatus.Pending,
            Amount = 499m
        };

        Assert.True(CashCustodyRules.ValidateResponsibleSales(payment, "sales-1").IsValid);
        Assert.Contains(CashCustodyRules.ValidateResponsibleSales(payment, "sales-2").Errors, error => error.Code == "cash_handover_responsible_sales_required");
        Assert.True(CashCustodyRules.ValidateRejectTransaction(handover, payment, collection).IsValid);
        Assert.Contains(CashCustodyRules.ValidateRejectTransaction(handover, payment, collection with { PaymentRecordId = Guid.NewGuid() }).Errors, error => error.Code == "cash_handover_collection_link_mismatch");
    }

    [Fact]
    public void Official_receipt_is_stable_and_contains_a_pdf_for_the_accepted_handover()
    {
        var handover = new CashHandover
        {
            Id = Guid.Parse("efb192b3-c5f8-41ec-827f-56769a8c5f59"),
            PaymentRecordId = Guid.NewGuid(),
            Amount = 58000m
        };
        var vehicle = VehicleSeed.Available(publicVisible: false);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var now = new DateTime(2026, 8, 8, 9, 30, 0, DateTimeKind.Utc);

        var first = OfficialReceiptFactory.Create(handover, vehicle, customer, "finance-1", now);
        var second = OfficialReceiptFactory.Create(handover, vehicle, customer, "finance-1", now.AddHours(1));

        Assert.Equal(first.ReceiptNumber, second.ReceiptNumber);
        Assert.Equal("YSR-20260808-EFB192", first.ReceiptNumber);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(first.Content));
        Assert.Equal(handover.Amount, first.Amount);
    }

    [Fact]
    public void Reconciled_collection_receipt_is_stable_linked_and_uses_the_branded_pdf_family()
    {
        var payment = new PaymentRecord { Id = Guid.NewGuid(), VehicleId = Guid.NewGuid(), FinanceWorkflowVersion = 2 };
        var collection = new CollectionTransaction
        {
            Id = Guid.Parse("aa1192b3-c5f8-41ec-827f-56769a8c5f59"),
            PaymentRecordId = payment.Id,
            Amount = 12500m,
            Method = CollectionMethod.BankTransfer,
            Reference = "BANK-REF-1001",
            ReceivedDate = new DateOnly(2026, 9, 13)
        };
        var invoice = new FinanceInvoice { Id = Guid.NewGuid(), PaymentRecordId = payment.Id, VehicleId = payment.VehicleId, CustomerId = Guid.NewGuid(), CustomerName = "Invoice Customer", CustomerPhone = "0199999999", VehiclePlateNumber = "SNAP123", VehicleDescription = "Honda Civic 2024" };
        var evidence = new DocumentBlob { Id = Guid.NewGuid(), VehicleId = payment.VehicleId, PaymentRecordId = payment.Id, CollectionTransactionId = collection.Id, FileName = "verified-payment.pdf" };
        var vehicle = VehicleSeed.Available(publicVisible: false) with { Id = payment.VehicleId, PlateNumber = "TEST123", Make = "Honda", Model = "Civic", Year = 2024 };
        var customer = new Customer { Id = invoice.CustomerId, Name = "Test Customer", Phone = "0100000000" };
        var now = new DateTime(2026, 9, 13, 9, 30, 0, DateTimeKind.Utc);

        var first = OfficialReceiptFactory.CreateForCollection(collection, payment, invoice, evidence, "finance-checker", now);
        var retry = OfficialReceiptFactory.CreateForCollection(collection, payment, invoice, evidence, "finance-checker", now.AddHours(1));

        Assert.Equal("YSR-20260913-AA1192", first.ReceiptNumber);
        Assert.Equal(first.ReceiptNumber, retry.ReceiptNumber);
        Assert.Equal(collection.Id, first.CollectionTransactionId);
        Assert.Equal(invoice.Id, first.FinanceInvoiceId);
        Assert.Equal(evidence.Id, first.EvidenceDocumentId);
        Assert.Equal(collection.Amount, first.Amount);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(first.Content));
        var pdfText = System.Text.Encoding.ASCII.GetString(first.Content);
        Assert.Contains("OFFICIAL RECEIPT", pdfText);
        Assert.Contains("BANK-REF-1001", pdfText);
        Assert.Contains("Invoice Customer", pdfText);
        Assert.Contains("SNAP123", pdfText);
        Assert.DoesNotContain(customer.Name, pdfText);
        Assert.DoesNotContain(vehicle.PlateNumber, pdfText);
        Assert.DoesNotContain(collection.Id.ToString(), pdfText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Reconciled_collection_receipt_preserves_long_details_on_continuation_pages()
    {
        var payment = new PaymentRecord { Id = Guid.NewGuid(), VehicleId = Guid.NewGuid(), FinanceWorkflowVersion = 2 };
        var collection = new CollectionTransaction
        {
            Id = Guid.NewGuid(),
            PaymentRecordId = payment.Id,
            Amount = 100m,
            Method = CollectionMethod.Other,
            Reference = string.Join(' ', Enumerable.Repeat("LONG-REFERENCE", 40)),
            ReceivedDate = new DateOnly(2026, 9, 13)
        };
        var invoice = new FinanceInvoice { Id = Guid.NewGuid(), PaymentRecordId = payment.Id, VehicleId = payment.VehicleId, CustomerId = Guid.NewGuid(), CustomerName = string.Join(' ', Enumerable.Repeat("Long Customer Name", 12)), CustomerPhone = "0100000000", VehiclePlateNumber = "TEST123", VehicleDescription = "Test Vehicle" };
        var evidence = new DocumentBlob { Id = Guid.NewGuid(), VehicleId = payment.VehicleId, PaymentRecordId = payment.Id, CollectionTransactionId = collection.Id, FileName = string.Join('-', Enumerable.Repeat("evidence", 20)) + ".pdf" };
        var receipt = OfficialReceiptFactory.CreateForCollection(collection, payment, invoice, evidence, "finance-checker", DateTime.UtcNow);
        var pdfText = System.Text.Encoding.ASCII.GetString(receipt.Content);

        var pageCountMarker = System.Text.RegularExpressions.Regex.Match(pdfText, @"/Type /Pages /Kids \[[^\]]+\] /Count (?<count>\d+)");
        Assert.True(pageCountMarker.Success);
        Assert.True(int.Parse(pageCountMarker.Groups["count"].Value) > 1);
        Assert.Contains("Full receipt details", pdfText);
    }

    [Fact]
    public void Photo_upload_validation_rejects_unsupported_image_bytes()
    {
        var result = PhotoUploadRules.CreateThumbnail([1, 2, 3, 4]);

        Assert.False(result.IsValid);
        Assert.Equal("unsupported_image", result.Error?.Code);
        Assert.Null(result.Thumbnail);
    }

    [Fact]
    public void Profit_calculation_subtracts_refurbishment_commission_and_charges()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            PurchasePrice = 42000m,
            ModifiedPurchasePrice = 40000m,
            SellingPrice = 58000m,
            AdditionalCharges = 600m,
            RefurbishmentTotal = 3500m,
            CommissionTotal = 1200m,
            OutstationPickupAllowance = 180m
        };

        Assert.Equal(13720m, ProfitCalculator.EstimatedProfit(vehicle));
    }

    [Fact]
    public void Business_clock_uses_the_singapore_calendar_day()
    {
        Assert.Equal(
            new DateOnly(2026, 6, 2),
            BusinessClock.SingaporeDate(new DateTimeOffset(2026, 6, 1, 17, 0, 0, TimeSpan.Zero)));
        Assert.Equal(
            new DateOnly(2026, 6, 1),
            BusinessClock.SingaporeDate(new DateTimeOffset(2026, 6, 1, 15, 59, 59, TimeSpan.Zero)));
    }

    [Fact]
    public void Dashboard_analytics_period_requires_an_inclusive_iso_date_pair()
    {
        Assert.True(DashboardAnalyticsPeriodRules.TryParse("2026-06-01", "2026-06-30", out var period, out var error));
        Assert.Equal(new DateOnly(2026, 6, 1), period.From);
        Assert.Equal(new DateOnly(2026, 6, 30), period.To);
        Assert.Null(error);
        Assert.False(DashboardAnalyticsPeriodRules.TryParse("2026-06-01", null, out _, out var missingPairError));
        Assert.Contains("both from and to", missingPairError);
        Assert.False(DashboardAnalyticsPeriodRules.TryParse("2026-06-30", "2026-06-01", out _, out var invertedError));
        Assert.Contains("must not be after", invertedError);
    }

    [Fact]
    public void Ai_document_processing_metrics_group_period_activity_without_exposing_document_content()
    {
        var acceptedResult = JsonSerializer.Serialize(new OcrExtractionResult(FileCategory.IdentityCard, 0.92m, [], [], "identity text", [], null));
        var lowConfidenceResult = JsonSerializer.Serialize(new OcrExtractionResult(FileCategory.Voc, 0.70m, [], [], "voc text", [], null));
        var rejectedResult = JsonSerializer.Serialize(new OcrExtractionResult(FileCategory.ApDocument, 0.86m, [], [], "supporting text", [], null));
        var jobs = new[]
        {
            new OcrJob { Category = FileCategory.IdentityCard, Status = OcrJobStatus.NeedsReview, ReviewDecision = OcrReviewDecision.Accepted, ResultJson = acceptedResult, CreatedAt = new DateTime(2026, 6, 10, 8, 0, 0, DateTimeKind.Utc) },
            new OcrJob { Category = FileCategory.Voc, Status = OcrJobStatus.NeedsReview, ReviewDecision = OcrReviewDecision.Pending, ResultJson = lowConfidenceResult, CreatedAt = new DateTime(2026, 6, 11, 8, 0, 0, DateTimeKind.Utc) },
            new OcrJob { Category = FileCategory.RepairInvoice, Status = OcrJobStatus.Failed, CreatedAt = new DateTime(2026, 6, 12, 8, 0, 0, DateTimeKind.Utc) },
            new OcrJob { Category = FileCategory.ApDocument, Status = OcrJobStatus.NeedsReview, ReviewDecision = OcrReviewDecision.Rejected, ResultJson = rejectedResult, CreatedAt = new DateTime(2026, 6, 13, 8, 0, 0, DateTimeKind.Utc) },
            new OcrJob { Category = FileCategory.LoanDocument, Status = OcrJobStatus.NeedsReview, ReviewDecision = OcrReviewDecision.Pending, CreatedAt = new DateTime(2026, 5, 25, 8, 0, 0, DateTimeKind.Utc) }
        };
        var usage = new AiUsageLimitSnapshot(
            new AiServiceLimit { Service = AiService.Ocr, MonthlyRequestLimit = 100 },
            UsedThisMonth: 32,
            RemainingThisMonth: 68);

        var metrics = AiDocumentProcessingMetrics.Create(jobs, usage, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30));

        Assert.Equal(4, metrics.ScanCount);
        Assert.Equal(1, metrics.AcceptedCount);
        Assert.Equal(1, metrics.RejectedCount);
        Assert.Equal(1, metrics.LowConfidenceCount);
        Assert.Equal(1, metrics.FailedCount);
        Assert.Equal(2, metrics.PendingReviewCount);
        Assert.Equal(32, metrics.UsedThisMonth);
        Assert.Equal(100, metrics.MonthlyRequestLimit);
        Assert.Equal(68, metrics.RemainingThisMonth);
        Assert.Collection(metrics.Categories,
            category => Assert.Equal(("IC", 1, 1, 0, 0, 0), (category.Label, category.ScanCount, category.AcceptedCount, category.RejectedCount, category.LowConfidenceCount, category.FailedCount)),
            category => Assert.Equal(("VOC", 1, 0, 0, 1, 0), (category.Label, category.ScanCount, category.AcceptedCount, category.RejectedCount, category.LowConfidenceCount, category.FailedCount)),
            category => Assert.Equal(("Invoices & receipts", 1, 0, 0, 0, 1), (category.Label, category.ScanCount, category.AcceptedCount, category.RejectedCount, category.LowConfidenceCount, category.FailedCount)),
            category => Assert.Equal(("Supporting documents", 1, 0, 1, 0, 0), (category.Label, category.ScanCount, category.AcceptedCount, category.RejectedCount, category.LowConfidenceCount, category.FailedCount)));
        var responseJson = JsonSerializer.Serialize(metrics);
        Assert.DoesNotContain("identity text", responseJson);
        Assert.DoesNotContain("voc text", responseJson);
        Assert.DoesNotContain("supporting text", responseJson);
    }

    [Fact]
    public void Dashboard_metrics_use_repair_jobs_for_repair_cost_and_profit()
    {
        var vehicleId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            Id = vehicleId,
            PurchasePrice = 42000m,
            SellingPrice = 58000m,
            AdditionalCharges = 600m,
            RefurbishmentTotal = 3500m,
            CommissionTotal = 1200m
        };
        var repairs = new[]
        {
            new RepairJob { VehicleId = vehicleId, WhatToDo = "Paint touch-up", Cost = 450m },
            new RepairJob { VehicleId = vehicleId, WhatToDo = "Interior clean", Cost = 550m }
        };

        var summary = DashboardMetrics.Create(
            [vehicle],
            [],
            [],
            [],
            [],
            repairs,
            [
                new SupplierInvoice { VehicleId = vehicleId, SupplierName = "ABC Spray", InvoiceNumber = "S-1", Amount = 500m },
                new SupplierInvoice { VehicleId = vehicleId, SupplierName = "Tint Shop", InvoiceNumber = "S-2", Amount = 1500m }
            ],
            [],
            [],
            [],
            [],
            [
                new Lead { VehicleId = vehicleId, CustomerName = "Ali", Phone = "012", Status = LeadStatus.Closed },
                new Lead { VehicleId = vehicleId, CustomerName = "Tan", Phone = "013", Status = LeadStatus.New }
            ],
            new DateOnly(2026, 5, 30));

        Assert.Equal(1000m, summary.RepairCost);
        Assert.Equal(14400m, summary.EstimatedProfit);
        Assert.Equal(summary.EstimatedProfit, summary.TotalProfit);
        Assert.Equal("Tint Shop", summary.TopSupplier);
        Assert.Equal(1, summary.SalesPerformance);
    }

    [Fact]
    public void Vehicle_repair_cost_uses_final_repair_total_then_refurbishment_fallback()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            Id = Guid.NewGuid(),
            RefurbishmentTotal = 1200m,
            RepairCost = 9999m
        };
        var repairs = new[]
        {
            new RepairJob { VehicleId = vehicle.Id, WhatToDo = "Polish", Cost = 450m },
            new RepairJob { VehicleId = vehicle.Id, WhatToDo = "Paint", Cost = 1500m, ChecklistDone = true, ApprovalStatus = RepairApprovalStatus.Pending }
        };

        var costs = VehicleRepairCosts.ByVehicle(repairs);

        Assert.Equal(450m, VehicleRepairCosts.EffectiveCost(vehicle, costs));
        Assert.Equal(1200m, VehicleRepairCosts.EffectiveCost(vehicle with { Id = Guid.NewGuid() }, costs));
    }

    [Fact]
    public void Dashboard_metrics_use_broker_commissions_for_profit_when_present()
    {
        var vehicleId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            Id = vehicleId,
            PurchasePrice = 42000m,
            SellingPrice = 58000m,
            AdditionalCharges = 600m,
            RefurbishmentTotal = 3500m,
            CommissionTotal = 1200m
        };

        var summary = DashboardMetrics.Create(
            [vehicle],
            [],
            [],
            [],
            [],
            [],
            [],
            [
                new BrokerCommission { VehicleId = vehicleId, BrokerName = "Ah Chong", Amount = 1800m },
                new BrokerCommission { VehicleId = vehicleId, BrokerName = "Synthetic", Amount = 10_000m, ClaimStatus = BrokerCommissionClaimStatus.PendingApproval }
            ],
            [],
            [],
            [],
            [],
            new DateOnly(2026, 5, 30));

        Assert.Equal(11300m, summary.EstimatedProfit);
        Assert.Equal(summary.EstimatedProfit, summary.TotalProfit);
    }

    [Fact]
    public void Dashboard_metrics_use_payment_vouchers_for_pickup_allowance_profit_when_present()
    {
        var vehicleId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: true) with
        {
            Id = vehicleId,
            PurchasePrice = 42000m,
            SellingPrice = 58000m,
            AdditionalCharges = 600m,
            RefurbishmentTotal = 3500m,
            CommissionTotal = 1200m,
            OutstationPickupAllowance = 100m
        };

        var summary = DashboardMetrics.Create(
            [vehicle],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [new PaymentVoucher { VehicleId = vehicleId, PayeeName = "Driver", Amount = 180m, Purpose = "Outstation Pickup Allowance", IssuedDate = new DateOnly(2026, 6, 3) }],
            [],
            [],
            [],
            new DateOnly(2026, 5, 30));

        Assert.Equal(11720m, summary.EstimatedProfit);
        Assert.Equal(summary.EstimatedProfit, summary.TotalProfit);
    }

    [Fact]
    public void Dashboard_metrics_group_unsold_stock_into_aging_buckets()
    {
        var today = new DateOnly(2026, 6, 1);
        var summary = DashboardMetrics.Create(
            [
                VehicleSeed.Available(publicVisible: true) with { IntakeDate = today.AddDays(-10) },
                VehicleSeed.LoanProcessing(publicVisible: false) with { IntakeDate = today.AddDays(-45) },
                VehicleSeed.Available(publicVisible: false) with { IntakeDate = today.AddDays(-75) },
                VehicleSeed.Sold(publicVisible: false) with { IntakeDate = today.AddDays(-90) }
            ],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            [],
            today);

        Assert.Equal(3, summary.TotalStock);
        Assert.Equal(1, summary.VehicleAging);
        Assert.Contains(summary.AgingBuckets, bucket => bucket.Label == "0-30" && bucket.Count == 1);
        Assert.Contains(summary.AgingBuckets, bucket => bucket.Label == "31-60" && bucket.Count == 1);
        Assert.Contains(summary.AgingBuckets, bucket => bucket.Label == "61+" && bucket.Count == 1);
    }

    [Fact]
    public void Dashboard_current_stock_financials_exclude_sold_vehicles()
    {
        var today = new DateOnly(2026, 6, 1);
        var available = VehicleSeed.Available(publicVisible: true) with
        {
            Id = Guid.NewGuid(),
            PurchasePrice = 42000m,
            ModifiedPurchasePrice = 40000m,
            SellingPrice = 58000m,
            AdditionalCharges = 600m,
            RefurbishmentTotal = 1000m,
            CommissionTotal = 1200m,
            OutstationPickupAllowance = 100m
        };
        var sold = VehicleSeed.Sold(publicVisible: false) with
        {
            Id = Guid.NewGuid(),
            PurchasePrice = 20000m,
            SellingPrice = 30000m,
            RefurbishmentTotal = 9000m,
            CommissionTotal = 500m
        };

        var summary = DashboardMetrics.Create(
            [available, sold],
            [], [], [], [], [], [], [], [], [], [], [],
            today);

        Assert.Equal(1, summary.TotalStock);
        Assert.Equal(40000m, summary.PurchaseCost);
        Assert.Equal(1000m, summary.RepairCost);
        Assert.Equal(16300m, summary.TotalProfit);
        Assert.Equal(summary.TotalProfit, summary.EstimatedProfit);
        Assert.Contains(summary.ProfitBreakdown, item => item.Label == "Purchase Cost" && item.Amount == 40000m);
        Assert.Contains(summary.ProfitBreakdown, item => item.Label == "Repair Cost" && item.Amount == 1000m);
        Assert.Contains(summary.ProfitBreakdown, item => item.Label == "Estimated Profit" && item.Amount == 16300m);
    }

    [Fact]
    public void Dashboard_metrics_create_chart_ready_management_insights()
    {
        var today = new DateOnly(2026, 6, 1);
        var availableVehicleId = Guid.NewGuid();
        var loanVehicleId = Guid.NewGuid();
        var soldVehicleId = Guid.NewGuid();
        var vehicles = new[]
        {
            VehicleSeed.Available(publicVisible: true) with
            {
                Id = availableVehicleId,
                StockOwner = StockOwner.YSHeng,
                PurchasePrice = 42000m,
                SellingPrice = 58000m,
                AdditionalCharges = 600m,
                RefurbishmentTotal = 3500m,
                CommissionTotal = 1200m,
                OutstationPickupAllowance = 100m
            },
            VehicleSeed.LoanProcessing(publicVisible: false) with
            {
                Id = loanVehicleId,
                StockOwner = StockOwner.KS,
                PurchasePrice = 30000m,
                SellingPrice = 42000m,
                AdditionalCharges = 300m,
                RefurbishmentTotal = 2000m,
                CommissionTotal = 900m
            },
            VehicleSeed.Sold(publicVisible: false) with
            {
                Id = soldVehicleId,
                StockOwner = StockOwner.KS,
                PurchasePrice = 20000m,
                SellingPrice = 30000m,
                RefurbishmentTotal = 1000m,
                CommissionTotal = 500m
            },
            VehicleSeed.Sold(publicVisible: false) with
            {
                Id = Guid.NewGuid(),
                Make = "Smoke",
                Model = "Workflow",
                StockOwner = StockOwner.KS
            }
        };

        var summary = DashboardMetrics.Create(
            vehicles,
            [new LoanApplication { VehicleId = loanVehicleId, CustomerId = Guid.NewGuid(), Status = LoanStatus.Pending, SubmittedAt = today.AddDays(-4) }],
            [new DeliverySchedule { VehicleId = loanVehicleId, Pic = "Ah Ming", Status = DeliveryStatus.Scheduled, ScheduledDate = today.AddDays(2) }],
            [
                new PaymentRecord { VehicleId = loanVehicleId, NettPrice = 58000m, Status = PaymentStatus.Disbursed, BankFollowUpDate = today, CreatedAt = new DateTime(2026, 5, 31, 0, 0, 0, DateTimeKind.Utc) },
                new PaymentRecord { VehicleId = soldVehicleId, NettPrice = 30000m, Status = PaymentStatus.Reconciled, CreatedAt = new DateTime(2026, 5, 28, 0, 0, 0, DateTimeKind.Utc) }
            ],
            [
                new SettlementReminder { VehicleId = availableVehicleId, Amount = 25000m, Deadline = today, IsPaid = false },
                new SettlementReminder { VehicleId = soldVehicleId, Amount = 12000m, Deadline = today, IsPaid = true }
            ],
            [new RepairJob { VehicleId = availableVehicleId, WhatToDo = "Paint", Cost = 450m }],
            [
                new SupplierInvoice { VehicleId = availableVehicleId, SupplierName = "ABC Spray", InvoiceNumber = "S-1", Amount = 500m },
                new SupplierInvoice { VehicleId = loanVehicleId, SupplierName = "Tint Shop", InvoiceNumber = "S-2", Amount = 1500m },
                new SupplierInvoice { VehicleId = soldVehicleId, SupplierName = "ABC Spray", InvoiceNumber = "S-3", Amount = 700m }
            ],
            [new BrokerCommission { VehicleId = availableVehicleId, BrokerName = "Broker A", Amount = 1800m }],
            [
                new PaymentVoucher { VehicleId = availableVehicleId, PayeeName = "Driver", Amount = 180m, Purpose = "Outstation Pickup Allowance", IssuedDate = today, Status = PaymentVoucherStatus.Approved },
                new PaymentVoucher { VehicleId = soldVehicleId, PayeeName = "Runner", Amount = 90m, Purpose = "JPJ", IssuedDate = today, Status = PaymentVoucherStatus.Paid }
            ],
            [new DailySpend { Description = "Electric", Amount = 480m, DueDate = today, IsPaid = false }],
            [
                new DebtRecoveryCase { VehicleId = loanVehicleId, CustomerId = Guid.NewGuid(), BalanceAmount = 3200m, Status = DebtRecoveryStatus.Open, FollowUpDate = today },
                new DebtRecoveryCase { VehicleId = soldVehicleId, CustomerId = Guid.NewGuid(), BalanceAmount = 1000m, Status = DebtRecoveryStatus.Closed, FollowUpDate = today }
            ],
            [
                new Lead { VehicleId = availableVehicleId, CustomerName = "Ali", Phone = "012", Status = LeadStatus.New, CreatedAt = new DateTime(2026, 6, 1, 1, 0, 0, DateTimeKind.Utc) },
                new Lead { VehicleId = availableVehicleId, CustomerName = "Aminah", Phone = "015", Status = LeadStatus.Contacted, CreatedAt = new DateTime(2026, 5, 15, 1, 0, 0, DateTimeKind.Utc) },
                new Lead { VehicleId = loanVehicleId, CustomerName = "Tan", Phone = "013", Status = LeadStatus.Contacted, CreatedAt = new DateTime(2026, 4, 15, 1, 0, 0, DateTimeKind.Utc) },
                new Lead { VehicleId = soldVehicleId, CustomerName = "Lim", Phone = "014", Status = LeadStatus.Closed, CreatedAt = new DateTime(2026, 6, 1, 2, 0, 0, DateTimeKind.Utc) },
                new Lead { VehicleId = LeadCapture.GeneralContactVehicleId, CustomerName = "Lee", Phone = "016", Status = LeadStatus.New, CreatedAt = new DateTime(2026, 6, 1, 3, 0, 0, DateTimeKind.Utc) }
            ],
            today);

        Assert.Contains(summary.StockStatusMix, item => item.Label == "Available" && item.Count == 1);
        Assert.Contains(summary.StockStatusMix, item => item.Label == "LoanProcessing" && item.Count == 1);
        Assert.Contains(summary.StockStatusMix, item => item.Label == "Sold" && item.Count == 2);
        Assert.Contains(summary.StockOwnerMix, item => item.Label == "YSHeng" && item.Count == 1);
        Assert.Contains(summary.StockOwnerMix, item => item.Label == "KS" && item.Count == 3);
        Assert.Contains(summary.MoneyRiskBreakdown, item => item.Label == "Outstanding Payment" && item.Amount == 58000m);
        Assert.Contains(summary.MoneyRiskBreakdown, item => item.Label == "Unpaid Settlement" && item.Amount == 25000m);
        Assert.Contains(summary.MoneyRiskBreakdown, item => item.Label == "Open Debt Recovery" && item.Amount == 3200m);
        Assert.Contains(summary.MoneyRiskBreakdown, item => item.Label == "Unpaid Daily Spend" && item.Amount == 480m);
        Assert.Contains(summary.MoneyRiskBreakdown, item => item.Label == "Open Payment Voucher" && item.Amount == 180m);
        Assert.DoesNotContain(summary.WorkflowBlockers.ByType, item => item.Label == "DeliveryPreparation");
        Assert.Contains(summary.WorkflowBlockers.DueBuckets, item => item.Label == "Overdue" && item.Count == 2);
        Assert.Contains(summary.WorkflowBlockers.DueBuckets, item => item.Label == "DueToday" && item.Count == 5);
        Assert.Contains(summary.WorkflowBlockers.DueBuckets, item => item.Label == "Upcoming" && item.Count == 0);
        Assert.Contains(summary.SalesFunnel.Stages, item => item.Label == "Closed" && item.Count == 1);
        Assert.Equal(20m, summary.SalesFunnel.ConversionRate);
        Assert.Equal(2, summary.TopEnquiredVehicles[0].Count);
        Assert.Contains(vehicles[0].PlateNumber, summary.TopEnquiredVehicles[0].Label);
        Assert.Equal(2, summary.RepairCostByVehicle.Length);
        Assert.Equal(2000m, summary.RepairCostByVehicle[0].Amount);
        Assert.Contains(vehicles[1].PlateNumber, summary.RepairCostByVehicle[0].Label);
        Assert.DoesNotContain(summary.RepairCostByVehicle, item => item.Amount == 1000m);
        Assert.Single(summary.TopSellingModels);
        Assert.Equal(1, summary.TopSellingModels[0].Count);
        Assert.DoesNotContain(summary.TopSellingModels, item => item.Label == "Smoke Workflow");
        Assert.Equal(6, summary.LeadTrend.Length);
        Assert.Equal("Jun 26", summary.LeadTrend[^1].Label);
        Assert.Equal(3, summary.LeadTrend[^1].Count);
        Assert.Contains(summary.ProfitBreakdown, item => item.Label == "Repair Cost" && item.Amount == summary.RepairCost);
        Assert.Contains(summary.ProfitBreakdown, item => item.Label == "Estimated Profit" && item.Amount == summary.TotalProfit);
        Assert.Equal(["Tint Shop", "ABC Spray"], summary.SupplierSpendTop.Select(item => item.Label).ToArray());
    }

    [Fact]
    public void Dashboard_metrics_scope_sales_profit_and_refurbishment_to_the_selected_singapore_period()
    {
        var today = new DateOnly(2026, 6, 2);
        var soldInsidePeriodId = Guid.NewGuid();
        var soldOutsidePeriodId = Guid.NewGuid();
        var vehicles = new[]
        {
            VehicleSeed.Sold(publicVisible: false) with
            {
                Id = soldInsidePeriodId,
                Make = "Toyota",
                Model = "Vios",
                PurchasePrice = 20000m,
                SellingPrice = 30000m,
                CommissionTotal = 500m,
                SoldAt = new DateTime(2026, 5, 31, 17, 0, 0, DateTimeKind.Utc)
            },
            VehicleSeed.Sold(publicVisible: false) with
            {
                Id = soldOutsidePeriodId,
                Make = "Honda",
                Model = "City",
                PurchasePrice = 15000m,
                SellingPrice = 25000m,
                SoldAt = new DateTime(2026, 5, 31, 15, 59, 59, DateTimeKind.Utc)
            }
        };

        var summary = DashboardMetrics.Create(
            vehicles,
            [], [],
            [new PaymentRecord { VehicleId = soldInsidePeriodId, NettPrice = 15000m, Status = PaymentStatus.Pending }],
            [
                new SettlementReminder { VehicleId = soldInsidePeriodId, Amount = 2000m, Deadline = today, IsPaid = false },
                new SettlementReminder { VehicleId = soldOutsidePeriodId, Direction = SettlementDirection.CollectFromSeller, PurchasePriceSnapshot = 20_000m, BankDebtAmount = 20_900m, Amount = 900m, Deadline = today, IsPaid = false }
            ],
            [
                new RepairJob { VehicleId = soldInsidePeriodId, WhatToDo = "Paint", Cost = 1000m, ChecklistDone = false, ExpectedCompletionDate = today.AddDays(-1), CreatedAt = new DateTime(2026, 6, 1, 2, 0, 0, DateTimeKind.Utc) },
                new RepairJob { VehicleId = soldOutsidePeriodId, WhatToDo = "Tyres", Cost = 800m, ChecklistDone = true, CreatedAt = new DateTime(2026, 5, 31, 2, 0, 0, DateTimeKind.Utc) }
            ],
            [], [], [], [],
            [new DebtRecoveryCase { VehicleId = soldInsidePeriodId, CustomerId = Guid.NewGuid(), BalanceAmount = 3000m, Status = DebtRecoveryStatus.Open, FollowUpDate = today }],
            [new Lead { VehicleId = soldInsidePeriodId, CustomerName = "Ali", Phone = "012", Status = LeadStatus.Closed, CreatedAt = new DateTime(2026, 5, 31, 17, 0, 0, DateTimeKind.Utc) }],
            today,
            new DateOnly(2026, 6, 1),
            today);

        Assert.Equal(1, summary.TotalSales);
        Assert.Equal(8500m, summary.ActualProfit);
        Assert.Equal(18000m, summary.OutstandingCollection);
        Assert.Equal(1, summary.SettlementDue);
        Assert.Equal(2000m, summary.SettlementDueAmount);
        Assert.Equal(1000m, summary.Refurbishment.FinalRepairSpend);
        Assert.Equal(1, summary.Refurbishment.VehicleCount);
        Assert.Equal(1000m, summary.Refurbishment.AverageSpendPerVehicle);
        Assert.Equal(1, summary.Refurbishment.WorkInProgressCount);
        Assert.Equal(1, summary.Refurbishment.OverdueWorkCount);
        Assert.Single(summary.Refurbishment.HighestCostVehicles);
        Assert.Contains(summary.TopSellingModels, item => item.Label == "Toyota Vios" && item.Count == 1);
        Assert.Single(summary.LeadTrend);
        Assert.Equal("Jun 26", summary.LeadTrend[0].Label);
    }

    [Fact]
    public void Broker_commission_validation_requires_vehicle_broker_and_positive_amount()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var commission = new BrokerCommission
        {
            VehicleId = Guid.NewGuid(),
            BrokerName = " ",
            Amount = 0m
        };

        var result = FinanceRules.ValidateBrokerCommission(commission, [vehicle]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_not_found");
        Assert.Contains(result.Errors, error => error.Code == "broker_name_required");
        Assert.Contains(result.Errors, error => error.Code == "invalid_broker_commission_amount");
    }

    [Fact]
    public void Broker_commission_validation_requires_cp58_before_prepared()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var commission = new BrokerCommission
        {
            VehicleId = vehicle.Id,
            BrokerName = "Ah Chong",
            Amount = 1200m,
            Cp58Required = false,
            Cp58Prepared = true
        };

        var result = FinanceRules.ValidateBrokerCommission(commission, [vehicle]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "cp58_required_missing");

        // Legacy commissions must stay undated; an explicit invalid sentinel must
        // not enter the deadline scheduler, and date edits cannot alter payment.
        var valid = commission with { Cp58Prepared = false };
        Assert.True(FinanceRules.ValidateBrokerCommission(valid, [vehicle]).IsValid);
        Assert.True(FinanceRules.ValidateBrokerCommission(valid with { DueDate = new DateOnly(2026, 10, 10) }, [vehicle]).IsValid);
        Assert.Contains(FinanceRules.ValidateBrokerCommission(valid with { DueDate = DateOnly.MinValue }, [vehicle]).Errors,
            error => error.Code == "invalid_commission_due_date");
    }

    [Fact]
    public void Debt_recovery_validation_requires_vehicle_customer_balance_and_follow_up_date()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan", Phone = "0123456789" };
        var debt = new DebtRecoveryCase
        {
            VehicleId = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            BalanceAmount = 0m,
            FollowUpDate = default
        };

        var result = FinanceRules.ValidateDebtRecovery(debt, [vehicle], [customer]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_not_found");
        Assert.Contains(result.Errors, error => error.Code == "customer_not_found");
        Assert.Contains(result.Errors, error => error.Code == "invalid_debt_balance_amount");
        Assert.Contains(result.Errors, error => error.Code == "debt_follow_up_date_required");
    }

    [Fact]
    public void Payment_voucher_validation_requires_vehicle_payee_amount_purpose_and_issued_date()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var voucher = new PaymentVoucher
        {
            VehicleId = Guid.NewGuid(),
            PayeeName = " ",
            Amount = 0m,
            Purpose = " ",
            IssuedDate = default
        };

        var result = FinanceRules.ValidatePaymentVoucher(voucher, [vehicle]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_not_found");
        Assert.Contains(result.Errors, error => error.Code == "payment_voucher_payee_required");
        Assert.Contains(result.Errors, error => error.Code == "invalid_payment_voucher_amount");
        Assert.Contains(result.Errors, error => error.Code == "payment_voucher_purpose_required");
        Assert.Contains(result.Errors, error => error.Code == "payment_voucher_issued_date_required");
    }

    [Fact]
    public void Repair_validation_rejects_blank_task_and_negative_cost()
    {
        var repair = new RepairJob
        {
            VehicleId = Guid.NewGuid(),
            WhatToDo = " ",
            Cost = -1m
        };

        var result = RepairRules.Validate(repair);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "repair_task_required");
        Assert.Contains(result.Errors, error => error.Code == "invalid_repair_cost");
    }

    [Fact]
    public void Repair_receipt_validation_requires_named_nonnegative_items()
    {
        var invalid = new ConfirmRepairReceiptRequest(
            Guid.NewGuid(),
            "Workshop",
            "INV-1",
            100m,
            [new ConfirmRepairReceiptItemRequest(" ", null, -1m, 1)]);
        var valid = new ConfirmRepairReceiptRequest(
            Guid.NewGuid(),
            "Workshop",
            "INV-1",
            100m,
            [new ConfirmRepairReceiptItemRequest("Replace wiper", "Wiper", 100m, 1)]);

        Assert.False(RepairReceiptRules.Validate(invalid).IsValid);
        Assert.Contains(RepairReceiptRules.Validate(invalid).Errors, error => error.Code == "repair_receipt_items_invalid");
        Assert.True(RepairReceiptRules.Validate(valid).IsValid);
    }

    [Fact]
    public void Repair_receipt_retry_requires_the_same_saved_document_and_normalized_items()
    {
        var receipt = new RepairReceipt
        {
            RepairJobId = Guid.NewGuid(),
            DocumentId = Guid.NewGuid(),
            SupplierName = "Workshop",
            InvoiceNumber = "INV-100",
            TotalAmount = 125m
        };
        var items = new[]
        {
            new RepairReceiptItem
            {
                RepairReceiptId = receipt.Id,
                Description = "Replace wiper",
                RepairPart = "Wiper",
                Quantity = "1",
                Unit = "pc",
                UnitPrice = 125m,
                Amount = 125m,
                SortOrder = 1
            }
        };
        var equivalent = new ConfirmRepairReceiptRequest(
            receipt.DocumentId,
            " Workshop ",
            " INV-100 ",
            125m,
            [new ConfirmRepairReceiptItemRequest(" Replace wiper ", " Wiper ", 125m, 1, " 1 ", " pc ", 125m)]);

        Assert.True(RepairReceiptRules.MatchesSavedReceipt(receipt, items, equivalent));
        Assert.False(RepairReceiptRules.MatchesSavedReceipt(receipt, items, equivalent with { TotalAmount = 126m }));
        Assert.False(RepairReceiptRules.MatchesSavedReceipt(receipt, items, equivalent with
        {
            Items = [new ConfirmRepairReceiptItemRequest("Replace wiper", "Wiper", 126m, 1, "1", "pc", 125m)]
        }));
    }

    [Fact]
    public void Repair_receipt_create_retry_requires_the_same_saved_repair_invoice_receipt_and_items()
    {
        var vehicleId = Guid.NewGuid();
        var repair = new RepairJob
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicleId,
            RepairPart = "Wiper",
            WhatToDo = "Replace worn wiper",
            Cost = 125m,
            ChecklistDone = false,
            AssignedTo = "Workshop A",
            StartedOn = new DateOnly(2026, 9, 7),
            ExpectedCompletionDate = new DateOnly(2026, 9, 8),
            ApprovalStatus = RepairApprovalStatus.Pending
        };
        var invoice = new SupplierInvoice
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicleId,
            SupplierId = Guid.NewGuid(),
            SupplierName = "Workshop A",
            InvoiceNumber = "INV-100",
            PlateNumberOnInvoice = "VAA 100",
            InvoiceDate = new DateOnly(2026, 9, 7),
            Amount = 125m,
            DueDate = new DateOnly(2026, 9, 14)
        };
        var receipt = new RepairReceipt
        {
            RepairJobId = repair.Id,
            DocumentId = Guid.NewGuid(),
            SupplierName = "Workshop A",
            InvoiceNumber = "INV-100",
            TotalAmount = 125m
        };
        var items = new[]
        {
            new RepairReceiptItem
            {
                RepairReceiptId = receipt.Id,
                Description = "Replace wiper",
                RepairPart = "Wiper",
                Quantity = "1",
                Unit = "pc",
                UnitPrice = 125m,
                Amount = 125m,
                SortOrder = 1
            }
        };
        var retry = new CreateRepairWithReceiptRequest(
            repair with { Id = Guid.NewGuid(), RepairPart = " Wiper " },
            invoice with { Id = Guid.NewGuid(), SupplierName = " Workshop A ", InvoiceNumber = " INV-100 " },
            new ConfirmRepairReceiptRequest(
                receipt.DocumentId,
                " Workshop A ",
                " INV-100 ",
                125m,
                [new ConfirmRepairReceiptItemRequest(" Replace wiper ", " Wiper ", 125m, 1, " 1 ", " pc ", 125m)]));

        Assert.True(RepairReceiptRules.MatchesSavedCreate(repair, invoice, receipt, items, retry));
        Assert.False(RepairReceiptRules.MatchesSavedCreate(repair, invoice, receipt, items, retry with
        {
            Repair = retry.Repair with { Cost = 126m }
        }));
        Assert.False(RepairReceiptRules.MatchesSavedCreate(repair, invoice, receipt, items, retry with
        {
            Invoice = retry.Invoice with { Amount = 126m }
        }));
        Assert.False(RepairReceiptRules.MatchesSavedCreate(repair, invoice, receipt, items, retry with
        {
            Receipt = retry.Receipt with
            {
                Items = [new ConfirmRepairReceiptItemRequest("Replace wiper", "Wiper", 126m, 1, "1", "pc", 125m)]
            }
        }));
    }

    [Fact]
    public void Reviewed_ocr_retry_compares_canonical_fields_items_and_notes_not_json_property_order()
    {
        var stored = new OcrReviewedResult(
            new Dictionary<string, string?>
            {
                ["supplierName"] = "Workshop",
                ["invoiceNumber"] = "INV-100"
            },
            [new OcrLineItem("Replace wiper", "1", "125.00", "125.00", 0.90m, "Replace wiper 1 125.00", "pc")]);
        var retried = new OcrReviewedResult(
            new Dictionary<string, string?>
            {
                ["invoiceNumber"] = " inv-100 ",
                ["supplierName"] = " workshop "
            },
            [new OcrLineItem(" replace  wiper ", "1", "125.00", "125.00", 0.90m, " Replace wiper 1 125.00 ", "pc")]);

        Assert.True(OcrReviewRetryRules.MatchesSavedReview(JsonSerializer.Serialize(stored), " Reviewed and applied ", retried, "reviewed AND applied"));
        Assert.False(OcrReviewRetryRules.MatchesSavedReview(JsonSerializer.Serialize(stored), "Reviewed and applied", retried with
        {
            Fields = new Dictionary<string, string?> { ["supplierName"] = "Other workshop", ["invoiceNumber"] = "INV-100" }
        }, "Reviewed and applied"));
        Assert.False(OcrReviewRetryRules.MatchesSavedReview(JsonSerializer.Serialize(stored), "Reviewed and applied", retried, "Changed note"));
        var duplicateSavedFields = stored with
        {
            Fields = new Dictionary<string, string?>
            {
                ["supplierName"] = "Workshop",
                ["SUPPLIERNAME"] = "Workshop"
            }
        };
        Assert.False(OcrReviewRetryRules.MatchesSavedReview(JsonSerializer.Serialize(duplicateSavedFields), "Reviewed and applied", retried with
        {
            Fields = new Dictionary<string, string?>
            {
                ["supplierName"] = "Workshop",
                ["invoiceNumber"] = "INV-100"
            }
        }, "Reviewed and applied"));
    }

    [Fact]
    public void Repair_validation_requires_approval_before_high_cost_completion()
    {
        var repair = new RepairJob
        {
            VehicleId = Guid.NewGuid(),
            WhatToDo = "Gearbox repair",
            Cost = 1500m,
            ChecklistDone = true,
            ApprovalStatus = RepairApprovalStatus.Pending
        };

        var result = RepairRules.Validate(repair);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "repair_approval_required");
        Assert.False(RepairRules.IsCostFinal(repair));
        Assert.True(RepairRules.IsCostFinal(repair with { ApprovalStatus = RepairApprovalStatus.Approved }));
    }

    [Fact]
    public void Dashboard_metrics_show_uncontacted_leads_and_incomplete_repair_work()
    {
        var vehicleId = Guid.NewGuid();
        var vehicle = VehicleSeed.Available(publicVisible: true) with { Id = vehicleId, PlateNumber = "VPK1234", Make = "Toyota", Model = "Vios" };

        var summary = DashboardMetrics.Create(
            [vehicle], [], [], [], [],
            [new RepairJob { VehicleId = vehicleId, WhatToDo = "Paint touch-up", ChecklistDone = false }],
            [], [], [], [], [],
            [
                new Lead { VehicleId = vehicleId, CustomerName = "Ali", Phone = "012", Status = LeadStatus.New, CreatedAt = DateTime.UtcNow.AddHours(-25) },
                new Lead { VehicleId = vehicleId, CustomerName = "Tan", Phone = "013", Status = LeadStatus.Contacted, CreatedAt = DateTime.UtcNow.AddHours(-48) }
            ],
            new DateOnly(2026, 5, 30));

        Assert.Equal(1, summary.LeadsAwaitingFirstResponse);
        Assert.Contains(summary.RepairWorkInProgress, item => item.Label == "VPK1234 · Toyota Vios" && item.Count == 1);
    }

    [Fact]
    public void Repair_approval_is_server_owned_and_material_changes_reset_it()
    {
        var clientSupplied = new RepairJob
        {
            VehicleId = Guid.NewGuid(),
            RepairPart = "Gearbox",
            WhatToDo = "Replace gearbox",
            Cost = 1500m,
            ApprovalStatus = RepairApprovalStatus.Approved,
            ApprovalNotes = "Client supplied",
            ApprovedBy = "repair@example.test",
            ApprovedAt = DateTime.UtcNow
        };
        var created = RepairApprovalRules.PrepareForCreate(clientSupplied);
        var approved = RepairApprovalRules.Approve(
            created,
            new RepairApprovalRequest("Budget confirmed"),
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "boss@example.test")], "Test")));
        var edited = RepairApprovalRules.PrepareForUpdate(approved, approved with { Cost = 1600m, ApprovalStatus = RepairApprovalStatus.Approved });

        Assert.Equal(RepairApprovalStatus.Pending, created.ApprovalStatus);
        Assert.Null(created.ApprovedBy);
        Assert.Null(created.ApprovedAt);
        Assert.Equal("boss@example.test", approved.ApprovedBy);
        Assert.NotNull(approved.ApprovedAt);
        Assert.Equal(RepairApprovalStatus.Pending, edited.ApprovalStatus);
        Assert.Null(edited.ApprovedBy);
        Assert.Null(edited.ApprovedAt);
    }

    [Fact]
    public void Active_suppliers_are_usable_for_new_operational_records()
    {
        Assert.True(SupplierRules.IsUsableForOperations(new Supplier { Status = SupplierStatus.Active }));
        Assert.False(SupplierRules.IsUsableForOperations(new Supplier { Status = SupplierStatus.Inactive }));
        Assert.False(SupplierRules.IsUsableForOperations(null));
        var inactiveSupplier = new Supplier { Id = Guid.NewGuid(), Status = SupplierStatus.Inactive };
        Assert.True(SupplierRules.IsAllowedForOperationalWrite(inactiveSupplier, inactiveSupplier.Id, inactiveSupplier.Id));
        Assert.False(SupplierRules.IsAllowedForOperationalWrite(inactiveSupplier, inactiveSupplier.Id));
        Assert.False(SupplierRules.IsAllowedForOperationalWrite(inactiveSupplier, Guid.NewGuid(), inactiveSupplier.Id));
        Assert.Contains(SupplierRules.Validate(new Supplier { Status = (SupplierStatus)99 }, []).Errors, error => error.Code == "supplier_status_invalid");
    }

    [Fact]
    public void Supplier_invoice_validation_rejects_duplicate_invoice_for_same_supplier()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var existing = new[]
        {
            new SupplierInvoice
            {
                Id = Guid.NewGuid(),
            VehicleId = vehicle.Id,
            SupplierName = "ABC Spray",
            InvoiceNumber = "INV-1001",
            PlateNumberOnInvoice = vehicle.PlateNumber,
            Amount = 800m
            }
        };
        var incoming = existing[0] with
        {
            Id = Guid.NewGuid(),
            SupplierName = " ABC Spray ",
            InvoiceNumber = " inv-1001 ",
            Amount = 900m
        };

        var result = SupplierInvoiceRules.Validate(incoming, existing, [vehicle]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "duplicate_invoice");
    }

    [Fact]
    public void Supplier_invoice_validation_rejects_wrong_plate_printed_on_invoice()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var incoming = new SupplierInvoice
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicle.Id,
            SupplierName = "Tint Shop",
            InvoiceNumber = "T-200",
            PlateNumberOnInvoice = "WRONG-999",
            Amount = 650m
        };

        var result = SupplierInvoiceRules.Validate(incoming, [], [vehicle]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "supplier_invoice_plate_mismatch");
    }

    [Fact]
    public void Supplier_invoice_validation_rejects_unknown_car_plate_link()
    {
        var incoming = new SupplierInvoice
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            SupplierName = "Tint Shop",
            InvoiceNumber = "T-200",
            Amount = 650m
        };

        var result = SupplierInvoiceRules.Validate(incoming, [], [VehicleSeed.Available(publicVisible: true)]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_not_found");
    }

    [Fact]
    public void Supplier_invoice_validation_requires_supplier_and_invoice_number()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var incoming = new SupplierInvoice
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicle.Id,
            SupplierName = " ",
            InvoiceNumber = "",
            Amount = 650m
        };

        var result = SupplierInvoiceRules.Validate(incoming, [], [vehicle]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "supplier_name_required");
        Assert.Contains(result.Errors, error => error.Code == "invoice_number_required");
    }

    [Fact]
    public void Supplier_invoice_validation_rejects_more_than_two_decimal_places_and_dates_before_the_invoice()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var incoming = new SupplierInvoice
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicle.Id,
            SupplierName = "Tint Shop",
            InvoiceNumber = "T-201",
            InvoiceDate = new DateOnly(2026, 9, 10),
            DueDate = new DateOnly(2026, 9, 9),
            PaidAt = new DateOnly(2026, 9, 8),
            Amount = 650.001m
        };

        var result = SupplierInvoiceRules.Validate(incoming, [], [vehicle]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "invalid_amount_precision");
        Assert.Contains(result.Errors, error => error.Code == "due_date_before_invoice_date");
        Assert.Contains(result.Errors, error => error.Code == "paid_date_before_invoice_date");

        var legacyInvoice = incoming with { InvoiceDate = null, Amount = 650m };
        Assert.True(SupplierInvoiceRules.Validate(legacyInvoice, [], [vehicle]).IsValid);
        var sameDayInvoice = incoming with { DueDate = incoming.InvoiceDate, PaidAt = incoming.InvoiceDate, Amount = 650.01m };
        Assert.True(SupplierInvoiceRules.Validate(sameDayInvoice, [], [vehicle]).IsValid);
        Assert.True(SupplierInvoiceRules.Validate(sameDayInvoice with { DueDate = null, PaidAt = null }, [], [vehicle]).IsValid);
    }

    [Fact]
    public void Supplier_invoice_helpers_create_master_summary_and_aging_view()
    {
        var vehicleId = Guid.NewGuid();
        var invoices = new[]
        {
            new SupplierInvoice { VehicleId = vehicleId, SupplierName = "ABC Spray", InvoiceNumber = "S-1", Amount = 500m, DueDate = new DateOnly(2026, 6, 9) },
            new SupplierInvoice { VehicleId = vehicleId, SupplierName = " abc spray ", InvoiceNumber = "S-2", Amount = 700m, PaidAt = new DateOnly(2026, 6, 10) },
            new SupplierInvoice { VehicleId = vehicleId, SupplierName = "Tint Shop", InvoiceNumber = "T-1", Amount = 300m, DueDate = new DateOnly(2026, 6, 15) }
        };

        var summaries = SupplierInvoiceRules.CreateSupplierSummaries(invoices).ToArray();
        var overdue = SupplierInvoiceRules.CreateAgingView(invoices[0], new DateOnly(2026, 6, 10));
        var paid = SupplierInvoiceRules.CreateAgingView(invoices[1], new DateOnly(2026, 6, 10));
        var dueSoon = SupplierInvoiceRules.CreateAgingView(invoices[2], new DateOnly(2026, 6, 10));

        Assert.Contains(summaries, item => item.SupplierName == "ABC Spray" && item.InvoiceCount == 2 && item.TotalAmount == 1200m);
        Assert.Equal(SupplierInvoiceAgingStatus.Overdue, overdue.Status);
        Assert.Equal(SupplierInvoiceAgingStatus.Paid, paid.Status);
        Assert.Equal(SupplierInvoiceAgingStatus.DueSoon, dueSoon.Status);
    }

    [Fact]
    public void Pending_linked_repair_allows_metadata_correction_without_changing_receipt_amounts()
    {
        var vehicleId = Guid.NewGuid();
        var repairId = Guid.NewGuid();
        var invoice = new SupplierInvoice { Id = Guid.NewGuid(), VehicleId = vehicleId, SupplierName = "Old supplier", InvoiceNumber = "MISKEY", Amount = 600m };
        var repair = new RepairJob { Id = repairId, VehicleId = vehicleId, ApprovalStatus = RepairApprovalStatus.Pending, Cost = 600m };
        var receipt = new RepairReceipt { RepairJobId = repairId, SupplierName = invoice.SupplierName, InvoiceNumber = invoice.InvoiceNumber, TotalAmount = 600m };
        var corrected = invoice with { SupplierName = "Correct supplier", InvoiceNumber = "CORRECT" };

        var result = RepairReviewRules.ValidatePendingInvoiceCorrection(
            repair,
            invoice,
            corrected,
            receipt,
            [new RepairReceiptItem { RepairReceiptId = receipt.Id, Description = "Paint", Amount = 600m }],
            [invoice]);

        Assert.True(result.IsValid);
        Assert.False(result.AmountChangeAllowed);
    }

    [Fact]
    public void Pending_linked_repair_allows_amount_correction_only_when_saved_receipt_and_repair_total_match()
    {
        var vehicleId = Guid.NewGuid();
        var repairId = Guid.NewGuid();
        var invoice = new SupplierInvoice { Id = Guid.NewGuid(), VehicleId = vehicleId, SupplierName = "Supplier", InvoiceNumber = "MISKEY", Amount = 500m };
        var repair = new RepairJob { Id = repairId, VehicleId = vehicleId, ApprovalStatus = RepairApprovalStatus.Pending, Cost = 600m };
        var receipt = new RepairReceipt { RepairJobId = repairId, SupplierName = invoice.SupplierName, InvoiceNumber = invoice.InvoiceNumber, TotalAmount = 600m };
        var corrected = invoice with { Amount = 600m };

        var result = RepairReviewRules.ValidatePendingInvoiceCorrection(
            repair,
            invoice,
            corrected,
            receipt,
            [new RepairReceiptItem { RepairReceiptId = receipt.Id, Description = "Paint", Amount = 600m }],
            [invoice]);

        Assert.True(result.IsValid);
        Assert.True(result.AmountChangeAllowed);

        var unsafeCorrection = corrected with { Amount = 700m };
        var blocked = RepairReviewRules.ValidatePendingInvoiceCorrection(
            repair,
            invoice,
            unsafeCorrection,
            receipt,
            [new RepairReceiptItem { RepairReceiptId = receipt.Id, Description = "Paint", Amount = 600m }],
            [invoice]);
        Assert.False(blocked.IsValid);
        Assert.Contains(blocked.Errors, error => error.Code == "repair_correction_amount_review");
    }

    [Fact]
    public void Approved_paid_or_rejected_repair_corrections_are_blocked()
    {
        var vehicleId = Guid.NewGuid();
        var repairId = Guid.NewGuid();
        var invoice = new SupplierInvoice { Id = Guid.NewGuid(), VehicleId = vehicleId, SupplierName = "Supplier", InvoiceNumber = "INV-1", Amount = 600m };
        var receipt = new RepairReceipt { RepairJobId = repairId, SupplierName = invoice.SupplierName, InvoiceNumber = invoice.InvoiceNumber, TotalAmount = 600m };
        foreach (var status in new[] { RepairApprovalStatus.Approved, RepairApprovalStatus.Rejected })
        {
            var result = RepairReviewRules.ValidatePendingInvoiceCorrection(
                new RepairJob { Id = repairId, VehicleId = vehicleId, ApprovalStatus = status, Cost = 600m },
                invoice,
                invoice with { InvoiceNumber = "CORRECT" },
                receipt,
                [new RepairReceiptItem { RepairReceiptId = receipt.Id, Description = "Paint", Amount = 600m }],
                [invoice]);
            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, error => error.Code == "repair_correction_pending_only");
        }
    }

    [Fact]
    public void Purchase_invoice_validation_requires_vehicle_invoice_number_and_positive_amount()
    {
        var incoming = new PurchaseInvoice
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            InvoiceNumber = " ",
            Amount = 0m
        };

        var result = PurchaseInvoiceRules.Validate(incoming, [], [VehicleSeed.Available(publicVisible: true)]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "vehicle_not_found");
        Assert.Contains(result.Errors, error => error.Code == "purchase_invoice_number_required");
        Assert.Contains(result.Errors, error => error.Code == "invalid_purchase_invoice_amount");
    }

    [Fact]
    public void Purchase_invoice_validation_rejects_duplicate_invoice_with_normalized_number()
    {
        var vehicle = VehicleSeed.Available(publicVisible: true);
        var existing = new[]
        {
            new PurchaseInvoice
            {
                Id = Guid.NewGuid(),
                VehicleId = vehicle.Id,
                InvoiceNumber = "PI-1001",
                Amount = 40000m
            }
        };
        var incoming = new PurchaseInvoice
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicle.Id,
            InvoiceNumber = " pi-1001 ",
            Amount = 40000m
        };

        var result = PurchaseInvoiceRules.Validate(incoming, existing, [vehicle]);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "duplicate_purchase_invoice");
    }

    [Fact]
    public void Loan_document_check_accepts_a_same_case_lou_without_a_duplicate_original()
    {
        var loan = new LoanApplication
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            Status = LoanStatus.Pending,
            SubmittedAt = new DateOnly(2026, 5, 30)
        };
        var documents = new[]
        {
            new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, CustomerId = loan.CustomerId, Category = FileCategory.LoanDocument }
        };

        var result = LoanDocumentRules.CheckCompleteness(loan, documents);

        Assert.True(result.IsComplete);
        Assert.Empty(result.MissingCategories);
        Assert.Equal(1, result.LouDocumentCount);
        Assert.Equal(0, result.OriginalDocumentCount);
    }

    [Fact]
    public void Loan_document_upload_requires_the_selected_canonical_loan_and_checklist_category()
    {
        var vehicleId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var loan = new LoanApplication { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = customerId };

        Assert.True(LoanDocumentRules.ValidateUpload(loan, vehicleId, customerId, FileCategory.StatusReceipt).IsValid);
        Assert.Contains(LoanDocumentRules.ValidateUpload(loan, Guid.NewGuid(), customerId, FileCategory.StatusReceipt).Errors, error => error.Code == "loan_document_vehicle_mismatch");
        Assert.Contains(LoanDocumentRules.ValidateUpload(loan, vehicleId, Guid.NewGuid(), FileCategory.StatusReceipt).Errors, error => error.Code == "loan_document_buyer_mismatch");
        Assert.Contains(LoanDocumentRules.ValidateUpload(loan, vehicleId, customerId, FileCategory.RepairInvoice).Errors, error => error.Code == "loan_document_category_invalid");
    }

    [Fact]
    public void Loan_document_check_accepts_explicit_loan_association_without_changing_category_ownership()
    {
        var loan = new LoanApplication { Id = Guid.NewGuid(), VehicleId = Guid.NewGuid(), CustomerId = Guid.NewGuid() };
        var documents = new[]
        {
            new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, OwnershipType = DocumentOwnershipType.Vehicle, Category = FileCategory.StatusReceipt },
            new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, OwnershipType = DocumentOwnershipType.Seller, Category = FileCategory.Voc },
            new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, OwnershipType = DocumentOwnershipType.Seller, Category = FileCategory.ApDocument },
            new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, CustomerId = loan.CustomerId, OwnershipType = DocumentOwnershipType.Buyer, Category = FileCategory.LoanDocument }
        };

        Assert.True(LoanDocumentRules.CheckCompleteness(loan, documents).IsComplete);
        Assert.False(LoanDocumentRules.CheckCompleteness(loan with { Id = Guid.NewGuid() }, documents).IsComplete);
    }

    [Fact]
    public void Loan_document_check_accepts_previously_recorded_originals_without_a_lou()
    {
        var loan = new LoanApplication { Id = Guid.NewGuid(), VehicleId = Guid.NewGuid(), CustomerId = Guid.NewGuid() };
        var documents = new[]
        {
            new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, CustomerId = loan.CustomerId, Category = FileCategory.LoanOriginalDocument },
            new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, CustomerId = loan.CustomerId, Category = FileCategory.LoanOriginalDocument },
            new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, CustomerId = loan.CustomerId, Category = FileCategory.LoanEditedDocument }
        };

        var result = LoanDocumentRules.CheckCompleteness(loan, documents);

        Assert.True(result.IsComplete);
        Assert.Equal(2, result.OriginalDocumentCount);
        Assert.Equal(1, result.EditedDocumentCount);
        Assert.Equal(0, result.LouDocumentCount);
        Assert.Empty(result.MissingCategories);
    }

    [Fact]
    public void Loan_document_check_rejects_missing_removed_and_wrong_case_lou_evidence()
    {
        var loan = new LoanApplication { Id = Guid.NewGuid(), VehicleId = Guid.NewGuid(), CustomerId = Guid.NewGuid(), RequiresExplicitOriginal = true };
        var wrongCase = new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = Guid.NewGuid(), CustomerId = loan.CustomerId, Category = FileCategory.LoanDocument };
        var wrongBuyer = new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = Guid.NewGuid(), Category = FileCategory.LoanDocument };
        var wrongVehicle = new DocumentBlob { VehicleId = Guid.NewGuid(), LoanApplicationId = loan.Id, CustomerId = loan.CustomerId, Category = FileCategory.LoanDocument };
        var validLou = new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, CustomerId = loan.CustomerId, Category = FileCategory.LoanDocument };

        var invalidEvidence = new[] { wrongCase, wrongBuyer, wrongVehicle };
        Assert.False(LoanDocumentRules.CheckCompleteness(loan, []).IsComplete);
        Assert.False(LoanDocumentRules.CheckCompleteness(loan, invalidEvidence).IsComplete);
        var evidence = invalidEvidence.Append(validLou).ToList();
        Assert.True(LoanDocumentRules.CheckCompleteness(loan, evidence).IsComplete);
        evidence.Remove(validLou);
        Assert.False(LoanDocumentRules.CheckCompleteness(loan, evidence).IsComplete);
    }

    [Fact]
    public void Loan_completion_requires_documents_for_the_current_vehicle_and_buyer()
    {
        var loan = new LoanApplication
        {
            VehicleId = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            Status = LoanStatus.Done,
            SubmittedAt = new DateOnly(2026, 5, 30),
            LouApproved = true,
            LouDone = true,
            FinalSellingPrice = 50000m, DepositAmount = 0, ContraAmount = 0, NcdPercentage = 0, WindscreenCovered = false, WarrantyInsuranceSelected = false, AgreementSignedAt = null
        };
        var documents = new[]
        {
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = loan.CustomerId, Category = FileCategory.StatusReceipt },
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = loan.CustomerId, Category = FileCategory.Voc },
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = loan.CustomerId, Category = FileCategory.ApDocument },
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = Guid.NewGuid(), Category = FileCategory.LoanDocument }
        };

        var check = LoanDocumentRules.CheckCompleteness(loan, documents);
        var completion = LoanDocumentRules.ValidateCompletion(loan, documents);

        Assert.DoesNotContain(FileCategory.LoanDocument, check.MissingCategories);
        Assert.True(completion.IsValid);
        Assert.False(LoanDocumentRules.ValidateCompletion(loan with { FinalSellingPrice = null }, documents).IsValid);
    }

    [Fact]
    public void Legacy_documents_without_buyer_ownership_do_not_complete_a_loan()
    {
        var loan = new LoanApplication { VehicleId = Guid.NewGuid(), CustomerId = Guid.NewGuid() };
        var legacyDocuments = new[]
        {
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = null, Category = FileCategory.StatusReceipt },
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = null, Category = FileCategory.Voc },
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = null, Category = FileCategory.ApDocument },
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = null, Category = FileCategory.LoanDocument }
        };

        var result = LoanDocumentRules.CheckCompleteness(loan, legacyDocuments);

        Assert.False(result.IsComplete);
        Assert.Equal([FileCategory.LoanOriginalDocument], result.MissingCategories);
    }

    [Fact]
    public void Loan_document_check_accepts_lou_when_explicit_original_tracking_is_enabled()
    {
        var loan = new LoanApplication
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            Status = LoanStatus.Pending,
            SubmittedAt = new DateOnly(2026, 5, 30)
        };
        var documents = new[]
        {
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = loan.CustomerId, Category = FileCategory.Voc },
            new DocumentBlob { VehicleId = loan.VehicleId, CustomerId = loan.CustomerId, Category = FileCategory.LoanDocument }
        };

        var result = LoanDocumentRules.CheckCompleteness(loan, documents);

        Assert.True(result.IsComplete);
        Assert.Empty(result.MissingCategories);
        Assert.False(result.HasExplicitOriginal);
        var restored = new DocumentBlob { VehicleId = loan.VehicleId, LoanApplicationId = loan.Id, Category = FileCategory.LoanOriginalDocument };
        var afterRemoval = loan with { RequiresExplicitOriginal = true };
        Assert.True(LoanDocumentRules.CheckCompleteness(afterRemoval, documents).IsComplete);
        Assert.True(LoanDocumentRules.CheckCompleteness(afterRemoval, documents.Append(restored)).HasExplicitOriginal);
    }

    [Fact]
    public void Loan_document_check_does_not_use_another_vehicle_evidence_for_the_same_customer()
    {
        var customerId = Guid.NewGuid();
        var loan = new LoanApplication
        {
            VehicleId = Guid.NewGuid(),
            CustomerId = customerId,
            Status = LoanStatus.Pending,
            SubmittedAt = new DateOnly(2026, 5, 30)
        };
        var otherVehicleId = Guid.NewGuid();
        var documents = new[]
        {
            new DocumentBlob { VehicleId = otherVehicleId, CustomerId = customerId, Category = FileCategory.Voc },
            new DocumentBlob { VehicleId = otherVehicleId, CustomerId = customerId, Category = FileCategory.LoanDocument }
        };

        var result = LoanDocumentRules.CheckCompleteness(loan, documents);

        Assert.False(result.IsComplete);
        Assert.Contains(FileCategory.LoanOriginalDocument, result.MissingCategories);
    }

    [Fact]
    public void Delivery_release_closes_the_canonical_buyer_lead_sold_and_other_open_leads_lost_once()
    {
        var vehicleId = Guid.NewGuid();
        var buyerId = Guid.NewGuid();
        var olderBuyerLead = new Lead { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = buyerId, Status = LeadStatus.Contacted, TakenByUserId = "sales-1", TakenByName = "Sales One", TakenAt = DateTime.UtcNow.AddDays(-2) };
        var winningLead = new Lead { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = buyerId, Status = LeadStatus.Contacted, TakenByUserId = "sales-2", TakenByName = "Sales Two", TakenAt = DateTime.UtcNow.AddDays(-1) };
        var competingLead = new Lead { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = Guid.NewGuid(), Status = LeadStatus.New };
        var unlinkedLegacyLead = new Lead { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = null, Status = LeadStatus.Contacted, TakenByUserId = "sales-3" };
        var alreadyClosed = new[]
        {
            new Lead { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = buyerId, Status = LeadStatus.Closed, ClosureOutcome = LeadClosureOutcome.Sold },
            new Lead { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = Guid.NewGuid(), Status = LeadStatus.Closed, ClosureOutcome = LeadClosureOutcome.Lost },
            new Lead { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = null, Status = LeadStatus.Closed, ClosureOutcome = LeadClosureOutcome.Invalid }
        };
        var unrelatedLead = new Lead { Id = Guid.NewGuid(), VehicleId = Guid.NewGuid(), CustomerId = buyerId, Status = LeadStatus.New };
        var leads = new[] { olderBuyerLead, winningLead, competingLead, unlinkedLegacyLead, unrelatedLead }.Concat(alreadyClosed).ToList();

        var closures = DeliveryLeadClosureRules.CloseOpenLeads(vehicleId, buyerId, "sales-1", leads);

        Assert.Equal(4, closures.Count);
        Assert.Equal(LeadClosureOutcome.Sold, Assert.Single(closures, closure => closure.Lead.Id == olderBuyerLead.Id).Outcome);
        Assert.All(closures.Where(closure => closure.Lead.Id != olderBuyerLead.Id), closure => Assert.Equal(LeadClosureOutcome.Lost, closure.Outcome));
        Assert.All(closures, closure => Assert.Equal(LeadStatus.Closed, closure.Lead.Status));
        Assert.Equal("sales-1", Assert.Single(closures, closure => closure.Lead.Id == olderBuyerLead.Id).Lead.TakenByUserId);
        Assert.Equal("Sales One", Assert.Single(closures, closure => closure.Lead.Id == olderBuyerLead.Id).Lead.TakenByName);
        Assert.DoesNotContain(closures, closure => closure.Lead.Id == unrelatedLead.Id || alreadyClosed.Any(closed => closed.Id == closure.Lead.Id));

        var afterFirstRelease = leads
            .Select(lead => closures.FirstOrDefault(closure => closure.Lead.Id == lead.Id)?.Lead ?? lead)
            .ToList();
        Assert.Empty(DeliveryLeadClosureRules.CloseOpenLeads(vehicleId, buyerId, "sales-1", afterFirstRelease));
        Assert.Equal(LeadStatus.New, unrelatedLead.Status);
        Assert.Equal([LeadClosureOutcome.Sold, LeadClosureOutcome.Lost, LeadClosureOutcome.Invalid], alreadyClosed.Select(lead => lead.ClosureOutcome));
    }

    [Fact]
    public void Delivery_release_does_not_invent_a_sold_lead_without_a_canonical_customer_match()
    {
        var vehicleId = Guid.NewGuid();
        var openLeads = new[]
        {
            new Lead { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = Guid.NewGuid(), Status = LeadStatus.Contacted, TakenByUserId = "sales-1" },
            new Lead { Id = Guid.NewGuid(), VehicleId = vehicleId, CustomerId = null, Status = LeadStatus.New }
        };

        var closures = DeliveryLeadClosureRules.CloseOpenLeads(vehicleId, Guid.NewGuid(), "sales-1", openLeads);

        Assert.Equal(2, closures.Count);
        Assert.All(closures, closure => Assert.Equal(LeadClosureOutcome.Lost, closure.Outcome));
    }

    [Fact]
    public void Delivery_is_ready_without_windscreen_cover_when_other_release_requirements_are_complete()
    {
        var delivery = new DeliverySchedule
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            Pic = "Ah Ming",
            Status = DeliveryStatus.ReadyForRelease,
            ScheduledDate = new DateOnly(2026, 6, 3),
            PolishDone = true,
            TintedDone = true,
            WashDone = true,
            DocumentsPrepared = true,
            InspectionDone = true,
            InspectionReportReference = "INSPECT-1001",
            TwoDayNoticeSent = true,
            InsuranceHandled = true,
            InsuranceExpiryDate = new DateOnly(2026, 6, 30),
            RoadTaxHandled = true,
            RoadTaxExpiryDate = new DateOnly(2026, 6, 30),
            WindscreenInsuranceHandled = false,
            WindscreenInsuranceExpiryDate = new DateOnly(2026, 6, 1),
            HandoverPhotoCaptured = true,
            SignedHandoverReceived = true,
            CustomerAcknowledged = true,
            FinalChecklistConfirmed = true
        };

        Assert.True(DeliveryRules.IsReadyForRelease(delivery));
        Assert.True(DeliveryRules.IsReadyForRelease(delivery with { WashDone = false }));
        Assert.False(DeliveryRules.IsReadyForRelease(delivery with { InsuranceHandled = false }));
        Assert.False(DeliveryRules.IsReadyForRelease(delivery with { RoadTaxHandled = false }));
        Assert.False(DeliveryRules.IsReadyForRelease(delivery with { FinalChecklistConfirmed = false }));
        Assert.False(DeliveryRules.IsReadyForRelease(delivery with { RoadTaxExpiryDate = new DateOnly(2026, 6, 1) }));
        Assert.Contains("Road tax expired before scheduled delivery", DeliveryRules.ExpiredDeliveryDocuments(delivery with { RoadTaxExpiryDate = new DateOnly(2026, 6, 1) }));
        Assert.DoesNotContain("Windscreen", DeliveryRules.ExpiredDeliveryDocuments(delivery));
    }

    [Fact]
    public void Delivery_notification_flag_is_tracked_separately_from_two_day_notice()
    {
        var delivery = new DeliverySchedule
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            Pic = "Ah Ming",
            Status = DeliveryStatus.Scheduled,
            ScheduledDate = new DateOnly(2026, 6, 3),
            NotificationSent = true,
            TwoDayNoticeSent = false
        };

        Assert.True(delivery.NotificationSent);
        Assert.False(delivery.TwoDayNoticeSent);
        Assert.False(DeliveryRules.IsReadyForRelease(delivery));
    }

    [Fact]
    public void Delivery_validation_rejects_release_when_checklist_is_incomplete()
    {
        var delivery = new DeliverySchedule
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            Pic = "Ah Ming",
            Status = DeliveryStatus.Released,
            ScheduledDate = new DateOnly(2026, 6, 3),
            PolishDone = true,
            TintedDone = true,
            WashDone = false,
            DocumentsPrepared = true,
            InspectionDone = true,
            InspectionReportReference = "INSPECT-1001",
            TwoDayNoticeSent = true,
            InsuranceHandled = true,
            RoadTaxHandled = true,
            WindscreenInsuranceHandled = true
        };

        var result = DeliveryRules.ValidateRelease(delivery);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "delivery_not_ready");
    }

    [Fact]
    public void Ordinary_delivery_validation_does_not_accept_raw_status_as_a_release_action()
    {
        var delivery = new DeliverySchedule
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            Pic = "Ah Ming",
            Status = DeliveryStatus.ReadyForRelease,
            ScheduledDate = new DateOnly(2026, 6, 3),
            PolishDone = true,
            TintedDone = true,
            WashDone = false,
            DocumentsPrepared = true,
            InspectionDone = true,
            InspectionReportReference = "INSPECT-1001",
            TwoDayNoticeSent = true,
            InsuranceHandled = true,
            RoadTaxHandled = true,
            WindscreenInsuranceHandled = true
        };

        var result = DeliveryRules.Validate(delivery);

        Assert.True(result.IsValid);
        Assert.False(DeliveryRules.IsReadyForRelease(delivery));
    }

    [Fact]
    public void Delivery_document_check_requires_delivery_handover_policy_and_road_tax_evidence_for_release()
    {
        var delivery = new DeliverySchedule
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            Pic = "Ah Ming",
            Status = DeliveryStatus.ReadyForRelease,
            ScheduledDate = new DateOnly(2026, 6, 3)
        };
        var oldPolicy = new DocumentBlob
        {
            VehicleId = delivery.VehicleId,
            CustomerId = delivery.CustomerId,
            DeliveryScheduleId = delivery.Id,
            Category = FileCategory.Policy,
            FileName = "old-policy.pdf",
            UploadedBy = "delivery@ysheng.local",
            UploadedAt = new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc)
        };
        var latestPolicy = oldPolicy with
        {
            Id = Guid.NewGuid(),
            FileName = "latest-policy.pdf",
            Checksum = "policy-checksum",
            UploadedAt = new DateTime(2026, 6, 2, 8, 0, 0, DateTimeKind.Utc)
        };
        var documents = new[]
        {
            oldPolicy,
            latestPolicy
        };

        var result = DeliveryDocumentRules.CheckCompleteness(delivery, documents);

        Assert.False(result.IsComplete);
        Assert.Contains(FileCategory.DeliveryDocument, result.MissingCategories);
        Assert.Contains(FileCategory.HandoverPhoto, result.MissingCategories);
        Assert.Contains(FileCategory.SignedHandover, result.MissingCategories);
        Assert.Contains(FileCategory.RoadTaxReceipt, result.MissingCategories);
        Assert.DoesNotContain(FileCategory.Policy, result.MissingCategories);
        var policyEvidence = result.Evidence.First(item => item.Category == FileCategory.Policy);
        Assert.True(policyEvidence.IsPresent);
        Assert.Equal(latestPolicy.Id, policyEvidence.DocumentId);
        Assert.Equal("latest-policy.pdf", policyEvidence.FileName);
        Assert.Equal("policy-checksum", policyEvidence.Checksum);
        Assert.Equal("delivery@ysheng.local", policyEvidence.UploadedBy);
        var policyHistory = result.Evidence.Where(item => item.Category == FileCategory.Policy).ToList();
        Assert.Equal(2, policyHistory.Count);
        Assert.Contains(policyHistory, item => item.DocumentId == oldPolicy.Id && item.FileName == "old-policy.pdf");
        var roadTaxEvidence = result.Evidence.First(item => item.Category == FileCategory.RoadTaxReceipt);
        Assert.False(roadTaxEvidence.IsPresent);
        Assert.Null(roadTaxEvidence.DocumentId);
        var deliveryEvidence = result.Evidence.First(item => item.Category == FileCategory.DeliveryDocument);
        Assert.False(deliveryEvidence.IsPresent);
        Assert.Null(deliveryEvidence.DocumentId);
    }

    [Fact]
    public void Delivery_document_check_does_not_require_windscreen_policy_for_release()
    {
        var delivery = DeliveryWorkboardSeed.Ready() with
        {
            WindscreenInsuranceHandled = false,
            WindscreenInsuranceExpiryDate = new DateOnly(2026, 1, 1)
        };
        var documents = DeliveryWorkboardSeed.EvidenceFor(delivery)
            .Where(document => document.Category != FileCategory.WindscreenPolicy)
            .ToList();

        var check = DeliveryDocumentRules.CheckCompleteness(delivery, documents);

        Assert.True(check.IsComplete);
        Assert.DoesNotContain(FileCategory.WindscreenPolicy, check.MissingCategories);
        Assert.DoesNotContain(FileCategory.WindscreenPolicy, check.Evidence.Select(item => item.Category));
        Assert.True(DeliveryWorkboardRules.CanRelease(delivery, true, check, new DateOnly(2026, 8, 27)));
    }

    [Fact]
    public void Delivery_document_check_skips_jpj_receipt_when_road_tax_was_paid_by_eauto()
    {
        var delivery = DeliveryWorkboardSeed.Ready() with { RoadTaxPaidViaEAuto = true };
        var documents = DeliveryWorkboardSeed.EvidenceFor(delivery)
            .Where(document => document.Category != FileCategory.RoadTaxReceipt)
            .ToList();

        var check = DeliveryDocumentRules.CheckCompleteness(delivery, documents);

        Assert.True(check.IsComplete);
        Assert.DoesNotContain(FileCategory.RoadTaxReceipt, check.MissingCategories);
        Assert.Contains(check.Evidence, item => item.Category == FileCategory.RoadTaxReceipt && !item.IsPresent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public void Road_tax_confirmation_requires_linked_receipt_unless_eauto(bool? eauto)
    {
        var existing = DeliveryWorkboardSeed.Ready() with { RoadTaxHandled = false };
        var update = existing with { RoadTaxHandled = true, RoadTaxPaidViaEAuto = eauto, RoadTaxReceiptReference = "legacy-number" };
        var receipts = DeliveryWorkboardSeed.EvidenceFor(update).Where(d => d.Category == FileCategory.RoadTaxReceipt).ToArray();
        var unrelated = new[]
        {
            receipts[0] with { VehicleId = Guid.NewGuid() },
            receipts[0] with { CustomerId = Guid.NewGuid() },
            receipts[0] with { DeliveryScheduleId = Guid.NewGuid() },
            receipts[0] with { Category = FileCategory.Policy }
        };

        Assert.Equal(eauto == true, DeliveryDocumentRules.ValidateRoadTaxConfirmation(existing, update, unrelated).IsValid);
        Assert.True(DeliveryDocumentRules.ValidateRoadTaxConfirmation(existing, update, receipts).IsValid);
        Assert.True(DeliveryDocumentRules.ValidateRoadTaxConfirmation(existing, update, [..unrelated, ..receipts, receipts[0] with { Id = Guid.NewGuid() }]).IsValid);
        var documents = DeliveryWorkboardSeed.EvidenceFor(update).Where(d => d.Category != FileCategory.RoadTaxReceipt).Concat(unrelated);
        var check = DeliveryDocumentRules.CheckCompleteness(update, documents);
        Assert.Equal(eauto == true, DeliveryWorkboardRules.CanRelease(update, true, check, new DateOnly(2026, 8, 27)));
        Assert.Equal(eauto == true ? DeliveryStage.Handover : DeliveryStage.ClearDocuments, DeliveryWorkboardRules.StageFor(update, true, check, new DateOnly(2026, 8, 27)));
        var linkedCheck = DeliveryDocumentRules.CheckCompleteness(update, documents.Concat(receipts));
        Assert.True(DeliveryWorkboardRules.CanRelease(update, true, linkedCheck, new DateOnly(2026, 8, 27)));
        Assert.Equal(DeliveryStage.Handover, DeliveryWorkboardRules.StageFor(update, true, linkedCheck, new DateOnly(2026, 8, 27)));
    }

    [Fact]
    public void Road_tax_drafts_remain_saveable_but_removing_eauto_requires_receipt_for_confirmation()
    {
        var legacy = DeliveryWorkboardSeed.Ready();
        Assert.True(DeliveryDocumentRules.ValidateRoadTaxConfirmation(legacy, legacy, []).IsValid);
        var eauto = legacy with { RoadTaxPaidViaEAuto = true };
        var manual = eauto with { RoadTaxPaidViaEAuto = false };
        Assert.False(DeliveryDocumentRules.ValidateRoadTaxConfirmation(eauto, manual, []).IsValid);
        Assert.True(DeliveryDocumentRules.ValidateRoadTaxConfirmation(eauto, manual with { RoadTaxHandled = false }, []).IsValid);
    }

    [Fact]
    public void Delivery_validation_requires_pic_and_schedule_date()
    {
        var delivery = new DeliverySchedule
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            Pic = " ",
            Status = DeliveryStatus.Scheduled,
            ScheduledDate = default
        };

        var result = DeliveryRules.Validate(delivery);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "delivery_pic_required");
        Assert.Contains(result.Errors, error => error.Code == "delivery_schedule_required");
    }

    [Fact]
    public void Delivery_evidence_does_not_require_inspection_report_from_the_Inspection_module()
    {
        var delivery = new DeliverySchedule
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            Pic = "Ah Ming",
            Status = DeliveryStatus.Inspection,
            ScheduledDate = new DateOnly(2026, 6, 3),
            InspectionDone = true,
            InspectionReportReference = " "
        };

        var validation = DeliveryRules.Validate(delivery);
        var documentCheck = DeliveryDocumentRules.CheckCompleteness(delivery, []);

        Assert.True(validation.IsValid);
        Assert.DoesNotContain(FileCategory.InspectionReport, documentCheck.MissingCategories);
    }

    [Fact]
    public void Delivery_validation_requires_outstation_destination_and_transport()
    {
        var delivery = new DeliverySchedule
        {
            VehicleId = Guid.NewGuid(),
            Pic = "Ah Ming",
            Status = DeliveryStatus.Scheduled,
            DeliveryType = DeliveryType.Outstation,
            ScheduledDate = new DateOnly(2026, 8, 27)
        };

        var result = DeliveryRules.Validate(delivery);

        Assert.Contains(result.Errors, error => error.Code == "outstation_delivery_address_required");
        Assert.Contains(result.Errors, error => error.Code == "outstation_transport_required");
    }

    [Fact]
    public void Delivery_transition_requires_order_or_a_rework_reason()
    {
        var scheduled = new DeliverySchedule { Pic = "Ah Ming", Status = DeliveryStatus.Scheduled, ScheduledDate = new DateOnly(2026, 8, 27) };

        Assert.True(DeliveryRules.ValidateTransition(scheduled, scheduled with { Status = DeliveryStatus.Inspection }).IsValid);
        Assert.False(DeliveryRules.ValidateTransition(scheduled, scheduled with { Status = DeliveryStatus.ReadyForRelease }).IsValid);
        Assert.True(DeliveryRules.ValidateTransition(scheduled with { Status = DeliveryStatus.CarPreparation }, scheduled with { Status = DeliveryStatus.Inspection, RescheduleReason = "Tint needs rework" }).IsValid);
        Assert.False(DeliveryRules.ValidateTransition(scheduled with { Status = DeliveryStatus.Released }, scheduled with { Status = DeliveryStatus.Scheduled }).IsValid);
    }

    [Fact]
    public void Delivery_terminal_records_reject_even_same_status_updates()
    {
        var released = new DeliverySchedule { Status = DeliveryStatus.Released, ScheduledDate = new DateOnly(2026, 8, 27) };
        var cancelled = released with { Status = DeliveryStatus.Cancelled };

        var releasedError = Assert.Single(DeliveryRules.ValidateTransition(released, released).Errors);
        var cancelledError = Assert.Single(DeliveryRules.ValidateTransition(cancelled, cancelled).Errors);

        Assert.Equal("delivery_terminal_status", releasedError.Code);
        Assert.DoesNotContain("Create a new delivery", releasedError.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("delivery_terminal_status", cancelledError.Code);
        Assert.Contains("Create a new delivery", cancelledError.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Delivery_create_resets_forged_progress_and_server_owned_fields()
    {
        var incoming = DeliveryWorkboardSeed.Ready() with
        {
            Id = Guid.NewGuid(),
            CustomerId = Guid.NewGuid(),
            PicUserId = "forged-user",
            Pic = "Forged PIC",
            Status = DeliveryStatus.Released,
            ReleasedAt = DateTime.UtcNow,
            ReleasedByUserId = "forged-user",
            InvoiceUpdateRequestedAt = DateTime.UtcNow,
            InspectionBookingReference = "BOOK-100"
        };
        var lockedCustomerId = Guid.NewGuid();

        var created = DeliveryMutationRules.PrepareCreate(incoming, lockedCustomerId, "delivery-1", "Delivery One");

        Assert.NotEqual(incoming.Id, created.Id);
        Assert.Equal(lockedCustomerId, created.CustomerId);
        Assert.Equal("delivery-1", created.PicUserId);
        Assert.Equal("Delivery One", created.Pic);
        Assert.Equal(DeliveryStatus.BookingInspection, created.Status);
        Assert.Null(created.InspectionBookingReference);
        Assert.False(created.InspectionDone);
        Assert.False(created.PolishDone);
        Assert.False(created.DocumentsPrepared);
        Assert.False(created.CustomerAcknowledged);
        Assert.Null(created.ReleasedAt);
        Assert.Null(created.InvoiceUpdateRequestedAt);
    }

    [Fact]
    public void Delivery_create_rejects_sold_or_previously_released_vehicle()
    {
        var soldVehicle = VehicleSeed.Sold(false);
        var releasedVehicle = VehicleSeed.Available(false) with { Id = Guid.NewGuid() };
        var priorRelease = new DeliverySchedule { VehicleId = releasedVehicle.Id, Status = DeliveryStatus.Released };

        Assert.Contains(
            DeliveryMutationRules.ValidateCreateEligibility(soldVehicle, []).Errors,
            error => error.Code == "delivery_vehicle_sold");
        Assert.Contains(
            DeliveryMutationRules.ValidateCreateEligibility(releasedVehicle, [priorRelease]).Errors,
            error => error.Code == "delivery_already_released");
        Assert.True(DeliveryMutationRules.ValidateCreateEligibility(releasedVehicle, []).IsValid);
    }

    [Fact]
    public void Vehicle_buyer_change_is_locked_by_active_or_released_delivery_history()
    {
        var existing = VehicleSeed.LoanProcessing(false) with { CustomerId = Guid.NewGuid() };
        var update = existing with { CustomerId = Guid.NewGuid() };
        var active = new DeliverySchedule { VehicleId = existing.Id, Status = DeliveryStatus.Scheduled };
        var released = active with { Id = Guid.NewGuid(), Status = DeliveryStatus.Released };
        var cancelled = active with { Id = Guid.NewGuid(), Status = DeliveryStatus.Cancelled };

        Assert.Contains(
            DeliveryMutationRules.ValidateVehicleCustomerChange(existing, update, [active]).Errors,
            error => error.Code == "vehicle_customer_delivery_locked");
        Assert.Contains(
            DeliveryMutationRules.ValidateVehicleCustomerChange(existing, update, [released]).Errors,
            error => error.Code == "vehicle_customer_delivery_locked");
        Assert.True(DeliveryMutationRules.ValidateVehicleCustomerChange(existing, update, [cancelled]).IsValid);
        Assert.True(DeliveryMutationRules.ValidateVehicleCustomerChange(existing, existing, [active]).IsValid);
    }

    [Fact]
    public void Delivery_lock_order_is_vehicle_first_deduplicated_and_delivery_scoped()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");

        Assert.Equal([first, second], DeliveryMutationRules.OrderedVehicleLockIds([second, first, second]));
        Assert.StartsWith("delivery-vehicle:", DeliveryMutationRules.VehicleAdvisoryLockKey(first));
        Assert.StartsWith("delivery:", DeliveryMutationRules.DeliveryAdvisoryLockKey(first));
        Assert.NotEqual(DeliveryMutationRules.VehicleAdvisoryLockKey(first), DeliveryMutationRules.DeliveryAdvisoryLockKey(first));
    }

    [Fact]
    public void Delivery_activity_summary_names_changed_operational_items()
    {
        var before = DeliveryWorkboardSeed.Ready() with
        {
            InspectionDone = false,
            PolishDone = false,
            TintedDone = false,
            TwoDayNoticeSent = false,
            CustomerAcknowledged = false,
            FinalChecklistConfirmed = false
        };
        var after = before with
        {
            InspectionDone = true,
            PolishDone = true,
            TintedDone = true,
            TwoDayNoticeSent = true,
            CustomerAcknowledged = true,
            FinalChecklistConfirmed = true
        };

        Assert.Equal("Updated customer acknowledgement, final handover confirmation", DeliveryMutationRules.ActivitySummary(before, after));
    }

    [Fact]
    public void Delivery_reopening_an_earlier_step_recomputes_readiness_and_keeps_reschedules_audited()
    {
        var before = DeliveryWorkboardSeed.Ready() with { Status = DeliveryStatus.ReadyForRelease };
        var reopened = DeliveryMutationRules.PrepareUpdate(
            before,
            before with { Status = DeliveryStatus.Released, WashDone = false },
            before.PicUserId!,
            before.Pic);
        var reopenedDocuments = DeliveryDocumentRules.CheckCompleteness(reopened, DeliveryWorkboardSeed.EvidenceFor(reopened));

        Assert.Equal(DeliveryStatus.ReadyForRelease, reopened.Status);
        Assert.True(DeliveryRules.ValidateTransition(before, reopened).IsValid);
        Assert.Equal(DeliveryStage.Handover, DeliveryWorkboardRules.StageFor(reopened, true, reopenedDocuments));
        Assert.True(DeliveryWorkboardRules.CanRelease(reopened, true, reopenedDocuments, new DateOnly(2026, 8, 27)));
        Assert.Equal("Delivery details updated", DeliveryMutationRules.ActivitySummary(before, reopened));

        var rescheduled = DeliveryMutationRules.PrepareUpdate(
            before,
            before with
            {
                ScheduledDate = new DateOnly(2026, 8, 28),
                RescheduleReason = "Customer requested a new handover time"
            },
            before.PicUserId!,
            before.Pic);

        Assert.True(DeliveryMutationRules.ValidateReschedule(before, rescheduled).IsValid);
        Assert.Equal("Delivery rescheduled: Customer requested a new handover time", DeliveryMutationRules.ActivitySummary(before, rescheduled));
    }

    [Fact]
    public void Delivery_rescheduling_clears_prior_notice_confirmations_until_the_new_notice_is_saved()
    {
        var before = DeliveryWorkboardSeed.Ready() with
        {
            Status = DeliveryStatus.ReadyForRelease,
            NotificationSent = true,
            TwoDayNoticeSent = true
        };
        var documents = DeliveryDocumentRules.CheckCompleteness(before, DeliveryWorkboardSeed.EvidenceFor(before));

        Assert.True(DeliveryWorkboardRules.CanRelease(before, true, documents, new DateOnly(2026, 8, 27)));

        var rescheduled = DeliveryMutationRules.PrepareUpdate(
            before,
            before with
            {
                ScheduledDate = new DateOnly(2026, 8, 28),
                RescheduleReason = "Customer requested a new handover time",
                NotificationSent = true,
                TwoDayNoticeSent = true
            },
            before.PicUserId!,
            before.Pic);
        var rescheduledDocuments = DeliveryDocumentRules.CheckCompleteness(rescheduled, DeliveryWorkboardSeed.EvidenceFor(rescheduled));

        Assert.True(DeliveryMutationRules.ValidateReschedule(before, rescheduled).IsValid);
        Assert.False(rescheduled.NotificationSent);
        Assert.True(rescheduled.TwoDayNoticeSent);
        Assert.Equal("Delivery rescheduled: Customer requested a new handover time", DeliveryMutationRules.ActivitySummary(before, rescheduled));
        Assert.True(DeliveryWorkboardRules.CanRelease(rescheduled, true, rescheduledDocuments, new DateOnly(2026, 8, 28)));

        var reconfirmed = DeliveryMutationRules.PrepareUpdate(
            rescheduled,
            rescheduled with { NotificationSent = true, TwoDayNoticeSent = true },
            before.PicUserId!,
            before.Pic);
        var reconfirmedDocuments = DeliveryDocumentRules.CheckCompleteness(reconfirmed, DeliveryWorkboardSeed.EvidenceFor(reconfirmed));

        Assert.True(reconfirmed.NotificationSent);
        Assert.True(reconfirmed.TwoDayNoticeSent);
        Assert.True(DeliveryWorkboardRules.CanRelease(reconfirmed, true, reconfirmedDocuments, new DateOnly(2026, 8, 28)));
    }

    [Fact]
    public void Delivery_allows_only_one_active_plan_per_vehicle()
    {
        var vehicleId = Guid.NewGuid();
        var currentId = Guid.NewGuid();
        var active = new DeliverySchedule { Id = currentId, VehicleId = vehicleId, Status = DeliveryStatus.BookingInspection };
        var released = active with { Id = Guid.NewGuid(), Status = DeliveryStatus.Released };

        Assert.Contains(
            DeliveryWorkboardRules.ValidateSingleActive(vehicleId, null, [active, released]).Errors,
            error => error.Code == "delivery_active_exists");
        Assert.True(DeliveryWorkboardRules.ValidateSingleActive(vehicleId, currentId, [active, released]).IsValid);
    }

    [Fact]
    public void Delivery_evidence_must_match_the_exact_delivery_and_locked_buyer()
    {
        var delivery = DeliveryWorkboardSeed.Ready();
        var correct = new DocumentBlob
        {
            Id = Guid.NewGuid(),
            VehicleId = delivery.VehicleId,
            CustomerId = delivery.CustomerId,
            DeliveryScheduleId = delivery.Id,
            Category = FileCategory.Policy
        };
        var wrongDelivery = correct with { Id = Guid.NewGuid(), DeliveryScheduleId = Guid.NewGuid() };
        var wrongBuyer = correct with { Id = Guid.NewGuid(), CustomerId = Guid.NewGuid() };

        var check = DeliveryDocumentRules.CheckCompleteness(delivery, [wrongDelivery, wrongBuyer, correct]);
        var policy = check.Evidence.Single(item => item.Category == FileCategory.Policy);

        Assert.True(policy.IsPresent);
        Assert.Equal(correct.Id, policy.DocumentId);
        Assert.Equal(4, check.MissingCategories.Count);
    }

    [Fact]
    public void Delivery_evidence_uses_file_signature_instead_of_claimed_mime_type()
    {
        var pdf = Encoding.ASCII.GetBytes("""
            %PDF-1.4
            1 0 obj
            << /Type /Catalog /Pages 2 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Count 0 >>
            endobj
            xref
            0 3
            0000000000 65535 f
            trailer
            << /Root 1 0 R /Size 3 >>
            startxref
            100
            %%EOF
            """);
        static byte[] EncodeImage(SKEncodedImageFormat format)
        {
            using var bitmap = new SKBitmap(2, 2);
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(format, 90);
            return data.ToArray();
        }
        var jpeg = EncodeImage(SKEncodedImageFormat.Jpeg);
        var png = EncodeImage(SKEncodedImageFormat.Png);
        var webp = EncodeImage(SKEncodedImageFormat.Webp);

        var document = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.Policy, pdf);
        var invalidPhoto = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.HandoverPhoto, pdf);
        var photo = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.HandoverPhoto, jpeg);
        var pngDocument = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.Policy, png);
        var webpPhoto = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.HandoverPhoto, webp);
        var truncatedPdf = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.Policy, "%PDF-"u8.ToArray());
        var truncatedJpeg = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.HandoverPhoto, [0xff, 0xd8, 0xff]);
        var truncatedPng = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.HandoverPhoto, [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
        var truncatedWebp = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.HandoverPhoto, "RIFF0000WEBP"u8.ToArray());
        var fake = DeliveryEvidenceUploadRules.ValidateAndDetect(FileCategory.Policy, Encoding.UTF8.GetBytes("not a document"));

        Assert.True(document.IsValid);
        Assert.Equal("application/pdf", document.MimeType);
        Assert.False(invalidPhoto.IsValid);
        Assert.True(photo.IsValid);
        Assert.Equal("image/jpeg", photo.MimeType);
        Assert.Equal("image/png", pngDocument.MimeType);
        Assert.Equal("image/webp", webpPhoto.MimeType);
        Assert.False(truncatedPdf.IsValid);
        Assert.False(truncatedJpeg.IsValid);
        Assert.False(truncatedPng.IsValid);
        Assert.False(truncatedWebp.IsValid);
        Assert.Equal("delivery_evidence_content_invalid", fake.Error?.Code);
    }

    [Fact]
    public void Workboard_stage_returns_one_next_action_and_blocks_open_invoice_request()
    {
        var planning = DeliveryWorkboardSeed.Ready() with { ScheduledTime = null };
        var planningDocuments = DeliveryDocumentRules.CheckCompleteness(planning, DeliveryWorkboardSeed.EvidenceFor(planning));
        Assert.Equal(DeliveryStage.PlanDelivery, DeliveryWorkboardRules.StageFor(planning, true, planningDocuments));
        Assert.Equal("Set delivery time", DeliveryWorkboardRules.NextAction(planning, true, planningDocuments));
        Assert.Null(DeliveryWorkboardRules.Blocker(planning, true, planningDocuments));

        var buyerNotLocked = DeliveryWorkboardSeed.Ready() with { CustomerId = null };
        var buyerDocuments = DeliveryDocumentRules.CheckCompleteness(buyerNotLocked, DeliveryWorkboardSeed.EvidenceFor(buyerNotLocked));
        Assert.Equal("Buyer not locked", DeliveryWorkboardRules.NextAction(buyerNotLocked, true, buyerDocuments));
        Assert.Equal("Delivery buyer is not locked or no longer matches the vehicle.", DeliveryWorkboardRules.Blocker(buyerNotLocked, true, buyerDocuments));

        var requestedAt = new DateTime(2026, 8, 27, 1, 0, 0, DateTimeKind.Utc);
        var waiting = DeliveryWorkboardSeed.Ready() with
        {
            InvoiceUpdateRequestedAt = requestedAt,
            InvoiceUpdateRequestReason = "Correct buyer address"
        };
        var waitingDocuments = DeliveryDocumentRules.CheckCompleteness(waiting, DeliveryWorkboardSeed.EvidenceFor(waiting));

        Assert.Equal(DeliveryStage.ClearDocuments, DeliveryWorkboardRules.StageFor(waiting, true, waitingDocuments, new DateOnly(2026, 8, 27)));
        Assert.Equal("Wait for Finance invoice update", DeliveryWorkboardRules.NextAction(waiting, true, waitingDocuments, today: new DateOnly(2026, 8, 27)));
        Assert.Equal("Finance has not resolved the invoice update request yet.", DeliveryWorkboardRules.Blocker(waiting, true, waitingDocuments, today: new DateOnly(2026, 8, 27)));
        Assert.False(DeliveryWorkboardRules.CanRelease(waiting, true, waitingDocuments, new DateOnly(2026, 8, 27)));

        var resolved = waiting with { InvoiceUpdateResolvedAt = requestedAt.AddMinutes(10) };
        var resolvedDocuments = DeliveryDocumentRules.CheckCompleteness(resolved, DeliveryWorkboardSeed.EvidenceFor(resolved));
        Assert.Equal(DeliveryStage.Handover, DeliveryWorkboardRules.StageFor(resolved, true, resolvedDocuments, new DateOnly(2026, 8, 27)));
        Assert.Equal("Release vehicle", DeliveryWorkboardRules.NextAction(resolved, true, resolvedDocuments, today: new DateOnly(2026, 8, 27)));
        Assert.True(DeliveryWorkboardRules.CanRelease(resolved, true, resolvedDocuments, new DateOnly(2026, 8, 27)));
    }

    [Fact]
    public void Release_checks_coverage_against_actual_handover_day()
    {
        var delivery = DeliveryWorkboardSeed.Ready() with
        {
            ScheduledDate = new DateOnly(2026, 8, 20),
            InsuranceExpiryDate = new DateOnly(2026, 8, 25)
        };
        var documents = DeliveryDocumentRules.CheckCompleteness(delivery, DeliveryWorkboardSeed.EvidenceFor(delivery));

        Assert.True(DeliveryWorkboardRules.CanRelease(delivery, true, documents, new DateOnly(2026, 8, 20)));
        Assert.False(DeliveryWorkboardRules.CanRelease(delivery, true, documents, new DateOnly(2026, 8, 27)));
        Assert.Contains("Insurance policy expired before scheduled delivery", DeliveryRules.ExpiredDeliveryDocuments(delivery, new DateOnly(2026, 8, 27)));
    }

    [Fact]
    public void Active_delivery_requires_time_while_legacy_records_remain_visible_as_plan_blockers()
    {
        var legacy = DeliveryWorkboardSeed.Ready() with { ScheduledTime = null };
        var documents = DeliveryDocumentRules.CheckCompleteness(legacy, DeliveryWorkboardSeed.EvidenceFor(legacy));

        Assert.Contains(DeliveryMutationRules.ValidateActiveSchedule(legacy).Errors, error => error.Code == "delivery_schedule_time_required");
        Assert.Equal(DeliveryStage.PlanDelivery, DeliveryWorkboardRules.StageFor(legacy, true, documents));
        Assert.Equal("Set delivery time", DeliveryWorkboardRules.NextAction(legacy, true, documents));
    }

    [Fact]
    public void Released_delivery_stays_visible_for_seven_days_then_leaves_default_workboard()
    {
        var today = new DateOnly(2026, 8, 27);
        var recent = DeliveryWorkboardSeed.Ready() with
        {
            Status = DeliveryStatus.Released,
            ReleasedAt = new DateTime(2026, 8, 20, 1, 0, 0, DateTimeKind.Utc)
        };
        var old = recent with
        {
            Id = Guid.NewGuid(),
            ReleasedAt = new DateTime(2026, 8, 19, 23, 59, 0, DateTimeKind.Utc)
        };

        Assert.True(DeliveryWorkboardRules.IsVisibleOnWorkboard(recent, today));
        Assert.False(DeliveryWorkboardRules.IsVisibleOnWorkboard(old, today));
    }

    [Fact]
    public void Outstation_date_is_derived_from_delivery_schedule_and_standard_delivery_clears_it()
    {
        var vehicleId = Guid.NewGuid();
        var releasedOutstation = new DeliverySchedule
        {
            VehicleId = vehicleId,
            Status = DeliveryStatus.Released,
            DeliveryType = DeliveryType.Outstation,
            ScheduledDate = new DateOnly(2026, 8, 20),
            ReleasedAt = new DateTime(2026, 8, 20, 1, 0, 0, DateTimeKind.Utc)
        };
        var activeOutstation = releasedOutstation with
        {
            Id = Guid.NewGuid(),
            Status = DeliveryStatus.BookingInspection,
            ScheduledDate = new DateOnly(2026, 8, 30),
            ReleasedAt = null
        };

        Assert.Equal(new DateOnly(2026, 8, 30), DeliveryMutationRules.AuthoritativeOutstationDate(vehicleId, [releasedOutstation, activeOutstation]));
        Assert.Null(DeliveryMutationRules.AuthoritativeOutstationDate(vehicleId, [releasedOutstation, activeOutstation with { DeliveryType = DeliveryType.Standard }]));
        Assert.Null(DeliveryMutationRules.AuthoritativeOutstationDate(vehicleId, [activeOutstation with { Status = DeliveryStatus.Cancelled }]));
    }

    [Fact]
    public void Sales_workboard_scopes_each_agent_and_counts_distinct_singapore_month_sales()
    {
        var today = new DateOnly(2026, 8, 27);
        var sharedVehicle = VehicleSeed.LoanProcessing(false);
        var soldVehicle = VehicleSeed.Sold(false) with
        {
            Id = Guid.NewGuid(),
            PlateNumber = "SOLD1",
            SalesAgentUserId = "agent-1",
            SalesAgentName = "Agent One",
            SoldAt = new DateTime(2026, 8, 1, 0, 30, 0, DateTimeKind.Utc)
        };
        var unassignedVehicle = VehicleSeed.Available(false) with { Id = Guid.NewGuid(), PlateNumber = "NEW1" };
        var leads = new[]
        {
            new Lead { VehicleId = sharedVehicle.Id, Status = LeadStatus.Contacted, TakenByUserId = "agent-1", TakenByName = "Agent One", TakenAt = DateTime.UtcNow },
            new Lead { Id = Guid.NewGuid(), VehicleId = sharedVehicle.Id, Status = LeadStatus.Contacted, TakenByUserId = "agent-2", TakenByName = "Agent Two", TakenAt = DateTime.UtcNow },
            new Lead { Id = Guid.NewGuid(), VehicleId = soldVehicle.Id, Status = LeadStatus.Contacted, TakenByUserId = "agent-2", TakenByName = "Agent Two", TakenAt = DateTime.UtcNow },
            new Lead { Id = Guid.NewGuid(), VehicleId = unassignedVehicle.Id, Status = LeadStatus.New, CustomerName = "New", Phone = "012" }
        };
        var vehicles = new[] { sharedVehicle, soldVehicle, unassignedVehicle };

        var agentOne = SalesWorkboardRules.Create(["agent-1"], today, vehicles, leads, [], [], [], [], []);
        var agentTwo = SalesWorkboardRules.Create(["agent-2"], today, vehicles, leads, [], [], [], [], []);
        var boss = SalesWorkboardRules.Create(["agent-1", "agent-2"], today, vehicles, leads, [], [], [], [], [], includeUnassigned: true);

        Assert.Equal(1, agentOne.SoldThisMonth);
        Assert.Equal(1, agentOne.InProgressCount);
        Assert.Equal(2, agentOne.Items.Count);
        Assert.Single(agentTwo.Items);
        Assert.Equal(0, agentTwo.SoldThisMonth);
        Assert.DoesNotContain(agentTwo.Items, item => item.VehicleId == soldVehicle.Id);
        Assert.All(agentTwo.Items, item => Assert.Equal("agent-2", item.SalesAgentUserId));
        Assert.Contains(boss.Items, item => item.VehicleId == unassignedVehicle.Id && item.SalesAgentName == "Unassigned");
    }

    [Fact]
    public void Finance_invoice_update_queue_includes_only_open_active_requests_with_canonical_identity()
    {
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Ali Tan" };
        var vehicle = VehicleSeed.LoanProcessing(false) with { CustomerId = customer.Id, PlateNumber = "QUEUE1", Make = "Toyota", Model = "Vios" };
        var requestedAt = new DateTime(2026, 8, 28, 1, 0, 0, DateTimeKind.Utc);
        var open = new DeliverySchedule
        {
            VehicleId = vehicle.Id,
            CustomerId = customer.Id,
            InvoiceUpdateRequestedAt = requestedAt,
            InvoiceUpdateRequestReason = "Correct invoice address"
        };
        var resolved = open with { Id = Guid.NewGuid(), InvoiceUpdateResolvedAt = requestedAt.AddMinutes(5) };
        var terminal = open with { Id = Guid.NewGuid(), Status = DeliveryStatus.Released };
        var invalidBuyer = open with { Id = Guid.NewGuid(), CustomerId = Guid.NewGuid() };

        var item = Assert.Single(DeliveryInvoiceUpdateQueueRules.Create([open, resolved, terminal, invalidBuyer], [vehicle], [customer]));

        Assert.Equal(open.Id, item.Id);
        Assert.Equal(vehicle.Id, item.VehicleId);
        Assert.Equal("QUEUE1", item.PlateNumber);
        Assert.Equal("Toyota Vios", item.VehicleLabel);
        Assert.Equal("Ali Tan", item.CustomerName);
        Assert.Equal("Correct invoice address", item.RequestReason);
        Assert.Equal(requestedAt, item.RequestedAt);
        Assert.DoesNotContain(item.GetType().GetProperties(), property => property.Name.Contains("Amount", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Sales_workboard_requires_finance_clearance_before_released_delivery_is_completed()
    {
        var vehicle = VehicleSeed.LoanProcessing(false) with { SalesAgentUserId = "agent-1", SalesAgentName = "Agent One" };
        var released = new DeliverySchedule { VehicleId = vehicle.Id, Status = DeliveryStatus.Released };
        var unfinishedRepair = new RepairJob { VehicleId = vehicle.Id, ChecklistDone = false };

        var waitingForFinance = SalesWorkboardRules.Create(
            ["agent-1"],
            new DateOnly(2026, 8, 27),
            [vehicle],
            [],
            [],
            [unfinishedRepair],
            [released],
            [],
            []);
        var completed = SalesWorkboardRules.Create(
            ["agent-1"],
            new DateOnly(2026, 8, 27),
            [vehicle],
            [],
            [],
            [unfinishedRepair],
            [released],
            [new PaymentRecord { VehicleId = vehicle.Id, Status = PaymentStatus.Reconciled }],
            []);

        var waitingItem = Assert.Single(waitingForFinance.Items);
        Assert.Equal("Delivery", waitingItem.Process);
        Assert.Equal("Finance", waitingItem.ResponsibleDepartment);
        Assert.Equal("Wait for Finance clearance", waitingItem.NextAction);
        Assert.Equal(1, waitingForFinance.InProgressCount);

        var completedItem = Assert.Single(completed.Items);
        Assert.Equal("Completed", completedItem.Process);
        Assert.Equal("Sale completed", completedItem.NextAction);
        Assert.Equal(0, completed.InProgressCount);
    }

    [Fact]
    public void Health_status_identifies_service_and_utc_timestamp()
    {
        var now = new DateTimeOffset(2026, 5, 30, 0, 30, 0, TimeSpan.Zero);

        var health = HealthStatus.Create(now);

        Assert.Equal("YS Heng API", health.Service);
        Assert.Equal("ok", health.Status);
        Assert.Equal(now, health.CheckedAt);
    }

    [Fact]
    public void Api_error_helper_returns_structured_route_id_mismatch_message()
    {
        var error = ApiErrors.RouteIdMismatch("supplier invoice");

        Assert.Equal("Route id and supplier invoice id do not match.", error.Message);
    }

    [Fact]
    public void Public_photo_selection_uses_saved_order_before_upload_time()
    {
        var vehicleId = Guid.NewGuid();
        var older = new VehiclePhoto
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicleId,
            FileName = "older.jpg",
            MimeType = "image/jpeg",
            Content = [1],
            Thumbnail = [9],
            UploadedAt = new DateTime(2026, 5, 29, 8, 0, 0, DateTimeKind.Utc),
            SortOrder = 0
        };
        var newer = older with
        {
            Id = Guid.NewGuid(),
            FileName = "newer.jpg",
            Content = [2],
            Thumbnail = [8],
            UploadedAt = new DateTime(2026, 5, 30, 8, 0, 0, DateTimeKind.Utc),
            SortOrder = 1
        };

        var selected = PublicVehiclePhotos.SelectPrimary(vehicleId, [older, newer]);

        Assert.NotNull(selected);
        Assert.Equal(older.Id, selected.Id);
        Assert.Equal([9], selected.Bytes);
        Assert.Equal("image/jpeg", selected.MimeType);
    }

    [Fact]
    public void Public_photo_gallery_uses_saved_order_and_keeps_legacy_photos_stable()
    {
        var vehicleId = Guid.NewGuid();
        var otherVehicleId = Guid.NewGuid();
        var older = new VehiclePhoto
        {
            Id = Guid.NewGuid(),
            VehicleId = vehicleId,
            FileName = "older.jpg",
            MimeType = "image/jpeg",
            Content = [1],
            UploadedAt = new DateTime(2026, 5, 29, 8, 0, 0, DateTimeKind.Utc)
        };
        var newer = older with
        {
            Id = Guid.NewGuid(),
            FileName = "newer.jpg",
            UploadedAt = new DateTime(2026, 5, 30, 8, 0, 0, DateTimeKind.Utc)
        };
        var unrelated = older with { Id = Guid.NewGuid(), VehicleId = otherVehicleId, FileName = "other.jpg" };

        var orderedNewer = newer with { SortOrder = 0 };
        var orderedOlder = older with { SortOrder = 1 };
        var gallery = PublicVehiclePhotos.SelectGallery(vehicleId, [orderedOlder, unrelated, orderedNewer]);

        Assert.Equal([newer.Id, older.Id], gallery.Select(photo => photo.Id).ToArray());
        Assert.Equal(["newer.jpg", "older.jpg"], gallery.Select(photo => photo.FileName).ToArray());
    }

    [Fact]
    public void Public_photo_selection_returns_null_when_vehicle_has_no_photo()
    {
        var selected = PublicVehiclePhotos.SelectPrimary(Guid.NewGuid(), []);

        Assert.Null(selected);
    }

    [Fact]
    public void Audit_trail_records_actor_action_entity_and_timestamp()
    {
        var vehicleId = Guid.NewGuid();
        var now = new DateTime(2026, 5, 30, 9, 30, 0, DateTimeKind.Utc);

        var log = AuditTrail.Record("seed", "vehicle.created", nameof(Vehicle), vehicleId, now);

        Assert.Equal("seed", log.Actor);
        Assert.Equal("vehicle.created", log.Action);
        Assert.Equal(nameof(Vehicle), log.EntityName);
        Assert.Equal(vehicleId, log.EntityId);
        Assert.Equal(now, log.CreatedAt);
    }

    [Fact]
    public void Audit_trail_uses_authenticated_staff_name_when_available()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "admin@ysheng.local")],
            authenticationType: "Identity.Application"));

        var actor = AuditTrail.ActorFrom(principal);

        Assert.Equal("admin@ysheng.local", actor);
    }

    [Fact]
    public void Uploaded_blob_metadata_records_authenticated_uploader()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "admin@ysheng.local")],
            authenticationType: "Identity.Application"));

        var uploader = UploadMetadata.UploaderFrom(principal);

        Assert.Equal("admin@ysheng.local", uploader);
    }

    [Fact]
    public void Runtime_seed_runs_for_api_but_not_worker_process()
    {
        Assert.True(RuntimeMode.ShouldSeed(workerEnabled: false, seedEnabled: true));
        Assert.False(RuntimeMode.ShouldSeed(workerEnabled: false, seedEnabled: false));
        Assert.False(RuntimeMode.ShouldSeed(workerEnabled: true, seedEnabled: true));
    }

    [Fact]
    public void Readiness_payload_reflects_database_connectivity()
    {
        var ready = HealthStatus.CreateReadiness(databaseConnected: true, DateTimeOffset.UnixEpoch);
        var notReady = HealthStatus.CreateReadiness(databaseConnected: false, DateTimeOffset.UnixEpoch);

        Assert.Equal("ready", ready.Status);
        Assert.True(ready.DatabaseConnected);
        Assert.Equal("degraded", notReady.Status);
        Assert.False(notReady.DatabaseConnected);
    }

    [Fact]
    public void Staff_user_validation_requires_identity_fields_and_known_role()
    {
        var result = StaffUserRules.ValidateCreate(new CreateStaffUserRequest("", " ", "", "Unknown"), SeedData.Roles);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Code == "staff_email_required");
        Assert.Contains(result.Errors, error => error.Code == "staff_display_name_required");
        Assert.Contains(result.Errors, error => error.Code == "staff_password_required");
        Assert.Contains(result.Errors, error => error.Code == "staff_role_invalid");
    }

    [Fact]
    public void Staff_role_update_validation_requires_at_least_one_known_role()
    {
        var emptyResult = StaffUserRules.ValidateRoleUpdate(new UpdateStaffUserRolesRequest([]), SeedData.Roles);
        var invalidResult = StaffUserRules.ValidateRoleUpdate(new UpdateStaffUserRolesRequest(["Finance", "Unknown"]), SeedData.Roles);

        Assert.False(emptyResult.IsValid);
        Assert.Contains(emptyResult.Errors, error => error.Code == "staff_roles_required");
        Assert.False(invalidResult.IsValid);
        Assert.Contains(invalidResult.Errors, error => error.Code == "staff_role_invalid");
    }

    [Fact]
    public void Staff_password_reset_validation_requires_strong_new_password()
    {
        var emptyResult = StaffUserRules.ValidatePasswordReset(new ResetStaffPasswordRequest(" "));
        var shortResult = StaffUserRules.ValidatePasswordReset(new ResetStaffPasswordRequest("short"));
        var validResult = StaffUserRules.ValidatePasswordReset(new ResetStaffPasswordRequest("NewPass123!"));

        Assert.False(emptyResult.IsValid);
        Assert.Contains(emptyResult.Errors, error => error.Code == "staff_password_required");
        Assert.False(shortResult.IsValid);
        Assert.Contains(shortResult.Errors, error => error.Code == "staff_password_too_short");
        Assert.True(validResult.IsValid);
    }

    [Fact]
    public void Department_access_allows_loan_staff_to_read_customers_for_loan_selection()
    {
        Assert.Contains("Loan", DepartmentAccess.CustomerReaders);
        Assert.Contains("Sales", DepartmentAccess.CustomerReaders);
        Assert.Contains("Finance", DepartmentAccess.CustomerReaders);
        Assert.Contains("BossAdmin", DepartmentAccess.CustomerReaders);
    }

    [Fact]
    public void Department_access_allows_workflow_staff_to_read_vehicle_lookup_without_mutation_rights()
    {
        Assert.Contains("Sales", DepartmentAccess.VehicleReaders);
        Assert.Contains("Loan", DepartmentAccess.VehicleReaders);
        Assert.Contains("Delivery", DepartmentAccess.VehicleReaders);
        Assert.Contains("Finance", DepartmentAccess.VehicleReaders);
        Assert.Contains("Repair", DepartmentAccess.VehicleReaders);
        Assert.Contains("BossAdmin", DepartmentAccess.VehicleWriters);
        Assert.Contains("Sales", DepartmentAccess.VehicleWriters);
        Assert.DoesNotContain("Loan", DepartmentAccess.VehicleWriters);
        Assert.DoesNotContain("Finance", DepartmentAccess.VehicleWriters);
    }

    [Fact]
    public void Department_access_limits_full_vehicle_records_to_vehicle_writers()
    {
        Assert.True(DepartmentAccess.CanReadFullVehicleRecords("BossAdmin"));
        Assert.True(DepartmentAccess.CanReadFullVehicleRecords("Sales"));
        Assert.False(DepartmentAccess.CanReadFullVehicleRecords("Loan"));
        Assert.False(DepartmentAccess.CanReadFullVehicleRecords("Delivery"));
        Assert.False(DepartmentAccess.CanReadFullVehicleRecords("Finance"));
        Assert.False(DepartmentAccess.CanReadFullVehicleRecords("Repair"));
    }

    [Fact]
    public void Department_access_allows_document_uploads_by_workflow_category()
    {
        Assert.True(DepartmentAccess.CanUploadDocument(["Sales"], FileCategory.Voc));
        Assert.True(DepartmentAccess.CanUploadDocument(["Sales"], FileCategory.LoanOriginalDocument));
        Assert.False(DepartmentAccess.CanUploadDocument(["Loan"], FileCategory.LoanOriginalDocument));
        Assert.True(DepartmentAccess.CanUploadDocument(["Loan"], FileCategory.LoanEditedDocument));
        Assert.True(DepartmentAccess.CanUploadDocument(["Loan"], FileCategory.LoanDocument));
        Assert.True(DepartmentAccess.CanViewDocument(["Loan"], FileCategory.LoanOriginalDocument));
        Assert.False(DepartmentAccess.CanViewDocument(["Sales"], FileCategory.LoanDocument));
        Assert.True(DepartmentAccess.CanUploadDocument(["Delivery"], FileCategory.Policy));
        Assert.True(DepartmentAccess.CanUploadDocument(["Delivery"], FileCategory.HandoverPhoto));
        Assert.True(DepartmentAccess.CanUploadDocument(["Delivery"], FileCategory.SignedHandover));
        Assert.True(DepartmentAccess.CanUploadDocument(["Delivery"], FileCategory.RoadTaxReceipt));
        Assert.True(DepartmentAccess.CanUploadDocument(["Repair"], FileCategory.RepairInvoice));
        Assert.True(DepartmentAccess.CanUploadDocument(["Finance"], FileCategory.PaymentReceipt));
        Assert.True(DepartmentAccess.CanUploadDocument(["Finance"], FileCategory.PaymentInvoice));
        Assert.True(DepartmentAccess.CanUploadDocument(["BossAdmin"], FileCategory.PaymentReceipt));
        Assert.True(DepartmentAccess.CanUploadDocument(["BossAdmin"], FileCategory.PaymentInvoice));
        Assert.True(DepartmentAccess.CanUploadDocument(["BossAdmin"], FileCategory.Policy));
        Assert.False(DepartmentAccess.CanUploadDocument(["Loan"], FileCategory.Policy));
        Assert.False(DepartmentAccess.CanUploadDocument(["Delivery"], FileCategory.PurchaseInvoice));
        Assert.False(DepartmentAccess.CanUploadDocument(["Sales"], FileCategory.PaymentReceipt));
    }

    [Fact]
    public void Purchase_invoice_documents_are_boss_only_for_upload_and_view()
    {
        Assert.False(DepartmentAccess.CanUploadDocument(["Sales"], FileCategory.PurchaseInvoice));
        Assert.False(DepartmentAccess.CanViewDocument(["Sales"], FileCategory.PurchaseInvoice));
        Assert.True(DepartmentAccess.CanUploadDocument(["BossAdmin"], FileCategory.PurchaseInvoice));
        Assert.True(DepartmentAccess.CanViewDocument(["BossAdmin"], FileCategory.PurchaseInvoice));
        Assert.True(DepartmentAccess.CanViewDocument(["Sales"], FileCategory.Voc));
    }

    [Fact]
    public void Vehicle_response_redacts_purchase_costs_for_non_management_users()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with
        {
            PurchasePrice = 50_000m,
            ModifiedPurchasePrice = 49_000m,
            AdditionalCharges = 500m,
            RefurbishmentTotal = 1_200m,
            CommissionTotal = 800m,
            OutstationPickupAllowance = 150m,
            OutstationPickupBookingSlip = "BOOK-1",
            BossConfirmed = true
        };

        var broker = BackOfficeVehicleResponses.ToResponse(vehicle, canViewPrivateFields: false, repairCost: 900m);
        var boss = BackOfficeVehicleResponses.ToResponse(vehicle, canViewPrivateFields: true, repairCost: 900m);

        Assert.Null(broker.PurchasePrice);
        Assert.Null(broker.ModifiedPurchasePrice);
        Assert.Null(broker.RepairCost);
        Assert.Null(broker.BossConfirmed);
        Assert.Equal(vehicle.PurchasePrice, boss.PurchasePrice);
        Assert.Equal(vehicle.ModifiedPurchasePrice, boss.ModifiedPurchasePrice);
        Assert.Equal(900m, boss.RepairCost);
    }

    [Fact]
    public void Dealer_fee_evidence_requires_same_vehicle_purchase_document_and_preserves_legacy_updates()
    {
        var vehicle = new Vehicle { DealerTrailerFee = 10, DealerParkingFee = 20 };
        var document = new DocumentBlob { VehicleId = vehicle.Id, Category = FileCategory.PurchaseInvoice };
        Assert.False(DealerFeeEvidence.Validate(vehicle, null, []).IsValid);
        var linked = vehicle with { DealerTrailerFeeDocumentId = document.Id, DealerParkingFeeDocumentId = document.Id };
        Assert.True(DealerFeeEvidence.Validate(linked, null, [document]).IsValid);
        Assert.False(DealerFeeEvidence.Validate(linked, null, [document with { VehicleId = Guid.NewGuid() }]).IsValid);
        Assert.False(DealerFeeEvidence.Validate(linked, null, [document with { Category = FileCategory.Voc }]).IsValid);
        Assert.False(DealerFeeEvidence.Validate(linked with { DealerTrailerFeeDocumentId = null }, linked, [document]).IsValid);
        Assert.True(DealerFeeEvidence.Validate(vehicle with { StockLocation = "Updated" }, vehicle, []).IsValid);
        Assert.False(DealerFeeEvidence.Validate(vehicle with { DealerTrailerFee = 11 }, vehicle, []).IsValid);
        Assert.False(DealerFeeEvidence.Validate(linked, null, []).IsValid);
        Assert.Null(BackOfficeVehicleResponses.ToResponse(linked, false).DealerTrailerFeeDocumentId);
    }

    [Fact]
    public void Dealer_charges_are_valid_only_for_dealer_sources_and_redacted_from_non_management_responses()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with
        {
            PurchaseSource = VehiclePurchaseSource.Carsome,
            DealerProcessingFee = 120m,
            DealerTrailerFee = 80m,
            DealerParkingFee = 40m,
            DealerLateCharge = 20m,
            DealerDiscount = 10m
        };

        Assert.True(VehicleRules.ValidateDealerCharges(vehicle).IsValid);
        Assert.True(VehicleRules.ValidateDealerCharges(vehicle with { PurchaseSource = VehiclePurchaseSource.Carro }).IsValid);
        var legacyKsa = vehicle with { PurchaseSource = VehiclePurchaseSource.KSA };
        Assert.False(VehicleRules.ValidateDealerCharges(legacyKsa).IsValid);
        Assert.True(VehicleRules.ValidateDealerCharges(legacyKsa, legacyKsa).IsValid);
        Assert.False(VehicleRules.ValidateDealerCharges(legacyKsa with { DealerTrailerFee = 81m }, legacyKsa).IsValid);
        var broker = BackOfficeVehicleResponses.ToResponse(vehicle, canViewPrivateFields: false);
        var boss = BackOfficeVehicleResponses.ToResponse(vehicle, canViewPrivateFields: true);
        Assert.Null(broker.DealerProcessingFee);
        Assert.Null(broker.DealerTrailerFee);
        Assert.Null(broker.DealerParkingFee);
        Assert.Null(broker.DealerLateCharge);
        Assert.Null(broker.DealerDiscount);
        Assert.Equal(120m, boss.DealerProcessingFee);
        Assert.Equal(10m, boss.DealerDiscount);
    }

    [Fact]
    public void Dealer_charges_reject_non_dealer_source_and_negative_values()
    {
        var nonDealer = VehicleSeed.Available(publicVisible: false) with
        {
            PurchaseSource = VehiclePurchaseSource.YSHeng,
            DealerProcessingFee = 1m
        };
        var negative = VehicleSeed.Available(publicVisible: false) with { DealerLateCharge = -1m };

        Assert.Contains(VehicleRules.ValidateDealerCharges(nonDealer).Errors, error => error.Code == "dealer_charges_source_invalid");
        Assert.Contains(VehicleRules.ValidateDealerCharges(negative).Errors, error => error.Code == "dealer_late_charge_invalid");
    }

    [Fact]
    public void Vehicle_owner_identity_normalizes_ic_dashes_and_requires_manual_tin_for_new_owner()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = Guid.NewGuid() };
        var owner = new Owner { Id = vehicle.OwnerId.Value, Name = "Seller", Phone = "0123456789", IcNumber = "900101-01-1234", TinNumber = "TIN-1" };

        var result = VehicleIntakeOwnerRules.Validate(vehicle, owner, [], requireIc: true);

        Assert.DoesNotContain(result.Errors, error => error.Code == "owner_ic_invalid");
        Assert.DoesNotContain(result.Errors, error => error.Code == "owner_tin_required");
        Assert.Equal("900101011234", ContactRules.NormalizeIcNumber(owner.IcNumber));
        Assert.Equal("", ContactRules.NormalizeIcNumber(null));
    }

    [Fact]
    public void Dealer_intake_can_create_owner_without_ic_but_tin_remains_manual()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { OwnerId = Guid.NewGuid() };
        var owner = new Owner { Id = vehicle.OwnerId.Value, Name = "Dealer", Phone = "0123456789", TinNumber = "TIN-DEALER" };

        var result = VehicleIntakeOwnerRules.Validate(vehicle, owner, [], requireIc: false);

        Assert.DoesNotContain(result.Errors, error => error.Code == "owner_ic_required");
        Assert.DoesNotContain(result.Errors, error => error.Code == "owner_tin_required");
    }

    [Fact]
    public void Dashboard_summary_redacts_private_financial_totals_for_broker_roles()
    {
        var summary = DashboardMetrics.Create([], [], [], [], [], [], [], [], [], [], [], [], BusinessClock.Today());
        summary = summary with
        {
            PurchaseCost = 100_000m,
            SettlementDue = 3,
            SettlementDueAmount = 25_000m,
            EstimatedProfit = 15_000m,
            Refurbishment = summary.Refurbishment with { FinalRepairSpend = 4_000m }
        };

        var redacted = DashboardSummaryPrivacy.ForRole(summary, canViewPrivateFinancials: false);

        Assert.Equal(0m, redacted.PurchaseCost);
        Assert.Equal(0, redacted.SettlementDue);
        Assert.Equal(0m, redacted.SettlementDueAmount);
        Assert.Equal(0m, redacted.EstimatedProfit);
        Assert.Equal(0m, redacted.Refurbishment.FinalRepairSpend);
    }

    [Fact]
    public void Ocr_parser_extracts_purchase_invoice_fields_from_provider_text()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { PlateNumber = "VPK1234" };
        var document = new DocumentBlob
        {
            VehicleId = vehicle.Id,
            Category = FileCategory.PurchaseInvoice,
            FileName = "purchase.txt",
            MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes("Purchase invoice PI-1001 plate VPK1234 amount RM 52000.00")
        };

        var result = AnalyzeOcrFixture(document, [vehicle]);

        Assert.Equal(FileCategory.PurchaseInvoice, result.DocumentCategory);
        Assert.Equal("PI-1001", result.Fields["invoiceNumber"]);
        Assert.Equal("VPK1234", result.Fields["plateNumber"]);
        Assert.Equal("52000.00", result.Fields["amount"]);
        Assert.True(result.Confidence > 0);
    }

    [Fact]
    public void Ocr_parser_extracts_typed_identity_card_fields_without_invoice_values()
    {
        var document = new DocumentBlob
        {
            Category = FileCategory.IdentityCard,
            FileName = "ic.txt",
            MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes("Identity Card Name Ali Tan IC 900101-01-1234 Address 12 Jalan Demo")
        };

        var result = AnalyzeOcrFixture(document, []);

        Assert.Equal("900101-01-1234", result.Fields["icNumber"]);
        Assert.Equal("Ali Tan", result.Fields["customerName"]);
        Assert.Equal("12 Jalan Demo", result.Fields["address"]);
        Assert.Null(result.Fields["invoiceNumber"]);
        Assert.Null(result.Fields["amount"]);
    }

    [Fact]
    public void Ocr_parser_extracts_road_tax_expiry_for_manual_review()
    {
        var document = new DocumentBlob { Category = FileCategory.RoadTaxReceipt, MimeType = "image/jpeg" };

        var result = OcrExtractionParser.Analyze(document, [], "JPJ ROAD TAX\nExpiry: 31/12/2026", 0.9m, []);

        Assert.Equal("2026-12-31", result.Fields["expiryDate"]);
    }

    [Fact]
    public void Identity_card_address_does_not_accept_an_identity_number_as_the_labeled_address()
    {
        var document = new DocumentBlob { Category = FileCategory.IdentityCard, MimeType = "image/jpeg" };
        var text = "MYKAD\nIC 900101-01-1234\nAddress: 900101-01-1234\nNO 12 JALAN DEMO\n50000 KUALA LUMPUR";

        var result = OcrExtractionParser.Analyze(document, [], text, 0.9m, []);

        Assert.Equal("900101-01-1234", result.Fields["icNumber"]);
        Assert.Equal("NO 12 JALAN DEMO 50000 KUALA LUMPUR", result.Fields["address"]);
    }

    [Fact]
    public void Identity_card_address_normalization_rejects_prefixed_identity_numbers_but_keeps_a_following_address()
    {
        Assert.Null(OcrExtractionParser.NormalizeIdentityCardAddress("IC: 900101-01-1234"));
        Assert.Null(OcrExtractionParser.NormalizeIdentityCardAddress("NRIC 900101-01-1234"));
        Assert.Null(OcrExtractionParser.NormalizeIdentityCardAddress("IC: 900101 01 1234"));
        Assert.Equal(
            "NO 12 JALAN DEMO 50000 KUALA LUMPUR",
            OcrExtractionParser.NormalizeIdentityCardAddress("IC: 900101-01-1234 NO 12 JALAN DEMO 50000 KUALA LUMPUR"));
    }

    [Fact]
    public void MyKad_parser_ignores_a_misread_card_header_and_starts_the_address_at_its_house_number()
    {
        var document = new DocumentBlob { Category = FileCategory.IdentityCard, MimeType = "image/jpeg" };
        var text = "KAD PENGENALAN\nSAAANMALAYSIAN\n900101-01-123 NO 12\nJALAN DEMO 4\nTAMAN CONTOH\n50000 KUALA LUMPUR\nALEX TAN\nWARGANEGARA\nLELAKI";

        var result = OcrExtractionParser.Analyze(document, [], text, 0.9m, []);

        Assert.Equal("ALEX TAN", result.Fields["customerName"]);
        Assert.Equal("NO 12 JALAN DEMO 4 TAMAN CONTOH 50000 KUALA LUMPUR", result.Fields["address"]);
        Assert.Equal("900101-01-123", result.Fields["icNumber"]);
        Assert.Contains(result.Warnings, warning => warning.Contains("appears incomplete", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("IDENTITY CARD", "SAMPLE USER")]
    [InlineData("IDENTITY CARI", "SAMPLE A/L PERSON")]
    [InlineData("IDENTITY CA", "SAMPLE USER")]
    [InlineData("IDENTITY", "SAMPLE A/P PERSON")]
    public void MyKad_parser_rejects_the_english_card_header_as_a_name(string heading, string name)
    {
        var document = new DocumentBlob { Category = FileCategory.IdentityCard, MimeType = "image/jpeg" };
        var text = $"{heading}\n900101-01-1234\n{name}\nNO 12 JALAN DEMO\n50000 KUALA LUMPUR\nWARGANEGARA";

        var result = OcrExtractionParser.Analyze(document, [], text, 0.9m, []);

        Assert.Equal(name, result.Fields["customerName"]);
    }

    [Theory]
    [InlineData("IDENTITY CARI")]
    [InlineData("IDENTITY CA")]
    [InlineData("Name: IDENTITY CA")]
    public void MyKad_parser_leaves_name_empty_when_only_a_card_heading_is_read(string heading)
    {
        var document = new DocumentBlob { Category = FileCategory.IdentityCard, MimeType = "image/jpeg" };
        var result = OcrExtractionParser.Analyze(document, [], $"900101-01-1234\n{heading}", 0.9m, []);

        Assert.Null(result.Fields["customerName"]);
    }

    [Theory]
    [InlineData("Name: SAMPLE A/L PERSON IC 900101-01-1234", "SAMPLE A/L PERSON")]
    [InlineData("900101-01-1234 SAMPLE A/L PERSON NO 12 JALAN DEMO", "SAMPLE A/L PERSON")]
    [InlineData("Name: NUR ISLAM BINTI ALI IC 900101-01-1234", "NUR ISLAM BINTI ALI")]
    public void MyKad_parser_preserves_valid_labeled_and_flattened_names(string text, string name)
    {
        var document = new DocumentBlob { Category = FileCategory.IdentityCard, MimeType = "image/jpeg" };
        var result = OcrExtractionParser.Analyze(document, [], text, 0.9m, []);

        Assert.Equal(name, result.Fields["customerName"]);
    }

    [Fact]
    public void MyKad_parser_preserves_clean_multiline_name_and_accepts_postcode_verified_gdw_kampung_address()
    {
        var document = new DocumentBlob { Category = FileCategory.IdentityCard, MimeType = "image/jpeg" };
        var text = "Kad Pengenalan\nMalaysia\nKERAJAAN\n900101-01-1234\n%%%%\n####\nKad Pengenalan\nEXAMPLE SAMPLE\nPERSON\nKad Pengenalan\nGDW KAMPUNG CONTOH\n80000 KENINGAU\nSABAH\nWARGANEGARA\nLELAKI\n@@@@";

        var result = OcrExtractionParser.Analyze(document, [], text, 0.9m, []);

        Assert.Equal("EXAMPLE SAMPLE PERSON", System.Text.RegularExpressions.Regex.Replace(result.Fields["customerName"]!, @"\s+", " "));
        Assert.Equal("900101-01-1234", result.Fields["icNumber"]);
        Assert.Equal("GDW KAMPUNG CONTOH 80000 KENINGAU SABAH", result.Fields["address"]);
    }

    [Fact]
    public void MyKad_parser_rejects_identity_only_and_unverified_locality_as_addresses()
    {
        var document = new DocumentBlob { Category = FileCategory.IdentityCard, MimeType = "image/jpeg" };
        var identityOnly = OcrExtractionParser.Analyze(document, [], "KAD PENGENALAN\n900101-01-1234\nWARGANEGARA\nLELAKI", 0.9m, []);
        var missingState = OcrExtractionParser.Analyze(document, [], "KAD PENGENALAN\n900101-01-1234\nGDW KAMPUNG CONTOH\n80000 KENINGAU\nWARGANEGARA\nLELAKI", 0.9m, []);

        Assert.Null(identityOnly.Fields["address"]);
        Assert.Null(missingState.Fields["address"]);
    }

    [Theory]
    [InlineData("900101-01-1234")]
    [InlineData("IC: 900101-01-1234")]
    [InlineData("NRIC: 900101-01-1234")]
    [InlineData("MYKAD 900101-01-1234")]
    [InlineData("MYKAD NO. 900101-01-1234")]
    [InlineData("MYKAD NO: 900101-01-1234")]
    [InlineData("NO: 900101-01-1234")]
    [InlineData("KAD PENGENALAN IC: 900101-01-1234")]
    [InlineData("KAD PENGENALAN NO. 900101-01-1234")]
    [InlineData("KAD PENGENALAN: 900101-01-1234")]
    public void MyKad_parser_excludes_identity_only_heading_forms_from_locality_and_numbered_addresses(string identityLine)
    {
        var document = new DocumentBlob { Category = FileCategory.IdentityCard, MimeType = "image/jpeg" };
        var locality = OcrExtractionParser.Analyze(document, [], $"900101-01-1234\nGDW KAMPUNG CONTOH\n{identityLine}\n80000 KENINGAU\nSABAH\nWARGANEGARA", 0.9m, []);
        var numbered = OcrExtractionParser.Analyze(document, [], $"900101-01-1234\nNO 12 JALAN DEMO\n{identityLine}\n50000 KUALA LUMPUR\nWARGANEGARA", 0.9m, []);

        Assert.Equal("GDW KAMPUNG CONTOH 80000 KENINGAU SABAH", locality.Fields["address"]);
        Assert.Equal("NO 12 JALAN DEMO 50000 KUALA LUMPUR", numbered.Fields["address"]);
    }

    [Fact]
    public void MyKad_parser_preserves_a_normal_numbered_street_address()
    {
        var document = new DocumentBlob { Category = FileCategory.IdentityCard, MimeType = "image/jpeg" };
        var result = OcrExtractionParser.Analyze(document, [], "900101-01-1234\nNO 12 JALAN DEMO\n50000 KUALA LUMPUR\nWARGANEGARA", 0.9m, []);

        Assert.Equal("NO 12 JALAN DEMO 50000 KUALA LUMPUR", result.Fields["address"]);
    }

    [Fact]
    public void Google_document_ai_identity_card_address_entity_does_not_map_an_identity_number()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.IdentityCard },
            [],
            "MYKAD IC 900101-01-1234",
            0.9m,
            []);

        var result = GoogleDocumentAiEntityMapper.Apply(extraction, [
            new GoogleDocumentAiEntity("address", "NRIC 900101-01-1234", 0.94m)
        ]);

        Assert.Equal("900101-01-1234", result.Fields["icNumber"]);
        Assert.Null(result.Fields["address"]);
    }

    [Fact]
    public void Ocr_parser_extracts_typed_voc_fields_without_invoice_values()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { PlateNumber = "WXY1234" };
        var document = new DocumentBlob
        {
            VehicleId = vehicle.Id,
            Category = FileCategory.Voc,
            FileName = "voc.txt",
            MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes("Vehicle Ownership Certificate Registration WXY1234 Chassis MMBXUFG2WNH123456 Engine 4B11T123456 Make Proton Model X70 Year 2024 Owner Ali Tan")
        };

        var result = AnalyzeOcrFixture(document, [vehicle]);

        Assert.Equal("WXY1234", result.Fields["plateNumber"]);
        Assert.Equal("MMBXUFG2WNH123456", result.Fields["chassisNumber"]);
        Assert.Equal("4B11T123456", result.Fields["engineNumber"]);
        Assert.Equal("Proton", result.Fields["make"]);
        Assert.Equal("X70", result.Fields["model"]);
        Assert.Equal("2024", result.Fields["year"]);
        Assert.Equal("Ali Tan", result.Fields["ownerName"]);
        Assert.Null(result.Fields["invoiceNumber"]);
    }

    [Fact]
    public void Ocr_parser_does_not_truncate_certificate_serial_into_plate()
    {
        var result = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [],
            "B60RKHAQ\nNo. Pendaftaran\nQAA1234\nNo. Chasis / No. Enjin : SYNTHCHASSIS12345 / SYNTHENGINE67890\nBuatan / Nama Model : PROTON / SAGA\nJenis Badan / Tahun Dibuat : MOTOKAR / 2022", .9m, []);
        Assert.Equal("QAA1234", result.Fields["plateNumber"]);
    }

    [Theory]
    [InlineData("MOTOKAR 12022")]
    [InlineData("MOTOKAR 4 PINTU / 2022")]
    public void Google_voc_mapper_recovers_observed_body_year_and_inline_model_rows(string bodyYear)
    {
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [],
            "No. Pendaftaran\nQAA1234\nNo. Chasis / No. Enjin\nSYNTHCHASSIS12345 / SYNTHENGINE67890\nBuatan/Nama Model PROTON/SAGA 1.3 AUTOMATIK PREMIUM M\u1ef9JPJ\nJenis Badan Tahun Dibuat\nMOTOKAR 12022", .9m, []);
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("Buatan/Nama Model PROTON/SAGA 1.3 AUTOMATIK PREMIUM M\u1ef9JPJ", 1, .13, .56, .82, .61),
            new("Keupayaan Enjin", 1, .13, .62, .26, .64),
            new("1332SP", 1, .37, .62, .43, .64),
            new("Jenis Badan Tahun Dibuat", 1, .13, .72, .34, .74),
            new(bodyYear, 1, .37, .72, .54, .74),
            new("Tarikh Pendaftaran", 1, .13, .76, .28, .78),
            new("12/08/2023", 1, .37, .76, .47, .78)
        ]);
        Assert.Equal("PROTON", result.Fields["make"]);
        Assert.StartsWith("SAGA 1.3", result.Fields["model"]);
        Assert.Equal("2022", result.Fields["year"]);
    }

    [Fact]
    public void Google_voc_mapper_handles_misread_model_heading_and_colon_plate()
    {
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [],
            "No. Pendaftaran\nNo. ID\nNo. Chasis / No. Enjin\nSYNTHCHASSIS12345 / SYNTHENGINE67890\nBuatan/Nana Model\nPERODUA/WYVI-1500 AV (AUTO)\nJenis Badan/Tahun Dibuat WOTOKAR/2018", .9m, []);
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("No. Pendaftaran", 1, .13, .25, .31, .28),
            new(": QAA1234", 1, .35, .25, .46, .28),
            new("Buatan/Nana Model", 1, .23, .46, .38, .48),
            new("PERODUA/WYVI-1500 AV (AUTO)", 1, .47, .46, .71, .48),
            new("Jenis Badan/Tahun Dibuat WOTOKAR/2018", 1, .23, .64, .58, .67)
        ]);
        Assert.Equal("QAA1234", result.Fields["plateNumber"]);
        Assert.Equal("PERODUA", result.Fields["make"]);
        Assert.Equal("WYVI-1500 AV (AUTO)", result.Fields["model"]);
        Assert.Equal("2018", result.Fields["year"]);
    }

    [Fact]
    public void Google_voc_mapper_keeps_adjacent_column_labels_out_of_identifier_row()
    {
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], "", .9m, []);
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("No. Chasis/No. Enjin", 1, .12847, .54933, .29688, .57067),
            new("SYNTHCHASSIS12345/ SYNTHENGINE67890", 1, .36632, .54133, .66319, .568),
            new("Buatan/ Nama Model", 1, .12847, .57867, .29861, .59733),
            new("PROTON/SAGA", 1, .36632, .57067, .81944, .608)
        ]);
        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
    }

    [Fact]
    public void Ocr_parser_maps_jpj_voc_column_layout_without_using_unlabelled_identifiers()
    {
        var document = new DocumentBlob
        {
            Category = FileCategory.Voc,
            FileName = "jpj-voc.txt",
            MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes(
                "DOC 1234\n" +
                "XYD 9988\n" +
                "NO. PENDAFTARAN\n" +
                "NO. CHASIS / NO. ENJIN\n" +
                "BUATAN / NAMA MODEL\n" +
                "KAPASITI ENJIN\n" +
                "1498 CC\n" +
                "MMBXXA12345678901 / 4B11T123456\n" +
                "Proton / X70\n" +
                "JENIS BADAN / TAHUN DIBUAT\n" +
                "TARIKH PENDAFTARAN\n" +
                "SUV / 2024\n" +
                "2024-05-10")
        };

        var result = AnalyzeOcrFixture(document, []);

        Assert.Equal("XYD9988", result.Fields["plateNumber"]);
        Assert.Equal("MMBXXA12345678901", result.Fields["chassisNumber"]);
        Assert.Equal("4B11T123456", result.Fields["engineNumber"]);
        Assert.Equal("Proton", result.Fields["make"]);
        Assert.Equal("X70", result.Fields["model"]);
        Assert.Equal("2024", result.Fields["year"]);
        Assert.Null(result.Fields["invoiceNumber"]);
        Assert.Null(result.Fields["amount"]);
        Assert.DoesNotContain(result.Warnings, warning => warning.Contains("No chassis number", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(result.Warnings, warning => warning.Contains("No engine number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ocr_parser_maps_jpj_voc_paired_values_when_make_model_heading_follows_identifiers()
    {
        var document = new DocumentBlob
        {
            Category = FileCategory.Voc,
            FileName = "jpj-voc-pdf-order.txt",
            MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes(
                "FORM 4567\n" +
                "VAB 1020\n" +
                "NO. PENDAFTARAN\n" +
                "NO. CHASSIS / NO. ENJIN\n" +
                "MMBXXA12345678901 / 4B11T123456\n" +
                "BUATAN / NAMA MODEL\n" +
                "Honda / City\n" +
                "JENIS BADAN / TAHUN DIBUAT\n" +
                "SEDAN / 2023")
        };

        var result = AnalyzeOcrFixture(document, []);

        Assert.Equal("VAB1020", result.Fields["plateNumber"]);
        Assert.Equal("MMBXXA12345678901", result.Fields["chassisNumber"]);
        Assert.Equal("4B11T123456", result.Fields["engineNumber"]);
        Assert.Equal("Honda", result.Fields["make"]);
        Assert.Equal("City", result.Fields["model"]);
        Assert.Equal("2023", result.Fields["year"]);
    }

    [Fact]
    public void Ocr_parser_maps_jpj_voc_observed_punctuation_variants()
    {
        var jpegLayout = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "jpj-voc-jpeg-layout.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    ": QXY 1234WATERMARK\n" +
                    "No. Pendaftaran\n" +
                    "No. Chasis No. Enjin\n" +
                    "Buatan Nama Model\n" +
                    "Keupayaan Enjin\n" +
                    "Bahan Bakar\n" +
                    "MMBXXA12345678901/4B11T123456\n" +
                    "Proton X70\n" +
                    "Jenis Badan Tahun Dibuat\n" +
                    "Tarikh Pendaftaran\n" +
                    "SUV / 2024\n" +
                    "10/05/2024")
            },
            []);

        var pdfLayout = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "jpj-voc-pdf-layout.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    ": HJK 2020WATERMARK\n" +
                    "No. Pendaftaran\n" +
                    "No. Chasis/No. Enjin\n" +
                    ": MMBXXA12345678901/4B11T123456\n" +
                    "Buatan/ Nama Model\n" +
                    ": Honda City\n" +
                    "Jenis Badan/Tahun Dibuat SEDAN / 2023\n" +
                    "Tarikh Pendaftaran\n" +
                    "10/05/2023")
            },
            []);

        // An attached alphanumeric suffix is ambiguous, just like a certificate serial.
        // Preserve the other punctuation mappings without guessing a truncated plate.
        Assert.Null(jpegLayout.Fields["plateNumber"]);
        Assert.Equal("MMBXXA12345678901", jpegLayout.Fields["chassisNumber"]);
        Assert.Equal("4B11T123456", jpegLayout.Fields["engineNumber"]);
        Assert.Equal("Proton", jpegLayout.Fields["make"]);
        Assert.Equal("X70", jpegLayout.Fields["model"]);
        Assert.Equal("2024", jpegLayout.Fields["year"]);
        Assert.Null(pdfLayout.Fields["plateNumber"]);
        Assert.Equal("MMBXXA12345678901", pdfLayout.Fields["chassisNumber"]);
        Assert.Equal("4B11T123456", pdfLayout.Fields["engineNumber"]);
        Assert.Equal("Honda", pdfLayout.Fields["make"]);
        Assert.Equal("City", pdfLayout.Fields["model"]);
        Assert.Equal("2023", pdfLayout.Fields["year"]);
    }

    [Fact]
    public void Ocr_parser_maps_jpj_voc_when_labels_and_values_share_each_row()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "jpj-voc-same-line-layout.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    "No. Pendaftaran : QAA1234\n" +
                    "No. ID : 900101010101\n" +
                    "Nama Pemunya Berdaftar : SYNTHETIC OWNER\n" +
                    "No. Chasis / No. Enjin : SYNTHCHASSIS12345 / SYNTHENGINE67890\n" +
                    "Buatan / Nama Model : HONDA / CIVIC 1.5L V\n" +
                    "Jenis Badan / Tahun Dibuat : MOTOKAR / 2024\n" +
                    "Tarikh Pendaftaran : 26/08/2024")
            },
            []);

        Assert.Equal("QAA1234", result.Fields["plateNumber"]);
        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Equal("HONDA", result.Fields["make"]);
        Assert.Equal("CIVIC 1.5L V", result.Fields["model"]);
        Assert.Equal("2024", result.Fields["year"]);
        Assert.DoesNotContain(result.Warnings, warning => warning.StartsWith("No ", StringComparison.Ordinal));
    }

    [Fact]
    public void Ocr_parser_uses_unambiguous_displayed_plate_when_certificate_plate_is_misread()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "jpj-voc-with-displayed-plate.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    "Vehicle Information\n" +
                    "VLL8215\n" +
                    "Vehicle Ownership Certificate\n" +
                    "No. Pendaftaran : VLLB215\n" +
                    "No. Chasis / No. Enjin : PMHRV3870ND714542 / L15C36214453\n" +
                    "Buatan\n" +
                    "HONDA\n" +
                    "Nama Model\n" +
                    "X70\n" +
                    "Jenis Badan / Tahun Dibuat : MOTOKAR / 2023\n" +
                    "Tarikh Pendaftaran : 16/11/2023")
            },
            []);

        Assert.Equal("VLL8215", result.Fields["plateNumber"]);
        Assert.DoesNotContain(result.Warnings, warning => warning.StartsWith("No car plate", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ocr_parser_does_not_guess_when_multiple_standalone_plates_are_visible()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "jpj-voc-with-conflicting-displayed-plates.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    "Vehicle Information\n" +
                    "VLL8215\n" +
                    "Previous vehicle\n" +
                    "Vehicle Information\n" +
                    "ABC1234\n" +
                    "Vehicle Ownership Certificate\n" +
                    "No. Pendaftaran : VLLB215\n" +
                    "No. ID : 900101010101\n" +
                    "No. Chasis / No. Enjin : PMHRV3870ND714542 / L15C36214453\n" +
                    "Buatan / Nama Model : HONDA / HR-V 1.5T V\n" +
                    "Jenis Badan / Tahun Dibuat : MOTOKAR / 2023\n" +
                    "Tarikh Pendaftaran : 16/11/2023")
            },
            []);

        Assert.Null(result.Fields["plateNumber"]);
        Assert.Contains(result.Warnings, warning => warning.StartsWith("No car plate", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ocr_parser_does_not_treat_standalone_model_as_displayed_plate()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "jpj-voc-with-unreadable-plate-and-short-model.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    "Vehicle Ownership Certificate\n" +
                    "No. Pendaftaran : VLLB215\n" +
                    "No. ID : 900101010101\n" +
                    "No. Chasis / No. Enjin : PMHRV3870ND714542 / L15C36214453\n" +
                    "Buatan\n" +
                    "HONDA\n" +
                    "Nama Model\n" +
                    "X70\n" +
                    "Jenis Badan / Tahun Dibuat : MOTOKAR / 2023\n" +
                    "Tarikh Pendaftaran : 16/11/2023")
            },
            []);

        Assert.Null(result.Fields["plateNumber"]);
        Assert.Contains(result.Warnings, warning => warning.StartsWith("No car plate", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ocr_parser_maps_full_malay_jpj_labels_without_treating_engine_capacity_as_engine_number()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "synthetic-full-malay-voc.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    "Nombor Pendaftaran : ABC1234\n" +
                    "Keupayaan Enjin : 1498 cc\n" +
                    "Nombor Casis / Nombor Enjin : SYNTHCHASSIS12345 / SYNTHENG12345\n" +
                    "Buatan / Nama Model : PROTON / S70\n" +
                    "Jenis Badan / Tahun Dibuat : MOTOKAR / 2025\n" +
                    "Tarikh Pendaftaran : 10/01/2025")
            },
            []);

        Assert.Equal("ABC1234", result.Fields["plateNumber"]);
        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENG12345", result.Fields["engineNumber"]);
        Assert.Equal("PROTON", result.Fields["make"]);
        Assert.Equal("S70", result.Fields["model"]);
        Assert.Equal("2025", result.Fields["year"]);
        Assert.NotEqual("1498", result.Fields["engineNumber"]);
    }

    [Fact]
    public void Ocr_parser_maps_google_document_ai_split_jpj_label_value_rows()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "synthetic-google-split-row-voc.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    "Nombor Pendaftaran\n" +
                    "QAA1234\n" +
                    "Nombor Casis\n" +
                    "SYNTHCHASSIS12345\n" +
                    "Nombor Enjin\n" +
                    "SYNTHENGINE67890\n" +
                    "Keupayaan Enjin\n" +
                    "1498 cc\n" +
                    "Buatan\n" +
                    "PROTON\n" +
                    "Nama Model\n" +
                    "S70 PREMIUM\n" +
                    "Jenis Badan\n" +
                    "MOTOKAR\n" +
                    "Tahun Dibuat\n" +
                    "2025\n" +
                    "Tarikh Pendaftaran\n" +
                    "10/01/2025")
            },
            []);

        Assert.Equal("QAA1234", result.Fields["plateNumber"]);
        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Equal("PROTON", result.Fields["make"]);
        Assert.Equal("S70 PREMIUM", result.Fields["model"]);
        Assert.Equal("2025", result.Fields["year"]);
        Assert.NotEqual("1498", result.Fields["engineNumber"]);
    }

    [Fact]
    public void Ocr_parser_maps_google_document_ai_column_major_jpj_rows()
    {
        const string rawText =
            "JABATAN PENGANGKUTAN JALAN\n" +
            "SIJIL PEMILIKAN KENDERAAN\n" +
            "SALINAN UJIAN\n" +
            "MAKLUMAT KENDERAAN\n" +
            "No. Pendaftaran\n" +
            "QAA1234\n" +
            "No. Chasis : SYNTHCHASSIS12345\n" +
            "No. Enjin : SYNTHENGINE67890\n" +
            "Keupayaan Enjin\n" +
            "1498 cc\n" +
            "Buatan\n" +
            "Nama Model\n" +
            "Jenis Badan\n" +
            "Tahun Dibuat\n" +
            "Tarikh Pendaftaran\n" +
            "PROTON\n" +
            "S70 PREMIUM\n" +
            "MOTOKAR\n" +
            "2025\n" +
            "10/01/2025\n" +
            "STATUS\n" +
            "AKTIF\n" +
            "KATEGORI\n" +
            "PERSENDIRIAN\n" +
            "WARNA\n" +
            "MERAH\n" +
            "BAHAN BAKAR\n" +
            "PETROL\n" +
            "NEGARA PEMBUAT\n" +
            "MALAYSIA\n" +
            "KELAS KEGUNAAN\n" +
            "MOTOKAR INDIVIDU\n" +
            "NO. RUJUKAN\n" +
            "SYNTHREF123\n" +
            "TARIKH CETAK\n" +
            "01/01/2026\n" +
            "TAMAT";
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "synthetic-google-column-major-voc.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(rawText)
            },
            []);
        var diagnostic = GoogleDocumentAiVocDiagnostic.Create(
            new GoogleDocumentAiRecognition(rawText, 0.9m, [], []),
            result);

        Assert.Equal(37, diagnostic.LineCount);
        Assert.Equal("next-line-content", diagnostic.RegistrationLayout);
        Assert.Equal("same-line-content", diagnostic.ChassisLayout);
        Assert.Equal("same-line-content", diagnostic.EngineLayout);
        Assert.Equal("next-line-label", diagnostic.MakeLayout);
        Assert.Equal("next-line-label", diagnostic.ModelLayout);
        Assert.Equal("next-line-label", diagnostic.YearLayout);
        Assert.Equal("QAA1234", result.Fields["plateNumber"]);
        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Equal("PROTON", result.Fields["make"]);
        Assert.Equal("S70 PREMIUM", result.Fields["model"]);
        Assert.Equal("2025", result.Fields["year"]);
        Assert.NotEqual("1498", result.Fields["engineNumber"]);
    }

    [Fact]
    public void Ocr_parser_maps_redacted_provider_grid_with_prefixed_identifier_separator_and_punctuated_labels()
    {
        const string rawText =
            "JABATAN PENGANGKUTAN JALAN\n" +
            "SIJIL PEMILIKAN KENDERAAN\n" +
            "No. Pendaftaran\n" +
            "QAA1234\n" +
            "No. Chasis / No. Enjin\n" +
            "/ SYNTHCHASSIS12345 SYNTHENGINE67890 !\n" +
            "Keupayaan Enjin :\n" +
            "Buatan :\n" +
            "Nama Model :\n" +
            "Jenis Badan :\n" +
            "Tahun Dibuat :\n" +
            "Tarikh Pendaftaran :\n" +
            "1498 cc\n" +
            "PROTON\n" +
            "S70 PREMIUM\n" +
            "MOTOKAR\n" +
            "2025\n" +
            "10/01/2025\n" +
            "STATUS\nAKTIF\nKATEGORI\nPERSENDIRIAN\nWARNA\nMERAH\n" +
            "BAHAN BAKAR\nPETROL\nNEGARA PEMBUAT\nMALAYSIA\nKELAS KEGUNAAN\n" +
            "MOTOKAR INDIVIDU\nNO. RUJUKAN\nSYNTHREF123\nTARIKH CETAK\n" +
            "01/01/2026\nSALINAN UJIAN\nDOKUMEN UJIAN\nTAMAT";
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "redacted-provider-grid.txt",
                MimeType = "text/plain",
                Content = Encoding.UTF8.GetBytes(rawText)
            },
            []);
        var diagnostic = GoogleDocumentAiVocDiagnostic.Create(
            new GoogleDocumentAiRecognition(rawText, 0.9m, [], []),
            result);

        Assert.Equal(37, diagnostic.LineCount);
        Assert.Equal("none", diagnostic.ChassisCandidate.LengthBucket);
        Assert.Equal("33-plus", diagnostic.EngineCandidate.LengthBucket);
        Assert.False(diagnostic.EngineCandidate.AllowedCharacters);
        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Equal("PROTON", result.Fields["make"]);
        Assert.Equal("S70 PREMIUM", result.Fields["model"]);
        Assert.Equal("2025", result.Fields["year"]);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_maps_validated_values_from_label_relative_cells()
    {
        const string flattenedProviderText =
            "No. Pendaftaran\nQAA1234\nNo. Chasis / No. Enjin / SYNTHCHASSIS12345 SYNTHENGINE67890\n" +
            "Buatan Nama Model Tahun Dibuat\nPROTON S70 PREMIUM 2025";
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [], flattenedProviderText, 0.9m, []);
        var layout = new GoogleDocumentAiLayoutLine[]
        {
            new("No. Pendaftaran", 1, .10, .10, .28, .13), new("QAA1234", 1, .32, .10, .42, .13),
            new("No. Chasis", 1, .10, .20, .24, .23), new("SYNTHCHASSIS12345", 1, .27, .20, .48, .23),
            new("No. Enjin", 1, .52, .20, .64, .23), new("SYNTHENGINE67890", 1, .68, .20, .89, .23),
            new("Buatan", 1, .10, .30, .24, .33), new("PROTON", 1, .27, .30, .40, .33),
            new("Nama Model", 1, .10, .40, .24, .43), new("S70 PREMIUM", 1, .27, .40, .45, .43),
            new("Tahun Dibuat", 1, .10, .50, .24, .53), new("2025", 1, .27, .50, .34, .53)
        };

        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction, layout);

        Assert.Equal("QAA1234", result.Fields["plateNumber"]);
        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Equal("PROTON", result.Fields["make"]);
        Assert.Equal("S70 PREMIUM", result.Fields["model"]);
        Assert.Equal("2025", result.Fields["year"]);
        Assert.DoesNotContain(result.Warnings, warning => warning.StartsWith("No chassis number", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(result.Warnings, warning => warning.StartsWith("No engine number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_rejects_invalid_nearby_values()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [], "No. Enjin 1498 cc unrelated", 0.9m, []);
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("No. Enjin", 1, .10, .20, .24, .23),
            new("1498 cc", 1, .27, .20, .35, .23),
            new("UNRELATED", 1, .40, .20, .52, .23)
        ]);

        Assert.Null(result.Fields["engineNumber"]);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_does_not_borrow_engine_value_for_missing_chassis()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [], "No. Chasis / No. Enjin", 0.9m, []);
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("No. Chasis", 1, .10, .20, .22, .23),
            new("No. Enjin", 1, .45, .20, .56, .23),
            new("ENGINE123", 1, .60, .20, .72, .23)
        ]);

        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Equal("ENGINE123", result.Fields["engineNumber"]);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_maps_below_cell_and_short_valid_engine()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [], "Buatan Proton No. Enjin A12B3", 0.9m, []);
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("Buatan", 1, .10, .20, .24, .23),
            new("PROTON", 1, .11, .25, .23, .28),
            new("No. Enjin", 1, .50, .20, .64, .23),
            new("A12B3", 1, .68, .20, .76, .23)
        ]);

        Assert.Equal("PROTON", result.Fields["make"]);
        Assert.Equal("A12B3", result.Fields["engineNumber"]);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_removes_resolved_plate_warning()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [], "No. Pendaftaran", 0.9m, []);
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("No. Pendaftaran", 1, .10, .10, .28, .13),
            new("QAA1234", 1, .32, .10, .42, .13)
        ]);

        Assert.Equal("QAA1234", result.Fields["plateNumber"]);
        Assert.DoesNotContain(result.Warnings, warning => warning.StartsWith("No car plate", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_splits_known_paired_rows_without_cross_mapping()
    {
        const string rawText =
            "No. Chasis / No. Enjin SYNTHCHASSIS12345 SYNTHENGINE67890 " +
            "Buatan / Nama Model HONDA / CIVIC 1.5L V Jenis Badan / Tahun Dibuat MOTOKAR / 2024";
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], rawText, 0.9m, []);
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("No. Chasis / No. Enjin", 1, .10, .20, .40, .23),
            new("SYNTHCHASSIS12345 SYNTHENGINE67890", 1, .11, .25, .39, .28),
            new("Buatan / Nama Model", 1, .10, .35, .40, .38),
            new("HONDA / CIVIC 1.5L V", 1, .11, .40, .39, .43),
            new("Jenis Badan / Tahun Dibuat", 1, .10, .50, .40, .53),
            new("MOTOKAR / 2024", 1, .11, .55, .39, .58)
        ], out var identifierMappingReason);

        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Equal("HONDA", result.Fields["make"]);
        Assert.Equal("CIVIC 1.5L V", result.Fields["model"]);
        Assert.Equal("2024", result.Fields["year"]);
        Assert.Equal("mapped-relative-pair", identifierMappingReason);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_maps_identifiers_interleaved_with_the_combined_label()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [],
            "No. Chasis SYNTHCHASSIS12345 / No. Enjin SYNTHENGINE67890", 0.9m, []);

        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            // Faithful redacted geometry: Document AI returns the two identifiers in
            // the same layout line as the combined labels, with a slash between them.
            new("No. Chasis SYNTHCHASSIS12345 / No. Enjin SYNTHENGINE67890", 1, .10, .20, .90, .23),
            new("1498 cc MOTOKAR", 1, .11, .25, .39, .28),
            new("10/01/2024", 1, .41, .25, .55, .28)
        ]);

        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_rejects_unstructured_tokens_after_the_combined_labels()
    {
        const string combinedRow = "No. Chasis / No. Enjin / No: SYNTHCHASSIS12345 SYNTHENGINE67890 Rujukan";
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [], combinedRow, 0.9m, []);

        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new(combinedRow, 1, .10, .20, .90, .23),
            new("1498 cc MOTOKAR", 1, .11, .25, .39, .28),
            new("10/01/2024", 1, .41, .25, .55, .28)
        ]);

        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_maps_merged_identifier_line_from_aligned_token_cells()
    {
        const string combinedRow = "No. Chasis / No. Enjin / No: SYNTHCHASSIS12345 SYNTHENGINE67890 Rujukan";
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], combinedRow, 0.9m, []);
        var label = new GoogleDocumentAiLayoutLine(combinedRow, 1, .10, .20, .92, .28);
        var tokens = new GoogleDocumentAiLayoutLine[]
        {
            new("No.", 1, .10, .20, .14, .23),
            new("Chasis", 1, .15, .20, .23, .23),
            new("/", 1, .24, .20, .25, .23),
            new("No.", 1, .26, .20, .30, .23),
            new("Enjin", 1, .31, .20, .38, .23),
            new(":", 1, .39, .20, .40, .23),
            new("SYNTHCHASSIS12345", 1, .43, .20, .61, .23),
            new("/", 1, .62, .20, .63, .23),
            new("SYNTHENGINE67890", 1, .65, .20, .80, .23),
            new("No.", 1, .10, .25, .14, .28),
            new("Rujukan", 1, .15, .25, .24, .28),
            new("SYNTHREFERENCE123", 1, .43, .25, .61, .28)
        };

        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction, [label], tokens, out var reason);

        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Equal("mapped-geometry-delimited", reason);
        Assert.Equal("mapped-geometry-delimited", GoogleDocumentAiVocLayoutMapper.DiagnoseGeometryIdentifierPair(label, tokens));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Google_document_ai_fixed_voc_layout_rejects_geometry_without_one_delimited_identifier_pair(
        bool includeDelimiter,
        bool includeExtraCandidate)
    {
        const string combinedRow = "No. Chasis / No. Enjin merged provider line";
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], combinedRow, 0.9m, []);
        var label = new GoogleDocumentAiLayoutLine(combinedRow, 1, .10, .20, .92, .23);
        var tokens = new List<GoogleDocumentAiLayoutLine>
        {
            new("No.", 1, .10, .20, .14, .23),
            new("Chasis", 1, .15, .20, .23, .23),
            new("/", 1, .24, .20, .25, .23),
            new("No.", 1, .26, .20, .30, .23),
            new("Enjin", 1, .31, .20, .38, .23),
            new("SYNTHCHASSIS12345", 1, .43, .20, .61, .23),
            new("SYNTHENGINE67890", 1, .65, .20, .80, .23)
        };
        if (includeDelimiter) tokens.Add(new("/", 1, .62, .20, .63, .23));
        if (includeExtraCandidate) tokens.Add(new("EXTRAREFERENCE123", 1, .82, .20, .91, .23));

        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction, [label], tokens, out var reason);

        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
        Assert.Equal(includeExtraCandidate ? "geometry-candidate-count" : "geometry-delimiter-missing", reason);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_rejects_multiple_full_geometry_headers_in_a_merged_line()
    {
        const string combinedRow = "No. Chasis / No. Enjin merged rows";
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], combinedRow, 0.9m, []);
        var label = new GoogleDocumentAiLayoutLine(combinedRow, 1, .10, .20, .92, .29);
        var tokens = GeometryHeaderTokens(.20, "SYNTHCHASSIS12345", "SYNTHENGINE67890")
            .Concat(GeometryHeaderTokens(.26, "OTHERCHASSIS12345", "OTHERENGINE67890"))
            .ToList();

        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction, [label], tokens, out var reason);

        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
        Assert.Equal("geometry-header-count", reason);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_rejects_a_distant_geometry_header_outside_the_merged_line()
    {
        const string combinedRow = "No. Chasis / No. Enjin merged provider line";
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], combinedRow, 0.9m, []);
        var label = new GoogleDocumentAiLayoutLine(combinedRow, 1, .10, .20, .92, .23);
        var tokens = GeometryHeaderTokens(.60, "OTHERCHASSIS12345", "OTHERENGINE67890");

        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction, [label], tokens, out var reason);

        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
        Assert.Equal("geometry-header-count", reason);
    }

    private static IReadOnlyList<GoogleDocumentAiLayoutLine> GeometryHeaderTokens(
        double top,
        string chassis,
        string engine) =>
    [
        new("No.", 1, .10, top, .14, top + .03),
        new("Chasis", 1, .15, top, .23, top + .03),
        new("/", 1, .24, top, .25, top + .03),
        new("No.", 1, .26, top, .30, top + .03),
        new("Enjin", 1, .31, top, .38, top + .03),
        new(":", 1, .39, top, .40, top + .03),
        new(chassis, 1, .43, top, .61, top + .03),
        new("/", 1, .62, top, .63, top + .03),
        new(engine, 1, .65, top, .80, top + .03)
    ];

    [Fact]
    public void Google_document_ai_fixed_voc_layout_maps_the_jpj_labels_first_delimited_row()
    {
        const string combinedRow = "No. Chasis / No. Enjin : SYNTHCHASSIS12345 / SYNTHENGINE67890";
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], combinedRow, 0.9m, []);

        var result = GoogleDocumentAiVocLayoutMapper.Apply(
            extraction,
            [new(combinedRow, 1, .10, .20, .90, .23)],
            out var identifierMappingReason);
        var diagnostic = GoogleDocumentAiVocDiagnostic.Create(
            new GoogleDocumentAiRecognition(combinedRow, 0.9m, [], [], [new(combinedRow, 1, .10, .20, .90, .23)]),
            result,
            identifierMappingReason);

        Assert.Equal(
            "mapped-labels-first-delimited",
            GoogleDocumentAiVocLayoutMapper.DiagnoseInlineIdentifierPair(combinedRow));
        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Equal("mapped-labels-first-delimited", diagnostic.IdentifierMappingReason);
        Assert.DoesNotContain("SYNTHCHASSIS12345", diagnostic.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("SYNTHENGINE67890", diagnostic.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("No. Chasis 1498CC / No. Enjin 10/01/2024")]
    [InlineData("No. Chasis SYNTHCHASSIS12345 OTHER12345 / No. Enjin SYNTHENGINE67890")]
    [InlineData("CHASREF123456 / ENJINREF67890")]
    [InlineData("DOCREFERENCE12345 No. Chasis / No. Enjin SYNTHENGINE67890")]
    [InlineData("No. Chasis / No. Enjin / SYNTHCHASSIS12345 SYNTHENGINE67890 EXTRA12345")]
    [InlineData("No. Chasis / No. Enjin / No SYNTHCHASSIS12345 SYNTHENGINE67890 Rujukan Extra")]
    [InlineData("No. Chasis / No. Enjin / No SHORT1 SYNTHENGINE67890 Rujukan")]
    [InlineData("No. Chasis / No. Enjin / No SYNTHCHASSIS123456789 SYNTHENGINE67890 Rujukan")]
    [InlineData("No. Chasis / No. Enjin / No ABCDEFGHIJKLMNOPQRSTUVWXYZ1234567890 SYNTHENGINE67890 Rujukan")]
    [InlineData("No. Chasis / No. Enjin / No SYNTHCHASSIS12345 SYNTHENGINE67890 Rujukan X")]
    [InlineData("No. Chasis / No. Enjin / No SYNTHCHASSIS12345 SYNTHENGINE67890 Rujukan ABCDEFGHIJKLMNOPQRSTUVWXYZABCDEFGHIJKLMNOPQRSTUVWXYZ12345678901234567890")]
    [InlineData("No. Chasis / No. Enjin / No SYNTHENGINE67890 10SEPT2024 Rujukan")]
    [InlineData("No. Chasis / No. Enjin / No SYNTHENGINE67890 2024SEPT10 Rujukan")]
    [InlineData("No. Chasis / No. Enjin / No SYNTHENGINE67890 10JANUARY2024 Rujukan")]
    [InlineData("No. Chasis / No. Enjin / No SYNTHENGINE67890 2024SEPTEMBER10 Rujukan")]
    [InlineData("No. Chasis / No. Enjin / No SYNTHENGINE67890 10DISEMBER2024 Rujukan")]
    public void Google_document_ai_fixed_voc_layout_rejects_ambiguous_or_non_identifier_inline_pairs(string label)
    {
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], label, 0.9m, []);

        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction, [new(label, 1, .10, .20, .90, .23)]);

        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_does_not_fall_back_from_an_ambiguous_inline_pair()
    {
        const string label = "No. Chasis SYNTHCHASSIS12345 OTHER12345 / No. Enjin SYNTHENGINE67890";
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], label, 0.9m, []);

        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new(label, 1, .10, .20, .90, .23),
            new("UNRELATEDREF12345 OTHERCODE67890", 1, .11, .25, .39, .28)
        ]);

        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
    }

    [Fact]
    public void Google_document_ai_fixed_voc_layout_preserves_conflicting_prepopulated_values()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [], "", 0.9m, []) with
        {
            Fields = new Dictionary<string, string?>
            {
                ["chassisNumber"] = "TRUSTEDCHASSIS123",
                ["engineNumber"] = null,
                ["make"] = "Trusted Make",
                ["model"] = null,
                ["year"] = "2023"
            }
        };
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("No. Chasis / No. Enjin", 1, .10, .20, .40, .23),
            new("OTHERCHASSIS12345 OTHERENGINE67890", 1, .11, .25, .39, .28),
            new("Buatan / Nama Model", 1, .10, .35, .40, .38),
            new("HONDA / CIVIC 1.5L V", 1, .11, .40, .39, .43),
            new("Jenis Badan / Tahun Dibuat", 1, .10, .50, .40, .53),
            new("MOTOKAR / 2024", 1, .11, .55, .39, .58)
        ], out var identifierMappingReason);

        Assert.Equal("TRUSTEDCHASSIS123", result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
        Assert.Equal("Trusted Make", result.Fields["make"]);
        Assert.Null(result.Fields["model"]);
        Assert.Equal("2023", result.Fields["year"]);
        Assert.Equal("existing-value-conflict", identifierMappingReason);
    }

    [Theory]
    [InlineData("HONDA / CIVIC 1.5L V", "Trusted Model", "HONDA / CIVIC 1.5L V", "Trusted Model")]
    [InlineData("Trusted Make", "HONDA / CIVIC 1.5L V", "Trusted Make", "HONDA / CIVIC 1.5L V")]
    public void Google_document_ai_fixed_voc_layout_preserves_a_trusted_partner_when_only_one_field_is_a_composite_echo(
        string existingMake,
        string existingModel,
        string? expectedMake,
        string? expectedModel)
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [], "", 0.9m, []) with
        {
            Fields = new Dictionary<string, string?>
            {
                ["make"] = existingMake,
                ["model"] = existingModel
            }
        };
        var result = GoogleDocumentAiVocLayoutMapper.Apply(extraction,
        [
            new("Buatan / Nama Model", 1, .10, .35, .40, .38),
            new("HONDA / CIVIC 1.5L V", 1, .11, .40, .39, .43)
        ]);

        Assert.Equal(expectedMake, result.Fields["make"]);
        Assert.Equal(expectedModel, result.Fields["model"]);
    }

    [Fact]
    public void Ocr_parser_does_not_cross_map_ambiguous_provider_identifier_tokens_or_incomplete_punctuated_columns()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "redacted-ambiguous-provider-grid.txt",
                MimeType = "text/plain",
                Content = Encoding.UTF8.GetBytes(
                    "No. Pendaftaran\nQAA1234\n" +
                    "No. Chasis / No. Enjin\n/ SYNTHCHASSIS12345 SYNTHENGINE67890 OTHERREF12345\n" +
                    "UNRELATEDREF12345 OTHERCODE67890\n" +
                    "Buatan :\nNama Model :\nJenis Badan :\nTahun Dibuat :\nTarikh Pendaftaran :\n" +
                    "PROTON\nMOTOKAR\n2025\n10/01/2025")
            },
            []);

        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
        Assert.Null(result.Fields["make"]);
        Assert.Null(result.Fields["model"]);
        Assert.Null(result.Fields["year"]);
    }

    [Fact]
    public void Ocr_parser_does_not_replace_standalone_identifiers_with_unrelated_header_codes()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "redacted-standalone-identifiers.txt",
                MimeType = "text/plain",
                Content = Encoding.UTF8.GetBytes(
                    "DOCREFERENCE12345 CASE2026\n" +
                    "No. Pendaftaran\nQAA1234\n" +
                    "No. Chasis\nSYNTHCHASSIS12345\n" +
                    "No. Enjin\nSYNTHENGINE67890\n" +
                    "Buatan\nPROTON\nNama Model\nS70 PREMIUM")
            },
            []);

        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
    }

    [Fact]
    public void Ocr_parser_maps_google_document_ai_interleaved_identifier_row()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "synthetic-google-interleaved-voc.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    "No. Pendaftaran\nQAA1234\n" +
                    "No. Chasis : SYNTHCHASSIS12345 / No. Enjin : SYNTHENGINE67890\n" +
                    "Buatan / Nama Model : PROTON / S70 PREMIUM\n" +
                    "Jenis Badan / Tahun Dibuat : MOTOKAR / 2025\n" +
                    "Tarikh Pendaftaran : 10/01/2025")
            },
            []);

        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Equal("PROTON", result.Fields["make"]);
        Assert.Equal("S70 PREMIUM", result.Fields["model"]);
        Assert.Equal("2025", result.Fields["year"]);
    }

    [Fact]
    public void Ocr_parser_does_not_shift_incomplete_google_document_ai_column_values()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "synthetic-google-incomplete-column-voc.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    "No. Pendaftaran\nQAA1234\n" +
                    "No. Chasis : SYNTHCHASSIS12345\n" +
                    "No. Enjin : SYNTHENGINE67890\n" +
                    "Buatan\nNama Model\nJenis Badan\nTahun Dibuat\nTarikh Pendaftaran\n" +
                    "PROTON\nMOTOKAR\n2025\n10/01/2025\nSTATUS")
            },
            []);

        Assert.Equal("SYNTHCHASSIS12345", result.Fields["chassisNumber"]);
        Assert.Equal("SYNTHENGINE67890", result.Fields["engineNumber"]);
        Assert.Null(result.Fields["make"]);
        Assert.Null(result.Fields["model"]);
        Assert.Null(result.Fields["year"]);
    }

    [Fact]
    public void Ocr_parser_does_not_cross_map_incomplete_interleaved_identifiers()
    {
        var result = AnalyzeOcrFixture(
            new DocumentBlob
            {
                Category = FileCategory.Voc,
                FileName = "synthetic-google-incomplete-interleaved-voc.txt",
                MimeType = "text/plain",
                Content = System.Text.Encoding.UTF8.GetBytes(
                    "No. Pendaftaran\nQAA1234\n" +
                    "No. Chasis : / No. Enjin : SYNTHENGINE67890\n" +
                    "Buatan / Nama Model : PROTON / S70 PREMIUM\n" +
                    "Jenis Badan / Tahun Dibuat : MOTOKAR / 2025")
            },
            []);

        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
    }

    [Fact]
    public void Google_document_ai_voc_diagnostic_reports_only_shape_and_field_presence()
    {
        const string syntheticChassis = "SYNTHCHASSIS12345";
        const string syntheticEngine = "SYNTHENGINE67890";
        var rawText =
            "Nombor Pendaftaran\nQAA1234\n" +
            $"Nombor Casis\n{syntheticChassis}\n" +
            $"Nombor Enjin\n{syntheticEngine}\n" +
            "Buatan\nPROTON\nNama Model\nS70 PREMIUM\nJenis Badan\nMOTOKAR\nTahun Dibuat\n2025";
        var recognition = new GoogleDocumentAiRecognition(
            rawText,
            0.9m,
            [new GoogleDocumentAiEntity("generic_type", "PRIVATE PROVIDER VALUE", 0.8m)],
            []);
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc },
            [],
            rawText,
            recognition.Confidence,
            recognition.Warnings);

        var diagnostic = GoogleDocumentAiVocDiagnostic.Create(recognition, extraction);

        Assert.Equal("next-line-content", diagnostic.RegistrationLayout);
        Assert.Equal("next-line-content", diagnostic.ChassisLayout);
        Assert.Equal("next-line-content", diagnostic.EngineLayout);
        Assert.Equal("next-line-content", diagnostic.MakeLayout);
        Assert.Equal("next-line-content", diagnostic.ModelLayout);
        Assert.Equal("10-17", diagnostic.ChassisCandidate.LengthBucket);
        Assert.True(diagnostic.ChassisCandidate.AllowedCharacters);
        Assert.True(diagnostic.ChassisCandidate.HasLetter);
        Assert.True(diagnostic.ChassisCandidate.HasDigit);
        Assert.Equal("10-17", diagnostic.EngineCandidate.LengthBucket);
        Assert.True(diagnostic.EngineCandidate.AllowedCharacters);
        Assert.True(diagnostic.EngineCandidate.HasLetter);
        Assert.True(diagnostic.EngineCandidate.HasDigit);
        Assert.Equal("next-line-content", diagnostic.YearLayout);
        Assert.True(diagnostic.PlateMapped);
        Assert.True(diagnostic.ChassisMapped);
        Assert.True(diagnostic.EngineMapped);
        Assert.True(diagnostic.MakeMapped);
        Assert.True(diagnostic.ModelMapped);
        Assert.True(diagnostic.YearMapped);
        Assert.Equal("10-17", diagnostic.ChassisCandidate.LengthBucket);
        Assert.True(diagnostic.ChassisCandidate.AllowedCharacters);
        Assert.True(diagnostic.ChassisCandidate.HasLetter);
        Assert.True(diagnostic.ChassisCandidate.HasDigit);
        Assert.Equal("10-17", diagnostic.EngineCandidate.LengthBucket);
        Assert.True(diagnostic.EngineCandidate.AllowedCharacters);
        Assert.Equal(1, diagnostic.VehicleColumn.LabelBlockCount);
        Assert.Equal(1, diagnostic.VehicleColumn.ValueBlockCount);
        var renderedDiagnostic = diagnostic.ToString();
        Assert.DoesNotContain(syntheticChassis, renderedDiagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain(syntheticEngine, renderedDiagnostic, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE PROVIDER VALUE", renderedDiagnostic, StringComparison.Ordinal);
    }

    [Fact]
    public void Google_document_ai_voc_rejection_diagnostic_is_bounded_and_contains_no_candidate_value()
    {
        const string privateCandidate = "PRIVATE-CHASSIS-VALUE-WITH-UNSUPPORTED-PUNCTUATION!123456789";
        var rawText =
            $"No. Chasis : {privateCandidate}\n" +
            "No. Enjin : !!!!\n" +
            "Keupayaan Enjin\nBuatan\nNama Model\nJenis Badan\nTahun Dibuat\nTarikh Pendaftaran\n" +
            "1498 cc\nPROTON\nS70 PREMIUM\nMOTOKAR\nYEAR UNKNOWN\nDATE UNKNOWN";
        var recognition = new GoogleDocumentAiRecognition(rawText, 0.9m, [], []);
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc },
            [],
            rawText,
            recognition.Confidence,
            recognition.Warnings);

        var diagnostic = GoogleDocumentAiVocDiagnostic.Create(recognition, extraction);

        Assert.Equal("33-plus", diagnostic.ChassisCandidate.LengthBucket);
        Assert.False(diagnostic.ChassisCandidate.AllowedCharacters);
        Assert.True(diagnostic.ChassisCandidate.HasLetter);
        Assert.True(diagnostic.ChassisCandidate.HasDigit);
        Assert.Equal("1-4", diagnostic.EngineCandidate.LengthBucket);
        Assert.False(diagnostic.EngineCandidate.AllowedCharacters);
        Assert.False(diagnostic.EngineCandidate.HasLetter);
        Assert.False(diagnostic.EngineCandidate.HasDigit);
        Assert.Equal(6, diagnostic.VehicleColumn.LabelBlockCount);
        Assert.Equal(6, diagnostic.VehicleColumn.ValueBlockCount);
        Assert.False(diagnostic.VehicleColumn.YearPositionValid);
        Assert.False(diagnostic.VehicleColumn.RegistrationDatePositionValid);
        var rendered = diagnostic.ToString();
        Assert.DoesNotContain(privateCandidate, rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("PROTON", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("S70 PREMIUM", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("YEAR UNKNOWN", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("DATE UNKNOWN", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Google_document_ai_voc_rejection_diagnostic_caps_block_counts()
    {
        var labels = string.Join('\n', Enumerable.Repeat("Buatan", 25));
        var values = string.Join('\n', Enumerable.Repeat("PRIVATE VALUE", 25));
        var rawText = $"{labels}\n{values}";
        var recognition = new GoogleDocumentAiRecognition(rawText, 0.9m, [], []);
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], rawText, recognition.Confidence, []);

        var diagnostic = GoogleDocumentAiVocDiagnostic.Create(recognition, extraction);

        Assert.Equal(20, diagnostic.VehicleColumn.LabelBlockCount);
        Assert.Equal(20, diagnostic.VehicleColumn.ValueBlockCount);
        Assert.DoesNotContain("PRIVATE VALUE", diagnostic.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Google_document_ai_voc_diagnostic_reports_identifier_geometry_shape_without_values()
    {
        const string privateChassis = "PRIVATECHASSIS12345";
        const string privateEngine = "PRIVATEENGINE67890";
        var recognition = new GoogleDocumentAiRecognition(
            "No. Chasis / No. Enjin",
            0.9m,
            [],
            [],
            [
                new("No. Chasis / No. Enjin", 1, .10, .20, .42, .23),
                new(privateChassis, 1, .44, .20, .64, .23),
                new(privateEngine, 1, .66, .20, .84, .23),
                new("UNRELATED99", 1, .11, .30, .24, .33)
            ],
            [
                new("No.", 1, .10, .20, .14, .23),
                new("Chasis", 1, .15, .20, .23, .23),
                new("/", 1, .24, .20, .25, .23),
                new("No.", 1, .26, .20, .30, .23),
                new("Enjin", 1, .31, .20, .38, .23),
                new(privateChassis, 1, .44, .20, .64, .23),
                new(privateEngine, 1, .66, .20, .84, .23),
                new("UNRELATED99", 1, .11, .30, .24, .33)
            ]);
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc }, [], recognition.RawText, recognition.Confidence, []);

        var diagnostic = GoogleDocumentAiVocDiagnostic.Create(recognition, extraction);

        Assert.Equal(0, diagnostic.IdentifierLayout.LabelTokenCount);
        Assert.Equal("slash", diagnostic.IdentifierLayout.LabelDelimiter);
        Assert.Equal(2, diagnostic.IdentifierLayout.SameBandCount);
        Assert.Equal("18-32,18-32", diagnostic.IdentifierLayout.SameBandTokenBuckets);
        Assert.Equal(1, diagnostic.IdentifierLayout.BelowBandCount);
        Assert.Equal("10-17", diagnostic.IdentifierLayout.BelowBandTokenBuckets);
        Assert.Equal(2, diagnostic.IdentifierLayout.WordSameBandCount);
        Assert.Equal("18-32,18-32", diagnostic.IdentifierLayout.WordSameBandBuckets);
        Assert.Equal(1, diagnostic.IdentifierLayout.WordBelowBandCount);
        Assert.Equal("10-17", diagnostic.IdentifierLayout.WordBelowBandBuckets);
        Assert.DoesNotContain(privateChassis, diagnostic.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(privateEngine, diagnostic.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("UNRELATED99", diagnostic.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Google_document_ai_voc_success_log_contains_only_bounded_diagnostic_metadata()
    {
        const string privateCandidate = "PRIVATECHASSIS12345";
        const string privateMake = "PRIVATE MAKE";
        var providerText = $"No. Pendaftaran\nQAA1234\nNo. Chasis : {privateCandidate}!\nNo. Enjin : !!!!\nBuatan\nNama Model\nJenis Badan\nTahun Dibuat\nTarikh Pendaftaran\n{privateMake}\nPRIVATE MODEL\nMOTOKAR\nUNKNOWN YEAR\nUNKNOWN DATE";
        var responseBody = JsonSerializer.Serialize(new
        {
            document = new
            {
                text = providerText,
                entities = Array.Empty<object>(),
                pages = Array.Empty<object>()
            }
        });
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
        }));
        var client = new GoogleDocumentAiClient(
            new HttpClient(handler),
            new FixedGoogleAccessTokenProvider("test-access-token"),
            Options.Create(new GoogleDocumentAiOptions { ProjectId = "ysheng-ocr", DefaultProcessorId = "general-processor" }));
        var logger = new CapturingLogger<GoogleDocumentAiExtractor>();
        var extractor = new GoogleDocumentAiExtractor(client, logger);

        await extractor.AnalyzeAsync(new DocumentBlob { Category = FileCategory.Voc, FileName = "private-voc.pdf", MimeType = "application/pdf", Content = [1] }, []);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("ChassisLengthBucket=18-32", entry.Message, StringComparison.Ordinal);
        Assert.Contains("ChassisAllowedCharacters=False", entry.Message, StringComparison.Ordinal);
        Assert.Contains("VehicleLabelBlockCount=5", entry.Message, StringComparison.Ordinal);
        Assert.Contains("IdentifierLabelTokenCount=0", entry.Message, StringComparison.Ordinal);
        Assert.Contains("IdentifierMappingReason=no-layout-lines", entry.Message, StringComparison.Ordinal);
        Assert.Contains("IdentifierSameBandTokenBuckets=none", entry.Message, StringComparison.Ordinal);
        Assert.Contains("IdentifierWordSameBandBuckets=none", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(privateCandidate, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(privateMake, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE MODEL", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("private-voc.pdf", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("test-access-token", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Google_document_ai_client_preserves_page_line_geometry_for_fixed_voc_mapping()
    {
        const string providerText = "BUATAN\nPROTON\n";
        static object Layout(string start, string end, double left, double right) => new
        {
            textAnchor = new { textSegments = new[] { new { startIndex = start, endIndex = end } } },
            boundingPoly = new { normalizedVertices = new[] { new { x = left, y = .2 }, new { x = right, y = .2 }, new { x = right, y = .23 }, new { x = left, y = .23 } } }
        };
        var responseBody = JsonSerializer.Serialize(new
        {
            document = new
            {
                text = providerText,
                entities = Array.Empty<object>(),
                pages = new[] { new
                {
                    lines = new[] { new { layout = Layout("0", "7", .1, .2) }, new { layout = Layout("7", "14", .3, .4) } },
                    tokens = new[] { new { layout = Layout("0", "7", .1, .2) }, new { layout = Layout("7", "14", .3, .4) } },
                    tables = new[] { new
                    {
                        headerRows = Array.Empty<object>(),
                        bodyRows = new[] { new { cells = new[] { new { layout = Layout("0", "7", .1, .2) }, new { layout = Layout("7", "14", .3, .4) } } } }
                    } }
                } }
            }
        });
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
        }));
        var client = new GoogleDocumentAiClient(
            new HttpClient(handler),
            new FixedGoogleAccessTokenProvider("test-access-token"),
            Options.Create(new GoogleDocumentAiOptions { ProjectId = "ysheng-ocr", DefaultProcessorId = "general-processor" }));

        var recognition = await client.RecognizeAsync(new DocumentBlob { Category = FileCategory.Voc, MimeType = "application/pdf", Content = [1] });

        Assert.Collection(recognition.LayoutLines!,
            label =>
            {
                Assert.Equal("BUATAN", label.Text);
                Assert.Equal(1, label.Page);
                Assert.Equal(.1, label.Left);
                Assert.Equal(.2, label.Right);
            },
            value => Assert.Equal("PROTON", value.Text));
        Assert.Collection(recognition.LayoutTokens!,
            token => Assert.Equal("BUATAN", token.Text),
            token => Assert.Equal("PROTON", token.Text));
        var extraction = OcrExtractionParser.Analyze(new DocumentBlob { Category = FileCategory.Voc }, [], providerText, recognition.Confidence, []);
        var mapped = GoogleDocumentAiVocLayoutMapper.Apply(extraction, recognition.LayoutLines!);
        Assert.Equal("PROTON", mapped.Fields["make"]);
    }

    [Fact]
    public async Task Google_document_ai_client_caps_examined_layout_tokens_even_when_tokens_are_rejected()
    {
        const string providerText = "SAFE";
        static object ValidLayout() => new
        {
            textAnchor = new { textSegments = new[] { new { startIndex = "0", endIndex = "4" } } },
            boundingPoly = new { normalizedVertices = new[] { new { x = .1, y = .2 }, new { x = .2, y = .2 }, new { x = .2, y = .23 }, new { x = .1, y = .23 } } }
        };
        var rejected = Enumerable.Range(0, 2_000).Select(_ => new { layout = new { } }).Cast<object>().ToList();
        rejected.Add(new { layout = ValidLayout() });
        var responseBody = JsonSerializer.Serialize(new
        {
            document = new
            {
                text = providerText,
                entities = Array.Empty<object>(),
                pages = new[] { new { lines = Array.Empty<object>(), tables = Array.Empty<object>(), tokens = rejected } }
            }
        });
        var client = new GoogleDocumentAiClient(
            new HttpClient(new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            }))),
            new FixedGoogleAccessTokenProvider("test-access-token"),
            Options.Create(new GoogleDocumentAiOptions { ProjectId = "ysheng-ocr", DefaultProcessorId = "general-processor" }));

        var recognition = await client.RecognizeAsync(new DocumentBlob { Category = FileCategory.Voc, MimeType = "application/pdf", Content = [1] });

        Assert.Empty(recognition.LayoutTokens!);
    }

    [Fact]
    public void Google_document_ai_voc_diagnostic_does_not_treat_combined_headers_as_values()
    {
        var rawText =
            "No. Pendaftaran\nQAA1234\n" +
            "No. Chasis / No. Enjin\nSYNTHCHASSIS12345 / SYNTHENGINE67890\n" +
            "Buatan / Nama Model\nPROTON / S70 PREMIUM\n" +
            "Jenis Badan / Tahun Dibuat\nMOTOKAR / 2025";
        var recognition = new GoogleDocumentAiRecognition(rawText, 0.9m, [], []);
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.Voc },
            [],
            rawText,
            recognition.Confidence,
            recognition.Warnings);

        var diagnostic = GoogleDocumentAiVocDiagnostic.Create(recognition, extraction);

        Assert.Equal("next-line-content", diagnostic.ChassisLayout);
        Assert.Equal("next-line-content", diagnostic.EngineLayout);
        Assert.Equal("next-line-content", diagnostic.MakeLayout);
        Assert.Equal("next-line-content", diagnostic.ModelLayout);
    }

    [Fact]
    public void Ocr_parser_keeps_unreadable_jpj_voc_values_for_manual_review()
    {
        var document = new DocumentBlob
        {
            Category = FileCategory.Voc,
            FileName = "jpj-voc-unreadable.txt",
            MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes(
                "SFE 1001\n" +
                "NO. PENDAFTARAN\n" +
                "NO. CHASSIS / NO. ENJIN\n" +
                "CHASSIS UNREADABLE / ENGINE UNREADABLE\n" +
                "CHASSIS FALLBACKCHASSIS\n" +
                "ENGINE FALLBACKENGINE\n" +
                "BUATAN / NAMA MODEL\n" +
                "MAKE UNREADABLE / MODEL UNREADABLE\n" +
                "MAKE FALLBACKMAKE\n" +
                "MODEL FALLBACKMODEL\n" +
                "JENIS BADAN / TAHUN DIBUAT\n" +
                "TARIKH PENDAFTARAN 10/05/2025")
        };

        var result = AnalyzeOcrFixture(document, []);

        Assert.Equal("SFE1001", result.Fields["plateNumber"]);
        Assert.Null(result.Fields["chassisNumber"]);
        Assert.Null(result.Fields["engineNumber"]);
        Assert.Null(result.Fields["make"]);
        Assert.Null(result.Fields["model"]);
        Assert.Null(result.Fields["year"]);
        Assert.Contains(result.Warnings, warning => warning.Contains("No chassis number", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Warnings, warning => warning.Contains("No engine number", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Repair_ocr_preserves_the_printed_plate_when_the_registered_plate_is_only_a_prefix()
    {
        var shorter = VehicleSeed.Available(publicVisible: false) with { PlateNumber = "ABC123" };
        var document = new DocumentBlob {
            Category = FileCategory.RepairInvoice, FileName = "repair.txt", MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes("Workshop\nPlate: ABC1234\nTotal RM 80.00")
        };
        var result = AnalyzeOcrFixture(document, [shorter]);
        Assert.Equal("ABC1234", result.Fields["plateNumberOnInvoice"]);
    }

    [Fact]
    public void Ocr_parser_extracts_repair_invoice_supplier_and_plate()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false) with { PlateNumber = "ABC1234" };
        var document = new DocumentBlob
        {
            VehicleId = vehicle.Id,
            Category = FileCategory.RepairInvoice,
            FileName = "repair.txt",
            MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes("Brilliant Spray\nSupplier invoice SUP-7788 plate ABC1234 total RM 880\nRepair part: Bumper\nDescription: Paint bumper and polish\n1. Replace bumper qty 1 RM 180\n2. Paint bumper qty 1 RM 200\nTotal 380")
        };

        var result = AnalyzeOcrFixture(document, [vehicle]);

        Assert.Equal("Brilliant Spray", result.Fields["supplierName"]);
        Assert.Equal("SUP-7788", result.Fields["invoiceNumber"]);
        Assert.Equal("ABC1234", result.Fields["plateNumberOnInvoice"]);
        Assert.Equal("380", result.Fields["amount"]);
        Assert.DoesNotContain("repairPart", result.Fields.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("whatToDo", result.Fields.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["Replace bumper", "Paint bumper"], result.LineItems?.Select(item => item.Description));
        Assert.Equal(["1", "1"], result.LineItems?.Select(item => item.Quantity));
        Assert.Equal(["180", "200"], result.LineItems?.Select(item => item.Amount));
    }

    [Fact]
    public void Ocr_parser_keeps_each_structured_repair_receipt_row_together()
    {
        var document = new DocumentBlob
        {
            Category = FileCategory.RepairInvoice,
            FileName = "repair.txt",
            MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes("LK TINT & CAR ACCESORIES\n50 HD 2PLY FRONT SCREEN 1 SQF 130.00 130.00\nCARWALES SOFTWIPER14 1 PC 7.50 7.50\nTotal 137.50")
        };

        var result = AnalyzeOcrFixture(document, []);
        var items = result.LineItems?.ToList();

        Assert.Equal("137.50", result.Fields["amount"]);
        Assert.NotNull(items);
        Assert.Collection(items,
            item =>
            {
                Assert.Equal("50 HD 2PLY FRONT SCREEN", item.Description);
                Assert.Equal("1", item.Quantity);
                Assert.Equal("SQF", item.Unit);
                Assert.Equal("130.00", item.UnitPrice);
                Assert.Equal("130.00", item.Amount);
            },
            item =>
            {
                Assert.Equal("CARWALES SOFTWIPER14", item.Description);
                Assert.Equal("1", item.Quantity);
                Assert.Equal("PC", item.Unit);
                Assert.Equal("7.50", item.UnitPrice);
                Assert.Equal("7.50", item.Amount);
            });
    }

    [Fact]
    public void Google_document_ai_keeps_repair_line_items_out_of_repair_master_fields()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.RepairInvoice },
            [],
            "Repair invoice",
            0.9m,
            []);

        var result = GoogleDocumentAiEntityMapper.Apply(extraction, [
            new GoogleDocumentAiEntity("line_item/description", "Replace driver seat foam", 0.91m),
            new GoogleDocumentAiEntity("line_item/description", "Repair driver backrest", 0.87m)
        ]);

        Assert.DoesNotContain("repairPart", result.Fields.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("whatToDo", result.Fields.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["Replace driver seat foam", "Repair driver backrest"], result.LineItems?.Select(item => item.Description));
    }

    [Fact]
    public void Google_document_ai_parses_a_unitless_repair_line_item()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.RepairInvoice },
            [],
            "Repair invoice",
            0.9m,
            []);

        var result = GoogleDocumentAiEntityMapper.Apply(extraction, [
            new GoogleDocumentAiEntity("line_item", "DASHCAM FRONT & REAR (OWNER GOODS) 1 60.00 60.00", 0.91m)
        ]);

        var item = Assert.Single(result.LineItems!);
        Assert.Equal("DASHCAM FRONT & REAR (OWNER GOODS)", item.Description);
        Assert.Equal("1", item.Quantity);
        Assert.Null(item.Unit);
        Assert.Equal("60.00", item.UnitPrice);
        Assert.Equal("60.00", item.Amount);
    }

    [Fact]
    public void Google_document_ai_maps_supplier_contact_details_for_review()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.RepairInvoice },
            [],
            "Repair invoice",
            0.9m,
            []);

        var result = GoogleDocumentAiEntityMapper.Apply(extraction, [
            new GoogleDocumentAiEntity("supplier_name", "LK Tint & Car Accessories", 0.91m),
            new GoogleDocumentAiEntity("supplier_address", "12 Jalan Example, Johor", 0.88m),
            new GoogleDocumentAiEntity("supplier_phone", "012-3456789", 0.87m),
            new GoogleDocumentAiEntity("supplier_registration", "202601012345", 0.86m),
            new GoogleDocumentAiEntity("supplier_tax_id", "C1234567890", 0.86m)
        ]);

        Assert.Equal("LK Tint & Car Accessories", result.Fields["supplierName"]);
        Assert.Equal("12 Jalan Example, Johor", result.Fields["supplierAddress"]);
        Assert.Equal("012-3456789", result.Fields["supplierPhone"]);
        Assert.Equal("202601012345", result.Fields["supplierRegistrationNumber"]);
        Assert.Equal("C1234567890", result.Fields["supplierTinNumber"]);
    }

    [Fact]
    public void Loan_document_ocr_maps_labelled_lou_fields_without_using_invoice_total()
    {
        var extraction = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.LoanDocument },
            [],
            "Bank name: Maybank\nApproved Amount: RM 80,000.00\nInterest Rate: 3.20% p.a.\nTenure: 84 months\nTerms and Conditions:\nSubject to bank approval and insurance requirements.",
            0.9m,
            []);

        Assert.Equal("80000.00", extraction.Fields["amount"]);
        var result = GoogleDocumentAiEntityMapper.Apply(extraction, [
            new GoogleDocumentAiEntity("total_amount", "5656565", 0.99m)
        ]);

        Assert.Equal(FileCategory.LoanDocument, extraction.DocumentCategory);
        Assert.Equal("Maybank", result.Fields["loanBank"]);
        Assert.Equal("80000.00", result.Fields["loanAmount"]);
        Assert.Equal("80000.00", result.Fields["amount"]);
        Assert.Equal("3.20", result.Fields["interestRate"]);
        Assert.Equal("84", result.Fields["loanTenureMonths"]);
        Assert.Equal("Subject to bank approval and insurance requirements.", result.Fields["loanTerms"]);
        Assert.Null(result.Fields["nettPrice"]);
        Assert.Null(result.Fields["salesPrice"]);
    }

    [Fact]
    public void Loan_document_ocr_leaves_conflicting_labelled_amount_blank()
    {
        var result = OcrExtractionParser.Analyze(
            new DocumentBlob { Category = FileCategory.LoanDocument },
            [],
            "Bank:\nApproved Amount: RM 80,000\nLoan Amount: RM 81,000\nInterest Rate: 3.20%\nTenure: 84 months\nTerms: Confirmed subject to bank terms.",
            0.9m,
            []);

        Assert.Null(result.Fields["loanBank"]);
        Assert.Null(result.Fields["loanAmount"]);
        Assert.Null(result.Fields["amount"]);
        Assert.Contains(result.Warnings, warning => warning.Contains("loanAmount", StringComparison.Ordinal));
    }

    [Fact]
    public void Ocr_parser_extracts_finance_receipt_fields()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false);
        var document = new DocumentBlob
        {
            VehicleId = vehicle.Id,
            Category = FileCategory.PaymentReceipt,
            FileName = "receipt.txt",
            MimeType = "text/plain",
            Content = System.Text.Encoding.UTF8.GetBytes("Receipt RCPT-9001 Maybank amount RM 58000 date 2026-06-08")
        };

        var result = AnalyzeOcrFixture(document, [vehicle]);

        Assert.Equal("RCPT-9001", result.Fields["receiptNumber"]);
        Assert.Equal("Maybank", result.Fields["bankName"]);
        Assert.Equal("58000", result.Fields["nettPrice"]);
        Assert.Equal("2026-06-08", result.Fields["documentDate"]);
    }

    [Fact]
    public async Task Baidu_unlimited_ocr_extractor_sends_image_to_openai_compatible_endpoint()
    {
        string? requestBody = null;
        Uri? requestUri = null;
        var handler = new StubHttpMessageHandler(async request =>
        {
            requestUri = request.RequestUri;
            requestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    data: {"choices":[{"delta":{"content":"Purchase invoice PI-1001 plate VPK1234 "}}]}

                    data: {"choices":[{"delta":{"content":"amount RM 52000.00"}}]}

                    data: [DONE]

                    """,
                    Encoding.UTF8,
                    "text/event-stream")
            };
        });
        var client = new BaiduUnlimitedOcrClient(
            new HttpClient(handler),
            Options.Create(new BaiduUnlimitedOcrOptions { Endpoint = "http://ocr.local:10000", RequestTimeoutSeconds = 30 }));
        var extractor = new BaiduUnlimitedOcrExtractor(client);
        var vehicle = VehicleSeed.Available(publicVisible: false) with { PlateNumber = "VPK1234" };
        var document = new DocumentBlob
        {
            VehicleId = vehicle.Id,
            Category = FileCategory.PurchaseInvoice,
            FileName = "purchase.png",
            MimeType = "image/png",
            Content = [1, 2, 3]
        };

        var result = await extractor.AnalyzeAsync(document, [vehicle]);

        Assert.Equal("http://ocr.local:10000/v1/chat/completions", requestUri?.ToString());
        Assert.Contains(@"""model"":""Unlimited-OCR""", requestBody);
        Assert.Contains(@"""image_mode"":""gundam""", requestBody);
        Assert.Contains("data:image/png;base64,AQID", requestBody);
        Assert.Equal("PI-1001", result.Fields["invoiceNumber"]);
        Assert.Equal("VPK1234", result.Fields["plateNumber"]);
        Assert.Equal("52000.00", result.Fields["amount"]);
        Assert.Contains(result.Warnings, warning => warning.Contains("Baidu Unlimited-OCR", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Google_document_ai_extractor_uses_specialized_invoice_processor_and_mapped_entities()
    {
        string? requestBody = null;
        string? authorization = null;
        Uri? requestUri = null;
        var handler = new StubHttpMessageHandler(async request =>
        {
            requestUri = request.RequestUri;
            authorization = request.Headers.Authorization?.ToString();
            requestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "document": {
                        "text": "Purchase invoice OCR-FALLBACK plate VPK1234 amount RM 1.00",
                        "entities": [
                          { "type": "invoice_id", "mentionText": "PI-1001", "confidence": 0.98 },
                          { "type": "supplier_name", "mentionText": "YS Parts", "confidence": 0.91 },
                          {
                            "type": "total_amount",
                            "mentionText": "RM 52,000.00",
                            "confidence": 0.96,
                            "normalizedValue": { "moneyValue": { "currencyCode": "MYR", "units": "52000", "nanos": 0 } }
                          }
                        ],
                        "pages": [{ "tokens": [{ "layout": { "confidence": 0.94 } }] }]
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            };
        });
        var client = new GoogleDocumentAiClient(
            new HttpClient(handler),
            new FixedGoogleAccessTokenProvider("test-access-token"),
            Options.Create(new GoogleDocumentAiOptions
            {
                ProjectId = "ysheng-ocr",
                Location = "asia-southeast1",
                DefaultProcessorId = "general-processor",
                InvoiceProcessorId = "invoice-processor",
                RequestTimeoutSeconds = 30
            }));
        var extractor = new GoogleDocumentAiExtractor(client, NullLogger<GoogleDocumentAiExtractor>.Instance);
        var vehicle = VehicleSeed.Available(publicVisible: false) with { PlateNumber = "VPK1234" };
        var document = new DocumentBlob
        {
            VehicleId = vehicle.Id,
            Category = FileCategory.PurchaseInvoice,
            FileName = "purchase.png",
            MimeType = "image/png",
            Content = [1, 2, 3]
        };

        var result = await extractor.AnalyzeAsync(document, [vehicle]);

        Assert.Equal(
            "https://asia-southeast1-documentai.googleapis.com/v1/projects/ysheng-ocr/locations/asia-southeast1/processors/invoice-processor:process",
            requestUri?.ToString());
        Assert.Equal("Bearer test-access-token", authorization);
        Assert.Contains("\"content\":\"AQID\"", requestBody);
        Assert.Contains("\"mimeType\":\"image/png\"", requestBody);
        Assert.DoesNotContain("test-access-token", requestBody);
        Assert.Equal("PI-1001", result.Fields["invoiceNumber"]);
        Assert.Equal("YS Parts", result.Fields["supplierName"]);
        Assert.Equal("52000", result.Fields["amount"]);
        Assert.Equal(0.98m, result.FieldConfidence["invoiceNumber"]);
        Assert.DoesNotContain(result.Warnings, warning => warning.Contains("default OCR processor", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Google_document_ai_voc_provider_failure_logs_only_safe_status_and_rethrows()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        var client = new GoogleDocumentAiClient(
            new HttpClient(handler),
            new FixedGoogleAccessTokenProvider("test-access-token"),
            Options.Create(new GoogleDocumentAiOptions { ProjectId = "ysheng-ocr", DefaultProcessorId = "general-processor" }));
        var logger = new CapturingLogger<GoogleDocumentAiExtractor>();
        var extractor = new GoogleDocumentAiExtractor(client, logger);
        var document = new DocumentBlob
        {
            Category = FileCategory.Voc,
            FileName = "private-voc.pdf",
            MimeType = "application/pdf",
            Content = [1, 2, 3]
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => extractor.AnalyzeAsync(document, []));

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("ProviderSucceeded=False", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(document.FileName, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("test-access-token", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Google_document_ai_voc_caller_cancellation_is_not_logged_as_provider_failure()
    {
        var handler = new StubHttpMessageHandler((_, cancellationToken) =>
            Task.FromCanceled<HttpResponseMessage>(cancellationToken));
        var client = new GoogleDocumentAiClient(
            new HttpClient(handler),
            new FixedGoogleAccessTokenProvider("test-access-token"),
            Options.Create(new GoogleDocumentAiOptions { ProjectId = "ysheng-ocr", DefaultProcessorId = "general-processor" }));
        var logger = new CapturingLogger<GoogleDocumentAiExtractor>();
        var extractor = new GoogleDocumentAiExtractor(client, logger);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => extractor.AnalyzeAsync(
            new DocumentBlob { Category = FileCategory.Voc, MimeType = "application/pdf", Content = [1] },
            [],
            cancellation.Token));

        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task Google_document_ai_uses_default_processor_with_warning_when_expense_processor_is_missing()
    {
        Uri? requestUri = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            requestUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"document":{"text":"Receipt RCPT-1001 amount RM 50.00","pages":[]}}""",
                    Encoding.UTF8,
                    "application/json")
            });
        });
        var client = new GoogleDocumentAiClient(
            new HttpClient(handler),
            new FixedGoogleAccessTokenProvider("test-access-token"),
            Options.Create(new GoogleDocumentAiOptions
            {
                ProjectId = "ysheng-ocr",
                DefaultProcessorId = "general-processor"
            }));
        var document = new DocumentBlob
        {
            Category = FileCategory.PaymentReceipt,
            FileName = "receipt.jpg",
            MimeType = "image/jpeg",
            Content = [4, 5, 6]
        };

        var recognition = await client.RecognizeAsync(document);

        Assert.Contains("/processors/general-processor:process", requestUri?.AbsolutePath);
        Assert.Contains(recognition.Warnings, warning => warning.Contains("specialized expense processor", StringComparison.Ordinal));
        Assert.Contains(recognition.Warnings, warning => warning.Contains("did not return confidence", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Google_document_ai_serializes_an_intake_voc_pdf_as_a_raw_document()
    {
        string? requestBody = null;
        var handler = new StubHttpMessageHandler(async request =>
        {
            requestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"document":{"text":"Vehicle ownership certificate","pages":[]}}""",
                    Encoding.UTF8,
                    "application/json")
            };
        });
        var client = new GoogleDocumentAiClient(
            new HttpClient(handler),
            new FixedGoogleAccessTokenProvider("test-access-token"),
            Options.Create(new GoogleDocumentAiOptions
            {
                ProjectId = "ysheng-ocr",
                Location = "asia-southeast1",
                DefaultProcessorId = "general-processor"
            }));
        var pdf = BuildPdfWithPageCount(1);
        var document = new DocumentBlob
        {
            Category = FileCategory.Voc,
            FileName = "voc.pdf",
            MimeType = "application/pdf",
            Content = pdf
        };

        var recognition = await client.RecognizeAsync(document);

        using var requestJson = JsonDocument.Parse(requestBody!);
        var rawDocument = requestJson.RootElement.GetProperty("rawDocument");
        Assert.Equal("application/pdf", rawDocument.GetProperty("mimeType").GetString());
        Assert.Equal(Convert.ToBase64String(pdf), rawDocument.GetProperty("content").GetString());
        Assert.Equal("Vehicle ownership certificate", recognition.RawText);
    }

    [Fact]
    public async Task Google_document_ai_rejects_missing_configuration_before_sending_document()
    {
        var handler = new StubHttpMessageHandler(_ => throw new InvalidOperationException("HTTP request should not be sent."));
        var client = new GoogleDocumentAiClient(
            new HttpClient(handler),
            new FixedGoogleAccessTokenProvider("test-access-token"),
            Options.Create(new GoogleDocumentAiOptions()));
        var document = new DocumentBlob
        {
            Category = FileCategory.Voc,
            FileName = "voc.png",
            MimeType = "image/png",
            Content = [1]
        };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.RecognizeAsync(document));

        Assert.Equal("Google Document AI project ID is not configured.", error.Message);
    }

    [Fact]
    public void Reminder_worker_retries_when_database_schema_is_not_ready()
    {
        Assert.True(ReminderWorkerPolicy.IsMissingSchemaErrorCode("42P01"));
        Assert.False(ReminderWorkerPolicy.IsMissingSchemaErrorCode("23505"));
    }

    [Fact]
    public void Payment_bank_follow_up_is_due_on_or_before_follow_up_date()
    {
        var payment = new PaymentRecord
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            NettPrice = 58000m,
            Status = PaymentStatus.Disbursed,
            BankName = "Maybank",
            BankFollowUpDate = new DateOnly(2026, 6, 1)
        };

        Assert.True(ReminderRules.IsPaymentBankFollowUpDue(payment, new DateOnly(2026, 6, 1)));
        Assert.False(ReminderRules.IsPaymentBankFollowUpDue(payment, new DateOnly(2026, 5, 31)));
        Assert.False(ReminderRules.IsPaymentBankFollowUpDue(payment with { Status = PaymentStatus.Reconciled }, new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void Payment_status_follow_up_is_due_for_unreconciled_workflow_statuses()
    {
        var payment = new PaymentRecord
        {
            Id = Guid.NewGuid(),
            VehicleId = Guid.NewGuid(),
            NettPrice = 58000m,
            Status = PaymentStatus.Approved,
            CreatedAt = new DateTime(2026, 6, 1, 8, 30, 0, DateTimeKind.Utc)
        };

        Assert.True(ReminderRules.IsPaymentStatusFollowUpDue(payment, new DateOnly(2026, 6, 1)));
        Assert.False(ReminderRules.IsPaymentStatusFollowUpDue(payment, new DateOnly(2026, 5, 31)));
        Assert.False(ReminderRules.IsPaymentStatusFollowUpDue(payment with { Status = PaymentStatus.Reconciled }, new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void Payment_voucher_requires_separate_creator_approver_and_payer_with_evidence()
    {
        var pending = new PaymentVoucher { CreatedBy = "finance-1", Status = PaymentVoucherStatus.Pending };
        Assert.Contains(PaymentVoucherWorkflowRules.ValidateApproval(pending, "finance-1").Errors, error => error.Code == "payment_voucher_self_approval");
        Assert.True(PaymentVoucherWorkflowRules.ValidateApproval(pending, "finance-2").IsValid);

        var approved = pending with { Status = PaymentVoucherStatus.Approved, ApprovedBy = "finance-2" };
        Assert.Contains(PaymentVoucherWorkflowRules.ValidatePaid(approved, "finance-2", "BANK-1").Errors, error => error.Code == "payment_voucher_approver_cannot_pay");
        Assert.Contains(PaymentVoucherWorkflowRules.ValidatePaid(approved, "finance-3", " ").Errors, error => error.Code == "payment_voucher_evidence_required");
        Assert.True(PaymentVoucherWorkflowRules.ValidatePaid(approved, "finance-3", "BANK-1").IsValid);
    }

    [Fact]
    public void Purchase_invoice_lines_must_be_classified_and_equal_the_invoice_total()
    {
        var vehicle = VehicleSeed.Available(publicVisible: false);
        var invoice = new PurchaseInvoice
        {
            VehicleId = vehicle.Id,
            InvoiceNumber = "PI-1",
            InvoiceDate = new DateOnly(2026, 8, 28),
            Amount = 100m,
            Lines = [new PurchaseInvoiceLine { LineType = PurchaseInvoiceLineType.VehiclePurchase, Description = "Vehicle", Amount = 90m }]
        };

        Assert.Contains(PurchaseInvoiceRules.Validate(invoice, [], [vehicle]).Errors, error => error.Code == "purchase_invoice_line_total_mismatch");
        Assert.True(PurchaseInvoiceRules.Validate(invoice with { Lines = [invoice.Lines[0] with { Amount = 100m }] }, [], [vehicle]).IsValid);
    }

    private static OcrExtractionResult AnalyzeOcrFixture(DocumentBlob document, IEnumerable<Vehicle> vehicles) =>
        OcrExtractionParser.Analyze(
            document,
            vehicles,
            Encoding.UTF8.GetString(document.Content),
            0.82m,
            []);

    private static byte[] BuildPdfWithPageCount(int pageCount)
    {
        var builder = new PdfDocumentBuilder();
        for (var page = 0; page < pageCount; page++)
        {
            builder.AddPage(100, 100);
        }

        return builder.Build();
    }

}

internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler;

    public StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        : this((request, _) => handler(request))
    {
    }

    public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        this.handler = handler;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        handler(request, cancellationToken);
}

internal sealed class FixedGoogleAccessTokenProvider(string accessToken) : IGoogleAccessTokenProvider
{
    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(accessToken);
}

internal sealed class CapturingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}

internal static class VehicleSeed
{
    public static Vehicle Available(bool publicVisible) => new()
    {
        Id = Guid.NewGuid(),
        PlateNumber = "VPK1234",
        Make = "Toyota",
        Model = "Vios",
        Year = 2021,
        StockOwner = StockOwner.YSHeng,
        Status = VehicleStatus.Available,
        IsPublic = publicVisible,
        PurchasePrice = 42000m,
        SellingPrice = 58000m,
        BossConfirmed = true,
        ContraRangePrice = 56000m,
        UcdStatus = "Ready"
    };

    public static Vehicle Sold(bool publicVisible) => Available(publicVisible) with { Status = VehicleStatus.Sold };

    public static Vehicle LoanProcessing(bool publicVisible) => Available(publicVisible) with { Status = VehicleStatus.LoanProcessing };
}

internal static class DeliveryWorkboardSeed
{
    public static DeliverySchedule Ready() => new()
    {
        Id = Guid.NewGuid(),
        VehicleId = Guid.NewGuid(),
        CustomerId = Guid.NewGuid(),
        PicUserId = "delivery-1",
        Pic = "Delivery One",
        Status = DeliveryStatus.BookingInspection,
        DeliveryType = DeliveryType.Standard,
        ScheduledDate = new DateOnly(2026, 8, 27),
        ScheduledTime = new TimeOnly(10, 0),
        InspectionBookingReference = "BOOK-100",
        InspectionDone = true,
        PolishDone = true,
        TintedDone = true,
        WashDone = true,
        DocumentsPrepared = true,
        TwoDayNoticeSent = true,
        InsuranceHandled = true,
        InsuranceExpiryDate = new DateOnly(2026, 12, 31),
        RoadTaxHandled = true,
        RoadTaxExpiryDate = new DateOnly(2026, 12, 31),
        WindscreenInsuranceHandled = true,
        WindscreenInsuranceExpiryDate = new DateOnly(2026, 12, 31),
        CustomerAcknowledged = true,
        FinalChecklistConfirmed = true
    };

    public static DocumentBlob[] EvidenceFor(DeliverySchedule delivery) =>
    [
        File(delivery, FileCategory.DeliveryDocument),
        File(delivery, FileCategory.InspectionReport),
        File(delivery, FileCategory.HandoverPhoto),
        File(delivery, FileCategory.SignedHandover),
        File(delivery, FileCategory.Policy),
        File(delivery, FileCategory.RoadTaxReceipt),
        File(delivery, FileCategory.WindscreenPolicy)
    ];

    private static DocumentBlob File(DeliverySchedule delivery, FileCategory category) => new()
    {
        VehicleId = delivery.VehicleId,
        CustomerId = delivery.CustomerId,
        DeliveryScheduleId = delivery.Id,
        OwnershipType = DocumentOwnershipType.Buyer,
        Category = category,
        FileName = $"{category}.pdf",
        MimeType = "application/pdf",
        UploadedBy = "delivery@ysheng.local"
    };
}
