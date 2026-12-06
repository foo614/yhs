using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Tests;

public sealed class BrokerCommissionClaimPostgresTests
{
    // Verify ownership, sequential approval and one payment against real Identity cookies and a real database.
    [CommissionPostgresFact]
    public async Task Brokers_submit_own_claim_once_and_finance_pays_only_after_boss_approval()
    {
        var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(config.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", config.Database);
        var dbName = "commission_check_" + Guid.NewGuid().ToString("N");
        await using var adminConnection = new NpgsqlConnection(config.ConnectionString);
        await adminConnection.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\"", adminConnection)) await create.ExecuteNonQueryAsync();
        config.Database = dbName;
        try
        {
            await using var app = new ClaimFactory(config.ConnectionString);
            using var boss = await LoginAsync(app, "boss@claims.example.test");
            var brokerId = await CreateStaffAsync(boss, "one@claims.example.test", "Sales");
            var otherId = await CreateStaffAsync(boss, "two@claims.example.test", "Sales");
            var financeId = await CreateStaffAsync(boss, "finance@claims.example.test", "Finance");
            using var broker = await LoginAsync(app, "one@claims.example.test");
            using var other = await LoginAsync(app, "two@claims.example.test");
            using var finance = await LoginAsync(app, "finance@claims.example.test");
            await CheckRosterSwapAsync(app, boss, broker, other, brokerId, otherId);
            await CheckAnnualRosterAsync(boss);
            await CheckGradeAsync(boss, broker, finance, other, brokerId, financeId, otherId);
            var vehicle = new Vehicle { PlateNumber = "TEST-CLAIM-1", Make = "Synthetic", Model = "Demo", Year = 2025, Status = VehicleStatus.Sold, SalesAgentUserId = brokerId, SellingPrice = 50_000 };
            var previouslyCreditedVehicle = vehicle with { Id = Guid.NewGuid(), PlateNumber = "TEST-CREDITED-OTHER" };
            var legacy = new BrokerCommission { VehicleId = Guid.NewGuid(), BrokerName = "one@claims.example.test", Amount = 150, IsPaid = true };
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var oldVehicle = vehicle with { Id = legacy.VehicleId, PlateNumber = "TEST-OLD-1" };
                var price = new BrokerDealPrice { VehicleId = vehicle.Id, BrokerUserId = brokerId, BrokerName = "Synthetic", Amount = 52_000 };
                var deal = new BrokerVehicleDeal { VehicleId = vehicle.Id, DealDate = new DateOnly(2026, 11, 20) };
                var previouslyCreditedPrice = price with { Id = Guid.NewGuid(), VehicleId = previouslyCreditedVehicle.Id, BrokerUserId = otherId };
                var previouslyCreditedDeal = new BrokerVehicleDeal { VehicleId = previouslyCreditedVehicle.Id, DealDate = new DateOnly(2026, 11, 21), BrokerUserId = otherId };
                db.AddRange(vehicle, previouslyCreditedVehicle, oldVehicle, legacy, price, price with { Id = Guid.NewGuid(), VehicleId = oldVehicle.Id }, deal, previouslyCreditedPrice, previouslyCreditedDeal);
                await db.SaveChangesAsync();
            }

