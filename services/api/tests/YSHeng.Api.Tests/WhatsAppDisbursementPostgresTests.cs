using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using YSHeng.Api.Data;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class WhatsAppDisbursementPostgresTests
{
    [PostgresFact]
    public async Task Concurrent_disbursements_reuse_only_the_matching_collection_and_recheck_binding_after_lock_wait()
    {
        var config = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES"));
        Assert.Contains(config.Host, new[] { "localhost", "127.0.0.1" });
        Assert.Equal("whatsapp_ci", config.Database);
        var database = "disbursement_check_" + Guid.NewGuid().ToString("N");
        config.Pooling = false;
        await using var admin = new NpgsqlConnection(config.ConnectionString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin))
            await create.ExecuteNonQueryAsync();
        config.Database = database;
        var applicationName = database;
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(config.ConnectionString).Options;
        config.ApplicationName = applicationName;
        var postingOptions = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(config.ConnectionString).Options;

        try
        {
            await using var db = new AppDbContext(dbOptions);
            await db.Database.EnsureCreatedAsync();
            var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            var receivedDate = AutoCountDateRules.SingaporeAccountingDate(now.UtcDateTime);
            var assistant = new WhatsAppAssistantOptions
            {
                Enabled = true, WebhookEnabled = true, TestRecipient = "60177777777", PhoneNumberId = "123",
                BusinessAccountId = "456", GraphApiVersion = "v25.0", AppSecret = new string('s', 32),
                VerifyToken = new string('v', 32), AccessToken = "synthetic"
            };
            var user = new AppUser { Id = "disbursement-admin", UserName = "disbursement-admin", SecurityStamp = "synthetic-stamp" };
            var role = new IdentityRole("BossAdmin") { Id = "disbursement-role", NormalizedName = "BOSSADMIN" };
            var binding = new WhatsAppStaffBinding
            {
                StaffUserId = user.Id, Recipient = assistant.TestRecipient, PhoneNumberId = assistant.PhoneNumberId,
                SecurityStampHash = WhatsAppStaffBindings.Hash(user.SecurityStamp!), VerifiedAt = now.ToUnixTimeSeconds()
            };
            db.AddRange(user, role, new IdentityUserRole<string> { UserId = user.Id, RoleId = role.Id }, binding);
            var firstInvoice = AddInvoice(db, 1, user.Id, now.UtcDateTime);
            var secondInvoice = AddInvoice(db, 2, user.Id, now.UtcDateTime);
            var pending = FinanceV2Rules.CreateCollection(firstInvoice.PaymentRecordId,
                new(100m, CollectionMethod.BankDisbursement, "BANK-ORIGINAL", receivedDate, null, null), user.Id, now.UtcDateTime);
            var otherPending = FinanceV2Rules.CreateCollection(firstInvoice.PaymentRecordId,
                new(260m, CollectionMethod.BankDisbursement, "OTHER-TRANCHE", receivedDate, null, null), user.Id, now.UtcDateTime);
            db.CollectionTransactions.AddRange(pending, otherPending);
            await db.SaveChangesAsync();

            var originalProof = new WhatsAppDownloadedMedia(SimplePdf.Create("Synthetic bank slip", ["BANK-ORIGINAL"]), "application/pdf", "proof.pdf");
            var sharedProof = new WhatsAppDownloadedMedia(SimplePdf.Create("Synthetic bank slip", ["BANK-SHARED"]), "application/pdf", "proof.pdf");
            async Task<WhatsAppDisbursementResult> PostAsync(FinanceInvoice invoice, decimal amount, string reference,
                WhatsAppDownloadedMedia proof, Guid requestId)
            {
                await using var posting = new AppDbContext(postingOptions);
                return await WhatsAppDisbursementPosting.PostAsync(posting, assistant, binding.Id, user.Id, now.ToUnixTimeSeconds(),
                    requestId, new(invoice.InvoiceNumber, amount, reference, receivedDate), proof, whatsappCaptureEnabled: false);
            }

            var incompatible = await PostAsync(firstInvoice, 101m, "BANK-ORIGINAL", originalProof, Guid.NewGuid());
            Assert.Equal(DisbursementPostingCode.ReferenceConflict, incompatible.Code);
            Assert.Empty(await db.OfficialReceipts.AsNoTracking().ToListAsync());

            var requestId = Guid.NewGuid();
            var replay = await Task.WhenAll(
                PostAsync(firstInvoice, 100m, " bank-original ", originalProof, requestId),
                PostAsync(firstInvoice, 100m, "BANK-ORIGINAL", originalProof, requestId),
                PostAsync(firstInvoice, 100m, "Bank-Original", originalProof, Guid.NewGuid()));
            Assert.Single(replay, result => result.Code == DisbursementPostingCode.Posted);
            Assert.Equal(2, replay.Count(result => result.Code == DisbursementPostingCode.AlreadyPosted));
            Assert.All(replay, result => Assert.Equal(pending.Id, result.CollectionId));
            Assert.Single(replay.Select(result => result.ReceiptNumber).Distinct());
            var alteredActive = await PostAsync(firstInvoice, 100m, "BANK-ALTERED-ACTIVE", originalProof, Guid.NewGuid());
            Assert.Equal(DisbursementPostingCode.EvidenceConflict, alteredActive.Code);

            await using var blocker = new AppDbContext(dbOptions);
            Task<WhatsAppDisbursementResult> firstClaim;
            Task<WhatsAppDisbursementResult> secondClaim;
            await using (var referenceLock = await blocker.Database.BeginTransactionAsync())
            {
                await FinanceApi.LockCollectionReferenceAsync(blocker, CollectionMethod.BankDisbursement, "BANK-SHARED");
                firstClaim = PostAsync(firstInvoice, 140m, " bank-shared ", sharedProof, Guid.NewGuid());
                secondClaim = PostAsync(secondInvoice, 140m, "BANK-SHARED", sharedProof, Guid.NewGuid());
                await WaitForAdvisoryWaitersAsync(db, applicationName, 2);
                await referenceLock.CommitAsync();
            }
            var claims = await Task.WhenAll(firstClaim, secondClaim);
            Assert.Single(claims, result => result.Code == DisbursementPostingCode.Posted);
            Assert.Single(claims, result => result.Code == DisbursementPostingCode.ReferenceConflict);
            Assert.Equal(otherPending, await db.CollectionTransactions.AsNoTracking().SingleAsync(item => item.Id == otherPending.Id));
            var reused = await db.CollectionTransactions.AsNoTracking().SingleAsync(item => item.Id == pending.Id);
            Assert.Equal(pending.IdempotencyKey, reused.IdempotencyKey);
            Assert.Equal(CollectionStatus.Reconciled, reused.Status);
            Assert.Equal(FinancingStatus.Disbursed, reused.FinancingStatus);
            await using (var reverse = await db.Database.BeginTransactionAsync())
            {
                await db.CollectionTransactions.Where(item => item.Id == pending.Id).ExecuteUpdateAsync(set =>
                    set.SetProperty(item => item.Status, CollectionStatus.Reversed).SetProperty(item => item.OfficialReceiptVoided, true));
                await db.OfficialReceipts.Where(item => item.CollectionTransactionId == pending.Id).ExecuteUpdateAsync(set =>
                    set.SetProperty(item => item.IsVoided, true));
                await reverse.CommitAsync();
            }
            var alteredReversed = await PostAsync(firstInvoice, 100m, "BANK-ALTERED-REVERSED", originalProof, Guid.NewGuid());
            Assert.Equal(DisbursementPostingCode.EvidenceConflict, alteredReversed.Code);

            var deniedProof = new WhatsAppDownloadedMedia(SimplePdf.Create("Synthetic bank slip", ["BANK-UNAUTHORIZED"]), "application/pdf", "proof.pdf");
            await using (var roleChange = await blocker.Database.BeginTransactionAsync())
            {
                Assert.Equal(1, await blocker.UserRoles.Where(item => item.UserId == user.Id && item.RoleId == role.Id).ExecuteDeleteAsync());
                var pendingDemotion = await PostAsync(secondInvoice, 20m, "BANK-PENDING-DEMOTION", deniedProof, Guid.NewGuid());
                Assert.Equal(DisbursementPostingCode.Unauthorized, pendingDemotion.Code);
                await roleChange.RollbackAsync();
            }

            Task<WhatsAppDisbursementResult> revokedAttempt;
            await using (var vehicleLock = await DeliveryConcurrencyLock.BeginVehiclesAsync(blocker, [secondInvoice.VehicleId]))
            {
                revokedAttempt = PostAsync(secondInvoice, 20m, "BANK-REVOKED", deniedProof, Guid.NewGuid());
                await WaitForAdvisoryWaitersAsync(db, applicationName, 1);
                await WhatsAppStaffBindings.RevokeAsync(db, user.Id, user.Id, now.ToUnixTimeSeconds());
                await vehicleLock.CommitAsync();
            }
            Assert.Equal(DisbursementPostingCode.Unauthorized, (await revokedAttempt).Code);
            Assert.Equal(3, await db.CollectionTransactions.CountAsync());
            Assert.Equal(2, await db.OfficialReceipts.CountAsync());
            Assert.Equal(2, await db.DocumentBlobs.CountAsync());
            Assert.Equal(2, await db.AuditLogs.CountAsync(row => row.Action == "finance.collectionDisbursedByWhatsApp" && row.Actor == user.Id));
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", admin);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static FinanceInvoice AddInvoice(AppDbContext db, int sequence, string actor, DateTime now)
    {
        var customer = new Customer { Name = "Synthetic buyer " + sequence };
        var vehicle = new Vehicle { PlateNumber = "PGWA" + sequence, CustomerId = customer.Id, Make = "Synthetic", Model = "Disbursement", Year = 2025 };
        var invoiceNumber = FinanceInvoiceFactory.NumberFor(now, sequence);
        var payment = new PaymentRecord
        {
            VehicleId = vehicle.Id, CustomerId = customer.Id, InvoiceNumber = invoiceNumber, FinanceWorkflowVersion = 2,
            NettPrice = 500m, SalesPrice = 500m, CalculatedNettPrice = 500m, DocumentsPrepared = true, InvoiceGenerated = true
        };
        var invoice = FinanceInvoiceFactory.Create(payment, vehicle, customer, invoiceNumber, actor, now);
        db.AddRange(customer, vehicle, payment, invoice);
        return invoice;
    }

    private static async Task WaitForAdvisoryWaitersAsync(AppDbContext db, string applicationName, int expected)
    {
        var start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(10))
        {
            var waiting = await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value"
                FROM pg_stat_activity
                WHERE datname = current_database() AND application_name = {applicationName}
                    AND wait_event_type = 'Lock' AND wait_event = 'advisory'
                """).SingleAsync();
            if (waiting == expected) return;
            await Task.Delay(50);
        }
        Assert.Fail($"Expected {expected} disbursement requests waiting on PostgreSQL advisory locks.");
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WHATSAPP_TEST_POSTGRES")))
                Skip = "Requires the isolated PostgreSQL CI service.";
        }
    }
}
