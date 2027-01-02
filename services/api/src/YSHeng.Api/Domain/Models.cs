using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace YSHeng.Api.Domain;

public enum StockOwner { YSHeng, KS }
public enum VehiclePurchaseSource { Carsome, Carro, KSA, YSHeng }
public enum VehicleStatus { Available, LoanProcessing, Sold }
public enum LeadStatus { New, Contacted, Closed }
public enum LeadClosureOutcome { Sold, Lost, Invalid }
public enum LoanStatus { Draft, Pending, Approved, Rejected, Done, Submitted }
public enum LoanBankOptionStatus { Pending, Submitted, Approved, Rejected }
public enum DeliveryStatus { BookingInspection, Scheduled, Inspection, PreparingDocuments, CarPreparation, ReadyForRelease, Released, Cancelled }
public enum DeliveryType { Standard, Outstation }
public enum DeliveryStage { PlanDelivery, PrepareCar, ClearDocuments, Handover, Completed, Cancelled }
public enum PaymentStatus { Pending, Approved, Disbursed, Reconciled }
public enum CollectionStatus { Pending, Reconciled, Reversed }
public enum CollectionMethod { BookingDeposit, DownPayment, BankTransfer, BankDisbursement, Cheque, Card, TradeInCredit, Other, Cash }
public enum BookingDepositStatus { Pending, Confirmed, Linked, Reversed, Cancelled }
public enum FinancingStatus { NotApplicable, Pending, Approved, Disbursed }
public enum ReceivableStatus { Draft, WaitingForApproval, ReadyToCollect, PartiallyPaid, Paid, AttentionNeeded }
public enum PaymentVoucherStatus { Pending, Approved, Paid }
public enum DisbursementMethod { BankTransfer, Cheque, Cash, Other }
public enum SupplierStatus { Active, Inactive }
public enum SettlementDirection { LegacyPaySeller, PaySeller, CollectFromSeller, InternalOffset, PayBank }
public enum PurchaseInvoiceLineType { VehiclePurchase, PurchaseProcessing, LatePaymentCharge, Parking, Transport, Refurbishment, Other }
public enum PurchaseInvoiceSourceType { LegacySupplier, OwnerAcquisition }
public enum PurchaseInvoiceSellerType { Private, Company }
public enum DeliveryAccountingChargeType { Insurance, RoadTax }
public enum AccountingConfirmationStatus { Draft, FinanceConfirmed }
public enum CashHandoverStatus { ReceivedBySales, PendingHandover, HandedOver, Rejected, Receipted }
public enum DebtRecoveryStatus { Open, FollowedUp, Closed }
// Null on BrokerCommission means a legacy finance row whose history is retained
// without inferring a submitter or past approval decision.
public enum BrokerCommissionClaimStatus { PendingApproval, Approved, Paid }
public enum BrokerGrade { Senior, Junior, SuperJunior }
public enum BrokerMonthlyRestDayReviewStatus { PendingReview, HrReviewed, Confirmed }
public enum BrokerRestDayDataQuality { Incomplete, ReadyForReview }
public enum RepairApprovalStatus { Pending, Approved, Rejected }
public enum SupplierInvoiceAgingStatus { Unmatched, DueSoon, Overdue, Paid }
public enum HrAttendanceStatus { Present, Late, HalfDay, Absent }
public enum HrAttendanceVerificationMethod { Manual, OfficeQr, Outstation, ManualException, OfficeIp }
public enum HrAttendanceAction { CheckIn, CheckOut }
public enum HrLeaveType { AnnualLeave, MedicalLeave, EmergencyLeave, UnpaidLeave }
public enum HrLeaveStatus { Pending, Approved, Rejected, Cancelled }
public enum HrBusinessTripStatus { Pending, Approved, Rejected, Cancelled }
public enum HrAttendanceReminderType { PendingApproval, UpcomingOutstation, MissingCheckOut, ManualCorrectionPending, ManualCorrectionDecision, BrokerShiftSwap }
public enum HrPayslipStatus { Draft, Generated, PendingFinance, PendingBoss, Published }
public enum HrEmploymentType { Monthly, Hourly }
public enum HrMonthlyPayrollMethod { Legacy, Worker26, ClericalCalendar }
public enum InspectionType { Awalan = 9001, Berkala = 9002, Khas = 9003, BerkalaSemula = 9004, PertukaranHakMilik = 9011 }
public enum InspectionCompany { YSHengAuto, YSHengAutomotive }
public enum InspectionStatus { Booked, Completed, Cancelled }
public enum FileCategory { VehiclePhoto, PurchaseInvoice, Voc, IdentityCard, ApDocument, StatusReceipt, LoanDocument, DeliveryDocument, HandoverPhoto, SignedHandover, Policy, RoadTaxReceipt, RepairInvoice, PaymentReceipt, PaymentInvoice, MedicalCertificate, InspectionReport, WindscreenPolicy, SettlementEvidence = 100, BankSettlementPayment = 101, InspectionReceipt = 110, InspectionAppointmentConfirmation = 111, LoanOriginalDocument = 112, LoanEditedDocument = 113 }
public enum DocumentOwnershipType { Seller, Buyer, Vehicle }
public enum OcrJobStatus { Queued, Analyzing, NeedsReview, Failed, Reviewed }
public enum CalendarTaskStatus { Open, Done, Cancelled }
// Accepted and Rejected are retained only for historical OCR jobs created before
// the review-and-correct workflow. New reviews use Reviewed.
public enum OcrReviewDecision { Pending, Accepted, Rejected, Reviewed }
public enum AiService { Ocr }
public enum AiUsageStatus { Reserved, Succeeded, Failed }

public sealed record Vehicle
{
    public bool? HasBankDebt { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string PlateNumber { get; init; } = "";
    public string? ChassisNumber { get; init; }
    public string? EngineNumber { get; init; }
    public string Make { get; init; } = "";
    public string Model { get; init; } = "";
    public int Year { get; init; }
    public StockOwner StockOwner { get; init; }
    public VehiclePurchaseSource PurchaseSource { get; init; } = VehiclePurchaseSource.YSHeng;
    public bool? HasSpareKey { get; init; }
    public string StockLocation { get; init; } = "";
    public VehicleStatus Status { get; init; }
    public bool IsPublic { get; init; }
    public string? PublicDescriptionMarkdown { get; init; }
    public decimal PurchasePrice { get; init; }
    public decimal? ModifiedPurchasePrice { get; init; }
    public decimal SellingPrice { get; init; }
    // Recorded dealer charges. Kept separate from existing margin and invoice totals
    // until the accounting treatment is confirmed.
    public decimal? DealerProcessingFee { get; init; }
    public decimal? DealerTrailerFee { get; init; }
    public decimal? DealerParkingFee { get; init; }
    public decimal? DealerLateCharge { get; init; }
    public decimal? DealerDiscount { get; init; }
    public Guid? DealerTrailerFeeDocumentId { get; init; }
    public Guid? DealerParkingFeeDocumentId { get; init; }
    public Guid? DealerLateChargeDocumentId { get; init; }
    public Guid? DealerDiscountDocumentId { get; init; }
    public decimal AdditionalCharges { get; init; }
    public decimal RefurbishmentTotal { get; init; }
    [NotMapped]
    public decimal? RepairCost { get; init; }
    public decimal CommissionTotal { get; init; }
    public bool BossConfirmed { get; init; }
    public decimal ContraRangePrice { get; init; }
    public string? UcdStatus { get; init; }
    public Guid? CustomerId { get; init; }
    public string? SaleKind { get; init; }
    public Guid? SaleKindCustomerId { get; init; }
    public Guid? OwnerId { get; init; }
    public decimal OutstationPickupAllowance { get; init; }
    public DateTime? OutstationPickupScheduledAt { get; init; }
    public string? OutstationPickupBookingSlip { get; init; }
    public DateOnly IntakeDate { get; init; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DateTime? IntakeAt { get; init; }
    public DateTime? SoldAt { get; init; }
    public string? SalesAgentUserId { get; init; }
    public string? SalesAgentName { get; init; }
}

public sealed record VehicleCatalogModel
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Make { get; init; } = "";
    public string Model { get; init; } = "";
    public bool IsActive { get; init; } = true;
}

public sealed record StockMovement
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public string FieldName { get; init; } = "";
    public string PreviousValue { get; init; } = "";
    public string NewValue { get; init; } = "";
    public string Reason { get; init; } = "";
    public string Actor { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record Customer
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? IcNumber { get; init; }
    public string? TinNumber { get; init; }
    public string? Email { get; init; }
    public string? Address { get; init; }
    public string? Notes { get; init; }
}

public sealed record Owner
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? IcNumber { get; init; }
    public string? TinNumber { get; init; }
    public string? Address { get; init; }
}

