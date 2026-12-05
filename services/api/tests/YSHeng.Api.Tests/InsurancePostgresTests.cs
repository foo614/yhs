using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class InsurancePostgresTests
{
    // API and worker can create the new tables together on the first production start.
    // PostgreSQL CREATE TABLE IF NOT EXISTS alone does not serialize catalog insertion.
    [InsurancePostgresFact]
    public async Task Concurrent_first_startups_create_schema_without_catalog_conflicts()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await using var app = await CreateIsolatedAppAsync(new SchemaCreationBarrier());
            await Task.WhenAll(InsuranceSchema.EnsureAsync(app), InsuranceSchema.EnsureAsync(app))
                .WaitAsync(TimeSpan.FromSeconds(20));
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Empty(await db.InsuranceCases.AsNoTracking().ToListAsync());
            Assert.Empty(await db.InsuranceReceipts.AsNoTracking().ToListAsync());
            Assert.Empty(await db.InsuranceInsurerPayments.AsNoTracking().ToListAsync());
            Assert.Empty(await db.InsuranceAttachments.AsNoTracking().ToListAsync());
        }
    }

    // Real PostgreSQL coverage prevents schema/parameter type failures hidden by SQLite.
    [InsurancePostgresFact]
    public async Task Startup_schema_is_idempotent_and_preserves_standalone_records()
    {
        await using var app = await CreateIsolatedAppAsync();
        await InsuranceSchema.EnsureAsync(app);
        var item = Case();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.InsuranceCases.Add(item);
            await db.SaveChangesAsync();
        }

        await InsuranceSchema.EnsureAsync(app);
        using var read = app.Services.CreateScope();
        var persisted = await read.ServiceProvider.GetRequiredService<AppDbContext>().InsuranceCases.SingleAsync();
        Assert.Equal(item.Id, persisted.Id);
        Assert.Equal(item.ExpiryDate, persisted.ExpiryDate);
        Assert.Equal(item.InsuranceAmount, persisted.InsuranceAmount);
        Assert.Equal(item.OtherCharges, persisted.OtherCharges);
    }

    // Both requests read the same outstanding balance; PostgreSQL must roll back the loser,
    // including its receipt and audit write, instead of collecting RM120 against RM100 due.
    [InsurancePostgresFact]
    public async Task Concurrent_receipt_confirmation_cannot_overcollect_and_retry_is_idempotent()
    {
        await using var app = await CreateIsolatedAppAsync();
        await InsuranceSchema.EnsureAsync(app);
        var item = Case();
        var first = Receipt(item.Id);
        var second = Receipt(item.Id);
        string connection;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            connection = db.Database.GetConnectionString()!;
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE "AuditLogs" (
                    "Id" uuid PRIMARY KEY, "Actor" text NOT NULL, "Action" text NOT NULL,
                    "EntityName" text NOT NULL, "EntityId" uuid NOT NULL,
                    "CreatedAt" timestamp with time zone NOT NULL);
                """);
            db.AddRange(item, first, second);
            await db.SaveChangesAsync();
        }

        var barrier = new ConfirmationBarrier();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).AddInterceptors(barrier).Options;
        var actor = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.Name, "synthetic-insurance-reviewer"), new Claim(ClaimTypes.Role, "BossAdmin")
        ], "Test"));
        await using var one = new AppDbContext(options);
        await using var two = new AppDbContext(options);
        var outcomes = await Task.WhenAll(
            InsuranceModule.ConfirmReceiptAsync(one, item.Id, first.Id, actor),
            InsuranceModule.ConfirmReceiptAsync(two, item.Id, second.Id, actor)).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Single(outcomes, result => result == null);
        Assert.Single(outcomes, result => result != null);

        using var verification = app.Services.CreateScope();
        var check = verification.ServiceProvider.GetRequiredService<AppDbContext>();
        var receipts = await check.InsuranceReceipts.AsNoTracking().ToListAsync();
        var confirmed = Assert.Single(receipts, receipt => receipt.Status == "Confirmed");
        Assert.Single(receipts, receipt => receipt.Status == "Pending");
        Assert.Equal(60m, InsuranceRules.Received(receipts));
        Assert.Equal(2, (await check.InsuranceCases.AsNoTracking().SingleAsync()).Version);
        Assert.Single(await check.AuditLogs.AsNoTracking().ToListAsync());
        Assert.Null(await InsuranceModule.ConfirmReceiptAsync(check, item.Id, confirmed.Id, actor));
        Assert.Equal(60m, InsuranceRules.Received(await check.InsuranceReceipts.AsNoTracking().ToListAsync()));
        Assert.Single(await check.AuditLogs.AsNoTracking().ToListAsync());
    }

    // Previewing a policy must isolate the original attachment and preserve the saved insurance amounts.
    [InsurancePostgresFact]
    public async Task Policy_preview_is_case_scoped_and_review_only_and_omits_unapproved_ocr_fields()
    {
        var config = LocalTestConnection();
        var database = "insurance_preview_" + Guid.NewGuid().ToString("N");
        await using (var connection = new NpgsqlConnection(config.ConnectionString))
        {
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection);
            await create.ExecuteNonQueryAsync();
        }
        config.Database = database;
        var extractor = new PolicyPreviewExtractor();
        await using var factory = new InsurancePreviewFactory(config.ConnectionString, extractor);
        using var admin = factory.CreateClient();
        await LoginAsync(admin, "insurance-preview-admin@example.test");
        using var createUser = await admin.PostAsJsonAsync("/api/admin/users", new
        {
            email = "insurance-preview-finance@example.test", displayName = "Synthetic Finance reviewer", password = "Synthetic-CI-123!", role = "Finance"
        });
        Assert.Equal(HttpStatusCode.Created, createUser.StatusCode);
        using var finance = factory.CreateClient();
        await LoginAsync(finance, "insurance-preview-finance@example.test");

        var savedAt = new DateTimeOffset(2026, 8, 20, 12, 0, 0, TimeSpan.Zero);
        var item = Case() with
        {
            PolicyNumber = "SYNTH-EXISTING", CaseType = "BankArranged", CreatedAt = savedAt, UpdatedAt = savedAt
        };
        var otherCase = Case() with { PlateNumber = "PGTEST283" };
        var policy = new InsuranceAttachment
        {
            CaseId = item.Id, Kind = "Policy", FileName = "synthetic-insurance-policy.pdf", MimeType = "application/pdf",
            Checksum = "synthetic-policy-checksum", Content = [1, 2, 3]
        };
        var paymentEvidence = policy with { Id = Guid.NewGuid(), Kind = "PaymentEvidence", Checksum = "synthetic-payment-checksum" };
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(item, otherCase, policy, paymentEvidence);
        await db.SaveChangesAsync();
        var caseUrl = $"/api/insurance/{item.Id}";
        var previewUrl = $"{caseUrl}/attachments/{policy.Id}/policy-preview";
        using var anonymous = factory.CreateClient();
        using var unsigned = await anonymous.PostAsync(previewUrl, null);
        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
        using var denied = await finance.PostAsync(previewUrl, null);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var wrongCase = await admin.PostAsync($"/api/insurance/{otherCase.Id}/attachments/{policy.Id}/policy-preview", null);
        Assert.Equal(HttpStatusCode.NotFound, wrongCase.StatusCode);
        using var wrongKind = await admin.PostAsync($"{caseUrl}/attachments/{paymentEvidence.Id}/policy-preview", null);
        Assert.Equal(HttpStatusCode.NotFound, wrongKind.StatusCode);
        Assert.Equal(0, extractor.Calls);
        Assert.Empty(await db.AiUsageRecords.AsNoTracking().ToListAsync());

        using var preview = await admin.PostAsync(previewUrl, null);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.True(preview.Headers.CacheControl?.NoStore);
        var result = await preview.Content.ReadFromJsonAsync<JsonElement>();
        var fields = result.GetProperty("fields");
        Assert.Equal(new[] { "coverEndDate", "coverStartDate", "insurerName", "policyNumber", "premium", "sumInsured" },
            fields.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("SYNTH-READ-2026", fields.GetProperty("policyNumber").GetString());
        Assert.Equal("798.12", fields.GetProperty("premium").GetString());
        Assert.False(result.TryGetProperty("rawText", out _));
        Assert.Equal(1, extractor.Calls);
        Assert.Equal(policy.Id, extractor.Document?.Id);
        Assert.Equal(FileCategory.Policy, extractor.Document?.Category);
        Assert.Equal(policy.Content, extractor.Document?.Content);

        var unchanged = await db.InsuranceCases.AsNoTracking().SingleAsync(saved => saved.Id == item.Id);
        Assert.Equal(item, unchanged);
        Assert.Equal(AiUsageStatus.Succeeded, (await db.AiUsageRecords.AsNoTracking().SingleAsync()).Status);
        Assert.Single(await db.AuditLogs.AsNoTracking().Where(item => item.EntityId == policy.Id && item.Action == "insurance.policyPreviewed").ToListAsync());
        Assert.Empty(await db.InsuranceReceipts.AsNoTracking().ToListAsync());
        Assert.Empty(await db.InsuranceInsurerPayments.AsNoTracking().ToListAsync());

        using var save = await admin.PutAsJsonAsync(caseUrl, unchanged with
        {
            PolicyNumber = fields.GetProperty("policyNumber").GetString(),
            Insurer = fields.GetProperty("insurerName").GetString()!,
            CoverStartDate = fields.GetProperty("coverStartDate").Deserialize<DateOnly>(),
            ExpiryDate = fields.GetProperty("coverEndDate").Deserialize<DateOnly>()
        });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        var afterSave = await db.InsuranceCases.AsNoTracking().SingleAsync(saved => saved.Id == item.Id);
        Assert.Equal("SYNTH-READ-2026", afterSave.PolicyNumber);
        Assert.Equal(new DateOnly(2027, 8, 31), afterSave.ExpiryDate);
        Assert.Equal(item.InsuranceAmount, afterSave.InsuranceAmount);
        Assert.Equal(item.Version + 1, afterSave.Version);
        Assert.Empty(await db.InsuranceReceipts.AsNoTracking().ToListAsync());
        Assert.Empty(await db.InsuranceInsurerPayments.AsNoTracking().ToListAsync());
    }

    private static async Task LoginAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { email, password = "Synthetic-CI-123!" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static InsuranceCase Case() => new()
    {
        PlateNumber = "PGTEST282", CustomerName = "Synthetic insurance customer", Version = 1,
        InsuranceAmount = 100m, RunnerFee = 0, InvoiceNumber = "SYNTHETIC-IV-282",
        ExpiryDate = new DateOnly(2027, 11, 21), OtherCharges = []
    };

    private static InsuranceReceipt Receipt(Guid caseId) => new()
    {
        CaseId = caseId, IdempotencyKey = Guid.NewGuid().ToString("N"), Amount = 60m,
        ReceivedDate = InsuranceRules.Today, InvoiceNumber = "SYNTHETIC-IV-282"
    };

    private static string? TestConnection => Environment.GetEnvironmentVariable("INSURANCE_TEST_POSTGRES")
        ?? Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES");

    private static NpgsqlConnectionStringBuilder LocalTestConnection()
    {
        var config = new NpgsqlConnectionStringBuilder(TestConnection) { Pooling = false };
        Assert.Contains(config.Host, new[] { "127.0.0.1", "localhost" });
        Assert.Contains(config.Database, new[] { "insurance_test", "whatsapp_ci" });
        return config;
    }

    private static async Task<WebApplication> CreateIsolatedAppAsync(IInterceptor? interceptor = null)
    {
        var config = LocalTestConnection();
        // A generated schema isolates these tests from every other test and application table.
        // The disposable test database owns cleanup; no shared schema/table is dropped here.
        var schema = "insurance_pg_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(config.ConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", admin);
            await create.ExecuteNonQueryAsync();
        }
        config.SearchPath = schema;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        builder.Services.AddDbContext<AppDbContext>(options =>
        {
            options.UseNpgsql(config.ConnectionString);
            if (interceptor != null) options.AddInterceptors(interceptor);
        });
        return builder.Build();
    }

    private sealed class InsurancePreviewFactory(string connectionString, PolicyPreviewExtractor extractor) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", connectionString);
            builder.UseSetting("SeedData:Enabled", "true");
            builder.UseSetting("SeedAdmin:Email", "insurance-preview-admin@example.test");
            builder.UseSetting("SeedAdmin:Password", "Synthetic-CI-123!");
            builder.UseSetting("Worker:Enabled", "false");
            builder.UseSetting("WhatsApp:SendingEnabled", "false");
            builder.UseSetting("WhatsApp:CaptureEnabled", "false");
            builder.ConfigureLogging(logging => logging.ClearProviders());
            builder.ConfigureTestServices(services => services.AddSingleton<IOcrExtractor>(extractor));
        }
    }

    private sealed class PolicyPreviewExtractor : IOcrExtractor
    {
        public int Calls { get; private set; }
        public DocumentBlob? Document { get; private set; }

        public Task<OcrExtractionResult> AnalyzeAsync(DocumentBlob document, IEnumerable<Vehicle> vehicles, CancellationToken cancellationToken = default)
        {
            Calls++;
            Document = document;
            return Task.FromResult(new OcrExtractionResult(FileCategory.Policy, 0.95m, [], new()
            {
                ["policyNumber"] = "SYNTH-READ-2026",
                ["insurerName"] = "Synthetic Reviewed Insurer",
                ["coverStartDate"] = "2026-09-01",
                ["coverEndDate"] = "2027-08-31",
                ["sumInsured"] = "21150.00",
                ["premium"] = "798.12",
                ["identityNumber"] = "SYNTHETIC-NOT-FOR-REVIEW",
                ["unrelatedAccount"] = "SYNTHETIC-OTHER-ACCOUNT"
            }, "Unfiltered synthetic document text", []));
        }
    }

    private sealed class SchemaCreationBarrier : DbCommandInterceptor
    {
        private int arrivals;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> startedContexts = new();
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            System.Data.Common.DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            // Align the first command from each startup context: currently lock acquisition.
            // If locking regresses, this aligns the competing DDL instead. Never block
            // a later DDL command after the first startup has acquired the lock.
            if (eventData.Context == null || !startedContexts.TryAdd(eventData.Context.ContextId.InstanceId, 0)) return result;
            if (Interlocked.Increment(ref arrivals) == 2) ready.TrySetResult();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return result;
        }
    }

    private sealed class ConfirmationBarrier : SaveChangesInterceptor
    {
        private int arrivals;
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref arrivals) == 2) ready.TrySetResult();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            return result;
        }
    }

    private sealed class InsurancePostgresFactAttribute : FactAttribute
    {
        public InsurancePostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(TestConnection))
                Skip = "Set INSURANCE_TEST_POSTGRES or WHATSAPP_TEST_POSTGRES to an isolated local test database.";
        }
    }
}
