using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Tests;

public sealed class HrLeaveApprovalPostgresTests
{
    // Verify the new role through the real endpoint policies and staff ownership checks.
    [HrPostgresFact]
    public async Task Office_admin_can_use_self_service_without_other_department_or_manager_access()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        Assert.True((await admin.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "hr-admin@example.test", password = "Synthetic-CI-123!" })).IsSuccessStatusCode);
        using var created = await admin.PostAsJsonAsync("/api/admin/users", new { email = "office@example.test", displayName = "Office", password = "Synthetic-CI-123!", role = "OfficeAdmin" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var user = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var id = user.RootElement.GetProperty("id").GetString()!;
        Assert.True((await staff.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "office@example.test", password = "Synthetic-CI-123!" })).IsSuccessStatusCode);
        foreach (var path in new[] { "/api/hr/attendance", "/api/hr/leave-requests", "/api/hr/leave-balances", "/api/hr/work-schedules", "/api/hr/public-holidays?year=2026", "/api/hr/office-admin-duty?from=2026-12-01&to=2026-12-31" })
        {
            var result = await staff.GetAsync(path);
            Assert.True(result.StatusCode == HttpStatusCode.OK, $"{path}: {result.StatusCode}");
        }
        foreach (var path in new[] { "/api/hr/staff", "/api/hr/payroll-profiles", "/api/admin/users", "/api/loans", "/api/deliveries", "/api/finance/collection-ageing" })
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync("/api/hr/leave-requests", new { staffUserId = "someone-else", type = "AnnualLeave", startDate = "2026-12-21", endDate = "2026-12-21" })).StatusCode);
        using var leave = await staff.PostAsJsonAsync("/api/hr/leave-requests", new { staffUserId = id, type = "AnnualLeave", startDate = "2026-12-21", endDate = "2026-12-21" });
        Assert.Equal(HttpStatusCode.Created, leave.StatusCode);
        using var leaveJson = JsonDocument.Parse(await leave.Content.ReadAsStringAsync());
        var leaveId = leaveJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsJsonAsync($"/api/hr/leave-requests/{leaveId}/decision", new { status = "Approved" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/admin/users/{id}/roles", new { roles = new[] { "OfficeAdmin", "Loan" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await staff.GetAsync("/api/hr/attendance")).StatusCode);
        Assert.True((await staff.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "office@example.test", password = "Synthetic-CI-123!" })).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync("/api/loans")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/deliveries")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/finance/collection-ageing")).StatusCode);
    }

    // Revoking a role must revoke both cookie and bearer access immediately.
    [HrPostgresFact]
    public async Task Office_role_change_revokes_prior_boss_access_from_existing_sessions()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var priorCookie = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var priorBearer = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.True((await admin.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "hr-admin@example.test", password = "Synthetic-CI-123!" })).IsSuccessStatusCode);
        using var created = await admin.PostAsJsonAsync("/api/admin/users", new { email = "formerboss@example.test", displayName = "Former boss", password = "Synthetic-CI-123!", role = "BossAdmin" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var json = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var id = json.RootElement.GetProperty("id").GetString()!;
        Assert.True((await priorCookie.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "formerboss@example.test", password = "Synthetic-CI-123!" })).IsSuccessStatusCode);
        using var bearerLogin = await priorBearer.PostAsJsonAsync("/api/auth/login", new { email = "formerboss@example.test", password = "Synthetic-CI-123!" });
        Assert.True(bearerLogin.IsSuccessStatusCode);
        using var bearerJson = JsonDocument.Parse(await bearerLogin.Content.ReadAsStringAsync());
        priorBearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearerJson.RootElement.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await priorBearer.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/admin/users/{id}/roles", new { roles = new[] { "OfficeAdmin" } })).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await priorCookie.GetAsync("/api/admin/users")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await priorBearer.GetAsync("/api/admin/users")).StatusCode);
        Assert.True((await priorCookie.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "formerboss@example.test", password = "Synthetic-CI-123!" })).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.OK, (await priorCookie.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await priorCookie.GetAsync("/api/admin/users")).StatusCode);
    }

    // Pure deduction tests cannot catch tracked-state bugs or concurrent approval overwrites.
    [HrPostgresFact]
    public async Task Approval_uses_uploaded_mc_and_current_balance_once_under_concurrency()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        var staffId = await LoginAsync(admin, staff);
        var balance = new HrLeaveBalance { StaffUserId = staffId, AnnualLeaveDays = 1, MedicalLeaveDays = 14 };
        Assert.True((await admin.PutAsJsonAsync($"/api/hr/leave-balances/{staffId}", balance)).IsSuccessStatusCode);

        async Task<Guid> Submit(string date, Guid? documentId = null)
        {
            using var response = await staff.PostAsJsonAsync("/api/hr/leave-requests", new { staffUserId = staffId, type = "MedicalLeave", startDate = date, endDate = date, medicalCertificateDocumentId = documentId });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Pending", json.RootElement.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("medicalCertificateDocumentId").ValueKind);
            return json.RootElement.GetProperty("id").GetGuid();
        }
        Task<HttpResponseMessage> Approve(Guid id) => admin.PutAsJsonAsync($"/api/hr/leave-requests/{id}/decision", new { status = "Approved", decisionNotes = "Checked" });

        using var emergency = await staff.PostAsJsonAsync("/api/hr/leave-requests", new { staffUserId = staffId, type = "EmergencyLeave", startDate = "2026-10-05", endDate = "2026-10-05" });
        Assert.Equal(HttpStatusCode.BadRequest, emergency.StatusCode);
        var first = await Submit("2026-10-05", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsJsonAsync($"/api/hr/leave-requests/{first}/decision", new { status = "Approved" })).StatusCode);
        var second = await Submit("2026-10-06");
        var approvals = await Task.WhenAll(Approve(first), Approve(second));
        Assert.All(approvals, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        foreach (var response in approvals) response.Dispose();
        var repeated = await Task.WhenAll(Approve(first), Approve(first));
        Assert.All(repeated, response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
        foreach (var response in repeated) response.Dispose();

        var withMc = await Submit("2026-10-07");
        using (var form = new MultipartFormDataContent())
        {
            var file = new ByteArrayContent("%PDF-1.4 synthetic MC"u8.ToArray());
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            form.Add(file, "file", "synthetic-mc.pdf");
            Assert.Equal(HttpStatusCode.Created, (await staff.PostAsync($"/api/hr/leave-requests/{withMc}/mc", form)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await Approve(withMc)).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.HrLeaveBalances.AsNoTracking().SingleAsync(item => item.StaffUserId == staffId);
        Assert.Equal(0m, saved.AnnualLeaveDays);
        Assert.Equal(13m, saved.MedicalLeaveDays);
        var leaves = await db.HrLeaveRequests.AsNoTracking().Where(item => item.StaffUserId == staffId).ToListAsync();
        Assert.Single(leaves, item => item.Type == HrLeaveType.AnnualLeave);
        Assert.Single(leaves, item => item.Type == HrLeaveType.UnpaidLeave);
        Assert.Equal(HrLeaveType.MedicalLeave, leaves.Single(item => item.Id == withMc).Type);
        Assert.All(leaves.Where(item => item.Id != withMc), item => Assert.Contains("without an MC", item.DecisionNotes));
        Assert.All(leaves, item => Assert.NotNull(item.ApprovedBy));
    }

    // The actual endpoints must serialize overlapping inserts and grandfathered approvals per employee.
    [HrPostgresFact]
    public async Task Leave_overlap_blocks_preview_submission_and_legacy_approval_without_double_deducting()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        var staffId = await LoginAsync(admin, staff);
        Task<HttpResponseMessage> Submit(string startDate, string endDate, string type = "AnnualLeave",
            string startSession = "AM", string endSession = "PM") =>
            staff.PostAsJsonAsync("/api/hr/leave-requests", new { staffUserId = staffId, startDate, endDate, startSession, endSession, type });
        Task<HttpResponseMessage> Decide(Guid id, string status = "Approved") =>
            admin.PutAsJsonAsync($"/api/hr/leave-requests/{id}/decision", new { status });
        var balance = new HrLeaveBalance { StaffUserId = staffId, AnnualLeaveDays = 10 };
        Assert.True((await admin.PutAsJsonAsync($"/api/hr/leave-balances/{staffId}", balance)).IsSuccessStatusCode);

        var submissions = await Task.WhenAll(Submit("2026-12-07", "2026-12-11"), Submit("2026-12-07", "2026-12-11"));
        using var submitted = Assert.Single(submissions, response => response.StatusCode == HttpStatusCode.Created);
        using var blocked = Assert.Single(submissions, response => response.StatusCode == HttpStatusCode.Conflict);
        using var submittedJson = JsonDocument.Parse(await submitted.Content.ReadAsStringAsync());
        var submittedId = submittedJson.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await Decide(submittedId)).StatusCode);

        using var preview = await staff.PostAsJsonAsync("/api/hr/leave-requests/preview",
            new { staffUserId = staffId, startDate = "2026-12-07", endDate = "2026-12-07" });
        Assert.Equal(HttpStatusCode.Conflict, preview.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Submit("2026-12-08", "2026-12-08", "MedicalLeave")).StatusCode);
        using var differentStaff = await admin.PostAsJsonAsync("/api/hr/leave-requests",
            new { type = "AnnualLeave", startDate = "2026-12-07", endDate = "2026-12-07" });
        Assert.Equal(HttpStatusCode.Created, differentStaff.StatusCode);

        using var morning = await Submit("2026-12-14", "2026-12-14", startSession: "AM", endSession: "AM");
        Assert.Equal(HttpStatusCode.Created, morning.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Submit("2026-12-14", "2026-12-14", "MedicalLeave", "AM", "AM")).StatusCode);
        using var afternoon = await Submit("2026-12-14", "2026-12-15", startSession: "PM", endSession: "AM");
        Assert.Equal(HttpStatusCode.Created, afternoon.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Submit("2026-12-15", "2026-12-15", endSession: "AM")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Submit("2026-12-15", "2026-12-15", startSession: "PM")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Submit("2026-12-16", "2026-12-16")).StatusCode);

        // Simulate pending overlaps saved before enforcement, including a request intersecting approved leave.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var first = new HrLeaveRequest { StaffUserId = staffId, StartDate = new(2026, 12, 21), EndDate = new(2026, 12, 21), Days = 1 };
        var second = first with { Id = Guid.NewGuid() };
        var alreadyCovered = first with { Id = Guid.NewGuid(), StartDate = new(2026, 12, 8), EndDate = new(2026, 12, 8) };
        var legacySessions = first with
        {
            Id = Guid.NewGuid(), StartDate = new(2026, 12, 17), EndDate = new(2026, 12, 18),
            StartSession = "pm", EndSession = "aM"
        };
        db.HrLeaveRequests.AddRange(first, second, alreadyCovered, legacySessions);
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Created, (await Submit("2026-12-17", "2026-12-17", endSession: "AM")).StatusCode);
        using var oppositeSessionPreview = await staff.PostAsJsonAsync("/api/hr/leave-requests/preview",
            new { staffUserId = staffId, startDate = "2026-12-18", endDate = "2026-12-18", startSession = "pm", endSession = "pm" });
        Assert.Equal(HttpStatusCode.OK, oppositeSessionPreview.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Submit("2026-12-18", "2026-12-18", endSession: "AM")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Decide(alreadyCovered.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.PutAsync($"/api/hr/leave-requests/{alreadyCovered.Id}/cancel", null)).StatusCode);
        var decisions = await Task.WhenAll(Decide(first.Id), Decide(second.Id));
        Assert.Single(decisions, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(decisions, response => response.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in decisions) response.Dispose();
        var pendingId = await db.HrLeaveRequests.AsNoTracking()
            .Where(request => (request.Id == first.Id || request.Id == second.Id) && request.Status == HrLeaveStatus.Pending)
            .Select(request => request.Id).SingleAsync();
        Assert.Equal(HttpStatusCode.OK, (await Decide(pendingId, "Rejected")).StatusCode);

        var saved = await db.HrLeaveBalances.AsNoTracking().SingleAsync(item => item.StaffUserId == staffId);
        var approvedDays = await db.HrLeaveRequests.AsNoTracking()
            .Where(request => request.StaffUserId == staffId && request.Status == HrLeaveStatus.Approved)
            .SumAsync(request => request.Days);
        Assert.Equal(10m - approvedDays, saved.AnnualLeaveDays);
        Assert.Equal(2, await db.HrLeaveRequests.CountAsync(request => request.StaffUserId == staffId && request.Status == HrLeaveStatus.Approved));

        using var morningJson = JsonDocument.Parse(await morning.Content.ReadAsStringAsync());
        using var afternoonJson = JsonDocument.Parse(await afternoon.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await Decide(morningJson.RootElement.GetProperty("id").GetGuid(), "Rejected")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.PutAsync($"/api/hr/leave-requests/{afternoonJson.RootElement.GetProperty("id").GetGuid()}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Submit("2026-12-14", "2026-12-14")).StatusCode);
    }

    // The shared calendar is an access boundary for leave decisions and private request details.
    [HrPostgresFact]
    public async Task Availability_calendar_decisions_are_opt_in_and_rejections_are_private()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        using var otherStaff = factory.CreateClient();
        var staffId = await LoginAsync(admin, staff);
        await CreateStaffAsync(admin, otherStaff, "other-worker@example.test");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var approvedLeave = new HrLeaveRequest
        {
            StaffUserId = staffId, Status = HrLeaveStatus.Approved, Type = HrLeaveType.MedicalLeave,
            StartDate = new(2026, 12, 7), EndDate = new(2026, 12, 7), EndSession = "AM", Days = 0.5m,
            Reason = "Synthetic private leave reason", DecisionNotes = "Synthetic private decision",
            MedicalCertificateDocumentId = Guid.NewGuid()
        };
        var rejectedLeave = approvedLeave with { Id = Guid.NewGuid(), Status = HrLeaveStatus.Rejected };
        var approvedTrip = new HrBusinessTrip
        {
            StaffUserId = staffId, Status = HrBusinessTripStatus.Approved,
            StartDate = new(2026, 12, 8), EndDate = new(2026, 12, 8),
            Location = "Synthetic private trip location", Purpose = "Synthetic private trip purpose"
        };
        var rejectedTrip = approvedTrip with { Id = Guid.NewGuid(), Status = HrBusinessTripStatus.Rejected };
        db.HrLeaveRequests.AddRange(approvedLeave, rejectedLeave,
            approvedLeave with { Id = Guid.NewGuid(), Status = HrLeaveStatus.Pending },
            approvedLeave with { Id = Guid.NewGuid(), Status = HrLeaveStatus.Cancelled });
        db.HrBusinessTrips.AddRange(approvedTrip, rejectedTrip,
            approvedTrip with { Id = Guid.NewGuid(), Status = HrBusinessTripStatus.Pending });
        await db.SaveChangesAsync();

        const string url = "/api/hr/availability-calendar?from=2026-12-07&to=2026-12-08";
        foreach (var client in new[] { admin, staff, otherStaff })
        {
            using var withDecisions = await client.GetFromJsonAsync<JsonDocument>(url + "&requestDecisions=true");
            var items = withDecisions!.RootElement.EnumerateArray().ToDictionary(item => item.GetProperty("requestId").GetGuid());
            Assert.Equal(client == otherStaff ? 2 : 4, items.Count);
            Assert.Equal("Approved", items[approvedLeave.Id].GetProperty("status").GetString());
            Assert.Equal("Approved", items[approvedTrip.Id].GetProperty("status").GetString());
            Assert.Equal("AM", items[approvedLeave.Id].GetProperty("endSession").GetString());
            if (client != otherStaff)
            {
                Assert.Equal("Rejected", items[rejectedLeave.Id].GetProperty("status").GetString());
                Assert.Equal("Rejected", items[rejectedTrip.Id].GetProperty("status").GetString());
            }
            foreach (var item in items.Values)
            {
                Assert.Equal(JsonValueKind.Null, item.GetProperty("location").ValueKind);
                Assert.Equal(JsonValueKind.Null, item.GetProperty("purpose").ValueKind);
                Assert.False(item.TryGetProperty("medicalCertificateDocumentId", out _));
                Assert.False(item.TryGetProperty("reason", out _));
                Assert.False(item.TryGetProperty("decisionNotes", out _));
            }

            using var withoutDecisions = await client.GetFromJsonAsync<JsonDocument>(url);
            var busyItems = withoutDecisions!.RootElement.EnumerateArray().ToDictionary(item => item.GetProperty("requestId").GetGuid());
            Assert.Equal(2, busyItems.Count);
            Assert.All(busyItems.Values, item => Assert.Equal("Busy", item.GetProperty("status").GetString()));
            Assert.Equal(client == otherStaff ? null : approvedLeave.Reason, busyItems[approvedLeave.Id].GetProperty("purpose").GetString());
            Assert.Equal(client == otherStaff ? null : approvedTrip.Purpose, busyItems[approvedTrip.Id].GetProperty("purpose").GetString());
            Assert.Equal(client == otherStaff ? null : approvedTrip.Location, busyItems[approvedTrip.Id].GetProperty("location").GetString());
        }
    }

    [HrPostgresFact]
    public async Task Calendar_projects_overlapping_approved_leave_once_per_employee_and_date()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        using var otherStaff = factory.CreateClient();
        var staffId = await LoginAsync(admin, staff);
        var otherStaffId = await CreateStaffAsync(admin, otherStaff, "second-calendar-worker@example.test");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var leave = new HrLeaveRequest
        {
            StaffUserId = staffId, Status = HrLeaveStatus.Approved, Type = HrLeaveType.MedicalLeave,
            StartDate = new(2026, 12, 7), EndDate = new(2026, 12, 11), Days = 5,
            Reason = "Synthetic private leave reason"
        };
        db.HrLeaveRequests.AddRange(
            leave,
            leave with { Id = Guid.NewGuid(), StartDate = new(2026, 12, 8), EndDate = new(2026, 12, 8) },
            leave with { Id = Guid.NewGuid(), StartDate = new(2026, 12, 11), EndDate = new(2026, 12, 13) },
            leave with { Id = Guid.NewGuid(), StartDate = new(2026, 12, 15), EndDate = new(2026, 12, 15) },
            leave with { Id = Guid.NewGuid(), StaffUserId = otherStaffId, StartDate = new(2026, 12, 10), EndDate = new(2026, 12, 10) },
            leave with { Id = Guid.NewGuid(), Status = HrLeaveStatus.Pending, StartDate = new(2026, 12, 14), EndDate = new(2026, 12, 14) });
        db.HrBusinessTrips.Add(new HrBusinessTrip
        {
            StaffUserId = staffId, Status = HrBusinessTripStatus.Approved,
            StartDate = new(2026, 12, 10), EndDate = new(2026, 12, 10)
        });
        await db.SaveChangesAsync();

        const string range = "?from=2026-12-08&to=2026-12-15";
        using var operations = await staff.GetFromJsonAsync<JsonDocument>("/api/operations-calendar" + range);
        var events = operations!.RootElement.EnumerateArray()
            .Where(item => item.GetProperty("kind").GetString() == "Busy")
            .ToArray();
        var leaves = events.Where(item => item.GetProperty("availabilityKind").GetString() == "Leave").ToArray();
        var dateRanges = leaves.Select(item => (item.GetProperty("startDate").GetString(), item.GetProperty("endDate").GetString()));
        Assert.Equal([("2026-12-08", "2026-12-13"), ("2026-12-10", "2026-12-10"), ("2026-12-15", "2026-12-15")], dateRanges);
        Assert.All(leaves, item =>
        {
            Assert.Equal("Synthetic leave worker", item.GetProperty("title").GetString());
            Assert.Equal(JsonValueKind.Null, item.GetProperty("description").ValueKind);
            Assert.False(item.TryGetProperty("reason", out _));
            Assert.False(item.TryGetProperty("staffUserId", out _));
        });
        Assert.Single(events, item => item.GetProperty("availabilityKind").GetString() == "BusinessTrip");

        using var bossCalendar = await admin.GetFromJsonAsync<JsonDocument>("/api/hr/boss-calendar" + range);
        var days = bossCalendar!.RootElement.EnumerateArray()
            .Select(item => (Staff: item.GetProperty("staffUserId").GetString(), Date: item.GetProperty("date").GetString()))
            .ToArray();
        Assert.Equal(8, days.Length);
        Assert.Equal(8, days.Distinct().Count());
        Assert.Contains((staffId, "2026-12-08"), days);
        Assert.Contains((staffId, "2026-12-10"), days);
        Assert.Contains((otherStaffId, "2026-12-10"), days);
        Assert.DoesNotContain(days, day => day.Date == "2026-12-14");
        Assert.Equal(6, await db.HrLeaveRequests.CountAsync());
    }

    // Concurrent requests, roster authorization and an atomic exchange must hold against the actual database.
    [HrPostgresFact]
    public async Task Office_admin_roster_rotates_around_holidays_and_preserves_authorized_rest_days()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var firstStaff = factory.CreateClient();
        using var secondStaff = factory.CreateClient();
        using var anonymous = factory.CreateClient();
        var firstId = await LoginAsync(admin, firstStaff);
        var secondId = await CreateStaffAsync(admin, secondStaff, "duty-second@example.test");
        const string endpoint = "/api/hr/office-admin-duty";
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        var sunday = today.AddDays(7 - (int)today.DayOfWeek);
        var skippedSunday = sunday.AddDays(7);
        var end = sunday.AddDays(21);
        var range = $"{endpoint}?from={today.AddDays(-1):yyyy-MM-dd}&to={end:yyyy-MM-dd}";

        using (var response = await anonymous.GetAsync(range))
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using (var response = await firstStaff.PutAsJsonAsync($"{endpoint}/roster/{firstId}", new { included = true }))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        foreach (var id in new[] { firstId, secondId })
        {
            using var response = await admin.PutAsJsonAsync($"{endpoint}/roster/{id}", new { included = true });
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var testDates = await db.HrPublicHolidays.AsNoTracking().Where(item => item.StateCode == "JHR" && item.Date >= sunday && item.Date <= end).ToListAsync();
        foreach (var existing in testDates) db.HrPublicHolidays.Remove(existing);
        await db.SaveChangesAsync();
        var firstTuesday = sunday.AddDays(2);
        db.HrPublicHolidays.AddRange(
            new HrPublicHoliday { Date = skippedSunday, Year = skippedSunday.Year, Name = "Synthetic Sunday holiday" },
            new HrPublicHoliday { Date = firstTuesday, Year = firstTuesday.Year, Name = "Synthetic rest-week holiday" },
            new HrPublicHoliday { Date = end, Year = end.Year, StateCode = "OTHER", Name = "Synthetic other-state holiday" });
        await db.SaveChangesAsync();

        Task<HttpResponseMessage> Generate(HttpClient client, DateOnly? from = null, DateOnly? to = null) =>
            client.PostAsJsonAsync($"{endpoint}/generate", new { startDate = from ?? sunday, endDate = to ?? end });
        using (var response = await Generate(secondStaff))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var existingSunday = sunday.AddDays(14);
        using (var response = await Generate(admin, existingSunday, existingSunday))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var counts = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            using var response = await Generate(admin);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(skippedSunday.ToString("yyyy-MM-dd"), Assert.Single(json.RootElement.GetProperty("skippedHolidayDates").EnumerateArray()).GetString());
            Assert.Empty(json.RootElement.GetProperty("uncoveredDates").EnumerateArray());
            return json.RootElement.GetProperty("created").GetInt32();
        }));
        Assert.Equal(new[] { 0, 2 }, counts.Order());

        var duties = await db.HrOfficeAdminDuties.AsNoTracking().OrderBy(item => item.SundayDate).ToListAsync();
        Assert.Equal(new[] { sunday, sunday.AddDays(14), end }, duties.Select(item => item.SundayDate));
        Assert.NotEqual(duties[0].StaffUserId, duties[1].StaffUserId);
        Assert.Equal(duties[0].StaffUserId, duties[2].StaffUserId);

        var firstDuty = duties[0];
        var secondDuty = duties[1];
        var owner = firstDuty.StaffUserId == firstId ? firstStaff : secondStaff;
        var other = firstDuty.StaffUserId == firstId ? secondStaff : firstStaff;
        var firstWednesday = sunday.AddDays(3);
        db.HrWorkSchedules.Add(new HrWorkSchedule
        {
            StaffUserId = firstDuty.StaffUserId,
            AttendanceDate = firstWednesday,
            StartAt = firstWednesday.ToDateTime(new TimeOnly(1, 0), DateTimeKind.Utc),
            EndAt = firstWednesday.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc)
        });
        await db.SaveChangesAsync();

        using (var calendar = JsonDocument.Parse(await owner.GetStringAsync(range)))
        {
            Assert.Empty(calendar.RootElement.GetProperty("rosterCandidates").EnumerateArray());
            Assert.All(calendar.RootElement.GetProperty("memberships").EnumerateArray(),
                member => Assert.Equal(today.ToString("yyyy-MM-dd"), member.GetProperty("activeFrom").GetString()));
            var selectedDuty = calendar.RootElement.GetProperty("duties")[0];
            Assert.Equal(new[] { sunday.AddDays(4), sunday.AddDays(5), sunday.AddDays(6) }.Select(item => item.ToString("yyyy-MM-dd")),
                selectedDuty.GetProperty("eligibleRestDates").EnumerateArray().Select(item => item.GetString()));
            Assert.Empty(calendar.RootElement.GetProperty("duties")[1].GetProperty("eligibleRestDates").EnumerateArray());
        }

        // The personal summary is independent of the visible month and never uses another employee's duty.
        var narrowRange = $"{endpoint}?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";
        using (var calendar = JsonDocument.Parse(await owner.GetStringAsync(narrowRange)))
        {
            var personalDuty = calendar.RootElement.GetProperty("nextPersonalDuty");
            Assert.Equal(firstDuty.Id, personalDuty.GetProperty("id").GetGuid());
            Assert.Equal(new[] { sunday.AddDays(4), sunday.AddDays(5), sunday.AddDays(6) }.Select(item => item.ToString("yyyy-MM-dd")),
                personalDuty.GetProperty("eligibleRestDates").EnumerateArray().Select(item => item.GetString()));
        }
        using (var calendar = JsonDocument.Parse(await other.GetStringAsync(narrowRange)))
            Assert.Equal(secondDuty.Id, calendar.RootElement.GetProperty("nextPersonalDuty").GetProperty("id").GetGuid());
        using (var calendar = JsonDocument.Parse(await admin.GetStringAsync(narrowRange)))
            Assert.Equal(JsonValueKind.Null, calendar.RootElement.GetProperty("nextPersonalDuty").ValueKind);

        Task<HttpResponseMessage> SetRest(HttpClient client, DateOnly restDate) =>
            client.PutAsJsonAsync($"{endpoint}/duties/{firstDuty.Id}/rest-day", new { restDate });
        using (var response = await SetRest(other, sunday.AddDays(4)))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        foreach (var invalid in new[] { sunday.AddDays(1), firstTuesday, firstWednesday, sunday.AddDays(7) })
        {
            using var response = await SetRest(owner, invalid);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        }
        var selectedRest = sunday.AddDays(4);
        using (var response = await SetRest(owner, selectedRest))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var calendar = JsonDocument.Parse(await owner.GetStringAsync(narrowRange)))
            Assert.Equal(selectedRest.ToString("yyyy-MM-dd"), calendar.RootElement.GetProperty("nextPersonalDuty").GetProperty("restDate").GetString());
        using (var operations = JsonDocument.Parse(await owner.GetStringAsync(
            $"/api/operations-calendar?from={selectedRest:yyyy-MM-dd}&to={selectedRest:yyyy-MM-dd}")))
        {
            var sharedRest = Assert.Single(operations.RootElement.EnumerateArray(),
                item => item.GetProperty("availabilityKind").GetString() == "CompensatoryRest");
            Assert.Equal(selectedRest.ToString("yyyy-MM-dd"), sharedRest.GetProperty("startDate").GetString());
        }

        var exchangePath = $"{endpoint}/duties/{firstDuty.Id}/exchange";
        var exchange = new { otherDutyId = secondDuty.Id, expectedStaffUserId = firstDuty.StaffUserId, expectedOtherStaffUserId = secondDuty.StaffUserId };
        using (var response = await owner.PutAsJsonAsync(exchangePath, exchange))
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        foreach (var response in await Task.WhenAll(admin.PutAsJsonAsync(exchangePath, exchange), admin.PutAsJsonAsync(exchangePath, exchange)))
        {
            using (response) Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        var exchanged = await db.HrOfficeAdminDuties.AsNoTracking().OrderBy(item => item.SundayDate).ToListAsync();
        Assert.Equal(secondDuty.StaffUserId, exchanged[0].StaffUserId);
        Assert.Equal(firstDuty.StaffUserId, exchanged[1].StaffUserId);
        Assert.Null(exchanged[0].RestDate);

        db.HrPublicHolidays.Add(new HrPublicHoliday { Date = sunday, Year = sunday.Year, Name = "Synthetic holiday announced later" });
        await db.SaveChangesAsync();
        using (var calendar = JsonDocument.Parse(await other.GetStringAsync(narrowRange)))
            Assert.Equal(JsonValueKind.Null, calendar.RootElement.GetProperty("nextPersonalDuty").ValueKind);
        using (var response = await Generate(admin))
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(0, json.RootElement.GetProperty("created").GetInt32());
            Assert.Equal(new[] { sunday, skippedSunday }.Select(item => item.ToString("yyyy-MM-dd")),
                json.RootElement.GetProperty("skippedHolidayDates").EnumerateArray().Select(item => item.GetString()));
        }
        using (var calendar = JsonDocument.Parse(await admin.GetStringAsync(range)))
            Assert.True(calendar.RootElement.GetProperty("duties")[0].GetProperty("isHoliday").GetBoolean());
        using (var operations = JsonDocument.Parse(await admin.GetStringAsync(
            $"/api/operations-calendar?from={sunday:yyyy-MM-dd}&to={sunday:yyyy-MM-dd}")))
            Assert.DoesNotContain(operations.RootElement.EnumerateArray(), item => item.GetProperty("kind").GetString() == "OfficeAdminDuty");
        var uncoveredSunday = end.AddDays(14);
        var nextSunday = end.AddDays(7);
        var extraHolidays = await db.HrPublicHolidays.Where(item => item.StateCode == "JHR"
            && item.Date >= nextSunday && item.Date <= uncoveredSunday.AddDays(6)).ToListAsync();
        db.HrPublicHolidays.RemoveRange(extraHolidays);
        db.HrBusinessTrips.Add(new HrBusinessTrip
        {
            StaffUserId = secondDuty.StaffUserId,
            StartDate = nextSunday.AddDays(2),
            EndDate = nextSunday.AddDays(6),
            Status = HrBusinessTripStatus.Approved
        });
        foreach (var id in new[] { firstId, secondId })
        {
            db.HrBusinessTrips.Add(new HrBusinessTrip
            {
                StaffUserId = id,
                StartDate = uncoveredSunday.AddDays(2),
                EndDate = uncoveredSunday.AddDays(6),
                Status = HrBusinessTripStatus.Approved
            });
        }
        await db.SaveChangesAsync();
        using (var response = await Generate(admin, nextSunday, uncoveredSunday))
        {
            using var outcome = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(1, outcome.RootElement.GetProperty("created").GetInt32());
            Assert.Equal(uncoveredSunday.ToString("yyyy-MM-dd"),
                Assert.Single(outcome.RootElement.GetProperty("uncoveredDates").EnumerateArray()).GetString());
        }
        var extraDuty = await db.HrOfficeAdminDuties.AsNoTracking().SingleAsync(item => item.SundayDate == nextSunday);
        Assert.Equal(firstDuty.StaffUserId, extraDuty.StaffUserId);

        var earlierMember = await db.HrOfficeAdminMemberships.SingleAsync(item => item.StaffUserId == firstDuty.StaffUserId);
        db.Entry(earlierMember).CurrentValues.SetValues(earlierMember with { ActiveFrom = today.AddDays(-2) });
        await db.SaveChangesAsync();
        using (var response = await admin.PutAsJsonAsync($"{endpoint}/roster/{firstDuty.StaffUserId}", new { included = false }))
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using (var calendar = JsonDocument.Parse(await admin.GetStringAsync(range)))
        {
            var membership = Assert.Single(calendar.RootElement.GetProperty("memberships").EnumerateArray(),
                item => item.GetProperty("staffUserId").GetString() == firstDuty.StaffUserId);
            Assert.Equal(today.AddDays(-1).ToString("yyyy-MM-dd"), membership.GetProperty("activeThrough").GetString());
            Assert.True(calendar.RootElement.GetProperty("duties")[1].GetProperty("assignmentConflicts").GetBoolean());
        }
        var disabled = await db.Users.SingleAsync(item => item.Id == secondDuty.StaffUserId);
        disabled.LockoutEnd = DateTimeOffset.UtcNow.AddDays(30);
        await db.SaveChangesAsync();
        using (var calendar = JsonDocument.Parse(await admin.GetStringAsync(range)))
        {
            var member = Assert.Single(calendar.RootElement.GetProperty("roster").EnumerateArray());
            Assert.Equal(secondDuty.StaffUserId, member.GetProperty("staffUserId").GetString());
            Assert.False(member.GetProperty("isActive").GetBoolean());
            Assert.DoesNotContain(calendar.RootElement.GetProperty("rosterCandidates").EnumerateArray(),
                candidate => candidate.GetProperty("staffUserId").GetString() == secondDuty.StaffUserId);
        }
        using (var response = await admin.PutAsJsonAsync($"{endpoint}/roster/{secondDuty.StaffUserId}", new { included = false }))
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await db.HrAttendanceRecords.ToListAsync());
        Assert.Single(await db.HrWorkSchedules.ToListAsync());
    }


    private static async Task<HrFactory> CreateFactoryAsync()
    {
        var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(config.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", config.Database);
        // Retain the synthetic database for inspection; never reset an existing database.
        var database = "hr_leave_check_" + Guid.NewGuid().ToString("N");
        await using (var connection = new NpgsqlConnection(config.ConnectionString))
        {
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection);
            await create.ExecuteNonQueryAsync();
        }
        config.Database = database;
        return new HrFactory(config.ConnectionString);
    }

    private static async Task<string> LoginAsync(HttpClient admin, HttpClient staff)
    {
        Assert.True((await admin.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email = "hr-admin@example.test", password = "Synthetic-CI-123!" })).IsSuccessStatusCode);
        return await CreateStaffAsync(admin, staff, "leave-worker@example.test");
    }

    private static async Task<string> CreateStaffAsync(HttpClient admin, HttpClient staff, string email)
    {
        using var staffResponse = await admin.PostAsJsonAsync("/api/admin/users", new { email, displayName = "Synthetic leave worker", password = "Synthetic-CI-123!", role = "Sales" });
        Assert.Equal(HttpStatusCode.Created, staffResponse.StatusCode);
        using var staffJson = JsonDocument.Parse(await staffResponse.Content.ReadAsStringAsync());
        Assert.True((await staff.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = "Synthetic-CI-123!" })).IsSuccessStatusCode);
        return staffJson.RootElement.GetProperty("id").GetString()!;
    }

    private sealed class HrFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("SeedData:Enabled", "true");
            builder.UseSetting("SeedAdmin:Email", "hr-admin@example.test");
            builder.UseSetting("SeedAdmin:Password", "Synthetic-CI-123!");
            builder.UseSetting("Worker:Enabled", "false");
            builder.UseSetting("WhatsApp:SendingEnabled", "false");
            builder.UseSetting("WhatsApp:CaptureEnabled", "false");
            builder.ConfigureLogging(logging => logging.ClearProviders());
        }
    }

    private sealed class HrPostgresFactAttribute : FactAttribute
    {
        public HrPostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")))
                Skip = "Set WHATSAPP_TEST_POSTGRES to an isolated local whatsapp_ci database.";
        }
    }
}