public sealed record Lead
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public Guid? CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? Message { get; init; }
    public string? SourcePage { get; init; }
    public string? SourceReferrer { get; init; }
    public string? SourceCampaign { get; init; }
    public int? VehicleBudget { get; init; }
    public DateOnly? BudgetSearchDate { get; init; }
    public LeadStatus Status { get; init; } = LeadStatus.New;
    public LeadClosureOutcome? ClosureOutcome { get; init; }
    [NotMapped] public DateOnly? DealDate { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public string? TakenByUserId { get; init; }
    public string? TakenByName { get; init; }
    public DateTime? TakenAt { get; init; }
}

public sealed record CalendarTask
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Title { get; init; } = "";
    public string? Description { get; init; }
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
    public TimeOnly? StartTime { get; init; }
    public TimeOnly? EndTime { get; init; }
    public string AssignedToUserId { get; init; } = "";
    public string AssignedToName { get; init; } = "";
    public CalendarTaskStatus Status { get; init; } = CalendarTaskStatus.Open;
    public string CreatedByUserId { get; init; } = "";
    public string CreatedByName { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; init; }
    public string? CompletedByUserId { get; init; }
}

public sealed record BrokerDealPrice
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public decimal Amount { get; init; }
    public string BrokerUserId { get; init; } = "";
    public string BrokerName { get; init; } = "";
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record BrokerVehicleDeal
{
    public Guid VehicleId { get; init; }
    public DateOnly DealDate { get; init; }
    public string? BrokerUserId { get; init; }
}

public sealed record BrokerMonthlyRestDayReview
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string BrokerUserId { get; init; } = "";
    public DateOnly Month { get; init; }
    public BrokerMonthlyRestDayReviewStatus Status { get; init; } = BrokerMonthlyRestDayReviewStatus.PendingReview;
    public BrokerRestDayDataQuality DataQuality { get; init; } = BrokerRestDayDataQuality.Incomplete;
    public string ExpectedWorkDatesJson { get; init; } = "[]";
    public string DayDetailsJson { get; init; } = "[]";
    public int? CandidateRestDays { get; init; }
    public int? ConfirmedRestDays { get; init; }
    public int SoldCount { get; init; }
    public decimal BasicSalary { get; init; }
    public decimal TargetBonus { get; init; }
    public decimal? RestDayDeduction { get; init; }
    public decimal? NetBasicSalary { get; init; }
    public string? ReviewNotes { get; init; }
    public string? ReviewedByUserId { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? ConfirmedByUserId { get; init; }
    public DateTime? ConfirmedAt { get; init; }
    public int Version { get; init; }
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record BudgetSearch
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public int BudgetBand { get; init; }
    public bool NoMatch { get; init; }
    public Guid? LeadId { get; init; }
}

public sealed record VehiclePhoto
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public string FileName { get; init; } = "";
    public string MimeType { get; init; } = "";
    public byte[] Content { get; init; } = [];
    public byte[]? Thumbnail { get; init; }
    public string Checksum { get; init; } = "";
    public string UploadedBy { get; init; } = "";
    public bool IsRepresentativeImage { get; init; }
    public string? SourceName { get; init; }
    public string? SourceUrl { get; init; }
    public string? CreatorAttribution { get; init; }
    public string? LicenseName { get; init; }
    public string? LicenseUrl { get; init; }
    public int? SortOrder { get; init; }
    public DateTime UploadedAt { get; init; } = DateTime.UtcNow;
}

public sealed record VehiclePhotoOrderRequest(Guid[]? PhotoIds);

public sealed record DocumentBlob
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? VehicleId { get; init; }
    public Guid? CustomerId { get; init; }
    public Guid? OwnerId { get; init; }
    public Guid? RepairJobId { get; init; }
    public Guid? OriginalRepairDocumentId { get; init; }
    public Guid? BankSettlementId { get; init; }
    public Guid? PaymentRecordId { get; init; }
    public Guid? CollectionTransactionId { get; init; }
    public Guid? DeliveryScheduleId { get; init; }
    public Guid? LoanApplicationId { get; init; }
    public Guid? InspectionId { get; init; }
    public DocumentOwnershipType OwnershipType { get; init; } = DocumentOwnershipType.Vehicle;
    public FileCategory Category { get; init; }
    public string FileName { get; init; } = "";
    public string MimeType { get; init; } = "";
    public byte[] Content { get; init; } = [];
    public string Checksum { get; init; } = "";
    public string UploadedBy { get; init; } = "";
    public DateTime UploadedAt { get; init; } = DateTime.UtcNow;
}

public sealed record InspectionRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public InspectionType? Type { get; init; }
    public InspectionCompany Company { get; init; }
    public InspectionStatus Status { get; init; } = InspectionStatus.Booked;
    public bool IsLorry { get; init; }
    public DateOnly AppointmentDate { get; init; }
    public TimeOnly? AppointmentTime { get; init; }
    public DateOnly ReportExpiryDate { get; init; }
    public string BookingReference { get; init; } = "";
    public string SourceReceiptNumber { get; init; } = "";
    public DateOnly? ReceiptDate { get; init; }
    public decimal ReceiptTotal { get; init; }
    public decimal AllocatedAmount { get; init; }
    public string SupplierInvoiceReference { get; init; } = "";
    public string? Notes { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public string CreatedBy { get; init; } = "";
    public DateTime? CompletedAt { get; init; }
    public string? CompletedBy { get; init; }
}

public sealed record OcrJob
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DocumentId { get; init; }
    public FileCategory Category { get; init; }
    public OcrJobStatus Status { get; init; } = OcrJobStatus.Queued;
    public int Progress { get; init; }
    public string ResultJson { get; init; } = "";
    public string[] Warnings { get; init; } = [];
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; init; }
    public OcrReviewDecision ReviewDecision { get; init; } = OcrReviewDecision.Pending;
    public string? ReviewNotes { get; init; }
    public string? ReviewedBy { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? ReviewedResultJson { get; init; }
    public string? ReviewChangesJson { get; init; }
    public int ComparedFieldCount { get; init; }
    public int CorrectFieldCount { get; init; }
}

public sealed record AiServiceLimit
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public AiService Service { get; init; }
    public bool IsEnabled { get; init; } = true;
    public int MonthlyRequestLimit { get; init; } = 300;
    public int PerStaffDailyRequestLimit { get; init; } = 25;
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
    public string UpdatedBy { get; init; } = "System";
}

public sealed record AiUsageRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public AiService Service { get; init; }
    public Guid SourceDocumentId { get; init; }
    public string StaffUserId { get; init; } = "";
    public AiUsageStatus Status { get; init; } = AiUsageStatus.Reserved;
    public DateTime RequestedAt { get; init; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; init; }
}

