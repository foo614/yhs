using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using YSHeng.Api.Domain;
using YSHeng.Api.Features;

namespace YSHeng.Api.Data;

public static class SeedData
{
    public static readonly string[] OperationalRoles = ["BossAdmin", "Sales", "Loan", "Delivery", "Finance", "Repair", "HrSalary"];
    public static readonly string[] Roles = [.. OperationalRoles, "OfficeAdmin"];

    internal static async Task<NpgsqlConnection?> AcquireStartupLockAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!db.Database.IsNpgsql()) return null;

        // Initializers open their own contexts. A dedicated physical session serializes them
        // without enclosing seed writes in a long transaction or returning locks to the pool.
        var settings = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()) { Pooling = false };
        var connection = new NpgsqlConnection(settings.ConnectionString);
        try
        {
            try
            {
                await connection.OpenAsync();
            }
            catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.InvalidCatalogName)
            {
                // Preserve first-run database creation on development installations.
                var creator = db.GetService<IRelationalDatabaseCreator>();
                try
                {
                    await creator.CreateAsync();
                }
                catch (PostgresException race) when (race.SqlState is PostgresErrorCodes.DuplicateDatabase or PostgresErrorCodes.UniqueViolation)
                {
                    // Another process created the database. Reopen it before touching any tables.
                }
                await connection.OpenAsync();
            }
            await using var command = new NpgsqlCommand(
                "SELECT pg_advisory_lock(hashtextextended('ysheng-startup-schema', 0))", connection) { CommandTimeout = 90 };
            await command.ExecuteNonQueryAsync();
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public static async Task EnsureOfficeAdminRoleAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (await roles.RoleExistsAsync("OfficeAdmin")) return;
        try
        {
            var result = await roles.CreateAsync(new IdentityRole("OfficeAdmin"));
            if (result.Succeeded) return;
        }
        catch (DbUpdateException)
        {
            // Another instance may have created the role during startup.
        }
        using var retryScope = app.Services.CreateScope();
        var retryRoles = retryScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await retryRoles.RoleExistsAsync("OfficeAdmin"))
            throw new InvalidOperationException("Unable to create the Office Admin role.");
    }

    public static async Task SeedAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureLeadSchemaAsync(db);
        await EnsureBudgetSearchSchemaAsync(db);
        await EnsureCalendarTaskSchemaAsync(db);
        await EnsureHrSchemaAsync(db);
        await EnsureOcrSchemaAsync(db);
        await EnsureAiUsageSchemaAsync(db);
        await EnsureDocumentOwnershipSchemaAsync(db);
        await EnsureCashCustodySchemaAsync(db);
        await EnsureVehicleEnhancementSchemaAsync(db);
        await EnsureVehiclePricingSchemaAsync(db);
        await EnsureVehicleIntakeTimestampSchemaAsync(db);
        await EnsureVehicleCatalogSchemaAsync(db);
        await EnsureFinanceRepairEnhancementSchemaAsync(db);
        await EnsureFinanceV2SchemaAsync(db);
        await EnsureRepairReceiptSchemaAsync(db);
        await EnsureVehiclePhotoAttributionSchemaAsync(db);
        await EnsureDeliveryWorkboardSchemaAsync(db);
        await EnsureAutoCountAccountingSchemaAsync(db);
        await EnsureSupplierOperationalStatusSchemaAsync(db);
        await EnsureOwnerPurchaseInvoiceSchemaAsync(db);
        await EnsureTradeInCreditSchemaAsync(db);
        await EnsureBookingDepositSchemaAsync(db);
        await EnsureLoanDecisionSchemaAsync(db);
        await EnsureLoanWorkflowSchemaAsync(db);

        if (!await db.AiServiceLimits.AnyAsync(limit => limit.Service == AiService.Ocr))
        {
            db.AiServiceLimits.Add(new AiServiceLimit { Service = AiService.Ocr });
            await db.SaveChangesAsync();
        }

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        if (!await db.HrLeavePolicies.AnyAsync())
        {
            db.HrLeavePolicies.AddRange(
                new HrLeavePolicy { Role = "BossAdmin", AnnualLeaveDays = 12, MedicalLeaveDays = 14, Notes = "Default full-time entitlement" },
                new HrLeavePolicy { Role = "Sales", AnnualLeaveDays = 12, MedicalLeaveDays = 14, Notes = "Default full-time entitlement" },
                new HrLeavePolicy { Role = "Loan", AnnualLeaveDays = 12, MedicalLeaveDays = 14, Notes = "Default full-time entitlement" },
                new HrLeavePolicy { Role = "Delivery", AnnualLeaveDays = 12, MedicalLeaveDays = 14, Notes = "Default full-time entitlement" },
                new HrLeavePolicy { Role = "Finance", AnnualLeaveDays = 12, MedicalLeaveDays = 14, Notes = "Default full-time entitlement" },
                new HrLeavePolicy { Role = "Repair", AnnualLeaveDays = 12, MedicalLeaveDays = 14, Notes = "Default full-time entitlement" },
                new HrLeavePolicy { Role = "HrSalary", AnnualLeaveDays = 12, MedicalLeaveDays = 14, Notes = "Default full-time entitlement" }
            );
            await db.SaveChangesAsync();
        }

        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var email = config["SeedAdmin:Email"] ?? "admin@ysheng.local";
        var password = config["SeedAdmin:Password"] ?? "ChangeMe123!";
        var admin = await userManager.FindByEmailAsync(email);
        if (admin is null)
        {
            admin = new AppUser { UserName = email, Email = email, DisplayName = "Boss Admin", EmailConfirmed = true };
            await userManager.CreateAsync(admin, password);
            await userManager.AddToRoleAsync(admin, "BossAdmin");
        }
        else
        {
            if (!admin.EmailConfirmed)
            {
                admin.EmailConfirmed = true;
                await userManager.UpdateAsync(admin);
            }
            if (!await userManager.CheckPasswordAsync(admin, password))
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(admin);
                await userManager.ResetPasswordAsync(admin, resetToken, password);
            }
        }

        var seedPassword = config["SeedAdmin:Password"] ?? "ChangeMe123!";
        var seededStaffUsers = new[]
        {
            ("hr-boss@ysheng.local", "HR Manager", "HrSalary"),
            ("hr-accountant@ysheng.local", "HR Payroll Clerk", "Finance"),
            ("hr-sales@ysheng.local", "HR Sales Liaison", "Sales")
        };

        foreach (var (seedEmail, displayName, role) in seededStaffUsers)
        {
            var seedUser = await userManager.FindByEmailAsync(seedEmail);
            if (seedUser is null)
            {
                seedUser = new AppUser { UserName = seedEmail, Email = seedEmail, DisplayName = displayName, EmailConfirmed = true };
                await userManager.CreateAsync(seedUser, seedPassword);
            }
            if (!seedUser.EmailConfirmed)
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(seedUser);
                seedUser.EmailConfirmed = true;
                await userManager.UpdateAsync(seedUser);
                await userManager.ResetPasswordAsync(seedUser, resetToken, seedPassword);
            }
            if (!await userManager.CheckPasswordAsync(seedUser, seedPassword))
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(seedUser);
                await userManager.ResetPasswordAsync(seedUser, resetToken, seedPassword);
            }

            var currentRoles = await userManager.GetRolesAsync(seedUser);
            if (!currentRoles.Contains(role))
            {
                await userManager.AddToRoleAsync(seedUser, role);
            }
        }

        if (!await db.Vehicles.AnyAsync())
        {
            var vehicleId = Guid.Parse("9f5d6f16-9bb5-46b9-bb13-e8a8b3534737");
            var customerId = Guid.Parse("863a9059-aac6-42f0-8616-f452c9221770");
            db.Vehicles.Add(new Vehicle
            {
                Id = vehicleId,
                PlateNumber = "VPK1234",
                Make = "Toyota",
                Model = "Vios",
                Year = 2021,
                StockOwner = StockOwner.YSHeng,
                StockLocation = "Main Yard",
                Status = VehicleStatus.Available,
                IsPublic = true,
                PurchasePrice = 42000m,
                SellingPrice = 58000m,
                AdditionalCharges = 600m,
                RefurbishmentTotal = 3500m,
                CommissionTotal = 1200m,
                BossConfirmed = true,
                ContraRangePrice = 56000m,
                UcdStatus = "Ready",
                OutstationPickupAllowance = 180m,
                OutstationPickupScheduledAt = new DateTime(2026, 6, 3, 10, 30, 0, DateTimeKind.Utc),
                OutstationPickupBookingSlip = "BOOK-DEMO-1001",
                IntakeDate = new DateOnly(2026, 3, 1),
                IntakeAt = new DateTime(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc)
            });
            db.Customers.Add(new Customer { Id = customerId, Name = "Ali Tan", Phone = "0123456789", IcNumber = "900101-01-1234", Address = "Demo customer address", Notes = "Seed customer for loan and delivery follow-up" });
            db.LoanApplications.Add(new LoanApplication { VehicleId = vehicleId, CustomerId = customerId, Status = LoanStatus.Pending, SubmittedAt = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)) });
            db.PaymentRecords.Add(new PaymentRecord
            {
                VehicleId = vehicleId,
                NettPrice = 58000m,
                Status = PaymentStatus.Pending,
                ReceiptNumber = "RCPT-DEMO-1001",
                InvoiceNumber = "INV-DEMO-1001",
                DocumentsPrepared = true,
                ChecklistValidated = true,
                SalesPrice = 58000m,
                InterestAdditionalCharges = 600m,
                NcdAmount = 1200m,
                WindscreenCharges = 450m,
                OutstationDeliveryDate = new DateOnly(2026, 6, 5),
                BankName = "Maybank",
                BankFollowUpDate = new DateOnly(2026, 6, 1)
            });
            db.SettlementReminders.Add(new SettlementReminder { VehicleId = vehicleId, Amount = 25000m, Deadline = DateOnly.FromDateTime(DateTime.UtcNow), IsPaid = false });
            db.DailySpends.Add(new DailySpend { Description = "Electric Bill", Amount = 480m, DueDate = new DateOnly(2026, 6, 15), IsPaid = false });
            db.BrokerCommissions.Add(new BrokerCommission { VehicleId = vehicleId, BrokerName = "Demo Broker", Amount = 1200m, IsPaid = false, Cp58Required = true, Cp58Prepared = false });
            db.DebtRecoveryCases.Add(new DebtRecoveryCase { VehicleId = vehicleId, CustomerId = customerId, BalanceAmount = 2500m, Status = DebtRecoveryStatus.Open, FollowUpDate = DateOnly.FromDateTime(DateTime.UtcNow), Notes = "Monthly balance follow-up" });
            db.PaymentVouchers.Add(new PaymentVoucher { VehicleId = vehicleId, PayeeName = "Demo Driver", Amount = 180m, Purpose = "Outstation Pickup Allowance", Status = PaymentVoucherStatus.Pending, IssuedDate = new DateOnly(2026, 6, 3), Notes = "Linked to pickup booking slip" });
            db.AuditLogs.Add(AuditTrail.Record("seed", "vehicle.created", nameof(Vehicle), vehicleId, DateTime.UtcNow));
            await db.SaveChangesAsync();
        }

        var existingCatalogModels = await db.VehicleCatalogModels.AsNoTracking()
            .Select(item => new { item.Make, item.Model })
            .ToListAsync();
        var catalogKeys = existingCatalogModels
            .Select(item => MalaysiaVehicleCatalog.Key(item.Make, item.Model))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stockModels = await db.Vehicles.AsNoTracking()
            .Select(vehicle => new { vehicle.Make, vehicle.Model })
            .ToListAsync();
        var catalogSeed = MalaysiaVehicleCatalog.Models
            .Concat(stockModels
                .Where(item => !string.IsNullOrWhiteSpace(item.Make) && !string.IsNullOrWhiteSpace(item.Model))
                .Select(item => (item.Make.Trim(), item.Model.Trim())));

        foreach (var (make, model) in catalogSeed)
        {
            if (catalogKeys.Add(MalaysiaVehicleCatalog.Key(make, model)))
            {
                db.VehicleCatalogModels.Add(new VehicleCatalogModel { Make = make, Model = model });
            }
        }

        await db.SaveChangesAsync();
    }

    public static async Task EnsureDeliveryWorkboardSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureDeliveryWorkboardSchemaAsync(db);
    }

    public static async Task EnsureCashCustodySchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureCashCustodySchemaAsync(db);
    }

    public static async Task EnsureFinanceV2SchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureFinanceV2SchemaAsync(db);
    }

    public static async Task EnsureTradeInCreditSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        await EnsureTradeInCreditSchemaAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public static async Task EnsureBookingDepositSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        await EnsureBookingDepositSchemaAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task EnsureBookingDepositSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "BookingDeposits" (
                "Id" uuid PRIMARY KEY,
                "VehicleId" uuid NOT NULL,
                "CustomerId" uuid NOT NULL,
                "PlateNumber" text NOT NULL,
                "CustomerName" text NOT NULL,
                "AccountingBook" integer NOT NULL,
                "Method" integer NOT NULL,
                "Status" integer NOT NULL,
                "Amount" numeric NOT NULL,
                "ReceivedDate" date NOT NULL,
                "Reference" text NULL,
                "NormalizedReference" text NULL,
                "IdempotencyKey" uuid NOT NULL,
                "BuyerEvidenceDocumentId" uuid NOT NULL,
                "EvidenceDocumentId" uuid NULL,
                "CreatedBy" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ConfirmedBy" text NULL,
                "ConfirmedAt" timestamp with time zone NULL,
                "PaymentRecordId" uuid NULL,
                "FinanceInvoiceId" uuid NULL,
                "LinkedBy" text NULL,
                "LinkedAt" timestamp with time zone NULL,
                "ReversedBy" text NULL,
                "ReversedAt" timestamp with time zone NULL,
                "ReversalReason" text NULL
            );
            ALTER TABLE "BookingDeposits" ADD COLUMN IF NOT EXISTS "CancellationOutcome" text NULL;
            ALTER TABLE "BookingDeposits" ADD COLUMN IF NOT EXISTS "CancellationAlreadyPosted" boolean NULL;
            ALTER TABLE "BookingDeposits" ADD COLUMN IF NOT EXISTS "CancellationReference" text NULL;
            ALTER TABLE "BookingDeposits" ADD COLUMN IF NOT EXISTS "CancellationReason" text NULL;
            ALTER TABLE "BookingDeposits" ADD COLUMN IF NOT EXISTS "CancellationRecordedBy" text NULL;
            ALTER TABLE "BookingDeposits" ADD COLUMN IF NOT EXISTS "CancellationRecordedAt" timestamp with time zone NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_BookingDeposits_IdempotencyKey" ON "BookingDeposits" ("IdempotencyKey");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_BookingDeposits_NormalizedReference" ON "BookingDeposits" ("NormalizedReference")
                WHERE "NormalizedReference" IS NOT NULL;
            CREATE INDEX IF NOT EXISTS "IX_BookingDeposits_VehicleId_Status" ON "BookingDeposits" ("VehicleId", "Status");
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "AccountingBook" integer NULL;
            ALTER TABLE "CashHandovers" ALTER COLUMN "PaymentRecordId" DROP NOT NULL;
            ALTER TABLE "OfficialReceipts" ALTER COLUMN "PaymentRecordId" DROP NOT NULL;
            ALTER TABLE "CashHandovers" ADD COLUMN IF NOT EXISTS "BookingDepositId" uuid NULL REFERENCES "BookingDeposits" ("Id") ON DELETE RESTRICT;
            ALTER TABLE "OfficialReceipts" ADD COLUMN IF NOT EXISTS "BookingDepositId" uuid NULL REFERENCES "BookingDeposits" ("Id") ON DELETE RESTRICT;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "BookingDepositId" uuid NULL REFERENCES "BookingDeposits" ("Id") ON DELETE RESTRICT;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_CashHandovers_BookingDepositId" ON "CashHandovers" ("BookingDepositId") WHERE "BookingDepositId" IS NOT NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_OfficialReceipts_BookingDepositId" ON "OfficialReceipts" ("BookingDepositId") WHERE "BookingDepositId" IS NOT NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_CollectionTransactions_BookingDepositId" ON "CollectionTransactions" ("BookingDepositId") WHERE "BookingDepositId" IS NOT NULL;
        """);
    }

    private static async Task EnsureTradeInCreditSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "PaysVehicleSeller" boolean NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "SellerClassificationReason" text NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "SellerClassifiedBy" text NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "SellerClassifiedAt" timestamp with time zone NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "TradeInVehicleId" uuid NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "TradeInPlateNumber" text NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "SalesAccountingBook" integer NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "PurchaseAccountingBook" integer NULL;
            CREATE INDEX IF NOT EXISTS "IX_CollectionTransactions_TradeInVehicleId" ON "CollectionTransactions" ("TradeInVehicleId")
                WHERE "TradeInVehicleId" IS NOT NULL;
            CREATE TABLE IF NOT EXISTS "TradeInAllocations" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "CollectionTransactionId" uuid NOT NULL REFERENCES "CollectionTransactions" ("Id") ON DELETE RESTRICT,
                "PaymentRecordId" uuid NOT NULL,
                "FinanceInvoiceId" uuid NOT NULL REFERENCES "FinanceInvoices" ("Id") ON DELETE RESTRICT,
                "SalesInvoiceNumber" text NOT NULL,
                "SalesVehicleId" uuid NOT NULL,
                "SalesPlateNumber" text NOT NULL,
                "BuyerCustomerId" uuid NOT NULL,
                "BuyerName" text NOT NULL,
                "TradeInVehicleId" uuid NOT NULL,
                "TradeInPlateNumber" text NOT NULL,
                "PurchaseInvoiceId" uuid NOT NULL REFERENCES "PurchaseInvoices" ("Id") ON DELETE RESTRICT,
                "PurchaseInvoiceNumber" text NOT NULL,
                "PurchaseInvoiceRevisionNumber" integer NOT NULL,
                "AutoCountPurchaseInvoiceNumber" text NULL,
                "SellerOwnerId" uuid NOT NULL,
                "SellerName" text NOT NULL,
                "StockOwner" integer NOT NULL,
                "SalesAccountingBook" integer NOT NULL,
                "PurchaseAccountingBook" integer NOT NULL,
                "Amount" numeric NOT NULL,
                "SellerPayableBefore" numeric NOT NULL,
                "SellerPayableAfter" numeric NOT NULL,
                "PostedAt" timestamp with time zone NOT NULL,
                "PostedBy" text NOT NULL,
                "ReversedAt" timestamp with time zone NULL,
                "ReversedBy" text NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_TradeInAllocations_CollectionTransactionId" ON "TradeInAllocations" ("CollectionTransactionId");
            CREATE INDEX IF NOT EXISTS "IX_TradeInAllocations_FinanceInvoiceId" ON "TradeInAllocations" ("FinanceInvoiceId");
            CREATE INDEX IF NOT EXISTS "IX_TradeInAllocations_PurchaseInvoiceId" ON "TradeInAllocations" ("PurchaseInvoiceId");
            CREATE INDEX IF NOT EXISTS "IX_TradeInAllocations_TradeInVehicleId" ON "TradeInAllocations" ("TradeInVehicleId");
        """);
    }

    public static async Task EnsureFinanceRepairEnhancementSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureFinanceRepairEnhancementSchemaAsync(db);
    }

    public static async Task EnsureWhatsAppSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await EnsureWhatsAppSchemaAsync(db);
    }

    public static async Task EnsureWhatsAppSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "WhatsAppConsents" (
                "Recipient" varchar(15) PRIMARY KEY, "Id" uuid NOT NULL,
                "OptedIn" boolean NOT NULL, "Language" text NOT NULL DEFAULT 'ms',
                "Evidence" text NOT NULL, "UpdatedAt" bigint NOT NULL);
            CREATE TABLE IF NOT EXISTS "WhatsAppDispatchUsage" (
                "Period" varchar(32) PRIMARY KEY, "Attempts" bigint NOT NULL,
                "ReservedCostSen" bigint NOT NULL);
            CREATE TABLE IF NOT EXISTS "WhatsAppDispatchBudgetSettings" (
                "Key" varchar(32) PRIMARY KEY, "DailyAttemptLimit" integer NOT NULL,
                "MonthlyBudgetSen" bigint NOT NULL, "MaximumCostPerAttemptSen" bigint NOT NULL,
                "UpdatedAt" bigint NOT NULL);
            ALTER TABLE "WhatsAppConsents" ADD COLUMN IF NOT EXISTS "Language" text NOT NULL DEFAULT 'ms';
            CREATE TABLE IF NOT EXISTS "WhatsAppOutbox" (
                "Id" uuid PRIMARY KEY, "IdempotencyKey" text NOT NULL, "Recipient" text NOT NULL,
                "TemplateVersion" text NOT NULL, "Language" text NOT NULL, "Body" text NOT NULL,
                "EventKind" text NOT NULL DEFAULT 'test', "BusinessReference" text NOT NULL DEFAULT '',
                "State" text NOT NULL, "Attempts" integer NOT NULL, "CreatedAt" bigint NOT NULL,
                "NextAttemptAt" bigint NOT NULL, "ExpiresAt" bigint NOT NULL, "LeaseUntil" bigint NOT NULL,
                "ProviderMessageId" text NULL);
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "EventKind" text NOT NULL DEFAULT 'test';
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "BusinessReference" text NOT NULL DEFAULT '';
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "TemplateReference" text NOT NULL DEFAULT '';
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "Audience" text NOT NULL DEFAULT 'Customer';
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "StaffBindingId" uuid NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "StaffUserId" text NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "MessageKind" text NOT NULL DEFAULT '';
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "RequiredStaffRole" text NOT NULL DEFAULT '';
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "BusinessEventKey" text NOT NULL DEFAULT '';
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "BusinessEventVersion" integer NOT NULL DEFAULT 0;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "SubmittedBody" text NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "SubmittedTemplateName" text NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "SubmittedLanguage" text NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "ScheduledAt" bigint NOT NULL DEFAULT 0;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "AcceptedAt" bigint NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "SentAt" bigint NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "DeliveredAt" bigint NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "ReadAt" bigint NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "FailedAt" bigint NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "SuppressedAt" bigint NULL;
            ALTER TABLE "WhatsAppOutbox" ADD COLUMN IF NOT EXISTS "FailureReason" text NULL;
            CREATE TABLE IF NOT EXISTS "DebtRecoveryReminderSchedules" (
                "Id" uuid PRIMARY KEY, "EffectiveMonth" date NOT NULL, "DayOfMonth" integer NOT NULL,
                "LocalMinuteOfDay" integer NOT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_DebtRecoveryReminderSchedules_EffectiveMonth"
                ON "DebtRecoveryReminderSchedules" ("EffectiveMonth");
            CREATE TABLE IF NOT EXISTS "WhatsAppStockListingPreferences" (
                "Id" uuid PRIMARY KEY, "Weekday" integer NOT NULL, "LocalMinuteOfDay" integer NOT NULL,
                "RecipientUserIdsJson" text NOT NULL);
            CREATE TABLE IF NOT EXISTS "WhatsAppStaffNotificationPolicies" (
                "Category" text PRIMARY KEY, "Enabled" boolean NOT NULL DEFAULT false,
                "LocalMinuteOfDay" integer NOT NULL DEFAULT 0, "LeadDays" integer NOT NULL DEFAULT 0,
                "ThresholdPercent" integer NOT NULL DEFAULT 0, "UpdatedAt" bigint NOT NULL DEFAULT 0);
            ALTER TABLE "WhatsAppStaffNotificationPolicies" ADD COLUMN IF NOT EXISTS "DelayMinutes" integer NOT NULL DEFAULT 0;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_WhatsAppOutbox_IdempotencyKey" ON "WhatsAppOutbox" ("IdempotencyKey");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_WhatsAppOutbox_ProviderMessageId" ON "WhatsAppOutbox" ("ProviderMessageId");
            CREATE INDEX IF NOT EXISTS "IX_WhatsAppOutbox_State_NextAttemptAt" ON "WhatsAppOutbox" ("State", "NextAttemptAt");
            CREATE INDEX IF NOT EXISTS "IX_WhatsAppOutbox_Audience_StaffUserId_CreatedAt" ON "WhatsAppOutbox" ("Audience", "StaffUserId", "CreatedAt");
            """);
    }

    public static async Task EnsureRepairReceiptSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureRepairReceiptSchemaAsync(db);
    }

    public static async Task EnsureOwnerPurchaseInvoiceSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureOwnerPurchaseInvoiceSchemaAsync(db);
    }

    public static async Task EnsureVehiclePricingSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureVehiclePricingSchemaAsync(db);
    }

    public static async Task EnsureSupplierOperationalStatusSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureSupplierOperationalStatusSchemaAsync(db);
    }

    internal static async Task EnsureDeliveryWorkboardSchemaAsync(AppDbContext db)
    {
        // A running instance can still hold conflicting table locks during a rolling update.
        // Only replay this idempotent DDL batch, never the seed writes.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ApplyDeliveryWorkboardSchemaAsync(db);
                return;
            }
            catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.DeadlockDetected && attempt < 3 && db.Database.CurrentTransaction is null)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt));
            }
        }
    }

    private static async Task ApplyDeliveryWorkboardSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "SalesAgentUserId" text NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "SalesAgentName" text NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "SaleKind" text NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "SaleKindCustomerId" uuid NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "SaleKind" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "AgreementSigningBackfillReason" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "AgreementSigningBackfillBy" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "AgreementSigningBackfilledAt" timestamp with time zone NULL;

            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "DeliveryScheduleId" uuid NULL;
            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_DeliveryScheduleId" ON "DocumentBlobs" ("DeliveryScheduleId");
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "InspectionId" uuid NULL;
            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_InspectionId" ON "DocumentBlobs" ("InspectionId");

            CREATE TABLE IF NOT EXISTS "InspectionRecords" (
                "Id" uuid NOT NULL,
                "VehicleId" uuid NOT NULL,
                "Type" integer NULL,
                "Company" integer NOT NULL,
                "Status" integer NOT NULL,
                "IsLorry" boolean NOT NULL,
                "AppointmentDate" date NOT NULL,
                "AppointmentTime" time without time zone NULL,
                "ReportExpiryDate" date NOT NULL,
                "BookingReference" text NOT NULL,
                "SourceReceiptNumber" text NOT NULL,
                "ReceiptTotal" numeric NOT NULL,
                "AllocatedAmount" numeric NOT NULL,
                "SupplierInvoiceReference" text NOT NULL,
                "Notes" text NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CreatedBy" text NOT NULL,
                "CompletedAt" timestamp with time zone NULL,
                "CompletedBy" text NULL,
                CONSTRAINT "PK_InspectionRecords" PRIMARY KEY ("Id")
            );
            ALTER TABLE "InspectionRecords" ALTER COLUMN "Type" DROP NOT NULL;
            ALTER TABLE "InspectionRecords" ADD COLUMN IF NOT EXISTS "ReceiptDate" date;
            CREATE INDEX IF NOT EXISTS "IX_InspectionRecords_VehicleId" ON "InspectionRecords" ("VehicleId");
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_InspectionRecords_SourceReceipt_Vehicle"
                ON "InspectionRecords" ("SourceReceiptNumber", "VehicleId")
                WHERE "SourceReceiptNumber" <> '';
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_InspectionRecords_SupplierInvoiceReference"
                ON "InspectionRecords" ("SupplierInvoiceReference")
                WHERE "SupplierInvoiceReference" <> '';

            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "CustomerId" uuid NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "PicUserId" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "ReleasedAt" timestamp with time zone NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "ReleasedByUserId" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InvoiceUpdateRequestedAt" timestamp with time zone NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InvoiceUpdateRequestedByUserId" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InvoiceUpdateRequestReason" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InvoiceUpdateResolvedAt" timestamp with time zone NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InvoiceUpdateResolvedByUserId" text NULL;
            CREATE INDEX IF NOT EXISTS "IX_DeliverySchedules_VehicleId" ON "DeliverySchedules" ("VehicleId");
            CREATE INDEX IF NOT EXISTS "IX_DeliverySchedules_CustomerId" ON "DeliverySchedules" ("CustomerId");

            CREATE TABLE IF NOT EXISTS "DeliveryActivities" (
                "Id" uuid NOT NULL,
                "DeliveryScheduleId" uuid NOT NULL,
                "Action" text NOT NULL,
                "ActorUserId" text NOT NULL,
                "ActorName" text NOT NULL,
                "Summary" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_DeliveryActivities" PRIMARY KEY ("Id")
            );
            CREATE INDEX IF NOT EXISTS "IX_DeliveryActivities_DeliveryScheduleId_CreatedAt"
                ON "DeliveryActivities" ("DeliveryScheduleId", "CreatedAt");
        """);
    }

    private static async Task EnsureLeadSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "TakenByUserId" text NULL;
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "TakenByName" text NULL;
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "TakenAt" timestamp with time zone NULL;
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "CustomerId" uuid NULL;
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "SourcePage" text NULL;
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "SourceReferrer" text NULL;
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "SourceCampaign" text NULL;
        """);
    }

    private static async Task EnsureCalendarTaskSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "CalendarTasks" (
                "Id" uuid NOT NULL,
                "Title" text NOT NULL,
                "Description" text NULL,
                "StartDate" date NOT NULL,
                "EndDate" date NOT NULL,
                "StartTime" time without time zone NULL,
                "EndTime" time without time zone NULL,
                "AssignedToUserId" text NOT NULL,
                "AssignedToName" text NOT NULL,
                "Status" integer NOT NULL DEFAULT 0,
                "CreatedByUserId" text NOT NULL,
                "CreatedByName" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CompletedAt" timestamp with time zone NULL,
                "CompletedByUserId" text NULL,
                CONSTRAINT "PK_CalendarTasks" PRIMARY KEY ("Id")
            );
            CREATE INDEX IF NOT EXISTS "IX_CalendarTasks_StartDate_EndDate_Status"
                ON "CalendarTasks" ("StartDate", "EndDate", "Status");
            CREATE INDEX IF NOT EXISTS "IX_CalendarTasks_AssignedToUserId"
                ON "CalendarTasks" ("AssignedToUserId");
            ALTER TABLE "CalendarTasks" ADD COLUMN IF NOT EXISTS "StartTime" time without time zone NULL;
            ALTER TABLE "CalendarTasks" ADD COLUMN IF NOT EXISTS "EndTime" time without time zone NULL;
        """);
    }

    public static async Task EnsureCalendarTaskSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureCalendarTaskSchemaAsync(db);
    }

    private static async Task EnsureBrokerDealPriceSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "BrokerDealPrices" (
                "Id" uuid NOT NULL,
                "VehicleId" uuid NOT NULL,
                "Amount" numeric NOT NULL,
                "BrokerUserId" text NOT NULL,
                "BrokerName" text NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_BrokerDealPrices" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_BrokerDealPrices_VehicleId"
                ON "BrokerDealPrices" ("VehicleId");
            CREATE TABLE IF NOT EXISTS "BrokerVehicleDeals" (
                "VehicleId" uuid PRIMARY KEY REFERENCES "Vehicles" ("Id") ON DELETE CASCADE,
                "DealDate" date NOT NULL,
                "BrokerUserId" text NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_BrokerVehicleDeals_BrokerUserId_DealDate"
                ON "BrokerVehicleDeals" ("BrokerUserId", "DealDate");
            CREATE TABLE IF NOT EXISTS "BrokerMonthlyRestDayReviews" (
                "Id" uuid NOT NULL,
                "BrokerUserId" text NOT NULL,
                "Month" date NOT NULL,
                "Status" integer NOT NULL DEFAULT 0,
                "DataQuality" integer NOT NULL DEFAULT 0,
                "ExpectedWorkDatesJson" text NOT NULL DEFAULT '[]',
                "DayDetailsJson" text NOT NULL DEFAULT '[]',
                "CandidateRestDays" integer NULL,
                "ConfirmedRestDays" integer NULL,
                "SoldCount" integer NOT NULL DEFAULT 0,
                "BasicSalary" numeric NOT NULL DEFAULT 0,
                "TargetBonus" numeric NOT NULL DEFAULT 0,
                "RestDayDeduction" numeric NULL,
                "NetBasicSalary" numeric NULL,
                "ReviewNotes" text NULL,
                "ReviewedByUserId" text NULL,
                "ReviewedAt" timestamp with time zone NULL,
                "ConfirmedByUserId" text NULL,
                "ConfirmedAt" timestamp with time zone NULL,
                "Version" integer NOT NULL DEFAULT 0,
                "UpdatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
                CONSTRAINT "PK_BrokerMonthlyRestDayReviews" PRIMARY KEY ("Id")
            );
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "SoldCount" integer NOT NULL DEFAULT 0;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "Status" integer NOT NULL DEFAULT 0;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "DataQuality" integer NOT NULL DEFAULT 0;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "ExpectedWorkDatesJson" text NOT NULL DEFAULT '[]';
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "DayDetailsJson" text NOT NULL DEFAULT '[]';
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "CandidateRestDays" integer NULL;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "ConfirmedRestDays" integer NULL;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "BasicSalary" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "TargetBonus" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "RestDayDeduction" numeric NULL;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "NetBasicSalary" numeric NULL;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "ReviewNotes" text NULL;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "ReviewedByUserId" text NULL;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "ReviewedAt" timestamp with time zone NULL;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "ConfirmedByUserId" text NULL;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "ConfirmedAt" timestamp with time zone NULL;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "Version" integer NOT NULL DEFAULT 0;
            ALTER TABLE "BrokerMonthlyRestDayReviews" ADD COLUMN IF NOT EXISTS "UpdatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_BrokerMonthlyRestDayReviews_Broker_Month"
                ON "BrokerMonthlyRestDayReviews" ("BrokerUserId", "Month");
        """);
    }

    public static async Task EnsureBudgetSearchSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        await EnsureBudgetSearchSchemaAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task EnsureBudgetSearchSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "VehicleBudget" integer NULL;
            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "BudgetSearchDate" date NULL;
            CREATE TABLE IF NOT EXISTS "BudgetSearches" (
                "Id" uuid PRIMARY KEY,
                "CreatedAt" timestamp with time zone NOT NULL,
                "BudgetBand" integer NOT NULL,
                "NoMatch" boolean NOT NULL,
                "LeadId" uuid NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_BudgetSearches_CreatedAt" ON "BudgetSearches" ("CreatedAt");
        """);
    }

    public static async Task EnsureHrSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureHrSchemaAsync(db);
    }

    public static async Task EnsureHrSchemaAsync(AppDbContext db)
    {
        await EnsureBrokerDealPriceSchemaAsync(db);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "HrAttendanceRecords" (
                "Id" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "AttendanceDate" date NOT NULL,
                "CheckInAt" timestamp with time zone NULL,
                "CheckOutAt" timestamp with time zone NULL,
                "Status" integer NOT NULL,
                "VerificationMethod" integer NOT NULL DEFAULT 0,
                "OfficeNetworkLabel" text NULL,
                "Notes" text NULL,
                CONSTRAINT "PK_HrAttendanceRecords" PRIMARY KEY ("Id")
            );
            ALTER TABLE "HrAttendanceRecords" ADD COLUMN IF NOT EXISTS "VerificationMethod" integer NOT NULL DEFAULT 0;

            CREATE TABLE IF NOT EXISTS "HrAttendanceQrChallenges" (
                "Id" uuid NOT NULL,
                "TokenHash" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ExpiresAt" timestamp with time zone NOT NULL,
                "CreatedBy" text NOT NULL,
                CONSTRAINT "PK_HrAttendanceQrChallenges" PRIMARY KEY ("Id")
            );

            CREATE TABLE IF NOT EXISTS "HrAttendanceQrRedemptions" (
                "Id" uuid NOT NULL,
                "ChallengeId" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "Action" integer NOT NULL,
                "RedeemedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrAttendanceQrRedemptions" PRIMARY KEY ("Id")
            );

            CREATE TABLE IF NOT EXISTS "HrBusinessTrips" (
                "Id" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "Status" integer NOT NULL,
                "StartDate" date NOT NULL,
                "EndDate" date NOT NULL,
                "Location" text NOT NULL,
                "Purpose" text NOT NULL,
                "IsUrgentException" boolean NOT NULL,
                "RequestedAt" timestamp with time zone NOT NULL,
                "ApprovedBy" text NULL,
                "ApprovedAt" timestamp with time zone NULL,
                "DecisionNotes" text NULL,
                CONSTRAINT "PK_HrBusinessTrips" PRIMARY KEY ("Id")
            );
            ALTER TABLE "HrBusinessTrips" ADD COLUMN IF NOT EXISTS "ApprovedBy" text NULL;
            ALTER TABLE "HrBusinessTrips" ADD COLUMN IF NOT EXISTS "ApprovedAt" timestamp with time zone NULL;
            ALTER TABLE "HrBusinessTrips" ADD COLUMN IF NOT EXISTS "DecisionNotes" text NULL;

            CREATE TABLE IF NOT EXISTS "HrAttendanceReminderPolicies" (
                "Id" uuid NOT NULL,
                "Type" integer NOT NULL,
                "IsEnabled" boolean NOT NULL,
                "LeadHours" integer NOT NULL,
                "UpdatedBy" text NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrAttendanceReminderPolicies" PRIMARY KEY ("Id")
            );

            CREATE TABLE IF NOT EXISTS "HrAttendanceNotifications" (
                "Id" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "Type" integer NOT NULL,
                "AttendanceCorrectionId" uuid NULL,
                "Message" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ReadAt" timestamp with time zone NULL,
                CONSTRAINT "PK_HrAttendanceNotifications" PRIMARY KEY ("Id")
            );
            CREATE INDEX IF NOT EXISTS "IX_HrAttendanceNotifications_StaffUserId_CreatedAt" ON "HrAttendanceNotifications" ("StaffUserId", "CreatedAt");

            CREATE TABLE IF NOT EXISTS "HrAttendanceNetworks" (
                "Id" uuid NOT NULL,
                "Label" text NOT NULL,
                "Cidr" text NOT NULL,
                "IsActive" boolean NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrAttendanceNetworks" PRIMARY KEY ("Id")
            );

            ALTER TABLE "HrAttendanceRecords" ADD COLUMN IF NOT EXISTS "VerificationMethod" integer NOT NULL DEFAULT 0;
            ALTER TABLE "HrAttendanceRecords" ADD COLUMN IF NOT EXISTS "OfficeNetworkLabel" text NULL;

            CREATE TABLE IF NOT EXISTS "HrAttendanceNetworks" (
                "Id" uuid NOT NULL,
                "Label" text NOT NULL,
                "Cidr" text NOT NULL,
                "IsActive" boolean NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrAttendanceNetworks" PRIMARY KEY ("Id")
            );

            ALTER TABLE "HrAttendanceRecords" ADD COLUMN IF NOT EXISTS "VerificationMethod" integer NOT NULL DEFAULT 0;
            ALTER TABLE "HrAttendanceRecords" ADD COLUMN IF NOT EXISTS "OfficeNetworkLabel" text NULL;

            CREATE TABLE IF NOT EXISTS "HrLeaveRequests" (
                "Id" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "Type" integer NOT NULL,
                "Status" integer NOT NULL,
                "StartDate" date NOT NULL,
                "EndDate" date NOT NULL,
                "Days" numeric NOT NULL,
                "Reason" text NULL,
                "MedicalCertificateDocumentId" uuid NULL,
                "ApprovedBy" text NULL,
                "ApprovedAt" timestamp with time zone NULL,
                "DecisionNotes" text NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrLeaveRequests" PRIMARY KEY ("Id")
            );
            ALTER TABLE "HrLeaveRequests" ADD COLUMN IF NOT EXISTS "StartSession" text NOT NULL DEFAULT 'AM';
            ALTER TABLE "HrLeaveRequests" ADD COLUMN IF NOT EXISTS "EndSession" text NOT NULL DEFAULT 'PM';

            CREATE TABLE IF NOT EXISTS "HrPublicHolidays" (
                "Id" uuid NOT NULL,
                "StateCode" text NOT NULL,
                "Year" integer NOT NULL,
                "Date" date NOT NULL,
                "Name" text NOT NULL,
                "IsSubstitute" boolean NOT NULL,
                "SourceTitle" text NOT NULL,
                "SourceUrl" text NOT NULL,
                "Notes" text NULL,
                "CreatedBy" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "UpdatedBy" text NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrPublicHolidays" PRIMARY KEY ("Id")
            );
            CREATE TABLE IF NOT EXISTS "HrPublicHolidayImportStatuses" (
                "Id" uuid NOT NULL,
                "StateCode" text NOT NULL,
                "Year" integer NOT NULL,
                "Status" text NOT NULL,
                "LastAttemptAt" timestamp with time zone NULL,
                "LastAttemptId" uuid NULL,
                "LastSuccessAt" timestamp with time zone NULL,
                "NextAttemptAt" timestamp with time zone NULL,
                "ConsecutiveFailures" integer NOT NULL,
                "ImportedCount" integer NOT NULL,
                "SkippedManualCount" integer NOT NULL,
                "SourceTitle" text NOT NULL,
                "SourceUrl" text NOT NULL,
                "LastError" text NULL,
                "UpdatedBy" text NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrPublicHolidayImportStatuses" PRIMARY KEY ("Id")
            );
            ALTER TABLE "HrPublicHolidayImportStatuses" ADD COLUMN IF NOT EXISTS "LastAttemptId" uuid NULL;

            CREATE TABLE IF NOT EXISTS "HrLeaveBalances" (
                "Id" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "AnnualLeaveDays" numeric NOT NULL,
                "MedicalLeaveDays" numeric NOT NULL,
                "Notes" text NULL,
                CONSTRAINT "PK_HrLeaveBalances" PRIMARY KEY ("Id")
            );

            CREATE TABLE IF NOT EXISTS "HrLeavePolicies" (
                "Id" uuid NOT NULL,
                "Role" text NOT NULL,
                "AnnualLeaveDays" numeric NOT NULL,
                "MedicalLeaveDays" numeric NOT NULL,
                "Notes" text NULL,
                CONSTRAINT "PK_HrLeavePolicies" PRIMARY KEY ("Id")
            );

            CREATE TABLE IF NOT EXISTS "HrLeaveAdjustments" (
                "Id" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "Type" integer NOT NULL,
                "Direction" integer NOT NULL,
                "Days" numeric NOT NULL,
                "AnnualLeaveBefore" numeric NOT NULL,
                "MedicalLeaveBefore" numeric NOT NULL,
                "AnnualLeaveAfter" numeric NOT NULL,
                "MedicalLeaveAfter" numeric NOT NULL,
                "Reason" text NOT NULL,
                "AdjustedBy" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrLeaveAdjustments" PRIMARY KEY ("Id")
            );

            CREATE TABLE IF NOT EXISTS "HrPayrollProfiles" (
                "Id" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "EmploymentType" integer NOT NULL DEFAULT 0,
                "MonthlyBaseSalary" numeric NOT NULL,
                "HourlyRate" numeric NOT NULL DEFAULT 0,
                "OvertimeHours" numeric NOT NULL,
                "OvertimeRate" numeric NOT NULL,
                "Allowances" numeric NOT NULL,
                "ManualDeductions" numeric NOT NULL,
                "Notes" text NULL,
                CONSTRAINT "PK_HrPayrollProfiles" PRIMARY KEY ("Id")
            );

            ALTER TABLE "HrPayrollProfiles" ADD COLUMN IF NOT EXISTS "EmploymentType" integer NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayrollProfiles" ADD COLUMN IF NOT EXISTS "HourlyRate" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayrollProfiles" ADD COLUMN IF NOT EXISTS "MonthlyPayrollMethod" integer NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayrollProfiles" ADD COLUMN IF NOT EXISTS "StandardMalaysianContributions" boolean NOT NULL DEFAULT false;
            CREATE TABLE IF NOT EXISTS "HrPayrollDayReviews" (
                "Id" uuid PRIMARY KEY, "PayPeriodId" uuid NOT NULL, "StaffUserId" text NOT NULL,
                "CreditedDays" numeric NOT NULL, "Notes" text NOT NULL, "SourceHash" text NOT NULL,
                "ReviewedBy" text NOT NULL, "ReviewedAt" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrPayrollDayReviews_PayPeriodId_StaffUserId" ON "HrPayrollDayReviews" ("PayPeriodId", "StaffUserId");

            CREATE TABLE IF NOT EXISTS "HrPayPeriods" (
                "Id" uuid NOT NULL,
                "Name" text NOT NULL,
                "StartDate" date NOT NULL,
                "EndDate" date NOT NULL,
                "WorkingDays" integer NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrPayPeriods" PRIMARY KEY ("Id")
            );

            CREATE TABLE IF NOT EXISTS "HrPayslips" (
                "Id" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "PayPeriodId" uuid NOT NULL,
                "Status" integer NOT NULL,
                "EmploymentType" integer NOT NULL DEFAULT 0,
                "BaseSalary" numeric NOT NULL,
                "HourlyRate" numeric NOT NULL DEFAULT 0,
                "WorkedHours" numeric NOT NULL DEFAULT 0,
                "AttendancePay" numeric NOT NULL DEFAULT 0,
                "WorkingDays" integer NOT NULL,
                "DailySalary" numeric NOT NULL,
                "UnpaidLeaveDays" numeric NOT NULL,
                "UnpaidLeaveDeduction" numeric NOT NULL,
                "OvertimePay" numeric NOT NULL,
                "Allowances" numeric NOT NULL,
                "ManualDeductions" numeric NOT NULL,
                "GrossPay" numeric NOT NULL,
                "NetPay" numeric NOT NULL,
                "GeneratedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_HrPayslips" PRIMARY KEY ("Id")
            );

            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "EmploymentType" integer NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "HourlyRate" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "WorkedHours" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "AttendancePay" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "MonthlyPayrollMethod" integer NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "ReviewedCreditedDays" numeric NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "WorkerExtraDayPay" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "WorkerDayDeduction" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "DayReviewNotes" text NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "DayReviewSourceHash" text NULL;

            CREATE TABLE IF NOT EXISTS "HrWorkSchedules" (
                "Id" uuid PRIMARY KEY, "StaffUserId" text NOT NULL, "AttendanceDate" date NOT NULL,
                "StartAt" timestamp with time zone NOT NULL, "EndAt" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrWorkSchedules_StaffUserId_AttendanceDate" ON "HrWorkSchedules" ("StaffUserId", "AttendanceDate");
            CREATE TABLE IF NOT EXISTS "HrOfficeAdminMemberships" (
                "Id" uuid PRIMARY KEY, "StaffUserId" text NOT NULL, "ActiveFrom" date NOT NULL,
                "ActiveThrough" date NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrOfficeAdminMemberships_StaffUserId"
                ON "HrOfficeAdminMemberships" ("StaffUserId") WHERE "ActiveThrough" IS NULL;
            CREATE TABLE IF NOT EXISTS "HrOfficeAdminDuties" (
                "Id" uuid PRIMARY KEY, "SundayDate" date NOT NULL, "StaffUserId" text NOT NULL,
                "RestDate" date NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrOfficeAdminDuties_SundayDate" ON "HrOfficeAdminDuties" ("SundayDate");
            CREATE TABLE IF NOT EXISTS "HrBrokerSwapRequests" (
                "Id" uuid PRIMARY KEY, "RequesterId" text NOT NULL, "RequesterName" text NOT NULL,
                "RequesterShiftId" uuid NOT NULL, "RequesterStartAt" timestamp with time zone NOT NULL, "RequesterEndAt" timestamp with time zone NOT NULL,
                "PeerId" text NOT NULL, "PeerName" text NOT NULL, "PeerShiftId" uuid NOT NULL,
                "PeerStartAt" timestamp with time zone NOT NULL, "PeerEndAt" timestamp with time zone NOT NULL,
                "Status" integer NOT NULL, "CreatedAt" timestamp with time zone NOT NULL
            );
            CREATE TABLE IF NOT EXISTS "HrTimeReviews" (
                "Id" uuid PRIMARY KEY REFERENCES "HrAttendanceRecords" ("Id") ON DELETE RESTRICT,
                "Version" integer NOT NULL, "BreakStart" timestamptz, "BreakEnd" timestamptz,
                "BreakReason" text, "BreakStatus" text, "BreakReviewer" text, "BreakReviewedAt" timestamptz,
                "OtMinutes" integer, "OtReason" text, "OtStatus" text, "OtReviewer" text, "OtReviewedAt" timestamptz
            );
            CREATE TABLE IF NOT EXISTS "HrAttendanceCorrections" (
                "Id" uuid PRIMARY KEY, "AttendanceRecordId" uuid NULL, "StaffUserId" text NOT NULL,
                "AttendanceDate" date NOT NULL, "OriginalCheckInAt" timestamp with time zone NULL,
                "OriginalCheckOutAt" timestamp with time zone NULL, "OriginalStatus" integer NULL,
                "CheckInAt" timestamp with time zone NOT NULL, "CheckOutAt" timestamp with time zone NOT NULL,
                "Reason" text NOT NULL, "Status" integer NOT NULL, "RequestedBy" text NOT NULL,
                "RequestedAt" timestamp with time zone NOT NULL, "DecidedBy" text NULL,
                "DecidedAt" timestamp with time zone NULL, "DecisionNotes" text NULL
            );
            ALTER TABLE "HrAttendanceCorrections" ALTER COLUMN "CheckOutAt" DROP NOT NULL;
            CREATE INDEX IF NOT EXISTS "IX_HrAttendanceCorrections_StaffUserId_AttendanceDate" ON "HrAttendanceCorrections" ("StaffUserId", "AttendanceDate");
            ALTER TABLE "HrAttendanceRecords" ADD COLUMN IF NOT EXISTS "ScheduledEndAt" timestamp with time zone NULL;
            ALTER TABLE "HrAttendanceRecords" ADD COLUMN IF NOT EXISTS "EarlyCheckOutReason" text NULL;
            ALTER TABLE "HrAttendanceRecords" ADD COLUMN IF NOT EXISTS "EmploymentCategory" text NULL;
            ALTER TABLE "HrAttendanceRecords" ADD COLUMN IF NOT EXISTS "LateCheckInReason" text NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "EmployeeEpf" numeric NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "EmployerEpf" numeric NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "EmployeeSocso" numeric NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "Bonus" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "AdminLoanCommission" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "AdminLoanClaimCount" integer NOT NULL DEFAULT 0;
            CREATE TABLE IF NOT EXISTS "HrLoanCommissionClaims" (
                "Id" uuid PRIMARY KEY, "LoanId" uuid NOT NULL, "VehiclePlate" text NOT NULL,
                "StaffUserId" text NOT NULL, "PayPeriodId" uuid NOT NULL, "Status" integer NOT NULL, "IsSpecialCase" boolean NOT NULL DEFAULT TRUE, "Amount" numeric NOT NULL DEFAULT 100,
                "SubmittedAt" timestamptz NOT NULL, "ReviewedAt" timestamptz NULL, "ReviewedBy" text NULL, "ReviewNote" text NULL
            );
            ALTER TABLE "HrLoanCommissionClaims" ADD COLUMN IF NOT EXISTS "IsSpecialCase" boolean NOT NULL DEFAULT TRUE;
            ALTER TABLE "HrLoanCommissionClaims" ADD COLUMN IF NOT EXISTS "Amount" numeric NOT NULL DEFAULT 100;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrLoanCommissionClaims_LoanId" ON "HrLoanCommissionClaims" ("LoanId") WHERE "Status" <> 2;
            CREATE INDEX IF NOT EXISTS "IX_HrLoanCommissionClaims_PayPeriodId_StaffUserId" ON "HrLoanCommissionClaims" ("PayPeriodId", "StaffUserId");
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "EmployerSocso" numeric NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "EmployeeEis" numeric NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "EmployerEis" numeric NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "Pcb" numeric NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "StatutoryReference" text NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "PreparedBy" text NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "SubmittedBy" text NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "SubmittedAt" timestamp with time zone NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "FinanceApprovedBy" text NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "BossApprovedBy" text NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "ReviewNotes" text NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "FinanceApprovedAt" timestamp with time zone NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "BossApprovedAt" timestamp with time zone NULL;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "Version" integer NOT NULL DEFAULT 0;
            ALTER TABLE "HrPayslips" ADD COLUMN IF NOT EXISTS "StaffName" text NULL;

            DROP INDEX IF EXISTS "IX_HrAttendanceRecords_StaffUserId_AttendanceDate";
            CREATE INDEX IF NOT EXISTS "IX_HrAttendanceRecords_StaffUserId_AttendanceDate" ON "HrAttendanceRecords" ("StaffUserId", "AttendanceDate");
            CREATE INDEX IF NOT EXISTS "IX_HrAttendanceQrChallenges_ExpiresAt" ON "HrAttendanceQrChallenges" ("ExpiresAt");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrAttendanceQrRedemptions_ChallengeId_StaffUserId_Action" ON "HrAttendanceQrRedemptions" ("ChallengeId", "StaffUserId", "Action");
            CREATE INDEX IF NOT EXISTS "IX_HrBusinessTrips_StaffUserId_StartDate_EndDate" ON "HrBusinessTrips" ("StaffUserId", "StartDate", "EndDate");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrAttendanceReminderPolicies_Type" ON "HrAttendanceReminderPolicies" ("Type");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrAttendanceNetworks_Cidr" ON "HrAttendanceNetworks" ("Cidr");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrLeaveBalances_StaffUserId" ON "HrLeaveBalances" ("StaffUserId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrPublicHolidays_StateCode_Date_IsSubstitute" ON "HrPublicHolidays" ("StateCode", "Date", "IsSubstitute");
            CREATE INDEX IF NOT EXISTS "IX_HrPublicHolidays_StateCode_Year_Date" ON "HrPublicHolidays" ("StateCode", "Year", "Date");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrPublicHolidayImportStatuses_StateCode_Year" ON "HrPublicHolidayImportStatuses" ("StateCode", "Year");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrLeavePolicies_Role" ON "HrLeavePolicies" ("Role");
            CREATE INDEX IF NOT EXISTS "IX_HrLeaveAdjustments_StaffUserId_CreatedAt" ON "HrLeaveAdjustments" ("StaffUserId", "CreatedAt");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrPayrollProfiles_StaffUserId" ON "HrPayrollProfiles" ("StaffUserId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrPayPeriods_Name" ON "HrPayPeriods" ("Name");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_HrPayslips_StaffUserId_PayPeriodId" ON "HrPayslips" ("StaffUserId", "PayPeriodId");
        """);
        // Route legacy submissions once without recording a fictitious Finance approval.
        await db.HrPayslips.Where(slip => slip.Status == HrPayslipStatus.PendingFinance)
            .ExecuteUpdateAsync(update => update
                .SetProperty(slip => slip.Status, HrPayslipStatus.PendingBoss)
                .SetProperty(slip => slip.Version, slip => slip.Version + 1));
        await SeedOfficialJohorHolidaysAsync(db);
    }

    private static async Task SeedOfficialJohorHolidaysAsync(AppDbContext db)
    {
        const string sourceTitle = "Cuti Umum Johor 2026";
        const string sourceUrl = "https://www.johor.gov.my/rakyat/cuti-umum-2";
        var official = new (DateOnly Date, string Name, bool IsSubstitute, string? Notes)[]
        {
            (new(2026, 2, 1), "Hari Thaipusam", false, "Johor state holiday; Sunday replacement follows the official notice."),
            (new(2026, 2, 2), "Hari Thaipusam (replacement day)", true, "Replacement for Sunday 1 February 2026."),
            (new(2026, 2, 17), "Tahun Baru Cina", false, null),
            (new(2026, 2, 18), "Tahun Baru Cina (Hari Kedua)", false, null),
            (new(2026, 2, 19), "Awal Ramadhan", false, "Johor state holiday."),
            (new(2026, 3, 21), "Hari Raya Puasa", false, "Subject to amendment in the official notice."),
            (new(2026, 3, 22), "Hari Raya Puasa (Hari Kedua)", false, "Subject to amendment in the official notice."),
            (new(2026, 3, 23), "Hari Keputeraan Rasmi DYMM Sultan Johor", false, "Johor state holiday."),
            (new(2026, 3, 24), "Hari Raya Puasa (replacement day)", true, "Replacement for Sunday 22 March 2026; 23 March is also a holiday."),
            (new(2026, 5, 1), "Hari Pekerja", false, null),
            (new(2026, 5, 27), "Hari Raya Qurban", false, "Subject to amendment in the official notice."),
            (new(2026, 5, 31), "Hari Wesak", false, null),
            (new(2026, 6, 1), "Hari Keputeraan Seri Paduka Baginda Yang di-Pertuan Agong", false, null),
            (new(2026, 6, 2), "Hari Wesak (replacement day)", true, "Replacement for Sunday 31 May 2026; 1 June is also a holiday."),
            (new(2026, 6, 17), "Awal Muharram (Ma’al Hijrah)", false, null),
            (new(2026, 7, 21), "Hari Hol Almarhum Sultan Iskandar", false, "Johor state holiday."),
            (new(2026, 8, 25), "Hari Keputeraan Nabi Muhammad S.A.W. (Maulidur Rasul)", false, null),
            (new(2026, 8, 31), "Hari Kebangsaan", false, null),
            (new(2026, 9, 16), "Hari Malaysia", false, null),
            (new(2026, 11, 8), "Hari Deepavali", false, "Subject to amendment in the official notice."),
            (new(2026, 11, 9), "Hari Deepavali (replacement day)", true, "Replacement for Sunday 8 November 2026."),
            (new(2026, 12, 25), "Hari Krismas", false, null)
        };

        foreach (var item in official)
        {
            if (await db.HrPublicHolidays.AnyAsync(existing => existing.StateCode == "JHR" && existing.Date == item.Date && existing.IsSubstitute == item.IsSubstitute)) continue;
            db.HrPublicHolidays.Add(new HrPublicHoliday
            {
                StateCode = "JHR",
                Year = item.Date.Year,
                Date = item.Date,
                Name = item.Name,
                IsSubstitute = item.IsSubstitute,
                SourceTitle = sourceTitle,
                SourceUrl = sourceUrl,
                Notes = item.Notes,
                CreatedBy = "system",
                UpdatedBy = "system"
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task EnsureOcrSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "OcrJobs" (
                "Id" uuid NOT NULL,
                "DocumentId" uuid NOT NULL,
                "Category" integer NOT NULL,
                "Status" integer NOT NULL,
                "Progress" integer NOT NULL,
                "ResultJson" text NOT NULL,
                "Warnings" text[] NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "CompletedAt" timestamp with time zone NULL,
                CONSTRAINT "PK_OcrJobs" PRIMARY KEY ("Id")
            );

            ALTER TABLE "OcrJobs" ADD COLUMN IF NOT EXISTS "ReviewDecision" integer NOT NULL DEFAULT 0;
            ALTER TABLE "OcrJobs" ADD COLUMN IF NOT EXISTS "ReviewNotes" text NULL;
            ALTER TABLE "OcrJobs" ADD COLUMN IF NOT EXISTS "ReviewedBy" text NULL;
            ALTER TABLE "OcrJobs" ADD COLUMN IF NOT EXISTS "ReviewedAt" timestamp with time zone NULL;
            ALTER TABLE "OcrJobs" ADD COLUMN IF NOT EXISTS "ReviewedResultJson" text NULL;
            ALTER TABLE "OcrJobs" ADD COLUMN IF NOT EXISTS "ReviewChangesJson" text NULL;
            ALTER TABLE "OcrJobs" ADD COLUMN IF NOT EXISTS "ComparedFieldCount" integer NOT NULL DEFAULT 0;
            ALTER TABLE "OcrJobs" ADD COLUMN IF NOT EXISTS "CorrectFieldCount" integer NOT NULL DEFAULT 0;

            CREATE INDEX IF NOT EXISTS "IX_OcrJobs_DocumentId" ON "OcrJobs" ("DocumentId");
        """);
    }

    private static async Task EnsureVehicleEnhancementSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "StockLocation" text NOT NULL DEFAULT '';
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "PurchaseSource" integer NOT NULL DEFAULT 3;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "HasSpareKey" boolean NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "ChassisNumber" text NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "EngineNumber" text NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "PublicDescriptionMarkdown" text NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "DealerProcessingFee" numeric NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "DealerTrailerFee" numeric NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "DealerParkingFee" numeric NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "DealerLateCharge" numeric NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "DealerDiscount" numeric NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "DealerTrailerFeeDocumentId" uuid NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "DealerParkingFeeDocumentId" uuid NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "DealerLateChargeDocumentId" uuid NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "DealerDiscountDocumentId" uuid NULL;

            CREATE TABLE IF NOT EXISTS "StockMovements" (
                "Id" uuid NOT NULL,
                "VehicleId" uuid NOT NULL,
                "FieldName" text NOT NULL,
                "PreviousValue" text NOT NULL,
                "NewValue" text NOT NULL,
                "Reason" text NOT NULL,
                "Actor" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_StockMovements" PRIMARY KEY ("Id")
            );

            CREATE INDEX IF NOT EXISTS "IX_StockMovements_VehicleId_CreatedAt" ON "StockMovements" ("VehicleId", "CreatedAt");
        """);
    }

    private static async Task EnsureVehiclePricingSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "ModifiedPurchasePrice" numeric NULL;
            UPDATE "Vehicles"
            SET "ModifiedPurchasePrice" = "PurchasePrice"
            WHERE "ModifiedPurchasePrice" IS NULL;
        """);
    }

    public static async Task EnsureVehicleIntakeTimestampSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await EnsureVehicleIntakeTimestampSchemaAsync(db);
    }

    private static async Task EnsureVehicleIntakeTimestampSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "IntakeAt" timestamp with time zone NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "HasBankDebt" boolean NULL;
            UPDATE "Vehicles"
            SET "IntakeAt" = ("IntakeDate"::timestamp AT TIME ZONE 'Asia/Singapore')
            WHERE "IntakeAt" IS NULL;
        """);
    }

    private static async Task EnsureAiUsageSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "AiServiceLimits" (
                "Id" uuid NOT NULL,
                "Service" integer NOT NULL,
                "IsEnabled" boolean NOT NULL,
                "MonthlyRequestLimit" integer NOT NULL,
                "PerStaffDailyRequestLimit" integer NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                "UpdatedBy" text NOT NULL,
                CONSTRAINT "PK_AiServiceLimits" PRIMARY KEY ("Id")
            );

            CREATE TABLE IF NOT EXISTS "AiUsageRecords" (
                "Id" uuid NOT NULL,
                "Service" integer NOT NULL,
                "SourceDocumentId" uuid NOT NULL,
                "StaffUserId" text NOT NULL,
                "Status" integer NOT NULL,
                "RequestedAt" timestamp with time zone NOT NULL,
                "CompletedAt" timestamp with time zone NULL,
                CONSTRAINT "PK_AiUsageRecords" PRIMARY KEY ("Id")
            );

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_AiServiceLimits_Service" ON "AiServiceLimits" ("Service");
            CREATE INDEX IF NOT EXISTS "IX_AiUsageRecords_Service_RequestedAt" ON "AiUsageRecords" ("Service", "RequestedAt");
            CREATE INDEX IF NOT EXISTS "IX_AiUsageRecords_Service_StaffUserId_RequestedAt" ON "AiUsageRecords" ("Service", "StaffUserId", "RequestedAt");
        """);
    }

    private static async Task EnsureVehicleCatalogSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "VehicleCatalogModels" (
                "Id" uuid NOT NULL,
                "Make" text NOT NULL,
                "Model" text NOT NULL,
                "IsActive" boolean NOT NULL,
                CONSTRAINT "PK_VehicleCatalogModels" PRIMARY KEY ("Id")
            );

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_VehicleCatalogModels_Make_Model" ON "VehicleCatalogModels" ("Make", "Model");
        """);
    }

    private static async Task EnsureVehiclePhotoAttributionSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "VehiclePhotos" ADD COLUMN IF NOT EXISTS "IsRepresentativeImage" boolean NOT NULL DEFAULT FALSE;
            ALTER TABLE "VehiclePhotos" ADD COLUMN IF NOT EXISTS "SourceName" text NULL;
            ALTER TABLE "VehiclePhotos" ADD COLUMN IF NOT EXISTS "SourceUrl" text NULL;
            ALTER TABLE "VehiclePhotos" ADD COLUMN IF NOT EXISTS "CreatorAttribution" text NULL;
            ALTER TABLE "VehiclePhotos" ADD COLUMN IF NOT EXISTS "LicenseName" text NULL;
            ALTER TABLE "VehiclePhotos" ADD COLUMN IF NOT EXISTS "LicenseUrl" text NULL;
            ALTER TABLE "VehiclePhotos" ADD COLUMN IF NOT EXISTS "SortOrder" integer NULL;
        """);
    }

    private static async Task EnsureDocumentOwnershipSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "RepairJobId" uuid NULL;
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "PaymentRecordId" uuid NULL;
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "CollectionTransactionId" uuid NULL;
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "BankSettlementId" uuid NULL;
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "OwnerId" uuid NULL;
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "LoanApplicationId" uuid NULL;
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "OwnershipType" integer NOT NULL DEFAULT 2;
            ALTER TABLE "Owners" ADD COLUMN IF NOT EXISTS "IcNumber" text NULL;
            ALTER TABLE "Owners" ADD COLUMN IF NOT EXISTS "Address" text NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_Owners_NormalizedIcNumber"
                ON "Owners" ((regexp_replace(COALESCE("IcNumber", ''), '[^0-9]', '', 'g')))
                WHERE regexp_replace(COALESCE("IcNumber", ''), '[^0-9]', '', 'g') <> '';

            UPDATE "DocumentBlobs"
            SET "OwnershipType" = CASE
                WHEN "OwnerId" IS NOT NULL THEN 0
                WHEN "CustomerId" IS NOT NULL THEN 1
                WHEN "Category" IN (1, 2, 4) THEN 0
                WHEN "Category" IN (3, 6, 7, 8) THEN 1
                ELSE 2
            END
            WHERE "OwnershipType" = 2
              AND ("OwnerId" IS NOT NULL OR "CustomerId" IS NOT NULL OR "Category" IN (1, 2, 3, 4, 6, 7, 8));

            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_OwnerId" ON "DocumentBlobs" ("OwnerId");
            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_LoanApplicationId" ON "DocumentBlobs" ("LoanApplicationId");
            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_RepairJobId" ON "DocumentBlobs" ("RepairJobId");
            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_PaymentRecordId" ON "DocumentBlobs" ("PaymentRecordId");
            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_CollectionTransactionId" ON "DocumentBlobs" ("CollectionTransactionId");
            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_OwnershipType" ON "DocumentBlobs" ("OwnershipType");
        """);
    }

    private static async Task EnsureCashCustodySchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "CashHandovers" (
                "Id" uuid NOT NULL,
                "PaymentRecordId" uuid NOT NULL,
                "CollectionTransactionId" uuid NULL,
                "VehicleId" uuid NOT NULL,
                "CustomerId" uuid NOT NULL,
                "Amount" numeric NOT NULL,
                "Status" integer NOT NULL,
                "CollectedByUserId" text NOT NULL,
                "CollectedAt" timestamp with time zone NOT NULL,
                "HandoverRequestedAt" timestamp with time zone NULL,
                "HandedOverByUserId" text NULL,
                "HandedOverToUserId" text NULL,
                "HandedOverAt" timestamp with time zone NULL,
                "AcceptedByUserId" text NULL,
                "AcceptedAt" timestamp with time zone NULL,
                "RejectedByUserId" text NULL,
                "RejectedAt" timestamp with time zone NULL,
                "RejectionReason" text NULL,
                "Notes" text NULL,
                "OfficialReceiptId" uuid NULL,
                "OfficialReceiptNumber" text NULL,
                "Version" bigint NOT NULL DEFAULT 0,
                CONSTRAINT "PK_CashHandovers" PRIMARY KEY ("Id")
            );

            ALTER TABLE "CashHandovers" ADD COLUMN IF NOT EXISTS "CollectionTransactionId" uuid NULL;
            ALTER TABLE "CashHandovers" ADD COLUMN IF NOT EXISTS "HandedOverByUserId" text NULL;
            ALTER TABLE "CashHandovers" ADD COLUMN IF NOT EXISTS "Version" bigint NOT NULL DEFAULT 0;
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1
                    FROM pg_indexes
                    WHERE schemaname = current_schema()
                      AND indexname = 'IX_CashHandovers_PaymentRecordId'
                      AND indexdef NOT LIKE '%WHERE%'
                ) THEN
                    DROP INDEX "IX_CashHandovers_PaymentRecordId";
                END IF;
            END $$;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_CashHandovers_PaymentRecordId" ON "CashHandovers" ("PaymentRecordId") WHERE "CollectionTransactionId" IS NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_CashHandovers_CollectionTransactionId" ON "CashHandovers" ("CollectionTransactionId") WHERE "CollectionTransactionId" IS NOT NULL;
            CREATE INDEX IF NOT EXISTS "IX_CashHandovers_Status_CollectedAt" ON "CashHandovers" ("Status", "CollectedAt");

            CREATE TABLE IF NOT EXISTS "OfficialReceipts" (
                "Id" uuid NOT NULL,
                "CashHandoverId" uuid NOT NULL,
                "PaymentRecordId" uuid NOT NULL,
                "ReceiptNumber" text NOT NULL,
                "Amount" numeric NOT NULL,
                "Content" bytea NOT NULL,
                "ContentMimeType" text NOT NULL,
                "CreatedBy" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_OfficialReceipts" PRIMARY KEY ("Id")
            );

            CREATE UNIQUE INDEX IF NOT EXISTS "IX_OfficialReceipts_CashHandoverId" ON "OfficialReceipts" ("CashHandoverId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_OfficialReceipts_ReceiptNumber" ON "OfficialReceipts" ("ReceiptNumber");

            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "OfficialReceiptId" uuid NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "OfficialReceiptNumber" text NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "OfficialReceiptVoided" boolean NOT NULL DEFAULT FALSE;
            ALTER TABLE "OfficialReceipts" ALTER COLUMN "CashHandoverId" DROP NOT NULL;
            ALTER TABLE "OfficialReceipts" ADD COLUMN IF NOT EXISTS "CollectionTransactionId" uuid NULL;
            ALTER TABLE "OfficialReceipts" ADD COLUMN IF NOT EXISTS "FinanceInvoiceId" uuid NULL;
            ALTER TABLE "OfficialReceipts" ADD COLUMN IF NOT EXISTS "EvidenceDocumentId" uuid NULL;
            ALTER TABLE "OfficialReceipts" ADD COLUMN IF NOT EXISTS "IsVoided" boolean NOT NULL DEFAULT FALSE;
            ALTER TABLE "OfficialReceipts" ADD COLUMN IF NOT EXISTS "VoidedBy" text NULL;
            ALTER TABLE "OfficialReceipts" ADD COLUMN IF NOT EXISTS "VoidedAt" timestamp with time zone NULL;
            ALTER TABLE "OfficialReceipts" ADD COLUMN IF NOT EXISTS "VoidReason" text NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_OfficialReceipts_CollectionTransactionId" ON "OfficialReceipts" ("CollectionTransactionId") WHERE "CollectionTransactionId" IS NOT NULL;
        """);
    }

    public static async Task EnsureFinanceRepairEnhancementSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "ReceiptNumber" text NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "InvoiceNumber" text NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "BossChecked" boolean NOT NULL DEFAULT false;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "DocumentsPrepared" boolean NOT NULL DEFAULT false;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "ChecklistValidated" boolean NOT NULL DEFAULT false;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "SalesPrice" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "InterestAdditionalCharges" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "NcdAmount" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "WindscreenCharges" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "OutstationDeliveryDate" date NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "BankName" text NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "BankFollowUpDate" date NULL;

            ALTER TABLE "RepairJobs" ADD COLUMN IF NOT EXISTS "RepairPart" text NOT NULL DEFAULT '';
            ALTER TABLE "RepairJobs" ADD COLUMN IF NOT EXISTS "ApprovalStatus" integer NOT NULL DEFAULT 1;
            ALTER TABLE "RepairJobs" ADD COLUMN IF NOT EXISTS "ApprovalNotes" text NULL;
            ALTER TABLE "RepairJobs" ADD COLUMN IF NOT EXISTS "ApprovedBy" text NULL;
            ALTER TABLE "RepairJobs" ADD COLUMN IF NOT EXISTS "ApprovedAt" timestamp with time zone NULL;
            ALTER TABLE "RepairJobs" ADD COLUMN IF NOT EXISTS "AssignedTo" text NULL;
            ALTER TABLE "RepairJobs" ADD COLUMN IF NOT EXISTS "StartedOn" date NULL;
            ALTER TABLE "RepairJobs" ADD COLUMN IF NOT EXISTS "ExpectedCompletionDate" date NULL;
            ALTER TABLE "RepairJobs" ADD COLUMN IF NOT EXISTS "CreatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP;

            ALTER TABLE "Leads" ADD COLUMN IF NOT EXISTS "ClosureOutcome" integer NULL;
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "SoldAt" timestamp with time zone NULL;

            ALTER TABLE "SupplierInvoices" ADD COLUMN IF NOT EXISTS "PlateNumberOnInvoice" text NULL;
            ALTER TABLE "SupplierInvoices" ADD COLUMN IF NOT EXISTS "DueDate" date NULL;
            ALTER TABLE "SupplierInvoices" ADD COLUMN IF NOT EXISTS "PaidAt" date NULL;
            ALTER TABLE "SupplierInvoices" ADD COLUMN IF NOT EXISTS "CreatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP;

            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "OwnerId" uuid NULL;
            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "Direction" integer NOT NULL DEFAULT 0;
            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "PurchasePriceSnapshot" numeric NULL;
            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "BankDebtAmount" numeric NULL;
            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "BankName" text NULL;
            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "BankAccountNumber" text NULL;
            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "ReplacesSettlementId" uuid NULL;
            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "SupersededById" uuid NULL;
            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "PaymentDocumentId" uuid NULL;
            ALTER TABLE "SettlementReminders" ADD COLUMN IF NOT EXISTS "PaidOn" date NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_SettlementReplacement" ON "SettlementReminders" ("ReplacesSettlementId") WHERE "ReplacesSettlementId" IS NOT NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_SettlementPaymentDocument" ON "SettlementReminders" ("PaymentDocumentId") WHERE "PaymentDocumentId" IS NOT NULL;

            ALTER TABLE "AspNetUsers" ADD COLUMN IF NOT EXISTS "EmploymentCategory" text NULL;
            ALTER TABLE "AspNetUsers" ADD COLUMN IF NOT EXISTS "WorkSchedule" text NULL;
            ALTER TABLE "AspNetUsers" ADD COLUMN IF NOT EXISTS "ScheduleHistoryJson" text NULL;
            ALTER TABLE "AspNetUsers" ADD COLUMN IF NOT EXISTS "BrokerGrade" integer NULL;

            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InsuranceExpiryDate" date NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "RoadTaxExpiryDate" date NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "WindscreenInsuranceExpiryDate" date NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InspectionBookingReference" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InspectionReportReference" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "NotificationSent" boolean NOT NULL DEFAULT false;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "TwoDayNoticeSent" boolean NOT NULL DEFAULT false;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InsurancePolicyReference" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InsuranceCompany" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InsurancePrice" numeric NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InsuranceSumInsured" numeric NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "InsuranceHandled" boolean NOT NULL DEFAULT false;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "RoadTaxReceiptReference" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "RoadTaxPaidViaEAuto" boolean NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "RoadTaxHandled" boolean NOT NULL DEFAULT false;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "WindscreenPolicyReference" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "WindscreenInsuranceHandled" boolean NOT NULL DEFAULT false;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "HandoverPhotoCaptured" boolean NOT NULL DEFAULT false;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "SignedHandoverReceived" boolean NOT NULL DEFAULT false;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "CustomerAcknowledged" boolean NOT NULL DEFAULT false;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "FinalChecklistConfirmed" boolean NOT NULL DEFAULT false;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "DeliveryType" integer NOT NULL DEFAULT 0;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "ScheduledTime" time without time zone NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "DeliveryAddress" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "TransportMethod" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "RescheduleReason" text NULL;
            ALTER TABLE "DeliverySchedules" ADD COLUMN IF NOT EXISTS "CancellationReason" text NULL;

            CREATE TABLE IF NOT EXISTS "DailySpends" (
                "Id" uuid NOT NULL,
                "Description" text NOT NULL,
                "Amount" numeric NOT NULL,
                "DueDate" date NOT NULL,
                "IsPaid" boolean NOT NULL,
                CONSTRAINT "PK_DailySpends" PRIMARY KEY ("Id")
            );

            CREATE TABLE IF NOT EXISTS "BrokerCommissions" (
                "Id" uuid NOT NULL,
                "VehicleId" uuid NOT NULL,
                "BrokerName" text NOT NULL,
                "Amount" numeric NOT NULL,
                "IsPaid" boolean NOT NULL,
                "Cp58Required" boolean NOT NULL,
                "Cp58Prepared" boolean NOT NULL,
                CONSTRAINT "PK_BrokerCommissions" PRIMARY KEY ("Id")
            );
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "DueDate" date NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "BrokerUserId" text NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "BrokerGrade" integer NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "DeliveryDate" date NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "BasePriceSnapshot" numeric NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "ActualPriceSnapshot" numeric NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "ClaimStatus" integer NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "ApprovedByUserId" text NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "ApprovedAt" timestamp with time zone NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "PaidByUserId" text NULL;
            ALTER TABLE "BrokerCommissions" ADD COLUMN IF NOT EXISTS "PaidAt" timestamp with time zone NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_BrokerCommissions_NewClaimVehicle"
                ON "BrokerCommissions" ("VehicleId") WHERE "BrokerUserId" IS NOT NULL;

            CREATE TABLE IF NOT EXISTS "DebtRecoveryCases" (
                "Id" uuid NOT NULL,
                "VehicleId" uuid NOT NULL,
                "CustomerId" uuid NOT NULL,
                "BalanceAmount" numeric NOT NULL,
                "Status" integer NOT NULL,
                "FollowUpDate" date NOT NULL,
                "Notes" text NULL,
                CONSTRAINT "PK_DebtRecoveryCases" PRIMARY KEY ("Id")
            );

            ALTER TABLE "DebtRecoveryCases" ADD COLUMN IF NOT EXISTS "PaymentRecordId" uuid NULL
                REFERENCES "PaymentRecords" ("Id") ON DELETE RESTRICT;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_DebtRecoveryCases_PaymentRecordId" ON "DebtRecoveryCases" ("PaymentRecordId")
                WHERE "PaymentRecordId" IS NOT NULL;

            CREATE TABLE IF NOT EXISTS "PaymentVouchers" (
                "Id" uuid NOT NULL,
                "VehicleId" uuid NOT NULL,
                "PayeeName" text NOT NULL,
                "Amount" numeric NOT NULL,
                "Purpose" text NOT NULL,
                "Status" integer NOT NULL,
                "IssuedDate" date NOT NULL,
                "Notes" text NULL,
                CONSTRAINT "PK_PaymentVouchers" PRIMARY KEY ("Id")
            );
        """);
    }

    private static async Task EnsureFinanceV2SchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "CollectionTransactionId" uuid NULL;
            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_CollectionTransactionId" ON "DocumentBlobs" ("CollectionTransactionId");

            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "CustomerId" uuid NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "CalculatedNettPrice" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "NettPriceVariance" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "NettPriceOverrideReason" text NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "NettPriceOverrideRequestedBy" text NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "NettPriceOverrideRequestedAt" timestamp with time zone NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "NettPriceOverrideApprovedBy" text NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "NettPriceOverrideApprovedAt" timestamp with time zone NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "FormulaVersion" text NOT NULL DEFAULT 'legacy';
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "FinanceWorkflowVersion" integer NOT NULL DEFAULT 1;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "InvoiceGenerated" boolean NOT NULL DEFAULT false;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "AutoCountKeyed" boolean NOT NULL DEFAULT false;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "ExternalSyncStatus" integer NOT NULL DEFAULT 0;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_PaymentRecords_VehicleId_FinanceV2" ON "PaymentRecords" ("VehicleId") WHERE "FinanceWorkflowVersion" = 2;

            WITH "UnambiguousLoanCustomers" AS (
                SELECT "VehicleId", MAX("CustomerId"::text)::uuid AS "CustomerId"
                FROM "LoanApplications"
                WHERE "Status" <> 3
                GROUP BY "VehicleId"
                HAVING COUNT(DISTINCT "CustomerId") = 1
            )
            UPDATE "Vehicles" AS vehicle
            SET "CustomerId" = mapping."CustomerId"
            FROM "UnambiguousLoanCustomers" AS mapping
            WHERE vehicle."Id" = mapping."VehicleId"
              AND vehicle."CustomerId" IS NULL;

            UPDATE "PaymentRecords" AS payment
            SET "CustomerId" = vehicle."CustomerId"
            FROM "Vehicles" AS vehicle
            WHERE payment."VehicleId" = vehicle."Id"
              AND payment."CustomerId" IS NULL
              AND vehicle."CustomerId" IS NOT NULL;

            CREATE TABLE IF NOT EXISTS "FinanceInvoices" (
                "Id" uuid NOT NULL,
                "PaymentRecordId" uuid NOT NULL,
                "VehicleId" uuid NOT NULL,
                "CustomerId" uuid NOT NULL,
                "CustomerName" text NOT NULL DEFAULT '',
                "CustomerPhone" text NULL,
                "CustomerAddress" text NULL,
                "VehiclePlateNumber" text NOT NULL DEFAULT '',
                "VehicleDescription" text NOT NULL DEFAULT '',
                "InvoiceNumber" text NOT NULL,
                "InvoiceDate" date NOT NULL,
                "Amount" numeric NOT NULL,
                "SalesPrice" numeric NOT NULL,
                "InterestAdditionalCharges" numeric NOT NULL,
                "NcdAmount" numeric NOT NULL,
                "WindscreenCharges" numeric NOT NULL,
                "Content" bytea NOT NULL,
                "ContentMimeType" text NOT NULL,
                "CreatedBy" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_FinanceInvoices" PRIMARY KEY ("Id")
            );
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "CustomerName" text NOT NULL DEFAULT '';
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "CustomerPhone" text NULL;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "CustomerAddress" text NULL;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "VehiclePlateNumber" text NOT NULL DEFAULT '';
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "VehicleDescription" text NOT NULL DEFAULT '';
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "Content" bytea NOT NULL DEFAULT '\x'::bytea;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "ContentMimeType" text NOT NULL DEFAULT 'application/pdf';
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "CreatedBy" text NOT NULL DEFAULT '';
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "CreatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "LoanBankName" text NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_FinanceInvoices_PaymentRecordId" ON "FinanceInvoices" ("PaymentRecordId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_FinanceInvoices_InvoiceNumber" ON "FinanceInvoices" ("InvoiceNumber");
            CREATE SEQUENCE IF NOT EXISTS "FinanceInvoiceNumberSequence" AS bigint START WITH 1 INCREMENT BY 1;

            CREATE TABLE IF NOT EXISTS "CollectionTransactions" (
                "Id" uuid NOT NULL,
                "PaymentRecordId" uuid NOT NULL,
                "IdempotencyKey" uuid NOT NULL,
                "IdempotencyFingerprint" text NOT NULL,
                "Amount" numeric NOT NULL,
                "Method" integer NOT NULL,
                "Status" integer NOT NULL,
                "FinancingStatus" integer NOT NULL,
                "Reference" text NULL,
                "NormalizedReference" text NULL,
                "ReceivedDate" date NOT NULL,
                "Notes" text NULL,
                "CreatedBy" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ReconciledBy" text NULL,
                "ReconciledAt" timestamp with time zone NULL,
                "ReversedBy" text NULL,
                "ReversedAt" timestamp with time zone NULL,
                "ReversalReason" text NULL,
                CONSTRAINT "PK_CollectionTransactions" PRIMARY KEY ("Id")
            );
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "IdempotencyKey" uuid NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "IdempotencyFingerprint" text NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "NormalizedReference" text NULL;
            UPDATE "CollectionTransactions" SET "IdempotencyKey" = "Id" WHERE "IdempotencyKey" IS NULL;
            UPDATE "CollectionTransactions" SET "IdempotencyFingerprint" = 'legacy:' || "Id"::text WHERE "IdempotencyFingerprint" IS NULL OR "IdempotencyFingerprint" = '';
            UPDATE "CollectionTransactions" SET "NormalizedReference" = NULLIF(UPPER(BTRIM("Reference")), '') WHERE "Reference" IS NOT NULL AND "NormalizedReference" IS NULL;
            ALTER TABLE "CollectionTransactions" ALTER COLUMN "IdempotencyKey" SET NOT NULL;
            ALTER TABLE "CollectionTransactions" ALTER COLUMN "IdempotencyFingerprint" SET NOT NULL;
            CREATE INDEX IF NOT EXISTS "IX_CollectionTransactions_PaymentRecordId_CreatedAt" ON "CollectionTransactions" ("PaymentRecordId", "CreatedAt");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_CollectionTransactions_PaymentRecordId_IdempotencyKey" ON "CollectionTransactions" ("PaymentRecordId", "IdempotencyKey");
            CREATE INDEX IF NOT EXISTS "IX_CollectionTransactions_Status_ReceivedDate" ON "CollectionTransactions" ("Status", "ReceivedDate");
            CREATE INDEX IF NOT EXISTS "IX_CollectionTransactions_Reference" ON "CollectionTransactions" ("Reference");
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_CollectionTransactions_ActiveMethod_NormalizedReference"
                ON "CollectionTransactions" ("Method", "NormalizedReference")
                WHERE "NormalizedReference" IS NOT NULL AND "Status" <> 2;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "Notes" text NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "CreatedBy" text NOT NULL DEFAULT '';
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "CreatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "ReconciledBy" text NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "ReconciledAt" timestamp with time zone NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "ReversedBy" text NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "ReversedAt" timestamp with time zone NULL;
            ALTER TABLE "CollectionTransactions" ADD COLUMN IF NOT EXISTS "ReversalReason" text NULL;
        """);
    }

    private static async Task EnsureRepairReceiptSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "DocumentBlobs" ADD COLUMN IF NOT EXISTS "OriginalRepairDocumentId" uuid NULL REFERENCES "DocumentBlobs" ("Id") ON DELETE RESTRICT;
            CREATE INDEX IF NOT EXISTS "IX_DocumentBlobs_OriginalRepairDocumentId" ON "DocumentBlobs" ("OriginalRepairDocumentId");
            CREATE TABLE IF NOT EXISTS "SourceRepairReceipts" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "SupplierId" uuid NOT NULL,
                "DocumentId" uuid NOT NULL REFERENCES "DocumentBlobs" ("Id") ON DELETE RESTRICT,
                "InvoiceNumber" text NOT NULL,
                "NormalizedInvoiceNumber" text NOT NULL,
                "InvoiceDate" date NOT NULL,
                "TotalAmount" numeric NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_SourceRepairReceipts_SupplierId_NormalizedInvoiceNumber"
                ON "SourceRepairReceipts" ("SupplierId", "NormalizedInvoiceNumber");
            CREATE INDEX IF NOT EXISTS "IX_SourceRepairReceipts_DocumentId" ON "SourceRepairReceipts" ("DocumentId");
            ALTER TABLE "SupplierInvoices" ADD COLUMN IF NOT EXISTS "SourceRepairReceiptId" uuid NULL REFERENCES "SourceRepairReceipts" ("Id") ON DELETE RESTRICT;
            ALTER TABLE "SupplierInvoices" ADD COLUMN IF NOT EXISTS "OriginalInvoiceNumber" text NULL;
            CREATE INDEX IF NOT EXISTS "IX_SupplierInvoices_SourceRepairReceiptId" ON "SupplierInvoices" ("SourceRepairReceiptId");
            CREATE TABLE IF NOT EXISTS "RepairReceipts" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "RepairJobId" uuid NOT NULL,
                "DocumentId" uuid NOT NULL,
                "SupplierName" text NULL,
                "InvoiceNumber" text NULL,
                "TotalAmount" numeric NULL,
                "CreatedAt" timestamp with time zone NOT NULL
            );
            ALTER TABLE "RepairReceipts" ADD COLUMN IF NOT EXISTS "SourceRepairReceiptId" uuid NULL REFERENCES "SourceRepairReceipts" ("Id") ON DELETE RESTRICT;
            CREATE INDEX IF NOT EXISTS "IX_RepairReceipts_SourceRepairReceiptId" ON "RepairReceipts" ("SourceRepairReceiptId");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_RepairReceipts_DocumentId" ON "RepairReceipts" ("DocumentId");
            CREATE INDEX IF NOT EXISTS "IX_RepairReceipts_RepairJobId" ON "RepairReceipts" ("RepairJobId");
            CREATE TABLE IF NOT EXISTS "RepairReceiptItems" (
                "Id" uuid NOT NULL PRIMARY KEY,
                "RepairReceiptId" uuid NOT NULL,
                "Description" text NOT NULL,
                "RepairPart" text NULL,
                "Quantity" text NULL,
                "Unit" text NULL,
                "UnitPrice" numeric NULL,
                "Amount" numeric NOT NULL,
                "SortOrder" integer NOT NULL
            );
            ALTER TABLE "RepairReceiptItems" ADD COLUMN IF NOT EXISTS "Quantity" text NULL;
            ALTER TABLE "RepairReceiptItems" ADD COLUMN IF NOT EXISTS "Unit" text NULL;
            ALTER TABLE "RepairReceiptItems" ADD COLUMN IF NOT EXISTS "UnitPrice" numeric NULL;
            CREATE INDEX IF NOT EXISTS "IX_RepairReceiptItems_RepairReceiptId_SortOrder" ON "RepairReceiptItems" ("RepairReceiptId", "SortOrder");
        """);
    }

    private static async Task EnsureAutoCountAccountingSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Customers" ADD COLUMN IF NOT EXISTS "TinNumber" text NULL;
            ALTER TABLE "Owners" ADD COLUMN IF NOT EXISTS "TinNumber" text NULL;

            CREATE TABLE IF NOT EXISTS "Suppliers" (
                "Id" uuid NOT NULL,
                "CompanyName" text NOT NULL,
                "RegistrationNumber" text NULL,
                "TinNumber" text NULL,
                "Address" text NOT NULL,
                "Phone" text NOT NULL,
                "ContactPerson" text NULL,
                "AutoCountCreditorCode" text NULL,
                "Status" integer NOT NULL DEFAULT 0,
                "CreatedBy" text NOT NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "ApprovedBy" text NULL,
                "ApprovedAt" timestamp with time zone NULL,
                CONSTRAINT "PK_Suppliers" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Suppliers_CompanyName" ON "Suppliers" ("CompanyName");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Suppliers_AutoCountCreditorCode" ON "Suppliers" ("AutoCountCreditorCode");

            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "SupplierId" uuid NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "InvoiceDate" date NOT NULL DEFAULT CURRENT_DATE;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "PurchaseDate" date NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "PaymentReference" text NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "AccountingStatus" integer NOT NULL DEFAULT 0;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "AccountingConfirmedBy" text NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "AccountingConfirmedAt" timestamp with time zone NULL;
            CREATE TABLE IF NOT EXISTS "PurchaseInvoiceLines" (
                "Id" uuid NOT NULL,
                "PurchaseInvoiceId" uuid NOT NULL,
                "LineType" integer NOT NULL,
                "Description" text NOT NULL,
                "Amount" numeric NOT NULL,
                "DiscountAmount" numeric NOT NULL DEFAULT 0,
                "CapitaliseIntoVehicleCost" boolean NOT NULL,
                CONSTRAINT "PK_PurchaseInvoiceLines" PRIMARY KEY ("Id")
            );
            CREATE INDEX IF NOT EXISTS "IX_PurchaseInvoiceLines_PurchaseInvoiceId_LineType" ON "PurchaseInvoiceLines" ("PurchaseInvoiceId", "LineType");

            ALTER TABLE "SupplierInvoices" ADD COLUMN IF NOT EXISTS "SupplierId" uuid NULL;
            ALTER TABLE "SupplierInvoices" ADD COLUMN IF NOT EXISTS "InvoiceDate" date NULL;

            CREATE TABLE IF NOT EXISTS "DeliveryAccountingCharges" (
                "Id" uuid NOT NULL,
                "DeliveryScheduleId" uuid NOT NULL,
                "VehicleId" uuid NOT NULL,
                "ChargeType" integer NOT NULL,
                "SupplierId" uuid NULL,
                "ProviderName" text NOT NULL,
                "ReferenceNumber" text NULL,
                "InvoiceDate" date NOT NULL,
                "Amount" numeric NOT NULL,
                "PaidOnBehalf" boolean NOT NULL,
                "DocumentId" uuid NULL,
                "AccountingStatus" integer NOT NULL DEFAULT 0,
                "UpdatedBy" text NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                "AccountingConfirmedBy" text NULL,
                "AccountingConfirmedAt" timestamp with time zone NULL,
                CONSTRAINT "PK_DeliveryAccountingCharges" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_DeliveryAccountingCharges_DeliveryScheduleId_ChargeType" ON "DeliveryAccountingCharges" ("DeliveryScheduleId", "ChargeType");

            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "SalesAgentUserId" text NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "SalesAgentName" text NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "LoanBankReference" text NULL;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "InsurancePaidOnBehalfAmount" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "RoadTaxPaidOnBehalfAmount" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentRecords" ADD COLUMN IF NOT EXISTS "AdvancePaidOnBehalfAmount" numeric NOT NULL DEFAULT 0;

            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "CustomerTinNumber" text NULL;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "SalesAgentUserId" text NULL;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "SalesAgentName" text NULL;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "LoanBankReference" text NULL;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "InsurancePaidOnBehalfAmount" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "RoadTaxPaidOnBehalfAmount" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "FinanceInvoices" ADD COLUMN IF NOT EXISTS "AdvancePaidOnBehalfAmount" numeric NOT NULL DEFAULT 0;

            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "PaymentMethod" integer NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "SourceAccountCode" text NOT NULL DEFAULT '';
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "ChequeNumber" text NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "PaymentReference" text NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "BankChargeAmount" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "BankChargeAccountCode" text NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "AccountingAccountCode" text NOT NULL DEFAULT '';
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "CreatedBy" text NOT NULL DEFAULT '';
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "CreatedAt" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "ApprovedBy" text NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "ApprovedAt" timestamp with time zone NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "PaidBy" text NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "PaidAt" timestamp with time zone NULL;
            ALTER TABLE "PaymentVouchers" ADD COLUMN IF NOT EXISTS "PaymentEvidenceReference" text NULL;
        """);
    }

    private static async Task EnsureSupplierOperationalStatusSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            DO $$
            BEGIN
                LOCK TABLE "Suppliers" IN ACCESS EXCLUSIVE MODE;
                IF NOT EXISTS (
                    SELECT 1
                    FROM information_schema.columns
                    WHERE table_schema = current_schema()
                      AND table_name = 'Suppliers'
                      AND column_name = 'Status'
                ) THEN
                    ALTER TABLE "Suppliers" ADD COLUMN "Status" integer;
                    UPDATE "Suppliers"
                    SET "Status" = CASE WHEN "ApprovalStatus" = 2 THEN 1 ELSE 0 END;
                    ALTER TABLE "Suppliers" ALTER COLUMN "Status" SET DEFAULT 0;
                    ALTER TABLE "Suppliers" ALTER COLUMN "Status" SET NOT NULL;
                END IF;
            END $$;
        """);
    }

    private static async Task EnsureOwnerPurchaseInvoiceSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Vehicles" ADD COLUMN IF NOT EXISTS "PurchaseSource" integer NOT NULL DEFAULT 3;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "SupplierInvoiceNumber" text NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "SupplierInvoiceDate" date NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "DiscountVoucherReference" text NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "AutoCountInvoiceNumber" text NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "AutoCountKeyed" boolean NOT NULL DEFAULT false;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "AutoCountKeyedBy" text NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "AutoCountKeyedByUserId" text NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "AutoCountKeyedAt" timestamp with time zone NULL;
            ALTER TABLE "PurchaseInvoiceLines" ADD COLUMN IF NOT EXISTS "SupplierInvoiceNumber" text NULL;
            ALTER TABLE "PurchaseInvoiceLines" ADD COLUMN IF NOT EXISTS "SupplierInvoiceDate" date NULL;
            ALTER TABLE "PurchaseInvoiceLines" ADD COLUMN IF NOT EXISTS "DiscountVoucherReference" text NULL;
            ALTER TABLE "PurchaseInvoiceLines" ADD COLUMN IF NOT EXISTS "DiscountAmount" numeric NOT NULL DEFAULT 0;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "SourceType" integer NOT NULL DEFAULT 0;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "OwnerId" uuid NULL;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "CurrentRevisionNumber" integer NOT NULL DEFAULT 0;
            ALTER TABLE "PurchaseInvoices" ADD COLUMN IF NOT EXISTS "AccountingConfirmedByUserId" text NULL;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_PurchaseInvoices_OwnerAcquisitionVehicle"
                ON "PurchaseInvoices" ("VehicleId") WHERE "SourceType" = 1;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_PurchaseInvoices_OwnerAcquisitionNumber"
                ON "PurchaseInvoices" ("InvoiceNumber") WHERE "SourceType" = 1;
            CREATE SEQUENCE IF NOT EXISTS "OwnerPurchaseInvoiceNumberSequence" AS bigint START WITH 1 INCREMENT BY 1;

            CREATE TABLE IF NOT EXISTS "PurchaseInvoiceRevisions" (
                "Id" uuid NOT NULL,
                "PurchaseInvoiceId" uuid NOT NULL,
                "RevisionNumber" integer NOT NULL,
                "InvoiceNumber" text NOT NULL,
                "SourceVehicleId" uuid NOT NULL,
                "SourceOwnerId" uuid NOT NULL,
                "InvoiceDate" date NOT NULL,
                "PurchaseDate" date NOT NULL,
                "PaymentReference" text NULL,
                "SellerName" text NOT NULL,
                "SellerPhone" text NOT NULL,
                "SellerIcNumber" text NULL,
                "SellerTinNumber" text NULL,
                "SellerAddress" text NULL,
                "SellerType" integer NOT NULL DEFAULT 0,
                "SellerRegistrationNumber" text NULL,
                "SupplierInvoiceNumber" text NULL,
                "SupplierInvoiceDate" date NULL,
                "DiscountVoucherReference" text NULL,
                "VehiclePlateNumber" text NOT NULL,
                "VehicleDescription" text NOT NULL,
                "Amount" numeric NOT NULL,
                "AccountingStatus" integer NOT NULL DEFAULT 0,
                "AccountingConfirmedBy" text NULL,
                "AccountingConfirmedByUserId" text NULL,
                "AccountingConfirmedAt" timestamp with time zone NULL,
                "CreatedBy" text NOT NULL,
                "CreatedByUserId" text NULL,
                "CreatedAt" timestamp with time zone NOT NULL,
                "Reason" text NULL,
                "Content" bytea NOT NULL DEFAULT '\x'::bytea,
                "ContentMimeType" text NOT NULL DEFAULT 'application/pdf',
                CONSTRAINT "PK_PurchaseInvoiceRevisions" PRIMARY KEY ("Id")
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_PurchaseInvoiceRevisions_Invoice_Revision"
                ON "PurchaseInvoiceRevisions" ("PurchaseInvoiceId", "RevisionNumber");
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_PurchaseInvoiceRevisions_Number_Revision"
                ON "PurchaseInvoiceRevisions" ("InvoiceNumber", "RevisionNumber");
            ALTER TABLE "PurchaseInvoiceRevisions" ADD COLUMN IF NOT EXISTS "AccountingConfirmedByUserId" text NULL;
            ALTER TABLE "PurchaseInvoiceRevisions" ADD COLUMN IF NOT EXISTS "CreatedByUserId" text NULL;
            ALTER TABLE "PurchaseInvoiceRevisions" ADD COLUMN IF NOT EXISTS "SellerType" integer NOT NULL DEFAULT 0;
            ALTER TABLE "PurchaseInvoiceRevisions" ADD COLUMN IF NOT EXISTS "SellerRegistrationNumber" text NULL;
            ALTER TABLE "PurchaseInvoiceRevisions" ADD COLUMN IF NOT EXISTS "SupplierInvoiceNumber" text NULL;
            ALTER TABLE "PurchaseInvoiceRevisions" ADD COLUMN IF NOT EXISTS "SupplierInvoiceDate" date NULL;
            ALTER TABLE "PurchaseInvoiceRevisions" ADD COLUMN IF NOT EXISTS "DiscountVoucherReference" text NULL;

            CREATE TABLE IF NOT EXISTS "PurchaseInvoiceRevisionLines" (
                "Id" uuid NOT NULL,
                "PurchaseInvoiceRevisionId" uuid NOT NULL,
                "LineType" integer NOT NULL,
                "Description" text NOT NULL,
                "Amount" numeric NOT NULL,
                "DiscountAmount" numeric NOT NULL DEFAULT 0,
                "CapitaliseIntoVehicleCost" boolean NOT NULL,
                "SortOrder" integer NOT NULL,
                "SupplierInvoiceNumber" text NULL,
                "SupplierInvoiceDate" date NULL,
                "DiscountVoucherReference" text NULL,
                CONSTRAINT "PK_PurchaseInvoiceRevisionLines" PRIMARY KEY ("Id")
            );
            ALTER TABLE "PurchaseInvoiceRevisionLines" ADD COLUMN IF NOT EXISTS "SupplierInvoiceNumber" text NULL;
            ALTER TABLE "PurchaseInvoiceRevisionLines" ADD COLUMN IF NOT EXISTS "SupplierInvoiceDate" date NULL;
            ALTER TABLE "PurchaseInvoiceRevisionLines" ADD COLUMN IF NOT EXISTS "DiscountVoucherReference" text NULL;
            ALTER TABLE "PurchaseInvoiceRevisionLines" ADD COLUMN IF NOT EXISTS "DiscountAmount" numeric NOT NULL DEFAULT 0;
            CREATE UNIQUE INDEX IF NOT EXISTS "UX_PurchaseInvoiceRevisionLines_Revision_SortOrder"
                ON "PurchaseInvoiceRevisionLines" ("PurchaseInvoiceRevisionId", "SortOrder");
        """);
    }

    private static async Task EnsureLoanDecisionSchemaAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "DecisionBy" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "DecisionAt" timestamp with time zone NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "FinalSellingPrice" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "RejectionReason" text NULL;
        """);
    }

    public static async Task EnsureLoanWorkflowSchemaAsync(WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        await EnsureLoanWorkflowSchemaAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public static Task EnsureLoanWorkflowSchemaAsync(AppDbContext db) => EnsureLoanWorkflowSchemaCoreAsync(db);

    private static async Task EnsureLoanWorkflowSchemaCoreAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "TakenByUserId" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "TakenByName" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "TakenAt" timestamp with time zone NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "RequiresExplicitOriginal" boolean NOT NULL DEFAULT false;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "LastUpdatedAt" timestamp with time zone NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "BankSubmittedAt" timestamp with time zone NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "IsSpecialCase" boolean NOT NULL DEFAULT FALSE;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "LoanAmount" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "LoanBank" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "InterestRate" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "LoanTenureMonths" integer NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "LoanTerms" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "FinalSellingPrice" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "DepositAmount" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "ContraAmount" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "TradeInPlateNumber" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "NcdAmount" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "NcdPercentage" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "NcdVehiclePlate" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "NcdInsurer" text NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "WindscreenCovered" boolean NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "WindscreenCover" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "WarrantyInsurance" numeric NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "WarrantyInsuranceSelected" boolean NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "AgreementSignedAt" date NULL;
            ALTER TABLE "LoanApplications" ADD COLUMN IF NOT EXISTS "FinalLouDocumentId" uuid NULL;
            CREATE INDEX IF NOT EXISTS "IX_LoanApplications_TakenByUserId" ON "LoanApplications" ("TakenByUserId");

            CREATE TABLE IF NOT EXISTS "LoanBankOptions" (
                "Id" uuid NOT NULL,
                "LoanApplicationId" uuid NOT NULL,
                "BankName" text NOT NULL,
                "LoanAmount" numeric NULL,
                "InterestRate" numeric NULL,
                "TenureMonths" integer NULL,
                "Terms" text NULL,
                "IsSelected" boolean NOT NULL DEFAULT FALSE,
                "CreatedAt" timestamp with time zone NOT NULL,
                "UpdatedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_LoanBankOptions" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_LoanBankOptions_LoanApplications_LoanApplicationId" FOREIGN KEY ("LoanApplicationId") REFERENCES "LoanApplications" ("Id") ON DELETE CASCADE
            );
            ALTER TABLE "LoanBankOptions" ADD COLUMN IF NOT EXISTS "Status" integer NOT NULL DEFAULT 0;
            ALTER TABLE "LoanBankOptions" ADD COLUMN IF NOT EXISTS "SubmittedAt" timestamp with time zone NULL;
            ALTER TABLE "LoanBankOptions" ADD COLUMN IF NOT EXISTS "RejectionReason" text NULL;
            ALTER TABLE "LoanBankOptions" ADD COLUMN IF NOT EXISTS "LouDocumentId" uuid NULL;
            ALTER TABLE "LoanBankOptions" ADD COLUMN IF NOT EXISTS "EditedLouDocumentId" uuid NULL;
            CREATE INDEX IF NOT EXISTS "IX_LoanBankOptions_LoanApplicationId_BankName"
                ON "LoanBankOptions" ("LoanApplicationId", "BankName");
            CREATE INDEX IF NOT EXISTS "IX_LoanBankOptions_LouDocumentId"
                ON "LoanBankOptions" ("LouDocumentId");
            CREATE TABLE IF NOT EXISTS "LoanBankLouDocuments" (
                "DocumentId" uuid NOT NULL,
                "BankOptionId" uuid NOT NULL,
                "ReviewedAt" timestamp with time zone NULL,
                "ReviewedBy" text NULL,
                "BankName" text NULL,
                "LoanAmount" numeric NULL,
                "InterestRate" numeric NULL,
                "TenureMonths" integer NULL,
                "Terms" text NULL,
                "IsLegacy" boolean NOT NULL DEFAULT FALSE,
                CONSTRAINT "PK_LoanBankLouDocuments" PRIMARY KEY ("DocumentId"),
                CONSTRAINT "FK_LoanBankLouDocuments_LoanBankOptions_BankOptionId" FOREIGN KEY ("BankOptionId") REFERENCES "LoanBankOptions" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_LoanBankLouDocuments_DocumentBlobs_DocumentId" FOREIGN KEY ("DocumentId") REFERENCES "DocumentBlobs" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX IF NOT EXISTS "IX_LoanBankLouDocuments_BankOptionId" ON "LoanBankLouDocuments" ("BankOptionId");
        """);
    }
}