            const string claims = "/api/sales/commission-claims";
            const string register = "/api/broker-commissions";
            var request = new { vehicleId = vehicle.Id, amount = 350.55m, deliveryDate = "2026-11-23" };
            Assert.Equal(HttpStatusCode.Forbidden, (await boss.GetAsync(claims)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await finance.GetAsync(claims + "/vehicles")).StatusCode);
            var options = await broker.GetFromJsonAsync<JsonElement[]>(claims + "/vehicles");
            Assert.Contains(options!, item => item.GetProperty("vehicleId").GetGuid() == vehicle.Id);
            var option = Assert.Single(options!, item => item.GetProperty("vehicleId").GetGuid() == vehicle.Id);
            Assert.Equal("2026-11-20", option.GetProperty("dealDate").GetString());
            Assert.Equal("Senior", option.GetProperty("commissionEstimate").GetProperty("grade").GetString());
            Assert.Equal(1_000m, option.GetProperty("commissionEstimate").GetProperty("baseCommission").GetDecimal());
            Assert.DoesNotContain(options!, item => item.GetProperty("vehicleId").GetGuid() == legacy.VehicleId);
            Assert.DoesNotContain(options!, item => item.GetProperty("vehicleId").GetGuid() == previouslyCreditedVehicle.Id);
            Assert.Equal(HttpStatusCode.Forbidden, (await broker.PostAsJsonAsync(claims, new { vehicleId = previouslyCreditedVehicle.Id, amount = 400m, deliveryDate = "2026-11-23" })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await broker.PostAsJsonAsync(claims, new { vehicleId = legacy.VehicleId, request.amount, request.deliveryDate })).StatusCode);
            Assert.Empty((await other.GetFromJsonAsync<JsonElement[]>(claims + "/vehicles"))!);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync(claims, request)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await broker.PostAsJsonAsync(claims, new { vehicleId = vehicle.Id, amount = 1.001m, request.deliveryDate })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await broker.GetAsync(register)).StatusCode);
            var submissions = await Task.WhenAll(broker.PostAsJsonAsync(claims, request), broker.PostAsJsonAsync(claims, request));
            var accepted = Assert.Single(submissions, response => response.StatusCode == HttpStatusCode.Created);
            Assert.Single(submissions, response => response.StatusCode == HttpStatusCode.Conflict);
            var submitted = await accepted.Content.ReadFromJsonAsync<JsonElement>();
            var id = submitted.GetProperty("id").GetGuid();
            Assert.Equal("Submitted", submitted.GetProperty("status").GetString());
            Assert.Equal(vehicle.PlateNumber, submitted.GetProperty("plateNumber").GetString());
            Assert.Equal("Senior", submitted.GetProperty("brokerGrade").GetString());
            Assert.Equal("Senior", submitted.GetProperty("commissionEstimate").GetProperty("grade").GetString());
            Assert.Equal("2026-11-20", submitted.GetProperty("dealDate").GetString());
            using (var changedGrade = await boss.PutAsJsonAsync($"/api/admin/users/{brokerId}/broker-grade", new { brokerGrade = "Junior" }))
                Assert.Equal(HttpStatusCode.OK, changedGrade.StatusCode);
            foreach (var response in submissions) response.Dispose();
            var mine = Assert.Single((await broker.GetFromJsonAsync<JsonElement[]>(claims))!);
            Assert.Equal(id, mine.GetProperty("id").GetGuid());
            Assert.Equal(350.55m, mine.GetProperty("amount").GetDecimal());
            Assert.Equal("Submitted", mine.GetProperty("status").GetString());
            Assert.Equal("Senior", mine.GetProperty("brokerGrade").GetString());
            Assert.Empty((await other.GetFromJsonAsync<JsonElement[]>(claims))!);
            var financeRows = await finance.GetFromJsonAsync<JsonElement[]>(register);
            var financeClaim = Assert.Single(financeRows!, item => item.GetProperty("id").GetGuid() == id);
            Assert.Equal("2026-11-20", financeClaim.GetProperty("dealDate").GetString());
            Assert.Equal("Senior", financeClaim.GetProperty("brokerGrade").GetString());
            var approve = $"{register}/{id}/approve";
            var pay = $"{register}/{id}/pay";
            Assert.Equal(HttpStatusCode.Forbidden, (await broker.PostAsync(approve, null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await finance.PostAsync(approve, null)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await finance.PostAsync(pay, null)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await finance.PutAsJsonAsync($"{register}/{id}", new BrokerCommission { Id = id, VehicleId = vehicle.Id, BrokerName = "Synthetic", Amount = 1m, IsPaid = true })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await finance.PutAsJsonAsync($"{register}/{legacy.Id}", legacy with { VehicleId = vehicle.Id })).StatusCode);
            var metadata = $"{register}/{id}/metadata";
            var accountingDetails = new { dueDate = "2026-12-01", cp58Required = true, cp58Prepared = false };
            Assert.Equal(HttpStatusCode.Forbidden, (await broker.PutAsJsonAsync(metadata, accountingDetails)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await finance.PutAsJsonAsync(metadata, accountingDetails)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await boss.PostAsync(approve, null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await broker.PostAsync(pay, null)).StatusCode);
            var payments = await Task.WhenAll(finance.PostAsync(pay, null), boss.PostAsync(pay, null));
            Assert.Contains(payments, response => response.StatusCode == HttpStatusCode.OK);
            Assert.All(payments, response => Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
            foreach (var response in payments) response.Dispose();
            Assert.Equal(HttpStatusCode.OK, (await finance.PostAsync(pay, null)).StatusCode);
            using var savedScope = app.Services.CreateScope();
            var saved = savedScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var claim = saved.BrokerCommissions.Single(row => row.Id == id);
            Assert.True(claim.IsPaid);
            Assert.Equal(350.55m, claim.Amount);
            Assert.Equal(new DateOnly(2026, 12, 1), claim.DueDate);
            Assert.True(claim.Cp58Required);
            Assert.NotNull(claim.ApprovedAt);
            Assert.NotNull(claim.PaidAt);
            Assert.Equal(50_000m, claim.BasePriceSnapshot);
            Assert.Equal(52_000m, claim.ActualPriceSnapshot);
            Assert.Equal(BrokerGrade.Senior, claim.BrokerGrade);
            Assert.Equal(brokerId, saved.BrokerVehicleDeals.Single(item => item.VehicleId == vehicle.Id).BrokerUserId);
            Assert.Equal(1, saved.AuditLogs.Count(row => row.Action == "brokerCommission.claimPaid"));
            Assert.Null(saved.BrokerCommissions.Single(row => row.Id == legacy.Id).ApprovedAt);
            using (var clearedGrade = await boss.PutAsJsonAsync($"/api/admin/users/{brokerId}/broker-grade", new { brokerGrade = (string?)null }))
                Assert.Equal(HttpStatusCode.OK, clearedGrade.StatusCode);
            Assert.Null((await boss.GetFromJsonAsync<JsonElement[]>($"/api/admin/users"))!
                .Single(item => item.GetProperty("id").GetString() == brokerId)
                .GetProperty("brokerGrade").GetString());
            Assert.Equal(BrokerGrade.Senior, saved.BrokerCommissions.Single(row => row.Id == id).BrokerGrade);
            var gradeAudit = saved.AuditLogs
                .Where(row => row.Action.StartsWith("staffUser.brokerGradeUpdated"))
                .OrderByDescending(row => row.CreatedAt)
                .First();
            Assert.Contains($"targetUserId={brokerId}", gradeAudit.Action);
            Assert.Equal(Guid.Parse(brokerId), gradeAudit.EntityId);
            await CheckDealMonthAsync(app, broker, other, boss, finance, brokerId);
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{dbName}\" WITH (FORCE)", adminConnection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task CheckAnnualRosterAsync(HttpClient boss)
    {
        const string endpoint = "/api/hr/work-schedules/generate";
        foreach (var (start, end) in new[]
        {
            (new DateOnly(2095, 3, 1), new DateOnly(2096, 2, 29)),
            (new DateOnly(2096, 2, 29), new DateOnly(2097, 2, 28))
        })
        {
            var tooLong = await boss.PostAsJsonAsync(endpoint, new { startDate = start, endDate = end.AddDays(1) });
            Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
            var range = new { startDate = start, endDate = end };
            var generated = await boss.PostAsJsonAsync(endpoint, range);
            generated.EnsureSuccessStatusCode();
            Assert.True((await generated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("created").GetInt32() > 0);
            var repeated = await boss.PostAsJsonAsync(endpoint, range);
            repeated.EnsureSuccessStatusCode();
            Assert.Equal(0, (await repeated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("created").GetInt32());
        }
    }

    private static async Task CheckRosterSwapAsync(ClaimFactory app, HttpClient boss, HttpClient first, HttpClient second, string firstId, string secondId)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));
        HrWorkSchedule Shift(string id, DateOnly day) => new()
        {
            StaffUserId = id, AttendanceDate = day,
            StartAt = day.ToDateTime(new TimeOnly(1, 0), DateTimeKind.Utc),
            EndAt = day.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc)
        };
        var own = Shift(firstId, date);
        var peer = Shift(secondId, date.AddDays(1));
        var duplicate = Shift(firstId, peer.AttendanceDate);
        db.AddRange(own, peer, duplicate);
        await db.SaveChangesAsync();
        const string swaps = "/api/hr/work-schedules/swaps";
        const string notifications = "/api/hr/notifications";
        var payload = new { ownShiftId = own.Id, peerShiftId = peer.Id };

        Assert.Equal(HttpStatusCode.Forbidden, (await boss.GetAsync(swaps)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await first.PostAsJsonAsync(swaps, payload)).StatusCode);
        Assert.Empty((await first.GetFromJsonAsync<JsonElement[]>($"{swaps}/options/{own.Id}"))!);
        db.Remove(duplicate);
        await db.SaveChangesAsync();
        var option = Assert.Single((await first.GetFromJsonAsync<JsonElement[]>($"{swaps}/options/{own.Id}"))!);
        Assert.Equal(peer.Id, option.GetProperty("shiftId").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await second.PostAsJsonAsync(swaps, payload)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await first.PostAsJsonAsync(swaps, payload)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await first.PostAsJsonAsync(swaps, payload)).StatusCode);
        var pending = Assert.Single((await second.GetFromJsonAsync<JsonElement[]>(swaps))!);
        Assert.True(pending.GetProperty("incoming").GetBoolean());
        Assert.Equal("Pending", pending.GetProperty("status").GetString());
        var id = pending.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await first.PutAsync($"{swaps}/{id}/true", null)).StatusCode);
        Assert.Equal(firstId, (await db.HrWorkSchedules.AsNoTracking().SingleAsync(item => item.Id == own.Id)).StaffUserId);
        Assert.DoesNotContain((await boss.GetFromJsonAsync<JsonElement[]>(notifications))!, item => item.GetProperty("type").GetString() == "BrokerShiftSwap");

        var leave = new HrLeaveRequest { StaffUserId = firstId, Status = HrLeaveStatus.Approved, StartDate = peer.AttendanceDate, EndDate = peer.AttendanceDate };
        db.Add(leave);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await second.PutAsync($"{swaps}/{id}/true", null)).StatusCode);
        Assert.Equal(firstId, (await db.HrWorkSchedules.AsNoTracking().SingleAsync(item => item.Id == own.Id)).StaffUserId);
        db.Remove(leave);
        await db.SaveChangesAsync();

        var decisions = await Task.WhenAll(second.PutAsync($"{swaps}/{id}/true", null), second.PutAsync($"{swaps}/{id}/true", null));
        Assert.Single(decisions, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(decisions, response => response.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in decisions) response.Dispose();
        Assert.Equal(secondId, (await db.HrWorkSchedules.AsNoTracking().SingleAsync(item => item.Id == own.Id)).StaffUserId);
        Assert.Equal(firstId, (await db.HrWorkSchedules.AsNoTracking().SingleAsync(item => item.Id == peer.Id)).StaffUserId);
        Assert.Single((await boss.GetFromJsonAsync<JsonElement[]>(notifications))!, item => item.GetProperty("type").GetString() == "BrokerShiftSwap");
    }

    private const string TestPassword = "Synthetic-Claim-123!";

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(2, 0, 0)]
    [InlineData(3, 1700, 0)]
    [InlineData(4, 1700, 0)]
    [InlineData(5, 1700, 500)]
    [InlineData(8, 1700, 1000)]
    public void Basic_salary_is_awarded_once_per_broker_and_month(int cars, int salary, int targetBonus)
    {
        var result = YSHeng.Api.Features.BrokerMonthlyCompensation.ForMonth(new DateOnly(2025, 11, 1), cars);
        Assert.Equal((decimal)salary, result.BasicSalary);
        Assert.Equal((decimal)targetBonus, result.TargetBonus);
    }

    [CommissionPostgresFact]
    public async Task Rest_day_review_scopes_roles_refreshes_changed_attendance_and_confirms_only_fresh_evidence()
    {
        var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(config.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", config.Database);
        var dbName = "rest_day_check_" + Guid.NewGuid().ToString("N");
        await using var adminConnection = new NpgsqlConnection(config.ConnectionString);
        await adminConnection.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\"", adminConnection)) await create.ExecuteNonQueryAsync();
        config.Database = dbName;
        try
        {
            await using var app = new ClaimFactory(config.ConnectionString);
            using var boss = await LoginAsync(app, "boss@claims.example.test");
            var brokerId = await CreateStaffAsync(boss, "rest-broker@claims.example.test", "Sales");
            var hrId = await CreateStaffAsync(boss, "rest-hr@claims.example.test", "HrSalary");
            var financeId = await CreateStaffAsync(boss, "rest-finance@claims.example.test", "Finance");
            using var broker = await LoginAsync(app, "rest-broker@claims.example.test");
            using var hr = await LoginAsync(app, "rest-hr@claims.example.test");
            using var finance = await LoginAsync(app, "rest-finance@claims.example.test");
            var month = new DateOnly(2026, 2, 1);
            var scheduledDate = new DateOnly(2026, 2, 3);
            var workedDate = new DateOnly(2026, 2, 4);
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var staffVehicles = Enumerable.Range(1, 3).Select(index => new Vehicle { PlateNumber = $"REST-{index}", SalesAgentUserId = brokerId, Status = VehicleStatus.Sold }).ToArray();
                db.AddRange(staffVehicles.Select(vehicle => new BrokerVehicleDeal { VehicleId = vehicle.Id, BrokerUserId = brokerId, DealDate = new DateOnly(2026, 2, 10 + vehicle.PlateNumber[^1] - '0') }).ToArray());
                db.AddRange(staffVehicles);
                db.HrWorkSchedules.Add(new HrWorkSchedule { StaffUserId = brokerId, AttendanceDate = scheduledDate, StartAt = scheduledDate.ToDateTime(new TimeOnly(9), DateTimeKind.Utc), EndAt = scheduledDate.ToDateTime(new TimeOnly(18), DateTimeKind.Utc) });
                db.HrAttendanceRecords.Add(new HrAttendanceRecord { StaffUserId = brokerId, AttendanceDate = workedDate, CheckInAt = workedDate.ToDateTime(new TimeOnly(9), DateTimeKind.Utc), CheckOutAt = workedDate.ToDateTime(new TimeOnly(18), DateTimeKind.Utc) });
                await db.SaveChangesAsync();
            }

            const string review = "/api/hr/broker-rest-day-reviews";
            var query = $"?brokerUserId={brokerId}&month=2026-02";
            Assert.Equal(HttpStatusCode.Forbidden, (await broker.GetAsync(review + query)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await finance.GetAsync(review + query)).StatusCode);
            var first = await hr.GetFromJsonAsync<JsonElement>(review + query);
            Assert.Equal(28, first.GetProperty("dayDetails").GetArrayLength());
            Assert.Contains(first.GetProperty("dayDetails").EnumerateArray(), item => item.GetProperty("date").GetString() == "2026-02-03" && item.GetProperty("classification").GetString() == "CandidateRestDay");
            Assert.Contains(first.GetProperty("dayDetails").EnumerateArray(), item => item.GetProperty("date").GetString() == "2026-02-04" && item.GetProperty("classification").GetString() == "Worked");
            using var bossCannotReview = await boss.PutAsJsonAsync($"{review}/{brokerId}/2026-02", new { reviewNotes = "Boss cannot perform HR review.", version = 0 });
            Assert.Equal(HttpStatusCode.Forbidden, bossCannotReview.StatusCode);
            var submitted = await hr.PutAsJsonAsync($"{review}/{brokerId}/2026-02", new { reviewNotes = "Rota coverage checked for ended month.", version = 0 });
            Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
            var reviewed = await submitted.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("HrReviewed", reviewed.GetProperty("status").GetString());
            var id = reviewed.GetProperty("id").GetGuid();
            var version = reviewed.GetProperty("version").GetInt32();
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.HrAttendanceRecords.Add(new HrAttendanceRecord { StaffUserId = brokerId, AttendanceDate = scheduledDate, CheckInAt = scheduledDate.ToDateTime(new TimeOnly(9), DateTimeKind.Utc), CheckOutAt = scheduledDate.ToDateTime(new TimeOnly(18), DateTimeKind.Utc) });
                await db.SaveChangesAsync();
            }
            using var staleConfirm = await boss.PostAsJsonAsync($"{review}/{id}/confirm", new { version });
            Assert.Equal(HttpStatusCode.Conflict, staleConfirm.StatusCode);
            var refreshed = await hr.GetFromJsonAsync<JsonElement>(review + query);
            var refreshedDates = refreshed.GetProperty("dayDetails").EnumerateArray().ToArray();
            Assert.Equal(28, refreshedDates.Length);
            Assert.Equal(2, refreshedDates.Count(item => item.GetProperty("classification").GetString() == "Worked"));
            Assert.Contains(refreshedDates, item => item.GetProperty("date").GetString() == "2026-02-03" && item.GetProperty("classification").GetString() == "Worked");
            var expectedRestDays = 28 - 2 - refreshedDates.Count(item => item.GetProperty("classification").GetString() == "PublicHoliday");
            var refreshedReview = await hr.PutAsJsonAsync($"{review}/{brokerId}/2026-02", new { reviewNotes = "Rota coverage rechecked after attendance correction.", version });
            Assert.Equal(HttpStatusCode.OK, refreshedReview.StatusCode);
            var finalReview = await refreshedReview.Content.ReadFromJsonAsync<JsonElement>();
            var finalVersion = finalReview.GetProperty("version").GetInt32();
            using var confirmed = await boss.PostAsJsonAsync($"{review}/{id}/confirm", new { version = finalVersion });
            Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
            var confirmedJson = await confirmed.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Confirmed", confirmedJson.GetProperty("status").GetString());
            Assert.Equal(expectedRestDays, confirmedJson.GetProperty("confirmedRestDays").GetInt32());
            Assert.Equal(50m * expectedRestDays, confirmedJson.GetProperty("restDayDeduction").GetDecimal());
            using var repeated = await boss.PostAsJsonAsync($"{review}/{id}/confirm", new { version = finalVersion });
            Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{dbName}\" WITH (FORCE)", adminConnection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task CheckGradeAsync(HttpClient boss, HttpClient broker, HttpClient finance, HttpClient other, string brokerId, string financeId, string otherId)
    {
        static string Path(string id) => $"/api/admin/users/{id}/broker-grade";

        Assert.Equal(HttpStatusCode.Forbidden, (await finance.PutAsJsonAsync(Path(brokerId), new { brokerGrade = "Senior" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await broker.PutAsJsonAsync(Path(brokerId), new { brokerGrade = "Senior" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync(Path(brokerId), new { brokerGrade = "Senior" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await boss.PutAsJsonAsync(Path(financeId), new { brokerGrade = "Senior" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await boss.PutAsJsonAsync(Path(otherId), new { brokerGrade = "NotARealGrade" })).StatusCode);

        using var assigned = await boss.PutAsJsonAsync(Path(brokerId), new { brokerGrade = "Senior" });
        Assert.Equal(HttpStatusCode.OK, assigned.StatusCode);
        var assignedJson = await assigned.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Senior", assignedJson.GetProperty("brokerGrade").GetString());
        var users = await boss.GetFromJsonAsync<JsonElement[]>("/api/admin/users");
        var brokerUser = Assert.Single(users!, item => item.GetProperty("id").GetString() == brokerId);
        Assert.Equal("Senior", brokerUser.GetProperty("brokerGrade").GetString());
    }

    private static async Task CheckDealMonthAsync(ClaimFactory app, HttpClient broker, HttpClient other, HttpClient boss, HttpClient finance, string brokerId)
    {
        var buyer = new Customer { Name = "Test buyer", Phone = "0000000000" };
        var cars = Enumerable.Range(1, 4).Select(index => new Vehicle {
            PlateNumber = $"QA-MONTH-{index}", SalesAgentUserId = brokerId, CustomerId = buyer.Id,
            Status = VehicleStatus.Available, Make = "Test", Model = "Commission", Year = 2024
        }).ToArray();
        var lead = new Lead { VehicleId = cars[2].Id, CustomerId = buyer.Id, CustomerName = buyer.Name, Phone = buyer.Phone, Status = LeadStatus.Contacted, TakenByUserId = brokerId };
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AddRange(cars);
            db.AddRange(buyer, lead);
            await db.SaveChangesAsync();
        }
        const string own = "/api/sales/commission-claims/monthly?month=";
        const string november = "2025-11";
        const string december = "2025-12";
        string Price(int index) => $"/api/sales/workboard/{cars[index].Id}/actual-selling-price";
        var novemberDeal = new { amount = 55000, dealDate = "2025-11-30" };
        (await broker.PutAsJsonAsync(Price(0), novemberDeal)).EnsureSuccessStatusCode();
        (await boss.PutAsJsonAsync(Price(1), novemberDeal)).EnsureSuccessStatusCode();
        var before = await broker.GetFromJsonAsync<JsonElement>(own + november);
        Assert.Equal(2, before.GetProperty("soldCount").GetInt32());
        Assert.Equal(0m, before.GetProperty("basicSalary").GetDecimal());
        var close = lead with { Status = LeadStatus.Closed, ClosureOutcome = LeadClosureOutcome.Sold, DealDate = new DateOnly(2025, 11, 30) };
        Assert.Equal(HttpStatusCode.BadRequest, (await broker.PutAsJsonAsync($"/api/leads/{lead.Id}", close with { DealDate = null })).StatusCode);
        (await broker.PutAsJsonAsync($"/api/leads/{lead.Id}", close)).EnsureSuccessStatusCode();
        (await broker.PutAsJsonAsync($"/api/leads/{lead.Id}", close)).EnsureSuccessStatusCode();
        var ownLeads = await broker.GetFromJsonAsync<JsonElement[]>("/api/leads");
        var otherLeads = await other.GetFromJsonAsync<JsonElement[]>("/api/leads");
        Assert.Equal("2025-11-30", ownLeads!.Single(item => item.GetProperty("id").GetGuid() == lead.Id).GetProperty("dealDate").GetString());
        Assert.Equal(JsonValueKind.Null, otherLeads!.Single(item => item.GetProperty("id").GetGuid() == lead.Id).GetProperty("dealDate").ValueKind);
        (await broker.PutAsJsonAsync(Price(2), new { amount = 58000 })).EnsureSuccessStatusCode();
        (await broker.PutAsJsonAsync(Price(3), new { amount = 45000, dealDate = "2025-12-01" })).EnsureSuccessStatusCode();
        var booked = await broker.PostAsJsonAsync("/api/sales/commission-claims", new { vehicleId = cars[2].Id, amount = 750, deliveryDate = "2025-12-02" });
        booked.EnsureSuccessStatusCode();
        var deal = await booked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("2025-11-30", deal.GetProperty("dealDate").GetString());
        Assert.Equal("2025-12-02", deal.GetProperty("deliveryDate").GetString());
        var after = await broker.GetFromJsonAsync<JsonElement>(own + november);
        Assert.Equal(3, after.GetProperty("soldCount").GetInt32());
        Assert.Equal(1700m, after.GetProperty("basicSalary").GetDecimal());
        Assert.Equal(0m, after.GetProperty("targetBonus").GetDecimal());
        var next = await broker.GetFromJsonAsync<JsonElement>(own + december);
        Assert.Equal(1, next.GetProperty("soldCount").GetInt32());
        Assert.Equal(0m, next.GetProperty("basicSalary").GetDecimal());
        var otherMonth = await other.GetFromJsonAsync<JsonElement>(own + november + "&brokerUserId=" + brokerId);
        Assert.Equal(0, otherMonth.GetProperty("soldCount").GetInt32());
        var registerMonth = $"/api/broker-commissions/monthly?month={november}&brokerUserId={brokerId}";
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(registerMonth)).StatusCode);
        var approvedView = await finance.GetFromJsonAsync<JsonElement>(registerMonth);
        Assert.Equal(1700m, approvedView.GetProperty("basicSalary").GetDecimal());
    }

    private static async Task<string> CreateStaffAsync(HttpClient boss, string email, string role)
    {
        using var response = await boss.PostAsJsonAsync("/api/admin/users", new { email, displayName = email, password = TestPassword, role });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
    }

    private static async Task<HttpClient> LoginAsync(ClaimFactory factory, string email)
    {
        var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = TestPassword });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    private sealed class ClaimFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("SeedData:Enabled", "true");
            builder.UseSetting("SeedAdmin:Email", "boss@claims.example.test");
            builder.UseSetting("SeedAdmin:Password", TestPassword);
            builder.UseSetting("Worker:Enabled", "false");
            builder.UseSetting("WhatsApp:SendingEnabled", "false");
            builder.UseSetting("WhatsApp:CaptureEnabled", "false");
            builder.ConfigureLogging(logging => logging.ClearProviders());
        }
    }

    private sealed class CommissionPostgresFactAttribute : FactAttribute
    {
        public CommissionPostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")))
                Skip = "Requires an isolated local PostgreSQL test database.";
        }
    }
}