public sealed record Supplier
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string CompanyName { get; init; } = "";
    public string? RegistrationNumber { get; init; }
    public string? TinNumber { get; init; }
    public string Address { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? ContactPerson { get; init; }
    public string? AutoCountCreditorCode { get; init; }
    public SupplierStatus Status { get; init; } = SupplierStatus.Active;
    public string CreatedBy { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    // Legacy maker-checker metadata is read-only history.
    public string? ApprovedBy { get; init; }
    public DateTime? ApprovedAt { get; init; }
}

public sealed record PurchaseInvoice
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public Guid? SupplierId { get; init; }
    public PurchaseInvoiceSourceType SourceType { get; init; } = PurchaseInvoiceSourceType.LegacySupplier;
    public Guid? OwnerId { get; init; }
    public int CurrentRevisionNumber { get; init; }
    public string InvoiceNumber { get; init; } = "";
    public DateOnly InvoiceDate { get; init; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DateOnly? PurchaseDate { get; init; }
    public string? PaymentReference { get; init; }
    public decimal Amount { get; init; }
    public AccountingConfirmationStatus AccountingStatus { get; init; } = AccountingConfirmationStatus.Draft;
    public string? AccountingConfirmedBy { get; init; }
    public string? AccountingConfirmedByUserId { get; init; }
    public DateTime? AccountingConfirmedAt { get; init; }
    public string? SupplierInvoiceNumber { get; init; }
    public DateOnly? SupplierInvoiceDate { get; init; }
    public string? DiscountVoucherReference { get; init; }
    public string? AutoCountInvoiceNumber { get; init; }
    public bool AutoCountKeyed { get; init; }
    public string? AutoCountKeyedBy { get; init; }
    public string? AutoCountKeyedByUserId { get; init; }
    public DateTime? AutoCountKeyedAt { get; init; }
    [NotMapped]
    public IReadOnlyList<PurchaseInvoiceLine> Lines { get; init; } = [];
    [NotMapped]
    public PurchaseInvoiceRevision? CurrentRevision { get; init; }
    [NotMapped]
    public decimal? TradeInOffsetTotal { get; init; }
    [NotMapped]
    public decimal? RemainingSellerPayable { get; init; }
}

public sealed record PurchaseInvoiceLine
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid PurchaseInvoiceId { get; init; }
    public PurchaseInvoiceLineType LineType { get; init; }
    public string Description { get; init; } = "";
    public decimal Amount { get; init; }
    // Amount is the net line total retained for existing invoices; this is the
    // native AutoCount discount which produces that net amount from the gross
    // unit price. Existing rows default to zero.
    public decimal DiscountAmount { get; init; }
    public bool CapitaliseIntoVehicleCost { get; init; }
    public string? SupplierInvoiceNumber { get; init; }
    public DateOnly? SupplierInvoiceDate { get; init; }
    public string? DiscountVoucherReference { get; init; }
}

public sealed record PurchaseInvoiceRevision
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid PurchaseInvoiceId { get; init; }
    public int RevisionNumber { get; init; }
    public string InvoiceNumber { get; init; } = "";
    public Guid SourceVehicleId { get; init; }
    public Guid SourceOwnerId { get; init; }
    public DateOnly InvoiceDate { get; init; }
    public DateOnly PurchaseDate { get; init; }
    public string? PaymentReference { get; init; }
    public string SellerName { get; init; } = "";
    public string SellerPhone { get; init; } = "";
    public string? SellerIcNumber { get; init; }
    public string? SellerTinNumber { get; init; }
    public string? SellerAddress { get; init; }
    public PurchaseInvoiceSellerType SellerType { get; init; } = PurchaseInvoiceSellerType.Private;
    public string? SellerRegistrationNumber { get; init; }
    public string? SupplierInvoiceNumber { get; init; }
    public DateOnly? SupplierInvoiceDate { get; init; }
    public string? DiscountVoucherReference { get; init; }
    public string VehiclePlateNumber { get; init; } = "";
    public string VehicleDescription { get; init; } = "";
    public decimal Amount { get; init; }
    public AccountingConfirmationStatus AccountingStatus { get; init; } = AccountingConfirmationStatus.Draft;
    public string? AccountingConfirmedBy { get; init; }
    public string? AccountingConfirmedByUserId { get; init; }
    public DateTime? AccountingConfirmedAt { get; init; }
    public string CreatedBy { get; init; } = "";
    public string? CreatedByUserId { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public string? Reason { get; init; }
    [JsonIgnore]
    public byte[] Content { get; init; } = [];
    public string ContentMimeType { get; init; } = "application/pdf";
    [NotMapped]
    public IReadOnlyList<PurchaseInvoiceRevisionLine> Lines { get; init; } = [];
}

public sealed record PurchaseInvoiceRevisionLine
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid PurchaseInvoiceRevisionId { get; init; }
    [NotMapped]
    public Guid PurchaseInvoiceId { get; init; }
    public PurchaseInvoiceLineType LineType { get; init; }
    public string Description { get; init; } = "";
    public decimal Amount { get; init; }
    public decimal DiscountAmount { get; init; }
    public bool CapitaliseIntoVehicleCost { get; init; }
    public int SortOrder { get; init; }
    public string? SupplierInvoiceNumber { get; init; }
    public DateOnly? SupplierInvoiceDate { get; init; }
    public string? DiscountVoucherReference { get; init; }
}
public sealed record RepairJob { public Guid Id { get; init; } = Guid.NewGuid(); public Guid VehicleId { get; init; } public string RepairPart { get; init; } = ""; public string WhatToDo { get; init; } = ""; public decimal Cost { get; init; } public bool ChecklistDone { get; init; } public string? AssignedTo { get; init; } public DateOnly? StartedOn { get; init; } public DateOnly? ExpectedCompletionDate { get; init; } public RepairApprovalStatus ApprovalStatus { get; init; } = RepairApprovalStatus.Approved; public string? ApprovalNotes { get; init; } public string? ApprovedBy { get; init; } public DateTime? ApprovedAt { get; init; } public DateTime CreatedAt { get; init; } = DateTime.UtcNow; }
public sealed record RepairReceipt { public Guid Id { get; init; } = Guid.NewGuid(); public Guid RepairJobId { get; init; } public Guid DocumentId { get; init; } public Guid? SourceRepairReceiptId { get; init; } public string? SupplierName { get; init; } public string? InvoiceNumber { get; init; } public decimal? TotalAmount { get; init; } public DateTime CreatedAt { get; init; } = DateTime.UtcNow; }
public sealed record RepairReceiptItem { public Guid Id { get; init; } = Guid.NewGuid(); public Guid RepairReceiptId { get; init; } public string Description { get; init; } = ""; public string? RepairPart { get; init; } public string? Quantity { get; init; } public string? Unit { get; init; } public decimal? UnitPrice { get; init; } public decimal Amount { get; init; } public int SortOrder { get; init; } }
public sealed record ConfirmRepairReceiptRequest(Guid DocumentId, string? SupplierName, string? InvoiceNumber, decimal? TotalAmount, IReadOnlyList<ConfirmRepairReceiptItemRequest> Items);
public sealed record ConfirmRepairReceiptItemRequest(string Description, string? RepairPart, decimal Amount, int SortOrder, string? Quantity = null, string? Unit = null, decimal? UnitPrice = null);
public sealed record SupplierInvoice { public Guid Id { get; init; } = Guid.NewGuid(); public Guid VehicleId { get; init; } public Guid? SupplierId { get; init; } public string SupplierName { get; init; } = ""; public string InvoiceNumber { get; init; } = ""; public Guid? SourceRepairReceiptId { get; init; } public string? OriginalInvoiceNumber { get; init; } public string? PlateNumberOnInvoice { get; init; } public DateOnly? InvoiceDate { get; init; } public decimal Amount { get; init; } public DateOnly? DueDate { get; init; } public DateOnly? PaidAt { get; init; } public DateTime CreatedAt { get; init; } = DateTime.UtcNow; }
public sealed record SourceRepairReceipt
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid SupplierId { get; init; }
    public Guid DocumentId { get; init; }
    public string InvoiceNumber { get; init; } = "";
    public string NormalizedInvoiceNumber { get; init; } = "";
    public DateOnly InvoiceDate { get; init; }
    public decimal TotalAmount { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}
public sealed record CreateRepairWithReceiptRequest(RepairJob Repair, SupplierInvoice Invoice, ConfirmRepairReceiptRequest Receipt);
public sealed record CreateRepairWithReceiptResponse(RepairJob Repair, SupplierInvoice Invoice, RepairReceipt Receipt, IReadOnlyList<RepairReceiptItem> Items);

