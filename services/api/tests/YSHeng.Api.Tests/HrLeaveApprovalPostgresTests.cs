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
