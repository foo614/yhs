using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using YSHeng.Api.Domain;

namespace YSHeng.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<FacebookReelMapping> FacebookReelMappings => Set<FacebookReelMapping>();
    public DbSet<VehicleCatalogModel> VehicleCatalogModels => Set<VehicleCatalogModel>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Owner> Owners => Set<Owner>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<BudgetSearch> BudgetSearches => Set<BudgetSearch>();
    public DbSet<CalendarTask> CalendarTasks => Set<CalendarTask>();
    public DbSet<BrokerDealPrice> BrokerDealPrices => Set<BrokerDealPrice>();
    public DbSet<BrokerVehicleDeal> BrokerVehicleDeals => Set<BrokerVehicleDeal>();
    public DbSet<BrokerMonthlyRestDayReview> BrokerMonthlyRestDayReviews => Set<BrokerMonthlyRestDayReview>();
    public DbSet<VehiclePhoto> VehiclePhotos => Set<VehiclePhoto>();
    public DbSet<DocumentBlob> DocumentBlobs => Set<DocumentBlob>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();
    public DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines => Set<PurchaseInvoiceLine>();
    public DbSet<PurchaseInvoiceRevision> PurchaseInvoiceRevisions => Set<PurchaseInvoiceRevision>();
    public DbSet<PurchaseInvoiceRevisionLine> PurchaseInvoiceRevisionLines => Set<PurchaseInvoiceRevisionLine>();
    public DbSet<RepairJob> RepairJobs => Set<RepairJob>();
    public DbSet<RepairReceipt> RepairReceipts => Set<RepairReceipt>();
    public DbSet<SourceRepairReceipt> SourceRepairReceipts => Set<SourceRepairReceipt>();
    public DbSet<RepairReceiptItem> RepairReceiptItems => Set<RepairReceiptItem>();
    public DbSet<SupplierInvoice> SupplierInvoices => Set<SupplierInvoice>();
    public DbSet<LoanApplication> LoanApplications => Set<LoanApplication>();
    public DbSet<LoanBankOption> LoanBankOptions => Set<LoanBankOption>();
    public DbSet<LoanBankLouDocument> LoanBankLouDocuments => Set<LoanBankLouDocument>();
    public DbSet<DeliverySchedule> DeliverySchedules => Set<DeliverySchedule>();
    public DbSet<InspectionRecord> InspectionRecords => Set<InspectionRecord>();
    public DbSet<DeliveryActivity> DeliveryActivities => Set<DeliveryActivity>();
    public DbSet<DeliveryAccountingCharge> DeliveryAccountingCharges => Set<DeliveryAccountingCharge>();
    public DbSet<PaymentRecord> PaymentRecords => Set<PaymentRecord>();
    public DbSet<FinanceInvoice> FinanceInvoices => Set<FinanceInvoice>();
    public DbSet<BankInvoice> BankInvoices => Set<BankInvoice>();
    public DbSet<CollectionTransaction> CollectionTransactions => Set<CollectionTransaction>();
    public DbSet<BookingDeposit> BookingDeposits => Set<BookingDeposit>();
    public DbSet<TradeInAllocation> TradeInAllocations => Set<TradeInAllocation>();
    public DbSet<SettlementReminder> SettlementReminders => Set<SettlementReminder>();
    public DbSet<DailySpend> DailySpends => Set<DailySpend>();
    public DbSet<BrokerCommission> BrokerCommissions => Set<BrokerCommission>();
    public DbSet<DebtRecoveryCase> DebtRecoveryCases => Set<DebtRecoveryCase>();
    public DbSet<PaymentVoucher> PaymentVouchers => Set<PaymentVoucher>();
    public DbSet<CashHandover> CashHandovers => Set<CashHandover>();
    public DbSet<OfficialReceipt> OfficialReceipts => Set<OfficialReceipt>();
    public DbSet<HrTimeReview> HrTimeReviews => Set<HrTimeReview>();
    public DbSet<HrAttendanceRecord> HrAttendanceRecords => Set<HrAttendanceRecord>();
    public DbSet<HrAttendanceQrChallenge> HrAttendanceQrChallenges => Set<HrAttendanceQrChallenge>();
    public DbSet<HrAttendanceQrRedemption> HrAttendanceQrRedemptions => Set<HrAttendanceQrRedemption>();
    public DbSet<HrBusinessTrip> HrBusinessTrips => Set<HrBusinessTrip>();
    public DbSet<HrAttendanceReminderPolicy> HrAttendanceReminderPolicies => Set<HrAttendanceReminderPolicy>();
    public DbSet<HrAttendanceNotification> HrAttendanceNotifications => Set<HrAttendanceNotification>();
    public DbSet<HrAttendanceNetwork> HrAttendanceNetworks => Set<HrAttendanceNetwork>();
    public DbSet<HrLeaveRequest> HrLeaveRequests => Set<HrLeaveRequest>();
    public DbSet<HrPublicHoliday> HrPublicHolidays => Set<HrPublicHoliday>();
    public DbSet<HrPublicHolidayImportStatus> HrPublicHolidayImportStatuses => Set<HrPublicHolidayImportStatus>();
    public DbSet<HrLeaveBalance> HrLeaveBalances => Set<HrLeaveBalance>();
    public DbSet<HrLeavePolicy> HrLeavePolicies => Set<HrLeavePolicy>();
    public DbSet<HrLeaveAdjustment> HrLeaveAdjustments => Set<HrLeaveAdjustment>();
    public DbSet<HrLoanCommissionClaim> HrLoanCommissionClaims => Set<HrLoanCommissionClaim>();
    public DbSet<HrPayrollProfile> HrPayrollProfiles => Set<HrPayrollProfile>();
    public DbSet<HrPayrollDayReview> HrPayrollDayReviews => Set<HrPayrollDayReview>();
    public DbSet<HrPayPeriod> HrPayPeriods => Set<HrPayPeriod>();
    public DbSet<HrPayslip> HrPayslips => Set<HrPayslip>();
    public DbSet<HrBrokerSwapRequest> HrBrokerSwapRequests => Set<HrBrokerSwapRequest>();
    public DbSet<HrWorkSchedule> HrWorkSchedules => Set<HrWorkSchedule>();
    public DbSet<HrOfficeAdminMembership> HrOfficeAdminMemberships => Set<HrOfficeAdminMembership>();
    public DbSet<HrOfficeAdminDuty> HrOfficeAdminDuties => Set<HrOfficeAdminDuty>();
    public DbSet<HrAttendanceCorrection> HrAttendanceCorrections => Set<HrAttendanceCorrection>();
    public DbSet<OcrJob> OcrJobs => Set<OcrJob>();
    public DbSet<AiServiceLimit> AiServiceLimits => Set<AiServiceLimit>();
    public DbSet<AiUsageRecord> AiUsageRecords => Set<AiUsageRecord>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<WhatsAppConsent> WhatsAppConsents => Set<WhatsAppConsent>();
    public DbSet<WhatsAppOutbox> WhatsAppOutbox => Set<WhatsAppOutbox>();
    public DbSet<DebtRecoveryReminderSchedule> DebtRecoveryReminderSchedules => Set<DebtRecoveryReminderSchedule>();
    public DbSet<WhatsAppStockListingPreferences> WhatsAppStockListingPreferences => Set<WhatsAppStockListingPreferences>();
    public DbSet<WhatsAppStaffNotificationPolicy> WhatsAppStaffNotificationPolicies => Set<WhatsAppStaffNotificationPolicy>();
    public DbSet<WhatsAppWorkflowEvent> WhatsAppWorkflowEvents => Set<WhatsAppWorkflowEvent>();
    public DbSet<WhatsAppDispatchUsage> WhatsAppDispatchUsage => Set<WhatsAppDispatchUsage>();
    public DbSet<WhatsAppDispatchBudgetSetting> WhatsAppDispatchBudgetSettings => Set<WhatsAppDispatchBudgetSetting>();
    public DbSet<WhatsAppStaffBinding> WhatsAppStaffBindings => Set<WhatsAppStaffBinding>();
    public DbSet<WhatsAppStaffChallenge> WhatsAppStaffChallenges => Set<WhatsAppStaffChallenge>();
    public DbSet<WhatsAppStaffRequest> WhatsAppStaffRequests => Set<WhatsAppStaffRequest>();
    public DbSet<WhatsAppPriceUpdateDraft> WhatsAppPriceUpdateDrafts => Set<WhatsAppPriceUpdateDraft>();
    public DbSet<WhatsAppVehicleIntakeDraft> WhatsAppVehicleIntakeDrafts => Set<WhatsAppVehicleIntakeDraft>();
    public DbSet<WhatsAppSettlementUpdateDraft> WhatsAppSettlementUpdateDrafts => Set<WhatsAppSettlementUpdateDraft>();

    public DbSet<InsuranceCase> InsuranceCases => Set<InsuranceCase>();
    public DbSet<InsuranceAttachment> InsuranceAttachments => Set<InsuranceAttachment>();
    public DbSet<InsuranceReceipt> InsuranceReceipts => Set<InsuranceReceipt>();
    public DbSet<InsuranceInsurerPayment> InsuranceInsurerPayments => Set<InsuranceInsurerPayment>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<BankInvoice>(entity =>
        {
            entity.Property(item => item.Version).IsConcurrencyToken();
            entity.HasIndex(item => item.LoanId).IsUnique();
            entity.HasIndex(item => item.InvoiceNumber).IsUnique();
            entity.HasOne<LoanApplication>().WithMany().HasForeignKey(item => item.LoanId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Vehicle>().WithMany().HasForeignKey(item => item.VehicleId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Customer>().WithMany().HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<PaymentRecord>().WithMany().HasForeignKey(item => item.PaymentRecordId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<HrLoanCommissionClaim>().HasIndex(item => item.LoanId).IsUnique().HasFilter("\"Status\" <> 2");
        builder.Entity<HrLoanCommissionClaim>().HasIndex(item => new { item.PayPeriodId, item.StaffUserId });
        builder.Entity<InsuranceCase>().Property(x => x.Version).IsConcurrencyToken();
        builder.Entity<InsuranceCase>().HasIndex(x => x.ImportKey).IsUnique().HasFilter("\"ImportKey\" IS NOT NULL");
        builder.Entity<InsuranceAttachment>().HasOne<InsuranceCase>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<InsuranceReceipt>().HasOne<InsuranceCase>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<InsuranceInsurerPayment>().HasOne<InsuranceCase>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<InsuranceReceipt>().HasIndex(x => new { x.CaseId, x.IdempotencyKey }).IsUnique();
        builder.Entity<InsuranceInsurerPayment>().HasIndex(x => new { x.CaseId, x.IdempotencyKey }).IsUnique();
        builder.Entity<SettlementReminder>().HasIndex(x => x.ReplacesSettlementId).IsUnique().HasFilter("\"ReplacesSettlementId\" IS NOT NULL").HasDatabaseName("UX_SettlementReplacement");
        builder.Entity<SettlementReminder>().HasIndex(x => x.PaymentDocumentId).IsUnique().HasFilter("\"PaymentDocumentId\" IS NOT NULL").HasDatabaseName("UX_SettlementPaymentDocument");
        builder.Entity<WhatsAppStaffBinding>().HasIndex(item => item.StaffUserId).IsUnique().HasFilter("\"RevokedAt\" IS NULL");
        builder.Entity<WhatsAppStaffBinding>().HasIndex(item => new { item.PhoneNumberId, item.Recipient }).IsUnique().HasFilter("\"RevokedAt\" IS NULL");
        builder.Entity<WhatsAppStaffBinding>().HasOne<AppUser>().WithMany().HasForeignKey(item => item.StaffUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WhatsAppStaffChallenge>().HasKey(item => item.StaffUserId);
        builder.Entity<WhatsAppStaffChallenge>().HasOne<AppUser>().WithMany().HasForeignKey(item => item.StaffUserId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WhatsAppStaffRequest>().HasIndex(item => item.EventKey).IsUnique();
        builder.Entity<WhatsAppStaffRequest>().HasIndex(item => item.ProviderMessageId).IsUnique();
        builder.Entity<WhatsAppStaffRequest>().HasIndex(item => new { item.State, item.CreatedAt });
        builder.Entity<WhatsAppPriceUpdateDraft>().HasIndex(item => item.IdempotencyKey).IsUnique();
        builder.Entity<WhatsAppPriceUpdateDraft>().HasIndex(item => new { item.BindingId, item.State, item.ExpiresAt });
        builder.Entity<WhatsAppVehicleIntakeDraft>().HasIndex(item => item.RequestId).IsUnique();
        builder.Entity<WhatsAppVehicleIntakeDraft>().HasIndex(item => item.ConfirmationToken).IsUnique();
        builder.Entity<WhatsAppVehicleIntakeDraft>().HasOne<WhatsAppStaffBinding>().WithMany().HasForeignKey(item => item.BindingId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WhatsAppSettlementUpdateDraft>().HasIndex(item => item.IdempotencyKey).IsUnique();
        builder.Entity<WhatsAppSettlementUpdateDraft>().HasIndex(item => new { item.BindingId, item.State, item.ExpiresAt });
        builder.Entity<WhatsAppSettlementUpdateDraft>().HasOne<WhatsAppStaffBinding>().WithMany().HasForeignKey(item => item.BindingId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WhatsAppSettlementUpdateDraft>().HasOne<SettlementReminder>().WithMany().HasForeignKey(item => item.SettlementId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WhatsAppSettlementUpdateDraft>().HasOne<Vehicle>().WithMany().HasForeignKey(item => item.VehicleId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WhatsAppStaffRequest>().HasOne<WhatsAppStaffBinding>().WithMany().HasForeignKey(item => item.BindingId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WhatsAppDispatchUsage>().HasKey(item => item.Period);
        builder.Entity<WhatsAppDispatchUsage>().Property(item => item.Period).HasMaxLength(32);
        builder.Entity<WhatsAppDispatchBudgetSetting>().HasKey(item => item.Key);
        builder.Entity<WhatsAppDispatchBudgetSetting>().Property(item => item.Key).HasMaxLength(32);
        builder.Entity<WhatsAppConsent>().HasKey(item => item.Recipient);
        builder.Entity<WhatsAppConsent>().Property(item => item.Recipient).HasMaxLength(15);
        builder.Entity<DebtRecoveryReminderSchedule>().HasIndex(schedule => schedule.EffectiveMonth).IsUnique();
        builder.Entity<WhatsAppOutbox>().HasIndex(item => item.IdempotencyKey).IsUnique();
        builder.Entity<WhatsAppOutbox>().HasIndex(item => item.ProviderMessageId).IsUnique();
        builder.Entity<WhatsAppOutbox>().HasIndex(item => new { item.State, item.NextAttemptAt });
        builder.Entity<WhatsAppOutbox>().HasIndex(item => new { item.Audience, item.StaffUserId, item.CreatedAt });
        builder.Entity<WhatsAppOutbox>().HasOne<WhatsAppStaffBinding>().WithMany().HasForeignKey(item => item.StaffBindingId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<WhatsAppStaffNotificationPolicy>().HasKey(item => item.Category);
        builder.Entity<WhatsAppWorkflowEvent>().HasIndex(item => item.EventKey).IsUnique();
        builder.Entity<WhatsAppWorkflowEvent>().HasIndex(item => new { item.State, item.CreatedAt });
        builder.Entity<WhatsAppWorkflowEvent>().HasIndex(item => new { item.EventKind, item.SourceId, item.SourceVersion }).IsUnique();
        builder.Entity<HrPayrollDayReview>().HasIndex(item => new { item.PayPeriodId, item.StaffUserId }).IsUnique();
        builder.Entity<Vehicle>().HasIndex(vehicle => vehicle.PlateNumber).IsUnique();
        builder.Entity<BrokerVehicleDeal>().HasKey(deal => deal.VehicleId);
        builder.Entity<BrokerVehicleDeal>().HasIndex(deal => new { deal.BrokerUserId, deal.DealDate });
        builder.Entity<BrokerVehicleDeal>().HasOne<Vehicle>().WithMany().HasForeignKey(deal => deal.VehicleId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<BrokerCommission>().HasIndex(commission => commission.VehicleId)
            .HasDatabaseName("UX_BrokerCommissions_NewClaimVehicle")
            .HasFilter("\"BrokerUserId\" IS NOT NULL")
            .IsUnique();
        builder.Entity<LoanBankOption>().HasIndex(option => new { option.LoanApplicationId, option.BankName });
        builder.Entity<LoanBankOption>().HasIndex(option => option.LouDocumentId);
        builder.Entity<LoanBankOption>().HasOne<LoanApplication>().WithMany().HasForeignKey(option => option.LoanApplicationId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<LoanBankLouDocument>().HasKey(lou => lou.DocumentId);
        builder.Entity<LoanBankLouDocument>().HasOne<LoanBankOption>().WithMany().HasForeignKey(lou => lou.BankOptionId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<LoanBankLouDocument>().HasOne<DocumentBlob>().WithMany().HasForeignKey(lou => lou.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<FacebookReelMapping>().HasIndex(reel => reel.VideoId).IsUnique();
        builder.Entity<FacebookReelMapping>().HasOne(reel => reel.VehicleCatalogModel)
            .WithMany().HasForeignKey(reel => reel.VehicleCatalogModelId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<VehicleCatalogModel>().HasIndex(item => new { item.Make, item.Model }).IsUnique();
        builder.Entity<StockMovement>().HasIndex(movement => new { movement.VehicleId, movement.CreatedAt });
        builder.Entity<Supplier>().HasIndex(supplier => supplier.CompanyName).IsUnique();
        builder.Entity<Supplier>().HasIndex(supplier => supplier.AutoCountCreditorCode).IsUnique();
        builder.Entity<PurchaseInvoiceLine>().HasIndex(line => new { line.PurchaseInvoiceId, line.LineType });
        builder.Entity<PurchaseInvoice>().HasIndex(invoice => new { invoice.AutoCountKeyed, invoice.AutoCountInvoiceNumber });
        builder.Entity<PurchaseInvoice>().HasIndex(invoice => invoice.InvoiceNumber);
        builder.Entity<PurchaseInvoice>().HasIndex(invoice => invoice.VehicleId)
            .HasDatabaseName("UX_PurchaseInvoices_OwnerAcquisitionVehicle")
            .HasFilter("\"SourceType\" = 1")
            .IsUnique();
        builder.Entity<PurchaseInvoice>().HasIndex(invoice => invoice.InvoiceNumber)
            .HasDatabaseName("UX_PurchaseInvoices_OwnerAcquisitionNumber")
            .HasFilter("\"SourceType\" = 1")
            .IsUnique();
        builder.Entity<PurchaseInvoiceRevision>().Property(revision => revision.Content).HasColumnType("bytea");
        builder.Entity<PurchaseInvoiceRevision>().HasIndex(revision => new { revision.PurchaseInvoiceId, revision.RevisionNumber })
            .HasDatabaseName("UX_PurchaseInvoiceRevisions_Invoice_Revision")
            .IsUnique();
        builder.Entity<PurchaseInvoiceRevision>().HasIndex(revision => new { revision.InvoiceNumber, revision.RevisionNumber })
            .HasDatabaseName("UX_PurchaseInvoiceRevisions_Number_Revision")
            .IsUnique();
        builder.Entity<PurchaseInvoiceRevisionLine>().HasIndex(line => new { line.PurchaseInvoiceRevisionId, line.SortOrder })
            .HasDatabaseName("UX_PurchaseInvoiceRevisionLines_Revision_SortOrder")
            .IsUnique();
        builder.Entity<DeliveryAccountingCharge>().HasIndex(charge => new { charge.DeliveryScheduleId, charge.ChargeType }).IsUnique();
        builder.Entity<Lead>().HasIndex(lead => lead.VehicleId);
        builder.Entity<CalendarTask>().HasIndex(task => new { task.StartDate, task.EndDate, task.Status });
        builder.Entity<CalendarTask>().HasIndex(task => task.AssignedToUserId);
        builder.Entity<BrokerDealPrice>().HasIndex(price => price.VehicleId).IsUnique();
        builder.Entity<VehiclePhoto>().Property(photo => photo.Content).HasColumnType("bytea");
        builder.Entity<VehiclePhoto>().Property(photo => photo.Thumbnail).HasColumnType("bytea");
        builder.Entity<DocumentBlob>().Property(document => document.Content).HasColumnType("bytea");
        builder.Entity<DocumentBlob>().HasIndex(document => document.OwnerId);
        builder.Entity<DocumentBlob>().HasIndex(document => document.OwnershipType);
        builder.Entity<DocumentBlob>().HasIndex(document => document.RepairJobId);
        builder.Entity<DocumentBlob>().HasOne<DocumentBlob>().WithMany().HasForeignKey(document => document.OriginalRepairDocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DocumentBlob>().HasIndex(document => document.PaymentRecordId);
        builder.Entity<DocumentBlob>().HasIndex(document => document.CollectionTransactionId);
        builder.Entity<DocumentBlob>().HasIndex(document => document.DeliveryScheduleId);
        builder.Entity<DeliverySchedule>().HasIndex(delivery => delivery.VehicleId);
        builder.Entity<DeliverySchedule>().HasIndex(delivery => delivery.CustomerId);
        builder.Entity<InspectionRecord>().HasIndex(item => item.VehicleId);
        builder.Entity<InspectionRecord>().HasIndex(item => new { item.SourceReceiptNumber, item.VehicleId })
            .HasDatabaseName("UX_InspectionRecords_SourceReceipt_Vehicle")
            .HasFilter("\"SourceReceiptNumber\" <> ''")
            .IsUnique();
        builder.Entity<InspectionRecord>().HasIndex(item => item.SupplierInvoiceReference)
            .HasDatabaseName("UX_InspectionRecords_SupplierInvoiceReference")
            .HasFilter("\"SupplierInvoiceReference\" <> ''")
            .IsUnique();
        builder.Entity<DeliveryActivity>().HasIndex(activity => new { activity.DeliveryScheduleId, activity.CreatedAt });
        builder.Entity<RepairReceipt>().HasIndex(receipt => receipt.RepairJobId);
        builder.Entity<RepairReceipt>().HasIndex(receipt => receipt.DocumentId).IsUnique();
        builder.Entity<SourceRepairReceipt>().HasOne<DocumentBlob>().WithMany().HasForeignKey(receipt => receipt.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<SourceRepairReceipt>().HasIndex(receipt => new { receipt.SupplierId, receipt.NormalizedInvoiceNumber }).IsUnique();
        builder.Entity<RepairReceipt>().HasOne<SourceRepairReceipt>().WithMany().HasForeignKey(receipt => receipt.SourceRepairReceiptId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<SupplierInvoice>().HasOne<SourceRepairReceipt>().WithMany().HasForeignKey(invoice => invoice.SourceRepairReceiptId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<RepairReceiptItem>().HasIndex(item => new { item.RepairReceiptId, item.SortOrder });
        builder.Entity<FinanceInvoice>().Property(invoice => invoice.Content).HasColumnType("bytea");
        builder.Entity<FinanceInvoice>().HasIndex(invoice => invoice.PaymentRecordId).IsUnique();
        builder.Entity<FinanceInvoice>().HasIndex(invoice => invoice.InvoiceNumber).IsUnique();
        builder.Entity<DebtRecoveryCase>()
            .HasOne<PaymentRecord>().WithOne().HasForeignKey<DebtRecoveryCase>(debt => debt.PaymentRecordId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<DebtRecoveryCase>().HasIndex(debt => debt.PaymentRecordId)
            .HasDatabaseName("UX_DebtRecoveryCases_PaymentRecordId")
            .HasFilter("\"PaymentRecordId\" IS NOT NULL").IsUnique();
        builder.Entity<PaymentRecord>()
            .HasIndex(payment => payment.VehicleId)
            .HasDatabaseName("IX_PaymentRecords_VehicleId_FinanceV2")
            .HasFilter("\"FinanceWorkflowVersion\" = 2")
            .IsUnique();
        builder.Entity<CollectionTransaction>().HasIndex(collection => new { collection.PaymentRecordId, collection.CreatedAt });
        builder.Entity<CollectionTransaction>()
            .HasIndex(collection => new { collection.PaymentRecordId, collection.IdempotencyKey })
            .HasDatabaseName("IX_CollectionTransactions_PaymentRecordId_IdempotencyKey")
            .IsUnique();
        builder.Entity<CollectionTransaction>().HasIndex(collection => new { collection.Status, collection.ReceivedDate });
        builder.Entity<CollectionTransaction>().HasIndex(collection => collection.Reference);
        builder.Entity<BookingDeposit>().HasIndex(deposit => deposit.IdempotencyKey).IsUnique();
        builder.Entity<BookingDeposit>().HasIndex(deposit => deposit.NormalizedReference)
            .HasFilter("\"NormalizedReference\" IS NOT NULL").IsUnique();
        builder.Entity<BookingDeposit>().HasIndex(deposit => new { deposit.VehicleId, deposit.Status });
        builder.Entity<CollectionTransaction>().HasIndex(collection => collection.BookingDepositId)
            .HasFilter("\"BookingDepositId\" IS NOT NULL").IsUnique();
        builder.Entity<CollectionTransaction>().HasOne<BookingDeposit>().WithMany()
            .HasForeignKey(collection => collection.BookingDepositId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CollectionTransaction>().HasIndex(collection => collection.TradeInVehicleId)
            .HasFilter("\"TradeInVehicleId\" IS NOT NULL");
        builder.Entity<TradeInAllocation>().HasOne<CollectionTransaction>().WithOne(collection => collection.TradeInAllocation)
            .HasForeignKey<TradeInAllocation>(allocation => allocation.CollectionTransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TradeInAllocation>().HasOne<PurchaseInvoice>().WithMany()
            .HasForeignKey(allocation => allocation.PurchaseInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TradeInAllocation>().HasOne<FinanceInvoice>().WithMany()
            .HasForeignKey(allocation => allocation.FinanceInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TradeInAllocation>().HasIndex(allocation => allocation.TradeInVehicleId);
        builder.Entity<CollectionTransaction>()
            .HasIndex(collection => new { collection.Method, collection.NormalizedReference })
            .HasDatabaseName("UX_CollectionTransactions_ActiveMethod_NormalizedReference")
            .HasFilter("\"NormalizedReference\" IS NOT NULL AND \"Status\" <> 2")
            .IsUnique();
        builder.Entity<CashHandover>()
            .HasIndex(handover => handover.PaymentRecordId)
            .HasFilter("\"CollectionTransactionId\" IS NULL")
            .IsUnique();
        builder.Entity<CashHandover>()
            .HasIndex(handover => handover.CollectionTransactionId)
            .HasFilter("\"CollectionTransactionId\" IS NOT NULL")
            .IsUnique();
        builder.Entity<CashHandover>().HasIndex(handover => new { handover.Status, handover.CollectedAt });
        builder.Entity<CashHandover>().HasIndex(handover => handover.BookingDepositId)
            .HasFilter("\"BookingDepositId\" IS NOT NULL").IsUnique();
        builder.Entity<CashHandover>().HasOne<BookingDeposit>().WithMany()
            .HasForeignKey(handover => handover.BookingDepositId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<CashHandover>().Property(handover => handover.Version).IsConcurrencyToken();
        builder.Entity<OfficialReceipt>().Property(receipt => receipt.Content).HasColumnType("bytea");
        builder.Entity<OfficialReceipt>().HasIndex(receipt => receipt.CashHandoverId).HasFilter("\"CashHandoverId\" IS NOT NULL").IsUnique();
        builder.Entity<OfficialReceipt>().HasIndex(receipt => receipt.CollectionTransactionId).HasFilter("\"CollectionTransactionId\" IS NOT NULL").IsUnique();
        builder.Entity<OfficialReceipt>().HasIndex(receipt => receipt.ReceiptNumber).IsUnique();
        builder.Entity<OfficialReceipt>().HasIndex(receipt => receipt.BookingDepositId)
            .HasFilter("\"BookingDepositId\" IS NOT NULL").IsUnique();
        builder.Entity<OfficialReceipt>().HasOne<BookingDeposit>().WithMany()
            .HasForeignKey(receipt => receipt.BookingDepositId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<HrTimeReview>().Property(row => row.Version).IsConcurrencyToken();
        builder.Entity<HrTimeReview>().HasOne<HrAttendanceRecord>().WithOne().HasForeignKey<HrTimeReview>(row => row.Id).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<HrAttendanceRecord>().HasIndex(record => new { record.StaffUserId, record.AttendanceDate });
        builder.Entity<HrAttendanceQrChallenge>().HasIndex(challenge => challenge.ExpiresAt);
        builder.Entity<HrAttendanceQrRedemption>().HasIndex(redemption => new { redemption.ChallengeId, redemption.StaffUserId, redemption.Action }).IsUnique();
        builder.Entity<HrBusinessTrip>().HasIndex(trip => new { trip.StaffUserId, trip.StartDate, trip.EndDate });
        builder.Entity<HrAttendanceReminderPolicy>().HasIndex(policy => policy.Type).IsUnique();
        builder.Entity<HrAttendanceNotification>().HasIndex(notification => new { notification.StaffUserId, notification.CreatedAt });
        builder.Entity<HrAttendanceNetwork>().HasIndex(network => network.Cidr).IsUnique();
        builder.Entity<HrLeaveBalance>().HasIndex(balance => balance.StaffUserId).IsUnique();
        builder.Entity<HrLeavePolicy>().HasIndex(policy => policy.Role).IsUnique();
        builder.Entity<HrLeaveAdjustment>().HasIndex(adjustment => new { adjustment.StaffUserId, adjustment.CreatedAt });
        builder.Entity<HrPublicHoliday>().HasIndex(item => new { item.StateCode, item.Date, item.IsSubstitute }).IsUnique();
        builder.Entity<HrPublicHoliday>().HasIndex(item => new { item.StateCode, item.Year, item.Date });
        builder.Entity<HrPublicHolidayImportStatus>().HasIndex(item => new { item.StateCode, item.Year }).IsUnique();
        builder.Entity<HrPayrollProfile>().HasIndex(profile => profile.StaffUserId).IsUnique();
        builder.Entity<HrPayPeriod>().HasIndex(period => period.Name).IsUnique();
        builder.Entity<HrPayslip>().HasIndex(payslip => new { payslip.StaffUserId, payslip.PayPeriodId }).IsUnique();
        builder.Entity<HrPayslip>().Property(payslip => payslip.Version).IsConcurrencyToken();
        builder.Entity<HrWorkSchedule>().HasIndex(schedule => new { schedule.StaffUserId, schedule.AttendanceDate }).IsUnique();
        builder.Entity<HrOfficeAdminMembership>().HasIndex(item => item.StaffUserId)
            .HasFilter("\"ActiveThrough\" IS NULL").IsUnique();
        builder.Entity<HrOfficeAdminDuty>().HasIndex(item => item.SundayDate).IsUnique();
        builder.Entity<HrAttendanceCorrection>().HasIndex(correction => new { correction.StaffUserId, correction.AttendanceDate });
        builder.Entity<BrokerMonthlyRestDayReview>().HasIndex(review => new { review.BrokerUserId, review.Month }).IsUnique();
        builder.Entity<OcrJob>().HasIndex(job => job.DocumentId);
        builder.Entity<AiServiceLimit>().HasIndex(limit => limit.Service).IsUnique();
        builder.Entity<AiUsageRecord>().HasIndex(record => new { record.Service, record.RequestedAt });
        builder.Entity<AiUsageRecord>().HasIndex(record => new { record.Service, record.StaffUserId, record.RequestedAt });
    }
}