public sealed record LoanApplication
{
    [NotMapped]
    public string? CreatedBy { get; init; }
    [NotMapped]
    public DateTime? CreatedAt { get; init; }
    [NotMapped]
    public IReadOnlyList<LoanApprovedBank> ApprovedBanks { get; init; } = [];
    [NotMapped]
    public bool RequiresExactLouFinalization { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool RequiresExplicitOriginal { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public Guid CustomerId { get; init; }
    public LoanStatus Status { get; init; } = LoanStatus.Draft;
    public bool IsSpecialCase { get; init; }
    public bool LouApproved { get; init; }
    public bool LouDone { get; init; }
    public Guid? FinalLouDocumentId { get; init; }
    public DateOnly? SubmittedAt { get; init; }
    public DateTime? LastUpdatedAt { get; init; }
    public DateTime? BankSubmittedAt { get; init; }
    public string? TakenByUserId { get; init; }
    public string? TakenByName { get; init; }
    public DateTime? TakenAt { get; init; }
    public decimal? LoanAmount { get; init; }
    public string? LoanBank { get; init; }
    public decimal? InterestRate { get; init; }
    public int? LoanTenureMonths { get; init; }
    public string? LoanTerms { get; init; }
    public decimal? FinalSellingPrice { get; init; }
    public decimal? DepositAmount { get; init; }
    public decimal? ContraAmount { get; init; }
    public string? TradeInPlateNumber { get; init; }
    public decimal? NcdAmount { get; init; }
    public decimal? NcdPercentage { get; init; }
    public string? NcdVehiclePlate { get; init; }
    public string? NcdInsurer { get; init; }
    public bool? WindscreenCovered { get; init; }
    public decimal? WindscreenCover { get; init; }
    public decimal? WarrantyInsurance { get; init; }
    public bool? WarrantyInsuranceSelected { get; init; }
    public DateOnly? AgreementSignedAt { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? AgreementSigningBackfillReason { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? AgreementSigningBackfillBy { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime? AgreementSigningBackfilledAt { get; init; }
    public string? DecisionBy { get; init; }
    public DateTime? DecisionAt { get; init; }
    public string? RejectionReason { get; init; }
}

public sealed record LoanApprovedBank(Guid Id, string BankName, bool IsSelected);

public sealed record LoanBankOption
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LoanApplicationId { get; init; }
    public string BankName { get; init; } = "";
    public decimal? LoanAmount { get; init; }
    public decimal? InterestRate { get; init; }
    public int? TenureMonths { get; init; }
    public string? Terms { get; init; }
    public bool IsSelected { get; init; }
    public LoanBankOptionStatus Status { get; init; } = LoanBankOptionStatus.Pending;
    public DateTime? SubmittedAt { get; init; }
    public string? RejectionReason { get; init; }
    public Guid? LouDocumentId { get; init; }
    public Guid? EditedLouDocumentId { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record LoanDecisionRequest(LoanStatus Status, string? RejectionReason);
public sealed record LoanBankLouDocument
{
    public Guid DocumentId { get; init; }
    public Guid BankOptionId { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? ReviewedBy { get; init; }
    public string? BankName { get; init; }
    public decimal? LoanAmount { get; init; }
    public decimal? InterestRate { get; init; }
    public int? TenureMonths { get; init; }
    public string? Terms { get; init; }
    public bool IsLegacy { get; init; }
}

public sealed record LoanBankResultRequest(LoanBankOptionStatus Status, string? RejectionReason);

public sealed record DeliverySchedule
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public Guid? CustomerId { get; init; }
    public string? PicUserId { get; init; }
    public string Pic { get; init; } = "";
    public DeliveryStatus Status { get; init; } = DeliveryStatus.BookingInspection;
    public DeliveryType DeliveryType { get; init; } = DeliveryType.Standard;
    public DateOnly ScheduledDate { get; init; }
    public TimeOnly? ScheduledTime { get; init; }
    public string? DeliveryAddress { get; init; }
    public string? TransportMethod { get; init; }
    public string? RescheduleReason { get; init; }
    public string? CancellationReason { get; init; }
    public bool PolishDone { get; init; }
    public bool TintedDone { get; init; }
    public bool WashDone { get; init; }
    public bool DocumentsPrepared { get; init; }
    public bool InspectionDone { get; init; }
    public string? InspectionBookingReference { get; init; }
    public string? InspectionReportReference { get; init; }
    public bool NotificationSent { get; init; }
    public bool TwoDayNoticeSent { get; init; }
    public bool InsuranceHandled { get; init; }
    public string? InsuranceCompany { get; init; }
    public decimal? InsurancePrice { get; init; }
    public decimal? InsuranceSumInsured { get; init; }
    public string? InsurancePolicyReference { get; init; }
    public DateOnly? InsuranceExpiryDate { get; init; }
    public bool RoadTaxHandled { get; init; }
    public bool? RoadTaxPaidViaEAuto { get; init; }
    public string? RoadTaxReceiptReference { get; init; }
    public DateOnly? RoadTaxExpiryDate { get; init; }
    public bool WindscreenInsuranceHandled { get; init; }
    public string? WindscreenPolicyReference { get; init; }
    public DateOnly? WindscreenInsuranceExpiryDate { get; init; }
    public bool HandoverPhotoCaptured { get; init; }
    public bool SignedHandoverReceived { get; init; }
    public bool CustomerAcknowledged { get; init; }
    public bool FinalChecklistConfirmed { get; init; }
    public DateTime? ReleasedAt { get; init; }
    public string? ReleasedByUserId { get; init; }
    public DateTime? InvoiceUpdateRequestedAt { get; init; }
    public string? InvoiceUpdateRequestedByUserId { get; init; }
    public string? InvoiceUpdateRequestReason { get; init; }
    public DateTime? InvoiceUpdateResolvedAt { get; init; }
    public string? InvoiceUpdateResolvedByUserId { get; init; }
}

public sealed record DeliveryActivity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DeliveryScheduleId { get; init; }
    public string Action { get; init; } = "";
    public string ActorUserId { get; init; } = "";
    public string ActorName { get; init; } = "";
    public string Summary { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record DeliveryAccountingCharge
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DeliveryScheduleId { get; init; }
    public Guid VehicleId { get; init; }
    public DeliveryAccountingChargeType ChargeType { get; init; }
    public Guid? SupplierId { get; init; }
    public string ProviderName { get; init; } = "";
    public string? ReferenceNumber { get; init; }
    public DateOnly InvoiceDate { get; init; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public decimal Amount { get; init; }
    public bool PaidOnBehalf { get; init; }
    public Guid? DocumentId { get; init; }
    public AccountingConfirmationStatus AccountingStatus { get; init; } = AccountingConfirmationStatus.Draft;
    public string UpdatedBy { get; init; } = "";
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
    public string? AccountingConfirmedBy { get; init; }
    public DateTime? AccountingConfirmedAt { get; init; }
}

public sealed record PaymentRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public Guid? CustomerId { get; init; }
    public string? SaleKind { get; init; }
    public decimal NettPrice { get; init; }
    public decimal CalculatedNettPrice { get; init; }
    public decimal NettPriceVariance { get; init; }
    public string? NettPriceOverrideReason { get; init; }
    public string? NettPriceOverrideRequestedBy { get; init; }
    public DateTime? NettPriceOverrideRequestedAt { get; init; }
    public string? NettPriceOverrideApprovedBy { get; init; }
    public DateTime? NettPriceOverrideApprovedAt { get; init; }
    public string FormulaVersion { get; init; } = "legacy";
    public int FinanceWorkflowVersion { get; init; } = 1;
    public PaymentStatus Status { get; init; } = PaymentStatus.Pending;
    public string? ReceiptNumber { get; init; }
    public string? InvoiceNumber { get; init; }
    public bool BossChecked { get; init; }
    public bool DocumentsPrepared { get; init; }
    public bool ChecklistValidated { get; init; }
    [JsonIgnore]
    public bool InvoiceGenerated { get; init; }
    [JsonIgnore]
    public bool AutoCountKeyed { get; init; }
    [JsonIgnore]
    public int ExternalSyncStatus { get; init; }
    public decimal SalesPrice { get; init; }
    public decimal InterestAdditionalCharges { get; init; }
    public decimal NcdAmount { get; init; }
    public decimal WindscreenCharges { get; init; }
    public DateOnly? OutstationDeliveryDate { get; init; }
    public string? BankName { get; init; }
    public DateOnly? BankFollowUpDate { get; init; }
    public string? SalesAgentUserId { get; init; }
    public string? SalesAgentName { get; init; }
    public string? LoanBankReference { get; init; }
    public decimal InsurancePaidOnBehalfAmount { get; init; }
    public decimal RoadTaxPaidOnBehalfAmount { get; init; }
    public decimal AdvancePaidOnBehalfAmount { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record FinanceInvoice
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public InspectionCompany? AccountingBook { get; init; }
    public Guid PaymentRecordId { get; init; }
    public Guid VehicleId { get; init; }
    public Guid CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string? CustomerPhone { get; init; }
    public string? CustomerAddress { get; init; }
    public string? CustomerTinNumber { get; init; }
    public string? SalesAgentUserId { get; init; }
    public string? SalesAgentName { get; init; }
    public string? LoanBankReference { get; init; }
    public string? LoanBankName { get; init; }
    public string VehiclePlateNumber { get; init; } = "";
    public string VehicleDescription { get; init; } = "";
    public string InvoiceNumber { get; init; } = "";
    public DateOnly InvoiceDate { get; init; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public decimal Amount { get; init; }
    public decimal SalesPrice { get; init; }
    public decimal InterestAdditionalCharges { get; init; }
    public decimal NcdAmount { get; init; }
    public decimal WindscreenCharges { get; init; }
    public decimal InsurancePaidOnBehalfAmount { get; init; }
    public decimal RoadTaxPaidOnBehalfAmount { get; init; }
    public decimal AdvancePaidOnBehalfAmount { get; init; }
    public byte[] Content { get; init; } = [];
    public string ContentMimeType { get; init; } = "application/pdf";
    public string CreatedBy { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record SettlementReminder
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public Guid? OwnerId { get; init; }
    // Existing records remain LegacyPaySeller until explicitly replaced through
    // their legacy update contract. New calculations always snapshot both inputs.
    public SettlementDirection Direction { get; init; } = SettlementDirection.LegacyPaySeller;
    public decimal? PurchasePriceSnapshot { get; init; }
    public decimal? BankDebtAmount { get; init; }
    public decimal Amount { get; init; }
    public DateOnly Deadline { get; init; }
    public bool IsPaid { get; init; }
    public string? BankName { get; init; }
    public string? BankAccountNumber { get; init; }
    public Guid? ReplacesSettlementId { get; init; }
    public Guid? SupersededById { get; init; }
    public Guid? PaymentDocumentId { get; init; }
    public DateOnly? PaidOn { get; init; }
}

public sealed record DailySpend
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Description { get; init; } = "";
    public decimal Amount { get; init; }
    public DateOnly DueDate { get; init; }
    public bool IsPaid { get; init; }
}

public sealed record BrokerCommission
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public string BrokerName { get; init; } = "";
    public string? BrokerUserId { get; init; }
    public BrokerGrade? BrokerGrade { get; init; }
    public decimal Amount { get; init; }
    public DateOnly? DueDate { get; init; }
    public DateOnly? DeliveryDate { get; init; }
    [NotMapped] public DateOnly? DealDate { get; init; }
    public decimal? BasePriceSnapshot { get; init; }
    public decimal? ActualPriceSnapshot { get; init; }
    public BrokerCommissionClaimStatus? ClaimStatus { get; init; }
    public string? ApprovedByUserId { get; init; }
    public DateTime? ApprovedAt { get; init; }
    public string? PaidByUserId { get; init; }
    public DateTime? PaidAt { get; init; }
    [NotMapped]
    public string? ApprovalStatus => ClaimStatus switch
    {
        BrokerCommissionClaimStatus.PendingApproval => "Submitted",
        BrokerCommissionClaimStatus.Approved => "Approved",
        BrokerCommissionClaimStatus.Paid => "Paid",
        _ => null
    };
    [NotMapped] public decimal? BossSellingPrice => BasePriceSnapshot;
    [NotMapped] public decimal? ActualDealPrice => ActualPriceSnapshot;
    [NotMapped] public string? ApprovedBy => ApprovedByUserId;
    [NotMapped] public string? PaidBy => PaidByUserId;
    [NotMapped] public YSHeng.Api.Features.CommissionEstimate CommissionEstimate => YSHeng.Api.Features.BrokerCommissionRules.Calculate(BrokerGrade, BasePriceSnapshot, ActualPriceSnapshot);
    public bool IsPaid { get; init; }
    public bool Cp58Required { get; init; }
    public bool Cp58Prepared { get; init; }
}

public sealed record DebtRecoveryCase
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public Guid CustomerId { get; init; }
    public Guid? PaymentRecordId { get; init; }
    public decimal BalanceAmount { get; init; }
    public DebtRecoveryStatus Status { get; init; } = DebtRecoveryStatus.Open;
    public DateOnly FollowUpDate { get; init; }
    public string? Notes { get; init; }
}

public sealed record PaymentVoucher
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public string PayeeName { get; init; } = "";
    public decimal Amount { get; init; }
    public string Purpose { get; init; } = "";
    public bool? PaysVehicleSeller { get; init; }
    public string? SellerClassificationReason { get; init; }
    public string? SellerClassifiedBy { get; init; }
    public DateTime? SellerClassifiedAt { get; init; }
    public PaymentVoucherStatus Status { get; init; } = PaymentVoucherStatus.Pending;
    public DateOnly IssuedDate { get; init; }
    public DisbursementMethod PaymentMethod { get; init; } = DisbursementMethod.BankTransfer;
    public string SourceAccountCode { get; init; } = "";
    public string? ChequeNumber { get; init; }
    public string? PaymentReference { get; init; }
    public decimal BankChargeAmount { get; init; }
    public string? BankChargeAccountCode { get; init; }
    public string AccountingAccountCode { get; init; } = "";
    public string CreatedBy { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public string? ApprovedBy { get; init; }
    public DateTime? ApprovedAt { get; init; }
    public string? PaidBy { get; init; }
    public DateTime? PaidAt { get; init; }
    public string? PaymentEvidenceReference { get; init; }
    public string? Notes { get; init; }
}

public sealed record MarkPaymentVoucherPaidRequest(string PaymentEvidenceReference);
public sealed record ClassifyLegacyPaymentVoucherRequest(bool? PaysVehicleSeller, string? Reason);

public sealed record CashHandover
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? PaymentRecordId { get; init; }
    public Guid? BookingDepositId { get; init; }
    public Guid? CollectionTransactionId { get; init; }
    public Guid VehicleId { get; init; }
    public Guid CustomerId { get; init; }
    public decimal Amount { get; init; }
    public CashHandoverStatus Status { get; init; } = CashHandoverStatus.ReceivedBySales;
    public string CollectedByUserId { get; init; } = "";
    public DateTime CollectedAt { get; init; } = DateTime.UtcNow;
    public DateTime? HandoverRequestedAt { get; init; }
    public string? HandedOverByUserId { get; init; }
    public string? HandedOverToUserId { get; init; }
    public DateTime? HandedOverAt { get; init; }
    public string? AcceptedByUserId { get; init; }
    public DateTime? AcceptedAt { get; init; }
    public string? RejectedByUserId { get; init; }
    public DateTime? RejectedAt { get; init; }
    public string? RejectionReason { get; init; }
    public string? Notes { get; init; }
    public Guid? OfficialReceiptId { get; init; }
    public string? OfficialReceiptNumber { get; init; }
    public long Version { get; init; }
}

public sealed record OfficialReceipt
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? CashHandoverId { get; init; }
    public Guid? CollectionTransactionId { get; init; }
    public Guid? FinanceInvoiceId { get; init; }
    public Guid? EvidenceDocumentId { get; init; }
    public Guid? PaymentRecordId { get; init; }
    public Guid? BookingDepositId { get; init; }
    public string ReceiptNumber { get; init; } = "";
    public decimal Amount { get; init; }
    public byte[] Content { get; init; } = [];
    public string ContentMimeType { get; init; } = "application/pdf";
    public string CreatedBy { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public bool IsVoided { get; init; }
    public string? VoidedBy { get; init; }
    public DateTime? VoidedAt { get; init; }
    public string? VoidReason { get; init; }
}

public sealed record CollectionTransaction
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid PaymentRecordId { get; init; }
    public Guid? BookingDepositId { get; init; }
    public Guid IdempotencyKey { get; init; } = Guid.NewGuid();
    [JsonIgnore]
    public string IdempotencyFingerprint { get; init; } = "";
    public decimal Amount { get; init; }
    public CollectionMethod Method { get; init; }
    public Guid? TradeInVehicleId { get; init; }
    public string? TradeInPlateNumber { get; init; }
    public InspectionCompany? SalesAccountingBook { get; init; }
    public InspectionCompany? PurchaseAccountingBook { get; init; }
    public TradeInAllocation? TradeInAllocation { get; init; }
    public CollectionStatus Status { get; init; } = CollectionStatus.Pending;
    public FinancingStatus FinancingStatus { get; init; } = FinancingStatus.NotApplicable;
    public string? Reference { get; init; }
    [JsonIgnore]
    public string? NormalizedReference { get; init; }
    public DateOnly ReceivedDate { get; init; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public string? Notes { get; init; }
    public string CreatedBy { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public string? ReconciledBy { get; init; }
    public DateTime? ReconciledAt { get; init; }
    public string? ReversedBy { get; init; }
    public DateTime? ReversedAt { get; init; }
    public string? ReversalReason { get; init; }
    public Guid? OfficialReceiptId { get; init; }
    public string? OfficialReceiptNumber { get; init; }
    public bool OfficialReceiptVoided { get; init; }
}

public sealed record BookingDeposit
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid VehicleId { get; init; }
    public Guid CustomerId { get; init; }
    public string PlateNumber { get; init; } = "";
    public string CustomerName { get; init; } = "";
    public InspectionCompany AccountingBook { get; init; }
    public CollectionMethod Method { get; init; }
    public BookingDepositStatus Status { get; init; } = BookingDepositStatus.Pending;
    public decimal Amount { get; init; }
    public DateOnly ReceivedDate { get; init; }
    public string? Reference { get; init; }
    public string? NormalizedReference { get; init; }
    public Guid IdempotencyKey { get; init; }
    public Guid BuyerEvidenceDocumentId { get; init; }
    public Guid? EvidenceDocumentId { get; init; }
    public string CreatedBy { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public string? ConfirmedBy { get; init; }
    public DateTime? ConfirmedAt { get; init; }
    public Guid? PaymentRecordId { get; init; }
    public Guid? FinanceInvoiceId { get; init; }
    public string? LinkedBy { get; init; }
    public DateTime? LinkedAt { get; init; }
    public string? ReversedBy { get; init; }
    public DateTime? ReversedAt { get; init; }
    public string? ReversalReason { get; init; }
    public string? CancellationOutcome { get; init; }
    public bool? CancellationAlreadyPosted { get; init; }
    public string? CancellationReference { get; init; }
    public string? CancellationReason { get; init; }
    public string? CancellationRecordedBy { get; init; }
    public DateTime? CancellationRecordedAt { get; init; }
}

public sealed record TradeInAllocation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CollectionTransactionId { get; init; }
    public Guid PaymentRecordId { get; init; }
    public Guid FinanceInvoiceId { get; init; }
    public string SalesInvoiceNumber { get; init; } = "";
    public Guid SalesVehicleId { get; init; }
    public string SalesPlateNumber { get; init; } = "";
    public Guid BuyerCustomerId { get; init; }
    public string BuyerName { get; init; } = "";
    public Guid TradeInVehicleId { get; init; }
    public string TradeInPlateNumber { get; init; } = "";
    public Guid PurchaseInvoiceId { get; init; }
    public string PurchaseInvoiceNumber { get; init; } = "";
    public int PurchaseInvoiceRevisionNumber { get; init; }
    public string? AutoCountPurchaseInvoiceNumber { get; init; }
    public Guid SellerOwnerId { get; init; }
    public string SellerName { get; init; } = "";
    public StockOwner StockOwner { get; init; }
    public InspectionCompany SalesAccountingBook { get; init; }
    public InspectionCompany PurchaseAccountingBook { get; init; }
    public decimal Amount { get; init; }
    public decimal SellerPayableBefore { get; init; }
    public decimal SellerPayableAfter { get; init; }
    public DateTime PostedAt { get; init; }
    public string PostedBy { get; init; } = "";
    public DateTime? ReversedAt { get; init; }
    public string? ReversedBy { get; init; }
}

public sealed record HrAttendanceRecord
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public DateOnly AttendanceDate { get; init; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DateTime? CheckInAt { get; init; }
    public DateTime? CheckOutAt { get; init; }
    public HrAttendanceStatus Status { get; init; } = HrAttendanceStatus.Present;
    public HrAttendanceVerificationMethod VerificationMethod { get; init; } = HrAttendanceVerificationMethod.Manual;
    public string? OfficeNetworkLabel { get; init; }
    public DateTime? ScheduledEndAt { get; init; }
    public string? EarlyCheckOutReason { get; init; }
    public string? EmploymentCategory { get; init; }
    public string? LateCheckInReason { get; init; }
    public string? Notes { get; init; }
}

// One review per attendance session. Kept outside payroll and ordinary attendance responses.
public sealed class HrTimeReview
{
    public Guid Id { get; set; }
    public int Version { get; set; }
    public DateTime? BreakStart { get; set; }
    public DateTime? BreakEnd { get; set; }
    public string? BreakReason { get; set; }
    public string? BreakStatus { get; set; }
    public string? BreakReviewer { get; set; }
    public DateTime? BreakReviewedAt { get; set; }
    public int? OtMinutes { get; set; }
    public string? OtReason { get; set; }
    public string? OtStatus { get; set; }
    public string? OtReviewer { get; set; }
    public DateTime? OtReviewedAt { get; set; }
}

public sealed record HrAttendanceQrChallenge
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string TokenHash { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; init; }
    public string CreatedBy { get; init; } = "";
}

public sealed record HrAttendanceQrRedemption
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ChallengeId { get; init; }
    public string StaffUserId { get; init; } = "";
    public HrAttendanceAction Action { get; init; }
    public DateTime RedeemedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrBusinessTrip
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public HrBusinessTripStatus Status { get; init; } = HrBusinessTripStatus.Pending;
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
    public string Location { get; init; } = "";
    public string Purpose { get; init; } = "";
    public bool IsUrgentException { get; init; }
    public DateTime RequestedAt { get; init; } = DateTime.UtcNow;
    public string? ApprovedBy { get; init; }
    public DateTime? ApprovedAt { get; init; }
    public string? DecisionNotes { get; init; }
}

public sealed record HrAttendanceReminderPolicy
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public HrAttendanceReminderType Type { get; init; }
    public bool IsEnabled { get; init; } = true;
    public int LeadHours { get; init; } = 24;
    public string UpdatedBy { get; init; } = "";
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrAttendanceNotification
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public HrAttendanceReminderType Type { get; init; }
    public Guid? AttendanceCorrectionId { get; init; }
    public string Message { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; init; }
}

public sealed record HrAttendanceNetwork
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Label { get; init; } = "";
    public string Cidr { get; init; } = "";
    public bool IsActive { get; init; } = true;
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrCalendarAvailability(string StaffUserId, string StaffName, DateOnly Date, string Status = "Unavailable");

public sealed record HrLeaveRequest
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public HrLeaveType Type { get; init; } = HrLeaveType.AnnualLeave;
    public HrLeaveStatus Status { get; init; } = HrLeaveStatus.Pending;
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
    public string StartSession { get; init; } = "AM";
    public string EndSession { get; init; } = "PM";
    public decimal Days { get; init; }
    public string? Reason { get; init; }
    public Guid? MedicalCertificateDocumentId { get; init; }
    public string? ApprovedBy { get; init; }
    public DateTime? ApprovedAt { get; init; }
    public string? DecisionNotes { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrPublicHoliday
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StateCode { get; init; } = "JHR";
    public int Year { get; init; }
    public DateOnly Date { get; init; }
    public string Name { get; init; } = "";
    public bool IsSubstitute { get; init; }
    public string SourceTitle { get; init; } = "";
    public string SourceUrl { get; init; } = "";
    public string? Notes { get; init; }
    public string CreatedBy { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public string UpdatedBy { get; init; } = "";
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrPublicHolidayImportStatus
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StateCode { get; init; } = "JHR";
    public int Year { get; init; }
    public string Status { get; init; } = "NeverRun";
    public DateTime? LastAttemptAt { get; init; }
    public Guid? LastAttemptId { get; init; }
    public DateTime? LastSuccessAt { get; init; }
    public DateTime? NextAttemptAt { get; init; }
    public int ConsecutiveFailures { get; init; }
    public int ImportedCount { get; init; }
    public int SkippedManualCount { get; init; }
    public string SourceTitle { get; init; } = "";
    public string SourceUrl { get; init; } = "";
    public string? LastError { get; init; }
    public string UpdatedBy { get; init; } = "system";
    public DateTime UpdatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrLeaveBalance
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public decimal AnnualLeaveDays { get; init; }
    public decimal MedicalLeaveDays { get; init; }
    public string? Notes { get; init; }
}

public sealed record HrLeavePolicy
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Role { get; init; } = "";
    public decimal AnnualLeaveDays { get; init; }
    public decimal MedicalLeaveDays { get; init; }
    public string? Notes { get; init; }
}

public enum HrLeaveAdjustmentType
{
    AnnualLeave = 0,
    MedicalLeave = 1
}

public enum HrLeaveAdjustmentDirection
{
    Increase = 0,
    Decrease = 1
}

public sealed record HrLeaveAdjustment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public HrLeaveAdjustmentType Type { get; init; } = HrLeaveAdjustmentType.AnnualLeave;
    public HrLeaveAdjustmentDirection Direction { get; init; } = HrLeaveAdjustmentDirection.Increase;
    public decimal Days { get; init; }
    public decimal AnnualLeaveBefore { get; init; }
    public decimal MedicalLeaveBefore { get; init; }
    public decimal AnnualLeaveAfter { get; init; }
    public decimal MedicalLeaveAfter { get; init; }
    public string Reason { get; init; } = "";
    public string AdjustedBy { get; init; } = "";
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrPayrollProfile
{
    public bool StandardMalaysianContributions { get; init; }
    public HrMonthlyPayrollMethod MonthlyPayrollMethod { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public HrEmploymentType EmploymentType { get; init; } = HrEmploymentType.Monthly;
    public decimal MonthlyBaseSalary { get; init; }
    public decimal HourlyRate { get; init; }
    public decimal OvertimeHours { get; init; }
    public decimal OvertimeRate { get; init; }
    public decimal Allowances { get; init; }
    public decimal ManualDeductions { get; init; }
    public string? Notes { get; init; }
}

public sealed record HrPayPeriod
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = "";
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
    public int WorkingDays { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrPayrollDayReview
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid PayPeriodId { get; init; }
    public string StaffUserId { get; init; } = "";
    public decimal CreditedDays { get; init; }
    public string Notes { get; init; } = "";
    public string SourceHash { get; init; } = "";
    public string ReviewedBy { get; init; } = "";
    public DateTime ReviewedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrPayslip
{
    public decimal Bonus { get; init; }
    public decimal AdminLoanCommission { get; init; }
    public int AdminLoanClaimCount { get; init; }
    public HrMonthlyPayrollMethod MonthlyPayrollMethod { get; init; }
    public decimal? ReviewedCreditedDays { get; init; }
    public decimal WorkerExtraDayPay { get; init; }
    public decimal WorkerDayDeduction { get; init; }
    public string? DayReviewNotes { get; init; }
    public string? DayReviewSourceHash { get; init; }
    public string? StaffName { get; init; }
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public Guid PayPeriodId { get; init; }
    public HrPayslipStatus Status { get; init; } = HrPayslipStatus.Generated;
    public HrEmploymentType EmploymentType { get; init; } = HrEmploymentType.Monthly;
    public decimal BaseSalary { get; init; }
    public decimal HourlyRate { get; init; }
    public decimal WorkedHours { get; init; }
    public decimal AttendancePay { get; init; }
    public int WorkingDays { get; init; }
    public decimal DailySalary { get; init; }
    public decimal UnpaidLeaveDays { get; init; }
    public decimal UnpaidLeaveDeduction { get; init; }
    public decimal OvertimePay { get; init; }
    public decimal Allowances { get; init; }
    public decimal ManualDeductions { get; init; }
    public decimal GrossPay { get; init; }
    public decimal NetPay { get; init; }
    public DateTime GeneratedAt { get; init; } = DateTime.UtcNow;
    public decimal? EmployeeEpf { get; init; }
    public decimal? EmployerEpf { get; init; }
    public decimal? EmployeeSocso { get; init; }
    public decimal? EmployerSocso { get; init; }
    public decimal? EmployeeEis { get; init; }
    public decimal? EmployerEis { get; init; }
    public decimal? Pcb { get; init; }
    public string? StatutoryReference { get; init; }
    public string? PreparedBy { get; init; }
    public string? SubmittedBy { get; init; }
    public DateTime? SubmittedAt { get; init; }
    public string? FinanceApprovedBy { get; init; }
    public DateTime? FinanceApprovedAt { get; init; }
    public string? BossApprovedBy { get; init; }
    public DateTime? BossApprovedAt { get; init; }
    public string? ReviewNotes { get; init; }
    public int Version { get; init; }
}

public sealed record HrWorkSchedule
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public DateOnly AttendanceDate { get; init; }
    public DateTime StartAt { get; init; }
    public DateTime EndAt { get; init; }
}

public sealed record HrOfficeAdminMembership
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public DateOnly ActiveFrom { get; init; }
    public DateOnly? ActiveThrough { get; init; }
}

public sealed record HrOfficeAdminDuty
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateOnly SundayDate { get; init; }
    public string StaffUserId { get; init; } = "";
    public DateOnly? RestDate { get; init; }
}

public enum HrBrokerSwapStatus { Pending, Accepted, Declined }

public sealed record HrBrokerSwapRequest
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string RequesterId { get; init; } = "";
    public string RequesterName { get; init; } = "";
    public Guid RequesterShiftId { get; init; }
    public DateTime RequesterStartAt { get; init; }
    public DateTime RequesterEndAt { get; init; }
    public string PeerId { get; init; } = "";
    public string PeerName { get; init; } = "";
    public Guid PeerShiftId { get; init; }
    public DateTime PeerStartAt { get; init; }
    public DateTime PeerEndAt { get; init; }
    public HrBrokerSwapStatus Status { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
}

public sealed record HrWorkScheduleGenerationRequest
{
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
}

public sealed record HrWorkScheduleSwapRequest
{
    public string FirstStaffUserId { get; init; } = "";
    public DateOnly FirstAttendanceDate { get; init; }
    public string SecondStaffUserId { get; init; } = "";
    public DateOnly SecondAttendanceDate { get; init; }
}

public enum HrCorrectionStatus { Pending, Approved, Rejected }

public sealed record HrAttendanceCorrection
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid? AttendanceRecordId { get; init; }
    public string StaffUserId { get; init; } = "";
    public DateOnly AttendanceDate { get; init; }
    public DateTime? OriginalCheckInAt { get; init; }
    public DateTime? OriginalCheckOutAt { get; init; }
    public HrAttendanceStatus? OriginalStatus { get; init; }
    public DateTime CheckInAt { get; init; }
    public DateTime? CheckOutAt { get; init; }
    public string Reason { get; init; } = "";
    public HrCorrectionStatus Status { get; init; }
    public string RequestedBy { get; init; } = "";
    public DateTime RequestedAt { get; init; } = DateTime.UtcNow;
    public string? DecidedBy { get; init; }
    public DateTime? DecidedAt { get; init; }
    public string? DecisionNotes { get; init; }
}

