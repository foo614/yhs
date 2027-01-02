using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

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

    [Fact]
    public void Rest_day_changes_keep_earlier_weekends_and_earned_rest()
    {
        var user = new AppUser();
        var saturday = new DateOnly(2027, 1, 2);
        WeeklyHours.SetSchedule(user, "SundayOff", "SaturdayOff", saturday.AddDays(2));
        var dates = WeeklyHours.WorkingDates(saturday, saturday.AddDays(8), [], "SaturdayOff",
            user.ScheduleHistoryJson, [saturday.AddDays(3)]);
        Assert.Contains(saturday, dates);
        Assert.DoesNotContain(saturday.AddDays(1), dates);
        Assert.DoesNotContain(saturday.AddDays(3), dates);
        Assert.DoesNotContain(saturday.AddDays(7), dates);
        Assert.Contains(saturday.AddDays(8), dates);
    }

    // A fixed day must survive reload and must never grant shift or role access.
    [HrPostgresFact]
    public async Task Weekly_schedule_is_self_scoped_and_replaces_sunday_rotation()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        var id = await LoginAsync(admin, staff);
        const string endpoint = "/api/hr/weekly-schedules";
        using var rotation = JsonDocument.Parse(await staff.GetStringAsync(endpoint));
        Assert.Equal("BrokerRotation", Assert.Single(rotation.RootElement.EnumerateArray()).GetProperty("workSchedule").GetString());
        var fixedDay = new { workSchedule = "SaturdayOff" };
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsJsonAsync($"{endpoint}/{id}", fixedDay)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"{endpoint}/{id}", fixedDay)).StatusCode);
        (await admin.PutAsJsonAsync($"/api/admin/users/{id}/roles", new { roles = new[] { "OfficeAdmin", "Loan" } })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/admin/users/{id}", new { displayName = "Worker", workSchedule = "BrokerRotation" })).StatusCode);
        (await admin.PutAsJsonAsync($"{endpoint}/{id}", fixedDay)).EnsureSuccessStatusCode();
        using var saved = JsonDocument.Parse(await admin.GetStringAsync(endpoint));
        Assert.Equal("SaturdayOff", saved.RootElement.EnumerateArray().Single(row => row.GetProperty("staffUserId").GetString() == id).GetProperty("workSchedule").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/hr/office-admin-duty/roster/{id}", new { included = true })).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await HrBrokerSwaps.Rotation(db).AnyAsync(user => user.Id == id));
        // Model a fixed schedule already in force on the transition date regardless of the test clock.
        (await db.Users.SingleAsync(user => user.Id == id)).ScheduleHistoryJson = null;
        var earned = new DateOnly(2026, 12, 15);
        db.HrOfficeAdminDuties.Add(new HrOfficeAdminDuty { SundayDate = earned.AddDays(-2), StaffUserId = id, RestDate = earned });
        await db.SaveChangesAsync();
        Assert.Equal(0m, (await HrLeaveCalculationService.CalculateAsync(db, id, earned, earned, "AM", "PM")).Days);
        var saturday = new DateOnly(2099, 1, 3);
        Assert.Equal(0m, (await HrLeaveCalculationService.CalculateAsync(db, id, saturday, saturday, "AM", "PM")).Days);
        Assert.Equal(1m, (await HrLeaveCalculationService.CalculateAsync(db, id, saturday.AddDays(1), saturday.AddDays(1), "AM", "PM")).Days);
    }

    // Only the owner may claim time and only a different Boss Admin can change approved totals.
    [HrPostgresFact]
    public async Task Monthly_minutes_require_independent_review_and_exclude_broker_claims()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        var id = await LoginAsync(admin, staff);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var date = HrBusinessClock.Today().AddDays(-1);
        DateTime At(int h, int m) => date.ToDateTime(new TimeOnly(h, m), DateTimeKind.Utc);
        var punch = new HrAttendanceRecord { StaffUserId = id, AttendanceDate = date, EmploymentCategory = "OfficeAdmin",
            CheckInAt = At(2, 1), CheckOutAt = At(11, 30), Status = HrAttendanceStatus.Late };
        var broker = punch with { Id = Guid.NewGuid(), EmploymentCategory = "Broker", AttendanceDate = date.AddDays(-1),
            CheckInAt = At(2, 1).AddDays(-1), CheckOutAt = At(11, 30).AddDays(-1) };
        db.HrAttendanceRecords.AddRange(punch, broker);
        await db.SaveChangesAsync();
        const string root = "/api/hr/attendance-minutes";
        var url = $"{root}/{punch.Id}";
        var claim = new { action = "ClaimOt", version = 0, minutes = 60, reason = "handover" };
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync($"{root}/{broker.Id}", claim)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsJsonAsync(url, claim)).StatusCode);
        (await staff.PostAsJsonAsync(url, claim)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync(url, claim)).StatusCode);
        var approve = new { action = "ApproveOt", version = 1 };
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync(url, approve)).StatusCode);
        (await admin.PostAsJsonAsync(url, approve)).EnsureSuccessStatusCode();
        (await staff.PostAsJsonAsync(url, new { action = "ManualBreak", version = 2, breakStart = At(4,0), breakEnd = At(5,16), reason = "missed punch" })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync(url, new { action = "ApproveBreak", version = 3 })).EnsureSuccessStatusCode();
        using var result = JsonDocument.Parse(await staff.GetStringAsync($"{root}?month={date:yyyy-MM}"));
        Assert.Equal(47, result.RootElement.GetProperty("lateMinutes").GetInt32());
        Assert.Equal(60, result.RootElement.GetProperty("approvedOtMinutes").GetInt32());
    }

    // Missing lunch blocks checkout until a staff member accounts for the exception.
    [HrPostgresFact]
    public async Task Checkout_requires_lunch_or_a_reason_before_redeeming_qr()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        var id = await LoginAsync(admin, staff);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var start = DateTime.UtcNow.AddMinutes(-5);
        var punch = new HrAttendanceRecord { StaffUserId = id, AttendanceDate = HrWorkflowRules.LocalDate(start),
            EmploymentCategory = "Broker", CheckInAt = start, Status = HrAttendanceStatus.Present };
        db.HrAttendanceNetworks.Add(new HrAttendanceNetwork { Label = "Test", Cidr = "127.0.0.1/32" });
        db.HrAttendanceRecords.Add(punch);
        await db.SaveChangesAsync();
        using var challenge = await admin.PostAsJsonAsync("/api/hr/attendance/qr/challenges", new {});
        using var json = JsonDocument.Parse(await challenge.Content.ReadAsStringAsync());
        var checkout = new { token = json.RootElement.GetProperty("token").GetString(), action = "CheckOut", confirmEarly = true, reason = "half day" };
        const string redeem = "/api/hr/attendance/qr/redeem";
        const string office = "/api/hr/attendance/check-out";
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync(office, checkout)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync(redeem, checkout)).StatusCode);
        var url = $"/api/hr/attendance-minutes/{punch.Id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await staff.PostAsJsonAsync(url, new { action = "NoBreak", version = 0 })).StatusCode);
        (await staff.PostAsJsonAsync(url, new { action = "NoBreak", version = 0, reason = "half day" })).EnsureSuccessStatusCode();
        (await staff.PostAsJsonAsync(redeem, checkout)).EnsureSuccessStatusCode();
        var second = punch with { Id = Guid.NewGuid(), CheckInAt = DateTime.UtcNow };
        db.HrAttendanceRecords.Add(second);
        await db.SaveChangesAsync();
        (await staff.PostAsJsonAsync($"/api/hr/attendance-minutes/{second.Id}", new { action = "StartBreak", version = 0 })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync(office, checkout)).StatusCode);
        (await staff.PostAsJsonAsync($"/api/hr/attendance-minutes/{second.Id}", new { action = "EndBreak", version = 1 })).EnsureSuccessStatusCode();
        (await staff.PostAsJsonAsync(office, checkout)).EnsureSuccessStatusCode();
    }

    [HrPostgresFact]
    public async Task Statutory_preview_requires_eligibility_rechecks_amounts_and_preserves_manual_pcb()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        var id = await LoginAsync(admin, staff);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var period = new HrPayPeriod { Name = "QA December", StartDate = new(2026, 12, 1), EndDate = new(2026, 12, 31) };
        var slip = new HrPayslip { StaffUserId = id, PayPeriodId = period.Id, Status = HrPayslipStatus.Draft,
            GrossPay = 2600m, UnpaidLeaveDeduction = 100m, ManualDeductions = 10m };
        db.AddRange(period, slip);
        await db.SaveChangesAsync();
        var url = $"/api/hr/payslips/{slip.Id}/statutory";
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(url + "-preview")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(url + "-preview")).StatusCode);
        var profile = new HrPayrollProfile { StaffUserId = id, MonthlyBaseSalary = 2600m, StandardMalaysianContributions = true };
        (await admin.PutAsJsonAsync($"/api/hr/payroll-profiles/{id}", profile)).EnsureSuccessStatusCode();
        var preview = await admin.GetFromJsonAsync<HrContributionPreview>(url + "-preview");
        Assert.NotNull(preview);
        Assert.Equal(2500m, preview.EpfWages);
        Assert.Equal(2500m, preview.SocsoWages);
        var input = new HrStatutoryInput(slip.Version, 275m, 325m, 30.60m, 42.85m, 4.90m, 4.90m, 12m, preview.Reference, EligibilityConfirmed: true);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, input with { EligibilityConfirmed = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, input with { Pcb = null })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(url, input with { EmployerSocso = 42.80m })).StatusCode);
        (await admin.PutAsJsonAsync(url, input)).EnsureSuccessStatusCode();
        var saved = await db.HrPayslips.AsNoTracking().SingleAsync(x => x.Id == slip.Id);
        Assert.Equal(2167.50m, saved.NetPay);
        Assert.Equal(12m, saved.Pcb);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(url, input)).StatusCode);
        var (overtime, _) = await HrContributionPreview.CalculateAsync(db, slip with { OvertimePay = 100m });
        Assert.Equal(2400m, overtime!.EpfWages);
        Assert.Equal(2500m, overtime.SocsoWages);
        Assert.Null((await HrContributionPreview.CalculateAsync(db, slip with { Bonus = 100m })).Preview);
        Assert.Null((await HrContributionPreview.CalculateAsync(db, slip with { Status = HrPayslipStatus.Published })).Preview);
        (await admin.PutAsJsonAsync($"/api/hr/payroll-profiles/{id}", profile with { StandardMalaysianContributions = false })).EnsureSuccessStatusCode();
        Assert.NotNull(await HrContributionPreview.CheckAsync(db, saved with { Status = HrPayslipStatus.PendingBoss }, input));
    }

    // Retiring hourly setup must not silently convert a legacy employee or change the stored rate.
    [HrPostgresFact]
    public async Task Payroll_setup_accepts_monthly_only_and_preserves_legacy_profiles()
    {
        await using var factory = await CreateFactoryAsync();
        using var admin = factory.CreateClient();
        using var staff = factory.CreateClient();
        var id = await LoginAsync(admin, staff);
        var url = $"/api/hr/payroll-profiles/{id}";
        var monthly = new HrPayrollProfile { StaffUserId = id, EmploymentType = HrEmploymentType.Monthly, MonthlyBaseSalary = 2200m };
        var legacy = monthly with { EmploymentType = HrEmploymentType.Hourly, HourlyRate = 15m };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, legacy)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, monthly with { HourlyRate = 15m })).StatusCode);
        (await admin.PutAsJsonAsync(url, monthly)).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var saved = await db.HrPayrollProfiles.SingleAsync(row => row.StaffUserId == id);
        db.Entry(saved).CurrentValues.SetValues(saved with { EmploymentType = HrEmploymentType.Hourly, HourlyRate = 15m });
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(url, monthly)).StatusCode);
        await db.Entry(saved).ReloadAsync();
        Assert.Equal(15m, saved.HourlyRate);
        Assert.Equal(HrEmploymentType.Hourly, saved.EmploymentType);
    }

    [HrPostgresFact]
    public async Task Payroll_migration_moves_only_pending_finance_once()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateClient();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(factory.DatabaseConnection).Options);
        var period = Guid.NewGuid();
        var slips = Enum.GetValues<HrPayslipStatus>().Select(status => new HrPayslip
        {
            StaffUserId = status.ToString(), PayPeriodId = period, Status = status, Version = 4, GeneratedAt = DateTime.UnixEpoch,
            PreparedBy = "hr", SubmittedBy = "submitter", NetPay = 1234.56m
        }).ToArray();
        db.HrPayslips.AddRange(slips);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await SeedData.EnsureHrSchemaAsync(db);
        await SeedData.EnsureHrSchemaAsync(db);
        foreach (var slip in slips)
        {
            var saved = await db.HrPayslips.SingleAsync(x => x.Id == slip.Id);
            Assert.Equal(slip.Status == HrPayslipStatus.PendingFinance
                ? slip with { Status = HrPayslipStatus.PendingBoss, Version = 5 } : slip, saved);
        }
    }

    // Reproduce the deployment deadlock: DDL holds Vehicles and waits for PaymentRecords,
    // while another transaction holds PaymentRecords and needs Vehicles.
    [HrPostgresFact]
    public async Task Delivery_schema_recovers_from_a_real_postgres_deadlock()
    {
        await using var factory = await CreateFactoryAsync();
        using var client = factory.CreateClient();
        await using var peer = new NpgsqlConnection(factory.DatabaseConnection);
        await peer.OpenAsync();
        var errors = new List<string>();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(factory.DatabaseConnection)
            .LogTo(errors.Add, [Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.CommandError]).Options;
        await using var db = new AppDbContext(options);
        await db.Database.OpenConnectionAsync();
        var pid = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        await using var transaction = await peer.BeginTransactionAsync();
        await using var command = peer.CreateCommand();
        command.CommandText = """LOCK TABLE "PaymentRecords" IN ACCESS EXCLUSIVE MODE""";
        await command.ExecuteNonQueryAsync();
        var startup = SeedData.EnsureDeliveryWorkboardSchemaAsync(db);
        command.CommandText = $"SELECT pg_backend_pid() = ANY(pg_blocking_pids({pid}))";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!(bool)(await command.ExecuteScalarAsync(timeout.Token))!)
            await Task.Delay(20, timeout.Token);
        // The first waiter detects the cycle and PostgreSQL aborts its batch.
        command.CommandText = """LOCK TABLE "Vehicles" IN ACCESS SHARE MODE""";
        await command.ExecuteNonQueryAsync(timeout.Token);
        await transaction.RollbackAsync();
        await startup.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Single(errors);
    }

    // Two processes starting together must wait before even the first schema statement.
    [HrPostgresFact]
    public async Task Startup_serializes_seed_and_schema_only_hosts_and_releases_on_rollback()
    {
        await using var api = await CreateFactoryAsync();
        await using var worker = new HrFactory(api.DatabaseConnection, worker: true);
        await using var observer = new NpgsqlConnection(api.DatabaseConnection);
        await observer.OpenAsync();
        await using var holder = await observer.BeginTransactionAsync();
        await using var gate = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended('ysheng-startup-schema', 0))", observer);
        await gate.ExecuteNonQueryAsync();
        var starts = Task.WhenAll(Task.Run(() => api.CreateClient()), Task.Run(() => worker.CreateClient()));
        var waiting = 0;
        try
        {
            await using var count = new NpgsqlCommand("""
                SELECT count(*)::int FROM pg_locks
                WHERE locktype = 'advisory' AND NOT granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                """, observer);
            for (var attempt = 0; attempt < 100 && waiting != 2 && !starts.IsCompleted; attempt++)
            {
                await Task.Delay(100);
                waiting = (int)(await count.ExecuteScalarAsync())!;
            }
        }
        finally
        {
            await holder.RollbackAsync();
        }
        foreach (var client in await starts.WaitAsync(TimeSpan.FromMinutes(1))) client.Dispose();
        Assert.Equal(2, waiting);
        Assert.Equal(0, (int)(await new NpgsqlCommand("SELECT count(*)::int FROM pg_locks WHERE locktype = 'advisory' AND database = (SELECT oid FROM pg_database WHERE datname = current_database())", observer).ExecuteScalarAsync())!);
    }

    // A new installation may have no target database until both hosts start.
    [HrPostgresFact]
    public async Task Startup_can_create_an_absent_database_concurrently()
    {
        var config = LocalTestDatabase();
        await using var api = new HrFactory(config.ConnectionString);
        await using var worker = new HrFactory(config.ConnectionString, worker: true);
        var clients = await Task.WhenAll(Task.Run(() => api.CreateClient()), Task.Run(() => worker.CreateClient()))
            .WaitAsync(TimeSpan.FromMinutes(1));
        foreach (var client in clients) client.Dispose();
        using var scope = api.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Roles.AnyAsync(role => role.Name == "OfficeAdmin"));
    }

    private static NpgsqlConnectionStringBuilder LocalTestDatabase()
    {
        var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")) { Pooling = false };
        Assert.Contains(config.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Equal("whatsapp_ci", config.Database);
        // Retain the synthetic database for inspection; never reset an existing database.
        config.Database = "hr_leave_check_" + Guid.NewGuid().ToString("N");
        return config;
    }

    private static async Task<HrFactory> CreateFactoryAsync()
    {
        var config = LocalTestDatabase();
        var database = config.Database;
        config.Database = "whatsapp_ci";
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

    private sealed class LocalOffice : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, run) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Loopback;
                await run();
            });
            next(app);
        };
    }

    private sealed class HrFactory(string connectionString, bool worker = false) : WebApplicationFactory<Program>
    {
        public string DatabaseConnection => connectionString;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, LocalOffice>());
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("SeedData:Enabled", "true");
            builder.UseSetting("SeedAdmin:Email", "hr-admin@example.test");
            builder.UseSetting("SeedAdmin:Password", "Synthetic-CI-123!");
            builder.UseSetting("Worker:Enabled", worker.ToString());
            if (worker)
            {
                // Run the real worker path without fetching external holiday or social data.
                builder.ConfigureTestServices(services =>
                {
                    foreach (var descriptor in services.Where(item => item.ImplementationType == typeof(JohorPublicHolidayImportWorker)
                        || item.ImplementationType == typeof(FacebookReelSyncWorker)).ToArray())
                        services.Remove(descriptor);
                });
            }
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