public sealed record WhatsAppStaffBinding
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string StaffUserId { get; init; } = "";
    public string Recipient { get; init; } = "";
    public string PhoneNumberId { get; init; } = "";
    public string SecurityStampHash { get; init; } = "";
    public string Language { get; init; } = "ms";
    public long VerifiedAt { get; init; }
    public long? RevokedAt { get; init; }
}

public sealed record WhatsAppStaffChallenge
{
    public string StaffUserId { get; init; } = "";
    public string Recipient { get; init; } = "";
    public string PhoneNumberId { get; init; } = "";
    public string CodeHash { get; init; } = "";
    public string SecurityStampHash { get; init; } = "";
    public string Language { get; init; } = "ms";
    public long CreatedAt { get; init; }
    public long ExpiresAt { get; init; }
    public int FailedAttempts { get; init; }
    public long? ConsumedAt { get; init; }
    public long IssueWindowStart { get; init; }
    public int IssuesInWindow { get; init; }
}

public sealed record WhatsAppStaffRequest
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string EventKey { get; init; } = "";
    public Guid BindingId { get; init; }
    public string Intent { get; init; } = "";
    public string Argument { get; init; } = "";
    public string State { get; init; } = "Queued";
    public long CreatedAt { get; init; }
    public long ExpiresAt { get; init; }
    public long LeaseUntil { get; init; }
    public int Attempts { get; init; }
    public string? ProviderMessageId { get; init; }
}

public sealed record WhatsAppPriceUpdateDraft
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string IdempotencyKey { get; init; } = "";
    public Guid BindingId { get; init; }
    public Guid VehicleId { get; init; }
    public string PlateNumber { get; init; } = "";
    public decimal OriginalSellingPrice { get; init; }
    public decimal ProposedSellingPrice { get; init; }
    public string State { get; init; } = "Preview";
    public long CreatedAt { get; init; }
    public long ExpiresAt { get; init; }
    public string? ConfirmedBy { get; init; }
    public string? ConfirmedByUserId { get; init; }
    public long? ConfirmedAt { get; init; }
}

public sealed record WhatsAppSettlementUpdateDraft
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string IdempotencyKey { get; init; } = "";
    public Guid BindingId { get; init; }
    public Guid SettlementId { get; init; }
    public Guid VehicleId { get; init; }
    public string PlateNumber { get; init; } = "";
    public decimal OriginalBankDebtAmount { get; init; }
    public decimal OriginalAmount { get; init; }
    public DateOnly OriginalDeadline { get; init; }
    public string OriginalBankName { get; init; } = "";
    public string OriginalBankAccountNumber { get; init; } = "";
    public decimal ProposedBankDebtAmount { get; init; }
    public DateOnly ProposedDeadline { get; init; }
    public string ProposedBankName { get; init; } = "";
    public string ProposedBankAccountNumber { get; init; } = "";
    public string State { get; init; } = "Preview";
    public long CreatedAt { get; init; }
    public long ExpiresAt { get; init; }
    public string? ConfirmedBy { get; init; }
    public string? ConfirmedByUserId { get; init; }
    public long? ConfirmedAt { get; init; }
}

public sealed record AuditLog { public Guid Id { get; init; } = Guid.NewGuid(); public string Actor { get; init; } = ""; public string Action { get; init; } = ""; public string EntityName { get; init; } = ""; public Guid EntityId { get; init; } public DateTime CreatedAt { get; init; } = DateTime.UtcNow; }

public sealed record WhatsAppConsent
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Recipient { get; init; } = "";
    public bool OptedIn { get; init; }
    public string Language { get; init; } = "ms";
    public string Evidence { get; init; } = "";
    public long UpdatedAt { get; init; }
}

public sealed record WhatsAppOutbox
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string IdempotencyKey { get; init; } = "";
    public string Recipient { get; init; } = "";
    public string TemplateVersion { get; init; } = "test-text-v1";
    public string TemplateReference { get; init; } = "";
    public string EventKind { get; init; } = "test";
    public string BusinessReference { get; init; } = "";
    public string Language { get; init; } = "en_US";
    public string Body { get; init; } = "";
    public string State { get; init; } = "Queued";
    public int Attempts { get; init; }
    public long CreatedAt { get; init; }
    public long NextAttemptAt { get; init; }
    public long ExpiresAt { get; init; }
    public long LeaseUntil { get; init; }
    public string? ProviderMessageId { get; init; }
    public string Audience { get; init; } = "Customer";
    public Guid? StaffBindingId { get; init; }
    public string? StaffUserId { get; init; }
    public string MessageKind { get; init; } = "";
    public string RequiredStaffRole { get; init; } = "";
    public string BusinessEventKey { get; init; } = "";
    public int BusinessEventVersion { get; init; }
    public string? SubmittedBody { get; init; }
    public string? SubmittedTemplateName { get; init; }
    public string? SubmittedLanguage { get; init; }
    public long ScheduledAt { get; init; }
    public long? AcceptedAt { get; init; }
    public long? SentAt { get; init; }
    public long? DeliveredAt { get; init; }
    public long? ReadAt { get; init; }
    public long? FailedAt { get; init; }
    public long? SuppressedAt { get; init; }
    public string? FailureReason { get; init; }
}

public sealed record DebtRecoveryReminderSchedule
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateOnly EffectiveMonth { get; init; }
    public int DayOfMonth { get; init; } = 25;
    public int LocalMinuteOfDay { get; init; } = 9 * 60;
}

public sealed record WhatsAppStockListingPreferences
{
    public Guid Id { get; init; }
    public int Weekday { get; init; } = (int)DayOfWeek.Friday;
    public int LocalMinuteOfDay { get; init; } = 9 * 60;
    public string RecipientUserIdsJson { get; init; } = "[]";
}

public sealed record WhatsAppStaffNotificationPolicy
{
    public string Category { get; init; } = "";
    public bool Enabled { get; init; }
    public int LocalMinuteOfDay { get; init; }
    public int LeadDays { get; init; }
    public int ThresholdPercent { get; init; }
    public int DelayMinutes { get; init; }
    public long UpdatedAt { get; init; }
}

public sealed record WhatsAppWorkflowEvent
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string EventKey { get; init; } = "";
    public string Category { get; init; } = "";
    public string EventKind { get; init; } = "";
    public Guid SourceId { get; init; }
    public int SourceVersion { get; init; }
    public Guid VehicleId { get; init; }
    public string RequiredRole { get; init; } = "";
    public string? TargetUserId { get; init; }
    public string Summary { get; init; } = "";
    public string State { get; init; } = "Pending";
    public string? Diagnostic { get; init; }
    public long CreatedAt { get; init; }
    public long ExpiresAt { get; init; }
    public long? ResolvedAt { get; init; }
    public long? StagedAt { get; init; }
}

public sealed record WhatsAppDispatchUsage
{
    public string Period { get; init; } = "";
    public long Attempts { get; init; }
    // Historical modeled reservations only; no longer written or used as billing or a dispatch gate.
    public long ReservedCostSen { get; init; }
}

public sealed record WhatsAppDispatchBudgetSetting
{
    public string Key { get; init; } = "default";
    public int DailyAttemptLimit { get; init; }
    // Inert legacy columns retained to preserve existing data without a destructive migration.
    public long MonthlyBudgetSen { get; init; }
    public long MaximumCostPerAttemptSen { get; init; }
    public long UpdatedAt { get; init; }
}


public sealed record WhatsAppVehicleIntakeDraft
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid BindingId { get; init; }
    public Guid RequestId { get; init; }
    public string PayloadJson { get; set; } = "";
    public string State { get; set; } = "Draft";
    public long ExpiresAt { get; init; }
    public Guid? ConfirmationToken { get; set; }
    public long? ConfirmBefore { get; set; }
    public byte[]? VocContent { get; set; }
    public string? VocMime { get; set; }
    public byte[]? IcContent { get; set; }
    public string? IcMime { get; set; }
    public long? ConfirmedAt { get; set; }
}

public sealed record FacebookReelMapping
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string VideoId { get; init; } = "";
    public string PageId { get; init; } = "";
    public Guid VehicleCatalogModelId { get; init; }
    public VehicleCatalogModel? VehicleCatalogModel { get; init; }
    public long? LifetimePlays { get; set; }
    public DateTimeOffset? LastSuccessAt { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public string SyncStatus { get; set; } = "Pending";
}
