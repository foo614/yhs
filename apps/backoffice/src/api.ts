export type StockOwner = "YSHeng" | "KS";
export type VehiclePurchaseSource = "Carsome" | "Carro" | "KSA" | "YSHeng";
export type VehicleStatus = "Available" | "LoanProcessing" | "Sold";
export type LeadStatus = "New" | "Contacted" | "Closed";
export type LeadClosureOutcome = "Sold" | "Lost" | "Invalid";
export type LoanStatus = "Draft" | "Pending" | "Approved" | "Rejected" | "Done" | "Submitted";
export type LoanDecisionStatus = "Approved" | "Rejected";
export type DeliveryStatus = "BookingInspection" | "Scheduled" | "Inspection" | "PreparingDocuments" | "CarPreparation" | "ReadyForRelease" | "Released" | "Cancelled";
export type DeliveryType = "Standard" | "Outstation";
export type PaymentStatus = "Pending" | "Approved" | "Disbursed" | "Reconciled";
export type CollectionMethod = "BookingDeposit" | "DownPayment" | "BankTransfer" | "BankDisbursement" | "Cheque" | "Card" | "TradeInCredit" | "Other" | "Cash";
export type CollectionStatus = "Pending" | "Reconciled" | "Reversed";
export type FinancingStatus = "NotApplicable" | "Pending" | "Approved" | "Disbursed";
export type ReceivableStatus = "Draft" | "WaitingForApproval" | "ReadyToCollect" | "PartiallyPaid" | "Paid" | "AttentionNeeded";
export type PaymentVoucherStatus = "Pending" | "Approved" | "Paid";
export type FinanceRegisterKey = "dailySpends" | "brokerCommissions" | "debtRecoveries" | "paymentVouchers";
export type FinanceRegisterLoadState = Record<FinanceRegisterKey, { loading: boolean; error: string | null }>;
export type DisbursementMethod = "BankTransfer" | "Cheque" | "Cash" | "Other";
export type SupplierStatus = "Active" | "Inactive";
export type PurchaseInvoiceLineType = "VehiclePurchase" | "PurchaseProcessing" | "LatePaymentCharge" | "Parking" | "Transport" | "Refurbishment" | "Other";
export type DeliveryAccountingChargeType = "Insurance" | "RoadTax";
export type AccountingConfirmationStatus = "Draft" | "FinanceConfirmed";
export type CashHandoverStatus = "ReceivedBySales" | "PendingHandover" | "HandedOver" | "Rejected" | "Receipted";
export type DebtRecoveryStatus = "Open" | "FollowedUp" | "Closed";
export type RepairApprovalStatus = "Pending" | "Approved" | "Rejected";
export type SupplierInvoiceAgingStatus = "Unmatched" | "DueSoon" | "Overdue" | "Paid";
export type HrAttendanceStatus = "Present" | "Late" | "HalfDay" | "Absent";
export type HrAttendanceVerificationMethod = "Manual" | "OfficeQr" | "Outstation" | "ManualException" | "OfficeIp";
export type HrAttendanceAction = "CheckIn" | "CheckOut";
export type HrBusinessTripStatus = "Pending" | "Approved" | "Rejected" | "Cancelled";
export type HrLeaveType = "AnnualLeave" | "MedicalLeave" | "EmergencyLeave" | "UnpaidLeave";
export type HrLeaveStatus = "Pending" | "Approved" | "Rejected" | "Cancelled";
export type HrPayslipStatus = "Draft" | "Generated" | "PendingFinance" | "PendingBoss" | "Published";
export type HrEmploymentType = "Monthly" | "Hourly";
export type HrMonthlyPayrollMethod = "Legacy" | "Worker26" | "ClericalCalendar";
export type DocumentCategory = "PurchaseInvoice" | "Voc" | "IdentityCard" | "ApDocument" | "StatusReceipt" | "LoanDocument" | "DeliveryDocument" | "HandoverPhoto" | "SignedHandover" | "Policy" | "RoadTaxReceipt" | "RepairInvoice" | "PaymentReceipt" | "PaymentInvoice" | "MedicalCertificate" | "InspectionReport" | "WindscreenPolicy" | "SettlementEvidence" | "BankSettlementPayment" | "InspectionReceipt" | "InspectionAppointmentConfirmation" | "LoanOriginalDocument" | "LoanEditedDocument";
export type DocumentOwnershipType = "Seller" | "Buyer" | "Vehicle";
export type OcrJobStatus = "Queued" | "Analyzing" | "NeedsReview" | "Failed" | "Reviewed";
export type OcrReviewDecision = "Pending" | "Accepted" | "Rejected" | "Reviewed";

export type OcrLineItem = {
  description: string;
  quantity?: string | null;
  unit?: string | null;
  unitPrice?: string | null;
  amount?: string | null;
  confidence?: number;
  rawText?: string;
};

export type OcrExtractionResult = {
  documentCategory: DocumentCategory;
  confidence: number;
  fieldConfidence: Record<string, number>;
  fields: Record<string, string | null | undefined>;
  lineItems?: OcrLineItem[];
  rawText: string;
  warnings: string[];
};

export type OwnerIdentityCardPreview = {
  result: OcrExtractionResult;
  existingOwner?: Owner;
};

export type VehicleIntakeVocPreview = {
  result: OcrExtractionResult;
};

export type OcrReviewedResult = {
  fields: Record<string, string | null | undefined>;
  lineItems?: OcrLineItem[];
};

export type OcrReviewChange = {
  field: string;
  extractedValue?: string | null;
  reviewedValue?: string | null;
};

export type OcrJob = {
  id: string;
  documentId: string;
  category: DocumentCategory;
  status: OcrJobStatus;
  progress: number;
  result?: OcrExtractionResult | null;
  warnings: string[];
  createdAt: string;
  completedAt?: string;
  reviewDecision: OcrReviewDecision;
  reviewNotes?: string;
  reviewedBy?: string;
  reviewedAt?: string;
  reviewedResult?: OcrReviewedResult | null;
  reviewChanges?: OcrReviewChange[];
  comparedFieldCount?: number;
  correctFieldCount?: number;
};

export type OcrDocumentSummary = {
  id: string;
  fileName: string;
  mimeType: string;
  category: DocumentCategory;
  ownershipType: DocumentOwnershipType;
  customerId?: string;
  ownerId?: string;
  checksum: string;
  uploadedBy: string;
  uploadedAt: string;
};

export type VehicleOcrJob = OcrJob & {
  document: OcrDocumentSummary;
};

export type UploadProgressHandler = (percent: number) => void;
export const sessionExpiredEventName = "ysheng:session-expired";

function notifySessionExpired() {
  if (typeof window !== "undefined") window.dispatchEvent(new Event(sessionExpiredEventName));
}
export type DocumentUploadOwner = {
  ownershipType?: DocumentOwnershipType;
  customerId?: string;
  ownerId?: string;
  repairJobId?: string;
  paymentRecordId?: string;
  collectionTransactionId?: string;
  deliveryScheduleId?: string;
  inspectionId?: string;
  loanApplicationId?: string;
  loanBankOptionId?: string;
  louPreview?: boolean;
  louEdited?: boolean;
};

export type InspectionTypeCode = 9001 | 9002 | 9003 | 9004 | 9011;
export type InspectionTypeName = "Awalan" | "Berkala" | "Khas" | "BerkalaSemula" | "PertukaranHakMilik";
export type InspectionCompany = "YSHengAuto" | "YSHengAutomotive";
export type InspectionStatus = "Booked" | "Completed" | "Cancelled";
export type InspectionRecord = {
  id: string;
  vehicleId: string;
  type: InspectionTypeCode | InspectionTypeName | null;
  company: InspectionCompany;
  status: InspectionStatus;
  isLorry: boolean;
  appointmentDate: string;
  appointmentTime?: string | null;
  reportExpiryDate: string;
  bookingReference: string;
  sourceReceiptNumber: string;
  receiptTotal: number;
  allocatedAmount: number;
  supplierInvoiceReference: string;
  receiptDate?: string | null;
  notes?: string | null;
  createdAt: string;
  createdBy: string;
  completedAt?: string | null;
  completedBy?: string | null;
  plateNumber?: string | null;
  vehicleLabel?: string | null;
  documents?: VehicleDocument[];
};
export type CreateInspectionRequest = {
  vehicleId: string;
  type: InspectionTypeCode | null;
  company: InspectionCompany;
  isLorry: boolean;
  appointmentDate: string;
  appointmentTime?: string | null;
  bookingReference: string;
  sourceReceiptNumber: string;
  supplierInvoiceReference: string;
  receiptTotal: number;
  allocatedAmount: number;
  receiptDate?: string | null;
  notes?: string | null;
};
export type UpdateInspectionRequest = Omit<CreateInspectionRequest, "vehicleId" | "sourceReceiptNumber" | "supplierInvoiceReference" | "type"> & {
  type: InspectionRecord["type"];
  status: InspectionStatus;
};
export type UpdateInspectionPaperworkRequest = Pick<CreateInspectionRequest,
  "bookingReference" | "supplierInvoiceReference" | "receiptTotal" | "allocatedAmount" | "receiptDate">;

export type Vehicle = {
  id: string;
  saleKind?: "Cash" | "Financed" | null;
  plateNumber: string;
  chassisNumber?: string;
  engineNumber?: string;
  make: string;
  model: string;
  year: number;
  stockOwner: StockOwner;
  purchaseSource?: VehiclePurchaseSource;
  stockLocation?: string;
  status: VehicleStatus;
  isPublic: boolean;
  publicDescriptionMarkdown?: string;
  purchasePrice: number;
  modifiedPurchasePrice?: number;
  sellingPrice: number;
  dealerProcessingFee?: number | null;
  dealerTrailerFee?: number | null;
  dealerParkingFee?: number | null;
  dealerLateCharge?: number | null;
  dealerDiscount?: number | null;
  dealerTrailerFeeDocumentId?: string | null;
  dealerParkingFeeDocumentId?: string | null;
  dealerLateChargeDocumentId?: string | null;
  dealerDiscountDocumentId?: string | null;
  additionalCharges: number;
  refurbishmentTotal: number;
  repairCost?: number;
  commissionTotal: number;
  bossConfirmed?: boolean;
  contraRangePrice?: number;
  ucdStatus?: string;
  customerId?: string;
  ownerId?: string;
  salesAgentUserId?: string;
  salesAgentName?: string;
  hasSpareKey?: boolean;
  intakeDate?: string;
  intakeAt?: string;
  soldAt?: string;
  outstationPickupAllowance?: number;
  outstationPickupScheduledAt?: string;
  outstationPickupBookingSlip?: string;
};

export type VehicleLookup = { deliveryEligible?: boolean | null } & Pick<Vehicle, "id" | "plateNumber" | "make" | "model" | "stockOwner" | "status" | "customerId"> &
  Partial<Pick<Vehicle, "year" | "sellingPrice" | "additionalCharges" | "salesAgentUserId" | "saleKind">>;

export type FinanceVehicleOption = Pick<Vehicle, "id" | "plateNumber" | "make" | "model" | "status" | "customerId" | "sellingPrice" | "additionalCharges">;

export type StockMovement = {
  id: string;
  vehicleId: string;
  fieldName: "Status" | "StockOwner" | "StockLocation" | string;
  previousValue: string;
  newValue: string;
  reason: string;
  actor: string;
  createdAt: string;
};

export type VehicleIntakeValues = Omit<Vehicle, "id">;

export type DashboardSummary = {
  budgetSearchAnalytics?: {
    searches: number;
    noMatches: number;
    enquiries: number;
    bands: Array<{ minimum: number; noMatches: number }>;
  };
  totalStock: number;
  purchaseCost?: number;
  pendingLoan: number;
  outstandingPayment: number;
  settlementDue: number;
  repairCost: number;
  estimatedProfit: number;
  totalProfit?: number;
  vehicleAging: number;
  agingBuckets: DashboardAgingBucket[];
  topSupplier: string;
  salesPerformance: number;
  stockStatusMix: DashboardCountSlice[];
  stockOwnerMix: DashboardCountSlice[];
  moneyRiskBreakdown: DashboardAmountSlice[];
  workflowBlockers: DashboardWorkflowBlockers;
  salesFunnel: DashboardSalesFunnel;
  topEnquiredVehicles: DashboardCountSlice[];
  repairCostByVehicle: DashboardAmountSlice[];
  topSellingModels: DashboardCountSlice[];
  leadTrend: DashboardCountSlice[];
  leadsAwaitingFirstResponse: number;
  repairWorkInProgress: DashboardCountSlice[];
  realisedProfit: number;
  monthlyProfitTrend: DashboardProfitTrendSlice[];
  profitBreakdown: DashboardAmountSlice[];
  supplierSpendTop: DashboardAmountSlice[];
  totalSales: number;
  actualProfit: number;
  outstandingCollection: number;
  settlementDueAmount: number;
  refurbishment: DashboardRefurbishmentSummary;
  aiDocumentProcessing?: DashboardAiDocumentProcessing;
};

export type DashboardAgingBucket = {
  label: "0-30" | "31-60" | "61+";
  count: number;
};

export type DashboardCountSlice = {
  label: string;
  count: number;
};

export type DashboardAmountSlice = {
  label: string;
  amount: number;
};

export type DashboardWorkflowBlockers = {
  byType: DashboardCountSlice[];
  dueBuckets: DashboardCountSlice[];
};

export type DashboardSalesFunnel = {
  stages: DashboardCountSlice[];
  conversionRate: number;
};

export type ActionRecordIdentity = {
  sourceType?: string | null;
  sourceId?: string | null;
};

export type DashboardReminder = ActionRecordIdentity & {
  type: "LoanFollowUp" | "DeliveryPreparation" | "SettlementDue" | "SettlementCollectionDue" | "PaymentBankFollowUp" | "PaymentStatusFollowUp" | "DailySpendDue" | "DebtRecoveryFollowUp" | "PaymentVoucherFollowUp";
  title: string;
  vehiclePlate: string;
  vehicleId: string;
  dueDate: string;
  amount?: number | null;
};

export type DashboardReminderDueFilter = "All" | "Overdue" | "DueToday" | "DueSoon" | "Upcoming";

export type DashboardReminderFilters = {
  type?: DashboardReminder["type"] | "All";
  due?: DashboardReminderDueFilter;
};

export type PriorityActionItem = ActionRecordIdentity & {
  vehicleId?: string | null;
  type: "LoanFollowUp" | "DeliveryPreparation" | "SettlementDue" | "SettlementCollectionDue" | "PaymentBankFollowUp" | "PaymentStatusFollowUp" | "DailySpendDue" | "DebtRecoveryFollowUp" | "PaymentVoucherFollowUp" | "DeliveryInvoiceUpdate" | "LeadFollowUp" | "RepairWorkInProgress" | "LeaveApproval";
  title: string;
  target: "Loans" | "Delivery" | "Finance" | "Leads" | "Repairs" | "HrSalary";
  dueDate: string;
  subject?: string;
  amount?: number;
};

export type DashboardProfitTrendSlice = {
  label: string;
  estimatedProfit: number;
  soldProfit: number;
  soldCount: number;
};

export type DashboardRefurbishmentSummary = {
  finalRepairSpend: number;
  vehicleCount: number;
  averageSpendPerVehicle: number;
  workInProgressCount: number;
  overdueWorkCount: number;
  highestCostVehicles: DashboardAmountSlice[];
};

export type DashboardAiDocumentCategory = {
  category: "IdentityCard" | "Voc" | "InvoicesAndReceipts" | "SupportingDocuments";
  label: string;
  scanCount: number;
  reviewedCount: number;
  comparedFieldCount: number;
  correctFieldCount: number;
  correctedFieldCount: number;
  accuracyPercent?: number | null;
  lowConfidenceCount: number;
  failedCount: number;
};

export type DashboardAiDocumentProcessing = {
  scanCount: number;
  reviewedCount: number;
  comparedFieldCount: number;
  correctFieldCount: number;
  correctedFieldCount: number;
  accuracyPercent?: number | null;
  lowConfidenceCount: number;
  failedCount: number;
  pendingReviewCount: number;
  usedThisMonth: number;
  monthlyRequestLimit: number;
  remainingThisMonth: number;
  categories: DashboardAiDocumentCategory[];
};

export type DashboardAnalyticsPeriod = {
  from?: string;
  to?: string;
};
export type DashboardReminderLoadResult = {
  reminders: DashboardReminder[];
  error?: string;
};

export type PriorityActionLoadResult = {
  actions: PriorityActionItem[];
  error?: string;
};

export type DashboardLoadResult = {
  dashboard: DashboardSummary | null;
  error?: string;
};

export type SupplierInvoice = {
  id: string;
  createdAt?: string;
  vehicleId: string;
  supplierId?: string;
  supplierName: string;
  sourceRepairReceiptId?: string | null;
  invoiceNumber: string;
  plateNumberOnInvoice?: string;
  invoiceDate?: string;
  amount: number;
  dueDate?: string;
  paidAt?: string;
};

export type SupplierSummary = {
  supplierName: string;
  invoiceCount: number;
  totalAmount: number;
};

export type SupplierInvoiceAgingView = {
  invoiceId: string;
  supplierName: string;
  invoiceNumber: string;
  vehicleId: string;
  status: SupplierInvoiceAgingStatus;
  dueDate?: string;
  paidAt?: string;
  amount: number;
};

export type PurchaseInvoice = {
  id: string;
  vehicleId: string;
  supplierId?: string;
  sourceType?: PurchaseInvoiceSourceType;
  ownerId?: string;
  invoiceNumber: string;
  invoiceDate?: string;
  purchaseDate?: string;
  paymentReference?: string;
  amount: number;
  accountingStatus?: AccountingConfirmationStatus;
  accountingConfirmedBy?: string;
  accountingConfirmedAt?: string;
  supplierInvoiceNumber?: string;
  supplierInvoiceDate?: string;
  discountVoucherReference?: string;
  autoCountInvoiceNumber?: string;
  autoCountKeyed?: boolean;
  autoCountKeyedBy?: string;
  autoCountKeyedAt?: string;
  tradeInOffsetTotal?: number;
  remainingSellerPayable?: number | null;
  /** Legacy supplier records remain revision zero. Owner-acquisition records start at one. */
  currentRevisionNumber?: number;
  /** The current snapshot is metadata only; official PDF bytes use the protected content route. */
  currentRevision?: PurchaseInvoiceRevision;
  lines?: PurchaseInvoiceLine[];
};

export type PurchaseInvoiceSourceType = "LegacySupplier" | "OwnerAcquisition";

export type PurchaseInvoiceLine = {
  id: string;
  purchaseInvoiceId: string;
  lineType: PurchaseInvoiceLineType;
  description: string;
  amount: number;
  discountAmount?: number;
  capitaliseIntoVehicleCost: boolean;
  supplierInvoiceNumber?: string;
  supplierInvoiceDate?: string;
  discountVoucherReference?: string;
};

export type PurchaseInvoiceRevisionLine = PurchaseInvoiceLine & {
  sortOrder?: number;
};

export type PurchaseInvoiceRevision = {
  id: string;
  purchaseInvoiceId: string;
  revisionNumber: number;
  invoiceNumber: string;
  sourceVehicleId: string;
  sourceOwnerId?: string;
  invoiceDate: string;
  purchaseDate: string;
  paymentReference?: string;
  sellerName: string;
  sellerPhone: string;
  sellerIcNumber?: string;
  sellerTinNumber?: string;
  sellerAddress?: string;
  sellerType?: "Private" | "Company";
  sellerRegistrationNumber?: string;
  supplierInvoiceNumber?: string;
  supplierInvoiceDate?: string;
  discountVoucherReference?: string;
  vehiclePlateNumber: string;
  vehicleDescription: string;
  amount: number;
  accountingStatus: AccountingConfirmationStatus;
  accountingConfirmedBy?: string;
  accountingConfirmedAt?: string;
  createdBy?: string;
  createdAt: string;
  reason?: string;
  lines: PurchaseInvoiceRevisionLine[];
};

export type GeneratePurchaseInvoiceInput = {
  expectedOwnerId: string;
  expectedPurchasePrice: number;
  expectedIntakeDate: string;
  expectedSupplierId?: string;
  supplierInvoiceNumber?: string;
  supplierInvoiceDate?: string;
  discountVoucherReference?: string;
  expectedDealerProcessingFee?: number;
  expectedDealerTrailerFee?: number;
  expectedDealerParkingFee?: number;
  expectedDealerLateCharge?: number;
  expectedDealerDiscount?: number;
  expectedPurchaseInvoiceTotal?: number;
};

export type RecordAutoCountKeyInput = {
  expectedRevision: number;
  autoCountInvoiceNumber: string;
};

export type PurchaseInvoiceRevisionSellerInput = {
  name: string;
  phone: string;
  icNumber?: string;
  tinNumber?: string;
  address?: string;
};

export type CreatePurchaseInvoiceRevisionInput = {
  expectedRevision: number;
  reason: string;
  invoiceDate: string;
  purchaseDate: string;
  paymentReference?: string;
  seller: PurchaseInvoiceRevisionSellerInput;
  lines: Array<Pick<PurchaseInvoiceLine, "lineType" | "description" | "amount" | "discountAmount" | "capitaliseIntoVehicleCost" | "supplierInvoiceNumber" | "supplierInvoiceDate" | "discountVoucherReference">>;
  supplierInvoiceNumber?: string;
  supplierInvoiceDate?: string;
  discountVoucherReference?: string;
};

export type Supplier = {
  id: string;
  companyName: string;
  registrationNumber?: string;
  tinNumber?: string;
  address: string;
  phone: string;
  contactPerson?: string;
  autoCountCreditorCode?: string;
  status: SupplierStatus;
  createdBy?: string;
  createdAt?: string;
  approvedBy?: string;
  approvedAt?: string;
};

export type DeliveryAccountingCharge = {
  id: string;
  deliveryScheduleId: string;
  vehicleId: string;
  chargeType: DeliveryAccountingChargeType;
  supplierId?: string;
  providerName: string;
  referenceNumber?: string;
  invoiceDate: string;
  amount: number;
  paidOnBehalf: boolean;
  documentId?: string;
  accountingStatus: AccountingConfirmationStatus;
  updatedBy?: string;
  updatedAt?: string;
  accountingConfirmedBy?: string;
  accountingConfirmedAt?: string;
};

export type Customer = {
  id: string;
  name: string;
  phone: string;
  icNumber?: string;
  tinNumber?: string;
  email?: string;
  address?: string;
  notes?: string;
};

export type Owner = {
  id: string;
  name: string;
  phone: string;
  icNumber?: string;
  tinNumber?: string;
  address?: string;
};

export type RepairJob = {
  id: string;
  createdAt?: string;
  vehicleId: string;
  repairPart: string;
  whatToDo: string;
  cost: number;
  checklistDone: boolean;
  assignedTo?: string;
  startedOn?: string;
  expectedCompletionDate?: string;
  approvalStatus?: RepairApprovalStatus;
  approvalNotes?: string;
  approvedBy?: string;
  approvedAt?: string;
};

export type LoanApplication = {
  id: string;
  isSpecialCase?: boolean;
  finalLouDocumentId?: string;
  requiresExactLouFinalization?: boolean;
  createdBy?: string;
  createdAt?: string;
  approvedBanks?: { id: string; bankName: string; isSelected: boolean }[];
  vehicleId: string;
  customerId: string;
  status: LoanStatus;
  louApproved: boolean;
  louDone: boolean;
  submittedAt?: string;
  takenByUserId?: string;
  takenByName?: string;
  takenAt?: string;
  loanAmount?: number;
  loanBank?: string;
  interestRate?: number;
  loanTenureMonths?: number;
  loanTerms?: string;
  finalSellingPrice?: number;
  depositAmount?: number;
  contraAmount?: number;
  tradeInPlateNumber?: string;
  ncdAmount?: number;
  ncdPercentage?: number;
  ncdVehiclePlate?: string;
  ncdInsurer?: string;
  windscreenCovered?: boolean;
  windscreenCover?: number;
  warrantyInsurance?: number;
  warrantyInsuranceSelected?: boolean;
  agreementSignedAt?: string;
  decisionBy?: string;
  decisionAt?: string;
  rejectionReason?: string;
};

export type LoanBankOption = {
  id: string;
  loanApplicationId: string;
  bankName: string;
  loanAmount?: number;
  interestRate?: number;
  tenureMonths?: number;
  terms?: string;
  isSelected: boolean;
  status: "Pending" | "Submitted" | "Approved" | "Rejected";
  submittedAt?: string;
  rejectionReason?: string;
  louDocumentId?: string;
  editedLouDocumentId?: string;
  createdAt: string;
  updatedAt: string;
};

export type LoanBankLouFile = {
  documentId: string;
  bankOptionId: string;
  fileName: string;
  mimeType: string;
  uploadedAt: string;
  reviewedAt?: string | null;
  bankName?: string | null;
  loanAmount?: number | null;
  interestRate?: number | null;
  tenureMonths?: number | null;
  terms?: string | null;
  isFinal: boolean;
  isLegacy: boolean;
};

export type LoanLouTerms = {
  bankName: string;
  loanAmount: number;
  interestRate: number;
  tenureMonths: number;
  terms?: string;
};

export type DeliverySchedule = {
  id: string;
  vehicleId: string;
  customerId?: string;
  picUserId?: string;
  pic: string;
  status: DeliveryStatus;
  deliveryType?: DeliveryType;
  scheduledDate: string;
  scheduledTime?: string;
  deliveryAddress?: string;
  transportMethod?: string;
  rescheduleReason?: string;
  cancellationReason?: string;
  polishDone: boolean;
  tintedDone: boolean;
  washDone: boolean;
  documentsPrepared: boolean;
  inspectionDone: boolean;
  inspectionBookingReference?: string;
  inspectionReportReference?: string;
  notificationSent: boolean;
  twoDayNoticeSent: boolean;
  insuranceHandled: boolean;
  insuranceCompany?: string;
  insurancePrice?: number;
  insuranceSumInsured?: number;
  insurancePolicyReference?: string;
  insuranceExpiryDate?: string;
  roadTaxHandled: boolean;
  roadTaxPaidViaEAuto?: boolean;
  roadTaxReceiptReference?: string;
  roadTaxExpiryDate?: string;
  windscreenInsuranceHandled: boolean;
  windscreenPolicyReference?: string;
  windscreenInsuranceExpiryDate?: string;
  handoverPhotoCaptured?: boolean;
  signedHandoverReceived?: boolean;
  customerAcknowledged?: boolean;
  finalChecklistConfirmed?: boolean;
};

export type DeliveryWorkboardStage = "PlanDelivery" | "PrepareCar" | "ClearDocuments" | "Handover" | "Completed" | "Cancelled";

export type DeliveryWorkboardItem = {
  id: string;
  vehicleId: string;
  plateNumber: string;
  vehicleLabel: string;
  finalSellingPrice?: number | null;
  loanAmount?: number | null;
  depositAmount?: number | null;
  contraAmount?: number | null;
  tradeInPlateNumber?: string | null;
  customerId?: string;
  customerName: string;
  picUserId?: string;
  picName: string;
  deliveryType?: DeliveryType;
  scheduledDate: string;
  scheduledTime?: string;
  releasedAt?: string;
  deliveryAddress?: string;
  transportMethod?: string;
  rescheduleReason?: string;
  cancellationReason?: string;
  status: DeliveryStatus;
  stage: DeliveryWorkboardStage;
  stageLabel: string;
  nextAction: string;
  blocker?: string | null;
  financeCleared: boolean;
  canRelease: boolean;
  terminal: boolean;
  invoiceUpdateRequested?: boolean;
  invoiceUpdateRequestReason?: string | null;
  polishDone: boolean;
  tintedDone: boolean;
  washDone: boolean;
  documentsPrepared: boolean;
  inspectionDone: boolean;
  inspectionBookingReference?: string;
  inspectionReportReference?: string;
  notificationSent: boolean;
  twoDayNoticeSent: boolean;
  insuranceHandled: boolean;
  insuranceCompany?: string;
  insurancePrice?: number;
  insuranceSumInsured?: number;
  insurancePolicyReference?: string;
  insuranceExpiryDate?: string;
  roadTaxHandled: boolean;
  roadTaxPaidViaEAuto?: boolean;
  roadTaxReceiptReference?: string;
  roadTaxExpiryDate?: string;
  windscreenInsuranceHandled: boolean;
  windscreenPolicyReference?: string;
  windscreenInsuranceExpiryDate?: string;
  handoverPhotoCaptured?: boolean;
  signedHandoverReceived?: boolean;
  customerAcknowledged?: boolean;
  finalChecklistConfirmed?: boolean;
  missingCategories: DocumentCategory[];
  evidence: DeliveryEvidenceItem[];
};

export type DeliveryInvoiceUpdateRequestItem = {
  id: string;
  vehicleId: string;
  plateNumber: string;
  vehicleLabel: string;
  customerName: string;
  requestReason: string;
  requestedAt: string;
};

export type DeliveryPicOption = {
  id: string;
  displayName: string;
};

export type DeliveryActivity = {
  id: string;
  deliveryScheduleId: string;
  action: string;
  actorUserId?: string | null;
  actorName: string;
  summary: string;
  createdAt: string;
};

export type SalesWorkboardItem = {
  vehicleId: string;
  plateNumber: string;
  vehicleLabel: string;
  salesAgentUserId?: string | null;
  salesAgentName?: string | null;
  process: string;
  responsibleDepartment: string;
  nextAction: string;
  soldAt?: string | null;
  actualSellingPrice?: number | null;
  dealDate?: string | null;
};

export type SalesWorkboard = {
  soldThisMonth: number;
  inProgressCount: number;
  availableAgents: DeliveryPicOption[];
  items: SalesWorkboardItem[];
};

export type PaymentRecord = {
  id: string;
  vehicleId: string;
  saleKind?: "Cash" | "Financed" | null;
  nettPrice: number;
  status: PaymentStatus;
  receiptNumber?: string;
  invoiceNumber?: string;
  bossChecked: boolean;
  documentsPrepared: boolean;
  checklistValidated: boolean;
  salesPrice?: number;
  interestAdditionalCharges?: number;
  ncdAmount?: number;
  windscreenCharges?: number;
  outstationDeliveryDate?: string;
  bankName?: string;
  bankFollowUpDate?: string;
  salesAgentUserId?: string;
  salesAgentName?: string;
  loanBankReference?: string;
  insurancePaidOnBehalfAmount?: number;
  roadTaxPaidOnBehalfAmount?: number;
  advancePaidOnBehalfAmount?: number;
  createdAt: string;
  customerId?: string;
  calculatedNettPrice?: number;
  nettPriceVariance?: number;
  nettPriceOverrideReason?: string;
  nettPriceOverrideRequestedBy?: string;
  nettPriceOverrideRequestedAt?: string;
  nettPriceOverrideApprovedBy?: string;
  nettPriceOverrideApprovedAt?: string;
  formulaVersion?: string;
  financeWorkflowVersion?: number;
  invoice?: FinanceInvoice;
  collections?: CollectionTransaction[];
  collectedAmount?: number;
  balanceAmount?: number;
  availableToAllocate?: number;
  unlinkedDepositAmount?: number;
  receivableStatus?: ReceivableStatus;
};

export type FinanceInvoice = {
  id: string;
  paymentRecordId: string;
  vehicleId: string;
  customerId: string;
  customerName?: string;
  customerPhone?: string;
  customerAddress?: string;
  vehiclePlateNumber?: string;
  vehicleDescription?: string;
  invoiceNumber: string;
  invoiceDate: string;
  amount: number;
  salesPrice: number;
  interestAdditionalCharges: number;
  ncdAmount: number;
  windscreenCharges: number;
  contentMimeType: string;
  createdBy: string;
  createdAt: string;
};

export type SettlementReminder = {
  id: string;
  vehicleId: string;
  ownerId?: string;
  amount: number;
  deadline: string;
  isPaid: boolean;
  direction?: "LegacyPaySeller" | "PaySeller" | "CollectFromSeller" | "InternalOffset" | "PayBank";
  purchasePriceSnapshot?: number;
  bankDebtAmount?: number;
  bankName?: string;
  bankAccountNumber?: string;
  replacesSettlementId?: string;
  supersededById?: string;
  paymentDocumentId?: string;
  paidOn?: string;
};

export type BankSettlementInput = { vehicleId: string; bankDebtAmount: number; deadline: string; bankName: string; bankAccountNumber: string; replacesSettlementId?: string; confirmUnrecordedBankDebt?: boolean };
export function createBankSettlement(input: BankSettlementInput) {
  return request<SettlementReminder>("/api/bank-settlements", { method: "POST", body: JSON.stringify(input) });
}
export function updateBankSettlement(id: string, input: Omit<BankSettlementInput, "vehicleId" | "replacesSettlementId"> & { expectedBankDebtAmount: number; expectedDeadline: string; expectedBankName: string; expectedBankAccountNumber: string }) {
  return request<SettlementReminder>(`/api/bank-settlements/${id}`, { method: "PUT", body: JSON.stringify(input) });
}
export async function uploadBankSettlementEvidence(vehicleId: string, settlementId: string, file: File) {
  const body = new FormData(); body.append("file", file);
  const response = await fetch(`${apiBaseUrl}/api/vehicles/${vehicleId}/documents?category=BankSettlementPayment&bankSettlementId=${settlementId}`, { method: "POST", credentials: "include", body });
  if (!response.ok) throw new Error(await responseErrorMessage(response, "Bank payment evidence upload failed"));
  return parseOptionalJson<VehicleDocument>(response);
}
export function completeBankSettlement(id: string, input: { paymentDocumentId: string; paidOn: string; expectedBankDebtAmount: number; expectedDeadline: string; expectedBankName: string; expectedBankAccountNumber: string }) {
  return request<SettlementReminder>(`/api/bank-settlements/${id}/complete`, { method: "POST", body: JSON.stringify(input) });
}

export type VehicleIntakeSettlementInput = {
  hasDebt?: boolean;
  bankName?: string;
  bankAccountNumber?: string;
  bankDebtAmount: number;
  expectedPurchasePrice?: number;
  deadline?: string;
};

export type SettlementCreateInput = VehicleIntakeSettlementInput & { vehicleId: string };

export type SettlementExpectedState = {
  expectedAmount: number;
  expectedDirection: NonNullable<SettlementReminder["direction"]>;
  expectedBankDebtAmount: number | null;
  expectedDeadline: string;
  expectedIsPaid: boolean;
};

export type SettlementUpdateInput = SettlementExpectedState & { id: string; bankDebtAmount?: number; deadline?: string };
export type SettlementStatusInput = SettlementExpectedState & { id: string; isPaid: boolean };

export type VehicleIntakeCreateInput = {
  vehicle: Vehicle;
  settlement?: VehicleIntakeSettlementInput;
  newOwner?: Owner;
};

export type VehicleIntakeCreateResponse = {
  vehicle: Vehicle;
  settlement?: SettlementReminder;
  createdOwner?: Owner;
};

export type DailySpend = {
  id: string;
  description: string;
  amount: number;
  dueDate: string;
  isPaid: boolean;
};

export type BrokerCommission = {
  id: string;
  vehicleId: string;
  brokerName: string;
  amount: number;
  dueDate?: string | null;
  isPaid: boolean;
  cp58Required: boolean;
  cp58Prepared: boolean;
  approvalStatus?: CommissionClaimStatus | null;
  brokerUserId?: string | null;
  deliveryDate?: string | null;
  dealDate?: string | null;
  bossSellingPrice?: number | null;
  actualDealPrice?: number | null;
  approvedBy?: string | null;
  approvedAt?: string | null;
  paidBy?: string | null;
  paidAt?: string | null;
  commissionEstimate?: CommissionEstimate | null;
};

export type CommissionClaimStatus = "Submitted" | "Approved" | "Paid";
export type BrokerGrade = "Senior" | "Junior" | "SuperJunior";

export type CommissionEstimate = {
  grade?: BrokerGrade | null;
  markupAmount?: number | null;
  baseCommission?: number | null;
  markupCommission?: number | null;
  total?: number | null;
};

export type SalesCommissionClaim = {
  id: string;
  vehicleId: string;
  brokerUserId?: string | null;
  brokerName?: string | null;
  plateNumber?: string | null;
  vehicleLabel?: string | null;
  deliveryDate: string;
  dealDate?: string | null;
  bossSellingPrice?: number | null;
  actualDealPrice?: number | null;
  amount: number;
  status: CommissionClaimStatus;
  approvedBy?: string | null;
  approvedAt?: string | null;
  paidBy?: string | null;
  paidAt?: string | null;
  commissionEstimate?: CommissionEstimate | null;
};

export type SalesCommissionClaimVehicle = {
  vehicleId: string;
  plateNumber: string;
  vehicleLabel: string;
  bossSellingPrice?: number | null;
  actualDealPrice?: number | null;
  deliveryDate?: string | null;
  commissionEstimate?: CommissionEstimate | null;
};

export type SalesCommissionClaimCreateInput = {
  vehicleId: string;
  deliveryDate: string;
  amount: number;
};

export type CommissionMonthlySummary = {
  month: string;
  soldCount: number;
  basicSalary: number;
  targetBonus: number;
  restDayReviewStatus?: "PendingReview" | "HrReviewed" | "Confirmed";
  restDayDataQuality?: "Incomplete" | "ReadyForReview";
  confirmedRestDays?: number | null;
  restDayDeduction?: number | null;
  netBasicSalary?: number | null;
  restDayReviewMessage?: string | null;
};

export type BrokerRestDayDetail = {
  date: string;
  classification: string;
  hasAttendance: boolean;
  excluded: boolean;
  explanation: string;
};

export type BrokerMonthlyRestDayReview = {
  id: string;
  brokerUserId: string;
  brokerName: string;
  month: string;
  status: "PendingReview" | "HrReviewed" | "Confirmed";
  dataQuality: "Incomplete" | "ReadyForReview";
  version: number;
  expectedWorkDates: string[];
  candidateRestDays?: number | null;
  proposedDeduction?: number | null;
  confirmedRestDays?: number | null;
  basicSalary: number;
  targetBonus: number;
  restDayDeduction?: number | null;
  netBasicSalary?: number | null;
  reviewNotes?: string | null;
  reviewedByUserId?: string | null;
  reviewedAt?: string | null;
  confirmedByUserId?: string | null;
  confirmedAt?: string | null;
  dayDetails: BrokerRestDayDetail[];
  reviewMessage: string;
};

export type DebtRecoveryCase = {
  id: string;
  vehicleId: string;
  customerId: string;
  paymentRecordId?: string | null;
  balanceAmount: number;
  status: DebtRecoveryStatus;
  followUpDate: string;
  notes?: string;
};

export type PaymentVoucher = {
  id: string;
  vehicleId: string;
  paysVehicleSeller?: boolean | null;
  sellerClassificationReason?: string | null;
  sellerClassifiedAt?: string | null;
  sellerClassifiedBy?: string | null;
  payeeName: string;
  amount: number;
  purpose: string;
  status: PaymentVoucherStatus;
  issuedDate: string;
  paymentMethod?: DisbursementMethod;
  sourceAccountCode?: string;
  chequeNumber?: string;
  paymentReference?: string;
  bankChargeAmount?: number;
  bankChargeAccountCode?: string;
  accountingAccountCode?: string;
  createdBy?: string;
  createdAt?: string;
  approvedBy?: string;
  approvedAt?: string;
  paidBy?: string;
  paidAt?: string;
  paymentEvidenceReference?: string;
  notes?: string;
};

export type SettlementDraft = {
  vehicleId: string;
  ownerId?: string;
  purchasePrice: number;
};

export type RepairReceiptItemInput = {
  description: string;
  /** Legacy field kept so existing confirmed receipts remain readable. */
  repairPart?: string;
  quantity?: string;
  unit?: string;
  unitPrice?: number;
  amount: number;
  sortOrder: number;
};

export type ConfirmRepairReceiptRequest = {
  documentId: string;
  supplierName?: string;
  invoiceNumber?: string;
  totalAmount?: number;
  items: RepairReceiptItemInput[];
};

export type CreateRepairWithReceiptRequest = {
  repair: RepairJob;
  invoice: SupplierInvoice;
  receipt: ConfirmRepairReceiptRequest;
};

export type RepairReceiptItem = RepairReceiptItemInput & {
  id: string;
  repairReceiptId: string;
};

export type RepairReceipt = {
  id: string;
  repairJobId: string;
  documentId: string;
  supplierName?: string;
  sourceRepairReceiptId?: string | null;
  invoiceNumber?: string;
  totalAmount?: number;
  createdAt: string;
};

export type CollectionTransaction = {
  id: string;
  paymentRecordId: string;
  amount: number;
  method: CollectionMethod;
  status: CollectionStatus;
  financingStatus: FinancingStatus;
  reference?: string;
  receivedDate: string;
  notes?: string;
  createdBy?: string;
  createdAt: string;
  reconciledBy?: string;
  reconciledAt?: string;
  reversedBy?: string;
  reversedAt?: string;
  reversalReason?: string;
  officialReceiptId?: string;
  officialReceiptNumber?: string;
  officialReceiptVoided?: boolean;
  tradeInVehicleId?: string;
  salesAccountingBook?: InspectionCompany;
  purchaseAccountingBook?: InspectionCompany;
  tradeInPlateNumber?: string;
  tradeInAllocation?: {
    tradeInVehicleId: string;
    tradeInPlateNumber: string;
    purchaseInvoiceId: string;
    purchaseInvoiceNumber: string;
    salesAccountingBook: InspectionCompany;
    purchaseAccountingBook: InspectionCompany;
    amount: number;
  };
};

export type TradeInCreditOption = {
  tradeInVehicleId: string;
  plateNumber: string;
  purchaseInvoiceId: string;
  purchaseInvoiceNumber: string;
  sellerPayableAmount: number;
  availableAmount: number;
  salesAccountingBook?: InspectionCompany | null;
  purchaseAccountingBook?: InspectionCompany | null;
};

export type FinanceSaleInput = {
  vehicleId: string;
  salesAgentUserId?: string;
  loanBankReference?: string;
  salesPrice: number;
  interestAdditionalCharges: number;
  ncdAmount: number;
  windscreenCharges: number;
  insurancePaidOnBehalfAmount?: number;
  roadTaxPaidOnBehalfAmount?: number;
  advancePaidOnBehalfAmount?: number;
  nettPrice?: number;
  nettPriceOverrideReason?: string;
};

export type CollectionCreateInput = {
  idempotencyKey: string;
  amount: number;
  method: CollectionMethod;
  tradeInVehicleId?: string;
  salesAccountingBook?: InspectionCompany;
  purchaseAccountingBook?: InspectionCompany;
  financingStatus: FinancingStatus;
  reference?: string;
  receivedDate: string;
  notes?: string;
};

export type RepairReceiptWithItems = {
  receipt: RepairReceipt;
  items: RepairReceiptItem[];
};

export type RepairReceiptListItem = {
  id: string;
  sourceReceiptId?: string | null;
  supplierName?: string | null;
  invoiceNumber?: string | null;
  invoiceDate?: string | null;
  totalAmount?: number | null;
  createdAt: string;
  document?: { id: string; vehicleId: string; fileName: string; mimeType: string } | null;
  allocations: { receiptId: string; repairId: string; vehicleId: string; plateNumber?: string | null; invoiceNumber?: string | null; amount?: number | null; items: RepairReceiptItem[] }[];
  ocrJobs: OcrJob[];
  warnings: string[];
};

export type CreateRepairWithReceiptResponse = {
  repair: RepairJob;
  invoice: SupplierInvoice;
  receipt: RepairReceipt;
  items: RepairReceiptItem[];
};

export type RepairReceiptBatchInput = {
  supplierId: string;
  receipts: {
    invoiceNumber: string;
    invoiceDate: string;
    dueDate?: string;
    ocrPreviewToken?: string;
    totalAmount: number;
    allocations: {
      vehicleId: string;
      plateNumberOnInvoice?: string;
      amount: number;
      whatToDo?: string;
      items?: RepairReceiptItemInput[];
    }[];
  }[];
};

export type RepairReceiptBatchResponse = {
  receipts: { allocations: CreateRepairWithReceiptResponse[] }[];
};

export type VehicleCatalogModel = {
  id: string;
  make: string;
  model: string;
  isActive: boolean;
};

export type VehicleCatalogModelInput = Omit<VehicleCatalogModel, "id">;

export type CustomerProfileOption = Pick<Customer, "id" | "name" | "phone">;

export type CustomerProfileContact = {
  id: string;
  name: string;
  phone?: string;
  icNumber?: string;
  tinNumber?: string;
  email?: string;
  address?: string;
  notes?: string;
};

export type CustomerProfileVehicle = Pick<Vehicle, "id" | "plateNumber" | "make" | "model" | "year" | "status"> & {
  relationship: "CurrentBuyer" | "DeliveryHistory" | "LegacyLoanInference";
};

export type CustomerProfileLoan = Pick<LoanApplication, "id" | "vehicleId" | "status" | "louApproved" | "louDone" | "submittedAt">;

export type CustomerProfileDelivery = Pick<DeliverySchedule,
  "id" | "vehicleId" | "status" | "scheduledDate" | "pic" |
  "insuranceHandled" | "insurancePolicyReference" | "insuranceExpiryDate" |
  "roadTaxHandled" | "roadTaxReceiptReference" | "roadTaxExpiryDate" |
  "windscreenInsuranceHandled" | "windscreenPolicyReference" | "windscreenInsuranceExpiryDate"> & {
  relationship: "ConfirmedCustomer" | "LegacyVehicleInference";
};

export type CustomerProfilePayment = Pick<PaymentRecord, "id" | "vehicleId" | "nettPrice" | "status" | "receiptNumber" | "invoiceNumber" | "createdAt"> & {
  collectedAmount: number;
  balanceAmount: number;
  receivableStatus: ReceivableStatus;
  relationship: "InvoiceOwner" | "ConfirmedCustomer" | "VehicleHistoryInference";
};

export type CustomerProfileInvoice = Pick<FinanceInvoice, "id" | "paymentRecordId" | "vehicleId" | "invoiceNumber" | "invoiceDate" | "amount">;

export type CustomerProfileReceipt = {
  cashHandoverId?: string | null;
  collectionTransactionId?: string | null;
  isVoided: boolean;
  collectionStatus?: CollectionStatus | null;
  id: string;
  paymentRecordId: string;
  receiptNumber: string;
  amount: number;
  createdAt: string;
};

export type CustomerProfileDocument = {
  id: string;
  vehicleId: string;
  category: DocumentCategory;
  fileName: string;
  mimeType: string;
  checksum: string;
  uploadedBy: string;
  uploadedAt: string;
};

export type CustomerProfileEnquiry = Pick<Lead, "id" | "vehicleId" | "status" | "message" | "sourcePage" | "createdAt">;

export type CustomerProfileMissingDocument = {
  vehicleId?: string;
  category: DocumentCategory;
  message: string;
  sourceModule: "Vehicles" | "Loans" | "Delivery";
  sourceRecordId: string;
  isActiveBlocker: boolean;
};

export type CustomerProfilePermissions = {
  canViewIdentity: boolean;
  canViewLoans: boolean;
  canViewDelivery: boolean;
  canViewFinance: boolean;
  canViewDocuments: boolean;
  canViewEnquiries: boolean;
};

export type CustomerProfile = {
  contact: CustomerProfileContact;
  vehicles: CustomerProfileVehicle[];
  loans: CustomerProfileLoan[];
  deliveries: CustomerProfileDelivery[];
  payments: CustomerProfilePayment[];
  invoices: CustomerProfileInvoice[];
  officialReceipts: CustomerProfileReceipt[];
  documents: CustomerProfileDocument[];
  enquiries: CustomerProfileEnquiry[];
  missingDocuments: CustomerProfileMissingDocument[];
  permissions: CustomerProfilePermissions;
};

export type CashHandover = {
  id: string;
  paymentRecordId?: string | null;
  bookingDepositId?: string;
  officialReceiptVoided?: boolean;
  collectionTransactionId?: string;
  vehicleId: string;
  customerId: string;
  amount: number;
  status: CashHandoverStatus;
  version: number;
  plateNumber: string;
  customerName: string;
  paymentInvoiceNumber?: string;
  paymentNettPrice?: number;
  paymentStatus?: PaymentStatus;
  collectionStatus?: CollectionStatus;
  transactionMatches: boolean;
  canRejectTransaction: boolean;
  rejectBlockReason?: string;
  collectedByUserId: string;
  collectedByName: string;
  collectedAt: string;
  handoverRequestedAt?: string;
  handedOverByUserId?: string;
  handedOverByName?: string;
  handedOverToUserId?: string;
  handedOverToName?: string;
  handedOverAt?: string;
  acceptedByUserId?: string;
  acceptedByName?: string;
  acceptedAt?: string;
  rejectedByUserId?: string;
  rejectedByName?: string;
  rejectedAt?: string;
  rejectionReason?: string;
  notes?: string;
  officialReceiptId?: string;
  officialReceiptNumber?: string;
};

export type CashHandoverPaymentLookup = {
  paymentRecordId: string;
  vehicleId: string;
  customerId: string;
  customerName: string;
  plateNumber: string;
  invoiceNumber?: string;
  nettPrice: number;
  availableAmount: number;
  financeWorkflowVersion: number;
};

export type HrAttendanceRecord = {
  scheduledEndAt?: string;
  earlyCheckOutReason?: string;
  lateCheckInReason?: string;
  id: string;
  staffUserId: string;
  attendanceDate: string;
  checkInAt?: string;
  checkOutAt?: string;
  status: HrAttendanceStatus;
  verificationMethod: HrAttendanceVerificationMethod;
  officeNetworkLabel?: string;
  notes?: string;
};

export type HrAttendanceQrChallenge = {
  id: string;
  token: string;
  expiresAt: string;
};

export type HrAttendanceQrRedemptionRequest = {
  confirmEarly?: boolean;
  reason?: string;
  token: string;
  action: HrAttendanceAction;
};

export type HrBusinessTrip = {
  id: string;
  staffUserId: string;
  status: HrBusinessTripStatus;
  startDate: string;
  endDate: string;
  location: string;
  purpose: string;
  isUrgentException: boolean;
  requestedAt: string;
  approvedBy?: string;
  approvedAt?: string;
  decisionNotes?: string;
};

export type HrOutstationAttendanceRequest = { businessTripId: string };

export type HrAttendanceDashboardSummary = {
  today: string;
  checkedInToday: number;
  checkedOutToday: number;
  openSessionsToday: number;
  officeQrSessionsToday: number;
  manualSessionsToday: number;
  outstationSessionsToday: number;
  pendingBusinessTripRequests: number;
  activeOutstationToday: number;
  upcomingApprovedTrips: number;
  fullDayLeaveToday: number;
  outstationToday: number;
  scheduledReviewToday: number;
  days: HrAttendanceDashboardDay[];
};

export type HrAttendanceDashboardPerson = {
  staffUserId: string;
  staffDisplayName: string;
  checkedIn: boolean;
  checkedOut: boolean;
  fullDayLeave: boolean;
  outstation: boolean;
  needsCheckInReview: boolean;
  firstCheckInAt?: string;
  lastCheckOutAt?: string;
  scheduledStartAt?: string;
  scheduledEndAt?: string;
  verificationMethod?: HrAttendanceVerificationMethod;
};

export type HrAttendanceDashboardDay = {
  date: string;
  checkedIn: number;
  fullDayLeave: number;
  outstation: number;
  scheduledReview: number;
  people: HrAttendanceDashboardPerson[];
};

export type HrAvailabilityCalendarItem = {
  requestId: string;
  staffUserId: string;
  staffDisplayName: string;
  startDate: string;
  endDate: string;
  kind: "Leave" | "Outstation";
  status: "Approved" | "Rejected";
  startSession?: "AM" | "PM" | null;
  endSession?: "AM" | "PM" | null;
};

export type HrAttendanceReminderType = "PendingApproval" | "UpcomingOutstation" | "MissingCheckOut" | "ManualCorrectionPending" | "ManualCorrectionDecision";
export type HrAttendanceReminderPolicy = { id: string; type: HrAttendanceReminderType; isEnabled: boolean; leadHours: number; updatedBy: string; updatedAt: string };
export type HrAttendanceReminderItem = { type: HrAttendanceReminderType; staffUserId: string; message: string; dueDate: string };

export type HrAttendanceNetwork = {
  id: string;
  label: string;
  cidr: string;
  isActive: boolean;
  createdAt: string;
};

export type HrCalendarAvailability = {
  staffUserId: string;
  staffName: string;
  date: string;
  status: "Unavailable";
};

export type HrOfficeAdminMember = {
  staffUserId: string;
  staffDisplayName: string;
  isActive: boolean;
};

export type HrOfficeAdminDuty = Pick<HrOfficeAdminMember, "staffUserId" | "staffDisplayName"> & {
  id: string;
  sundayDate: string;
  restDate: string | null;
  eligibleRestDates: string[];
  canReassign: boolean;
  isHoliday: boolean;
  assignmentConflicts: boolean;
  restDateConflicts: boolean;
};

export type HrOfficeAdminCalendar = {
  nextPersonalDuty: HrOfficeAdminDuty | null;
  today: string;
  roster: HrOfficeAdminMember[];
  rosterCandidates: HrOfficeAdminMember[];
  memberships: (HrOfficeAdminMember & { activeFrom: string; activeThrough: string | null })[];
  duties: HrOfficeAdminDuty[];
  holidayDates: string[];
};

export type HrOfficeAdminGeneration = {
  created: number;
  skippedHolidayDates: string[];
  uncoveredDates: string[];
};

export type HrLeaveRequest = {
  id: string;
  staffUserId: string;
  type: HrLeaveType;
  status: HrLeaveStatus;
  startDate: string;
  endDate: string;
  startSession?: "AM" | "PM";
  endSession?: "AM" | "PM";
  days: number;
  reason?: string;
  medicalCertificateDocumentId?: string;
  approvedBy?: string;
  approvedAt?: string;
  decisionNotes?: string;
  createdAt: string;
};

export type HrLeaveCalculationPreview = {
  staffUserId: string;
  days: number;
  scheduledDates: string[];
  holidayDates: string[];
};

export type HrPublicHoliday = {
  id: string;
  stateCode: "JHR";
  year: number;
  date: string;
  name: string;
  isSubstitute: boolean;
  sourceTitle: string;
  sourceUrl: string;
  notes?: string;
  createdBy: string;
  createdAt: string;
  updatedBy: string;
  updatedAt: string;
};

export type HrPublicHolidayImportStatus = {
  id: string;
  stateCode: "JHR";
  year: number;
  status: "NeverRun" | "Running" | "Succeeded" | "Failed" | string;
  lastAttemptAt?: string;
  lastSuccessAt?: string;
  nextAttemptAt?: string;
  consecutiveFailures: number;
  importedCount: number;
  skippedManualCount: number;
  sourceTitle: string;
  sourceUrl: string;
  lastError?: string;
  updatedBy: string;
  updatedAt: string;
};

export type HrLeaveBalance = {
  id: string;
  staffUserId: string;
  annualLeaveDays: number;
  medicalLeaveDays: number;
  notes?: string;
};

export type HrLeavePolicy = {
  id: string;
  role: StaffRole;
  annualLeaveDays: number;
  medicalLeaveDays: number;
  notes?: string;
};

export type HrLeaveAdjustmentType = "AnnualLeave" | "MedicalLeave";
export type HrLeaveAdjustmentDirection = "Increase" | "Decrease";

export type HrLeaveAdjustment = {
  id: string;
  staffUserId: string;
  type: HrLeaveAdjustmentType;
  direction: HrLeaveAdjustmentDirection;
  days: number;
  annualLeaveBefore: number;
  medicalLeaveBefore: number;
  annualLeaveAfter: number;
  medicalLeaveAfter: number;
  reason: string;
  adjustedBy: string;
  createdAt: string;
};

export type HrLeaveAdjustmentRequest = {
  staffUserId: string;
  type: HrLeaveAdjustmentType;
  direction: HrLeaveAdjustmentDirection;
  days: number;
  reason: string;
};

export type HrLeaveAdjustmentResult = {
  balance: HrLeaveBalance;
  adjustment: HrLeaveAdjustment;
};

export type HrPayrollProfile = {
  standardMalaysianContributions?: boolean;
  monthlyPayrollMethod?: HrMonthlyPayrollMethod;
  id: string;
  staffUserId: string;
  employmentType: HrEmploymentType;
  monthlyBaseSalary: number;
  hourlyRate: number;
  overtimeHours: number;
  overtimeRate: number;
  allowances: number;
  manualDeductions: number;
  notes?: string;
};

export type HrPayPeriod = {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  workingDays: number;
  createdAt: string;
};

export type HrPayslip = {
  bonus?: number;
  adminLoanCommission?: number;
  adminLoanClaimCount?: number;
  monthlyPayrollMethod?: HrMonthlyPayrollMethod;
  reviewedCreditedDays?: number | null;
  workerExtraDayPay?: number;
  workerDayDeduction?: number;
  dayReviewNotes?: string | null;
  staffName?: string;
  employeeEpf?: number | null;
  employerEpf?: number | null;
  employeeSocso?: number | null;
  employerSocso?: number | null;
  employeeEis?: number | null;
  employerEis?: number | null;
  pcb?: number | null;
  statutoryReference?: string;
  preparedBy?: string;
  submittedBy?: string;
  submittedAt?: string;
  financeApprovedBy?: string;
  bossApprovedBy?: string;
  reviewNotes?: string;
  version?: number;
  id: string;
  staffUserId: string;
  payPeriodId: string;
  status: HrPayslipStatus;
  employmentType: HrEmploymentType;
  baseSalary: number;
  hourlyRate: number;
  workedHours: number;
  attendancePay: number;
  workingDays: number;
  dailySalary: number;
  unpaidLeaveDays: number;
  unpaidLeaveDeduction: number;
  overtimePay: number;
  allowances: number;
  manualDeductions: number;
  grossPay: number;
  netPay: number;
  generatedAt: string;
};

export type HrPayrollCandidate = {
  staffUserId: string;
  staffName?: string;
  existingPayslip: HrPayslip | null;
  draft: HrPayslip | null;
  action: "Prepare" | "Recalculate" | null;
  blockingReason: string | null;
  previewToken: string | null;
};

export type Lead = {
  vehicleBudget?: number | null;
  budgetSearchDate?: string | null;
  id: string;
  vehicleId: string;
  customerId?: string;
  customerName: string;
  phone: string;
  message?: string;
  sourcePage?: string;
  sourceReferrer?: string;
  sourceCampaign?: string;
  status: LeadStatus;
  closureOutcome?: LeadClosureOutcome;
  dealDate?: string | null;
  createdAt: string;
  takenByUserId?: string;
  takenByName?: string;
  takenAt?: string;
};

export type AuditLog = {
  id: string;
  actor: string;
  action: string;
  entityName: string;
  entityId: string;
  createdAt: string;
};

export type AuditLogFilters = {
  keyword?: string;
  actor?: string;
  action?: string;
  entityName?: string;
};

export type AuditLogRequestOptions = {
  strict?: boolean;
};

export type VehicleDocument = {
  id: string;
  fileName: string;
  mimeType: string;
  category: DocumentCategory;
  ownershipType: DocumentOwnershipType;
  loanApplicationId?: string;
  customerId?: string;
  ownerId?: string;
  repairJobId?: string;
  bankSettlementId?: string;
  paymentRecordId?: string;
  collectionTransactionId?: string;
  deliveryScheduleId?: string;
  inspectionId?: string;
  uploadedBy: string;
  checksum: string;
  uploadedAt: string;
};

export type DeliveryEvidenceItem = {
  category: DocumentCategory;
  isPresent: boolean;
  documentId?: string | null;
  fileName?: string | null;
  mimeType?: string | null;
  checksum?: string | null;
  uploadedBy?: string | null;
  uploadedAt?: string | null;
};

export type VehiclePhoto = {
  id: string;
  fileName: string;
  mimeType: string;
  uploadedBy: string;
  checksum: string;
  sortOrder?: number | null;
  uploadedAt: string;
};

export type LoanDocumentCheck = {
  isComplete: boolean;
  missingCategories: DocumentCategory[];
  originalDocumentCount?: number;
  hasExplicitOriginal?: boolean;
  editedDocumentCount?: number;
  louDocumentCount?: number;
};

export type DeliveryReleaseReadiness = {
  isReady: boolean;
  financeCleared: boolean;
  missingCategories: DocumentCategory[];
  missingEvidence: string[];
  expiredDocuments: string[];
  evidence: DeliveryEvidenceItem[];
};

export type CurrentUser = {
  isAuthenticated: boolean;
  id?: string;
  name?: string;
  roles: string[];
};

export type StaffRole = "BossAdmin" | "Sales" | "Loan" | "Delivery" | "Finance" | "Repair" | "HrSalary" | "OfficeAdmin";
export const staffRoleValues: StaffRole[] = ["BossAdmin", "Sales", "Loan", "Delivery", "Finance", "Repair", "HrSalary", "OfficeAdmin"];

export const getWorkSchedules = () =>
  request<{ staffUserId: string; staffDisplayName: string; earnedRestDates?: string[]; workSchedule: string }[]>("/api/hr/weekly-schedules");
export const updateWeeklySchedule = (staffUserId: string, workSchedule: string) =>
  request<void>(`/api/hr/weekly-schedules/${encodeURIComponent(staffUserId)}`, { method: "PUT", body: JSON.stringify({ workSchedule }) });

export type StaffUser = {
  employmentCategory?: string;
  workSchedule?: string;
  id: string;
  email: string;
  displayName: string;
  roles: StaffRole[];
  isActive: boolean;
  brokerGrade?: BrokerGrade | null;
};

export type StaffWhatsAppConnection = {
  enabled: boolean;
  state: "Disabled" | "Disconnected" | "AwaitingVerification" | "Connected" | "RelinkRequired";
  maskedNumber?: string;
  language: "ms" | "en_US";
  verifiedAt?: number;
  expiresAt?: number;
  invitationState?: "NotRequested" | "Queued" | "Sending" | "Accepted" | "Sent" | "Delivered" | "Read" | "RetryScheduled" | "DeadLetter" | "Failed" | "Suppressed" | "UnknownOutcome";
  businessDisplayNumber?: string;
  invitationAvailable: boolean;
  invitationLanguages?: ("ms" | "en_US")[];
  manualLinkAvailable?: boolean;
  invitationCreatedAt?: number;
};
export type StaffWhatsAppLink = { command: string; expiresAt: number; invitationState: string; businessDisplayNumber?: string };
export type StaffWhatsAppConnectionSummary = {
  staffUserId: string;
  state: StaffWhatsAppConnection["state"];
  maskedNumber?: string | null;
  verifiedAt?: number | null;
};
export function getStaffWhatsAppConnections(): Promise<StaffWhatsAppConnectionSummary[]> {
  return request<StaffWhatsAppConnectionSummary[]>("/api/whatsapp/staff/connections");
}
export type StaffWhatsAppConnectInput = { recipient: string; language: "ms" | "en_US"; consentConfirmed: boolean; staffUserId?: string; manualLink?: boolean };
export function getStaffWhatsAppConnection(staffUserId?: string): Promise<StaffWhatsAppConnection> {
  return request<StaffWhatsAppConnection>(staffUserId ? `/api/whatsapp/assistant/connection?staffUserId=${encodeURIComponent(staffUserId)}` : "/api/whatsapp/assistant/connection");
}
export function connectStaffWhatsApp(input: StaffWhatsAppConnectInput): Promise<StaffWhatsAppLink> {
  return request<StaffWhatsAppLink>("/api/whatsapp/assistant/connection", { method: "POST", body: JSON.stringify(input) });
}
export function disconnectStaffWhatsApp(staffUserId?: string): Promise<{ message: string }> {
  return request<{ message: string }>("/api/whatsapp/assistant/disconnect", { method: "POST", body: JSON.stringify({ staffUserId }) });
}
export function resendStaffWhatsAppInvitation(staffUserId?: string): Promise<{ message: string }> {
  return request<{ message: string }>("/api/whatsapp/assistant/connection/invitation/resend", {
    method: "POST", body: JSON.stringify({ staffUserId })
  });
}

export type StaffWhatsAppPolicyCategory =
  "OutstandingDigest" | "AttendanceSummary" | "LeaveApproval" | "OcrUsage" |
  "VehicleEvent" | "DeliveryEvent" | "FinanceEvent" | "CompanyNews" | "CalendarTasks" | "InspectionReminder" | "InsuranceReminder";
export type StaffWhatsAppHistoryCategory = StaffWhatsAppPolicyCategory | "StaffInvitation" | "DebtRecoveryMonthly";
export type StaffWhatsAppPolicy = {
  category: StaffWhatsAppPolicyCategory;
  enabled: boolean;
  localMinuteOfDay: number;
  leadDays: number;
  thresholdPercent: number;
  delayMinutes?: number;
  senderReady: boolean;
  templateReady: boolean;
  categoryReady: boolean;
  senderIssues?: string[];
  templateReadiness?: { language: "ms" | "en_US"; ready: boolean; issues: string[]; templateKey?: string }[];
};
export type StaffWhatsAppPolicyInput = Pick<StaffWhatsAppPolicy,
  "enabled" | "localMinuteOfDay" | "leadDays" | "thresholdPercent" | "delayMinutes">;
export type StaffWhatsAppHistoryItem = {
  id: string;
  staffUserId: string;
  staffName: string;
  maskedNumber: string;
  category: StaffWhatsAppHistoryCategory;
  submittedBody: string | null;
  submittedTemplateName: string | null;
  submittedLanguage: string | null;
  state: string;
  scheduledAt: number | null;
  acceptedAt: number | null;
  sentAt: number | null;
  deliveredAt: number | null;
  readAt: number | null;
  failedAt: number | null;
  suppressedAt: number | null;
  failureReason: string | null;
  canRetry: boolean;
  waitingReason?: string | null;
};
export type StaffWhatsAppHistoryFilters = {
  from?: string;
  to?: string;
  staffUserId?: string;
  category?: StaffWhatsAppHistoryCategory;
  status?: string;
  page?: number;
};
export type StaffWhatsAppHistoryPage = { items: StaffWhatsAppHistoryItem[]; page: number; total: number };
export type StaffWhatsAppDiagnostics = {
  missingRequiredDate: number;
  unassignedDelivery: number;
  missingCommissionDate: number;
  eligibleStaff: number;
  connectedStaff: number;
  unroutableWorkflowEvents: number;
};
export type StaffWhatsAppLimits = {
  dailyAttemptLimit: number;
  dailyAttempts: number;
  dailyRemainingAttempts: number;
  adminConfigured: boolean;
  updatedAt: number | null;
  blockedReason: string | null;
};
export type StaffWhatsAppLimitsInput = Pick<StaffWhatsAppLimits, "dailyAttemptLimit">;
export function getStaffWhatsAppDiagnostics(): Promise<StaffWhatsAppDiagnostics> {
  return request<StaffWhatsAppDiagnostics>("/api/whatsapp/staff/diagnostics");
}
export type StockListingPreferencesInput = { weekday: number; localMinuteOfDay: number; recipientUserIds: string[] };
export type StockListingPreferences = StockListingPreferencesInput & {
  eligibleRecipients: { userId: string; displayName: string }[];
  deliveryState: "XlsxTemplateUnsupported";
};

export function getStockListingPreferences(): Promise<StockListingPreferences> {
  return request("/api/whatsapp/staff/stock-listing");
}

export function updateStockListingPreferences(input: StockListingPreferencesInput): Promise<StockListingPreferences> {
  return request("/api/whatsapp/staff/stock-listing", { method: "PUT", body: JSON.stringify(input) });
}

export function getStaffWhatsAppPolicies(): Promise<StaffWhatsAppPolicy[]> {
  return request<StaffWhatsAppPolicy[]>("/api/whatsapp/staff/policies");
}
export function getStaffWhatsAppLimits(): Promise<StaffWhatsAppLimits> {
  return request<StaffWhatsAppLimits>("/api/whatsapp/staff/limits");
}
export function updateStaffWhatsAppLimits(input: StaffWhatsAppLimitsInput): Promise<{ message: string }> {
  return request<{ message: string }>("/api/whatsapp/staff/limits", {
    method: "PUT", body: JSON.stringify(input)
  });
}
export function updateStaffWhatsAppPolicy(category: StaffWhatsAppPolicyCategory, input: StaffWhatsAppPolicyInput): Promise<{ message: string }> {
  return request<{ message: string }>(`/api/whatsapp/staff/policies/${encodeURIComponent(category)}`, {
    method: "PUT", body: JSON.stringify(input)
  });
}
export function getStaffWhatsAppHistory(filters: StaffWhatsAppHistoryFilters = {}): Promise<StaffWhatsAppHistoryPage> {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(filters)) {
    if (value !== undefined && value !== "") search.set(key, String(value));
  }
  return request<StaffWhatsAppHistoryPage>(`/api/whatsapp/staff/history?${search}`);
}

export type AiServiceLimit = {
  id: string;
  service: "Ocr";
  isEnabled: boolean;
  monthlyRequestLimit: number;
  perStaffDailyRequestLimit: number;
  updatedAt: string;
  updatedBy: string;
};

export type AiUsageLimitSnapshot = {
  limit: AiServiceLimit;
  usedThisMonth: number;
  remainingThisMonth: number;
};

export type UpdateAiServiceLimitRequest = Pick<AiServiceLimit, "isEnabled" | "monthlyRequestLimit" | "perStaffDailyRequestLimit">;

export type CreateStaffUserRequest = {
  employmentCategory?: string;
  workSchedule?: string;
  email: string;
  displayName: string;
  password: string;
  role: StaffRole;
};

export type UpdateStaffUserRolesRequest = {
  roles: StaffRole[];
};

export type UpdateStaffUserRequest = {
  employmentCategory?: string;
  workSchedule?: string;
  displayName: string;
};

export type ResetStaffPasswordRequest = {
  password: string;
};

export type UpdateStaffUserStatusRequest = {
  isActive: boolean;
};

const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? "http://localhost:5000";

export function humanizeApiError(error: unknown, fallback = "Please try again.") {
  const rawMessage = error instanceof Error ? error.message.trim() : typeof error === "string" ? error.trim() : "";
  const normalized = rawMessage.toLowerCase();

  if (!rawMessage || normalized.includes("failed to fetch") || normalized.includes("networkerror")) {
    return "We could not connect to the server. Please check your connection and try again.";
  }
  if (normalized.includes("(401)") || normalized.includes("unauthorized")) {
    return "Your session has expired. Please sign in again.";
  }
  if (normalized.includes("(403)") || normalized.includes("forbidden")) {
    return "You do not have permission to perform this action.";
  }
  if (normalized.includes("(404)") || normalized.includes("not found")) {
    return "The requested record could not be found. It may have been removed or is no longer available.";
  }
  if (/^\s*(?:request|upload) failed with status\s*\(?409\)?\.?\s*$/i.test(rawMessage)) {
    return "This record conflicts with existing data. Please check for duplicates and try again.";
  }
  if (normalized.includes("(409)") || normalized.includes("conflict")) return rawMessage;
  if (normalized.includes("(413)")) {
    return "The file is too large. Please choose a smaller file and try again.";
  }
  if (normalized.includes("(415)")) {
    return "This file type is not supported. Please choose an accepted file and try again.";
  }
  if (normalized.includes("(429)")) {
    return rawMessage || "The AI service limit has been reached. Ask an administrator to adjust the limit.";
  }
  if (normalized.includes("(400)") || normalized.includes("(422)")) {
    const cleanedMessage = rawMessage.replace(/\s*\((?:400|422)\)\.?$/i, ".");
    return /^\s*(?:request|upload) failed with status\.?$/i.test(cleanedMessage)
      ? "Some information is missing or invalid. Please review the form and try again."
      : cleanedMessage || "Some information is missing or invalid. Please review the form and try again.";
  }
  if (/\b(?:request|upload) failed with status \(?5\d{2}\)?/i.test(rawMessage) || /\b(?:internal server|server error)\b/i.test(normalized)) {
    return "The server could not complete this request. Please try again. If the problem continues, contact an administrator.";
  }

  return rawMessage || fallback;
}

const sampleVehicle: Vehicle = {
  id: "9f5d6f16-9bb5-46b9-bb13-e8a8b3534737",
  plateNumber: "VPK1234",
  make: "Toyota",
  model: "Vios",
  year: 2021,
  stockOwner: "YSHeng",
    status: "Available",
    isPublic: true,
    publicDescriptionMarkdown: "## Ready to view\n\n- Full service history available\n- Viewing by appointment",
  purchasePrice: 42000,
    sellingPrice: 58000,
    additionalCharges: 600,
    refurbishmentTotal: 3500,
    commissionTotal: 1200,
    bossConfirmed: true,
    contraRangePrice: 56000,
    ucdStatus: "Ready",
    outstationPickupAllowance: 180,
    outstationPickupScheduledAt: "2026-06-03T10:30:00Z",
    outstationPickupBookingSlip: "BOOK-DEMO-1001",
    customerId: undefined,
    ownerId: undefined
};

export type CollectionAgeingBucketKey = "NotYetDue" | "Overdue1To7" | "Overdue8To30" | "OverdueOver30" | "UnknownDueDate";
export type CollectionAgeingSummary = {
  asOfDate: string;
  timeZone: string;
  totalAmount: number;
  totalCount: number;
  buckets: { key: CollectionAgeingBucketKey; amount: number; count: number }[];
};
export type CollectionAgeingRecord = {
  sourceType: "PaymentRecord" | "DebtRecoveryCase";
  sourceId: string;
  vehicleId: string;
  amount: number;
  dueDate: string | null;
};
export type CollectionAgeingRecords = { asOfDate: string; bucket: CollectionAgeingBucketKey; totalAmount: number; records: CollectionAgeingRecord[] };

export async function getCollectionAgeing(): Promise<CollectionAgeingSummary> {
  const response = await fetch(`${apiBaseUrl}/api/dashboard/collection-ageing`, { credentials: "include" });
  if (!response.ok) throw new Error(await responseErrorMessage(response, "Collection ageing could not be loaded. Please retry."));
  return response.json();
}

export async function getCollectionAgeingRecords(bucket: CollectionAgeingBucketKey): Promise<CollectionAgeingRecords> {
  const response = await fetch(`${apiBaseUrl}/api/finance/collection-ageing?bucket=${encodeURIComponent(bucket)}`, { credentials: "include" });
  if (!response.ok) throw new Error(await responseErrorMessage(response, "Collection records could not be loaded. Please retry."));
  return response.json();
}

export async function getDashboard(period: DashboardAnalyticsPeriod = {}): Promise<DashboardLoadResult> {
  const params = new URLSearchParams();
  if (period.from && period.to) {
    params.set("from", period.from);
    params.set("to", period.to);
  }
  const query = params.toString();
  try {
    const response = await fetch(`${apiBaseUrl}/api/dashboard/summary${query ? `?${query}` : ""}`, { credentials: "include" });
    if (response.ok) return { dashboard: await response.json() };
    return { dashboard: null, error: await responseErrorMessage(response, "Dashboard data could not be loaded. Please try again.") };
  } catch {
    return { dashboard: null, error: "Dashboard data could not be loaded. Check the connection and try again." };
  }
}

export async function getDashboardReminders(filters: DashboardReminderFilters = {}): Promise<DashboardReminderLoadResult> {
  const params = new URLSearchParams();
  if (filters.type && filters.type !== "All") params.set("type", filters.type);
  if (filters.due && filters.due !== "All") params.set("due", filters.due);
  const query = params.toString();
  try {
    const response = await fetch(`${apiBaseUrl}/api/dashboard/reminders${query ? `?${query}` : ""}`, { credentials: "include" });
    if (response.ok) return { reminders: await response.json() };
    return { reminders: [], error: await responseErrorMessage(response, "Reminder inbox could not be loaded. Please try again.") };
  } catch {
    return { reminders: [], error: "Reminder inbox could not be loaded. Check the connection and try again." };
  }
}

export async function getPriorityActions(): Promise<PriorityActionLoadResult> {
  try {
    const response = await fetch(`${apiBaseUrl}/api/priority-actions`, { credentials: "include" });
    if (response.ok) return { actions: await response.json() };
    return { actions: [], error: await responseErrorMessage(response, "Priority action queue could not be loaded. Please try again.") };
  } catch {
    return { actions: [], error: "Priority action queue could not be loaded. Check the connection and try again." };
  }
}

export async function getLoanDocumentCheck(loanId: string): Promise<LoanDocumentCheck> {
  return getWithNetworkFallback(`/api/loans/${loanId}/document-check`, { isComplete: false, missingCategories: [] });
}

export async function getLoanDocumentCheckStrict(loanId: string, errorMessage = "Unable to load loan document checks"): Promise<LoanDocumentCheck> {
  return request<LoanDocumentCheck>(`/api/loans/${loanId}/document-check`, {}, errorMessage);
}

export async function getDeliveryReleaseReadiness(deliveryId: string): Promise<DeliveryReleaseReadiness> {
  return getWithNetworkFallback(`/api/deliveries/${deliveryId}/release-readiness`, { isReady: false, financeCleared: false, missingCategories: [], missingEvidence: [], expiredDocuments: [], evidence: [] });
}

export async function login(email: string, password: string) {
  return request("/api/auth/login?useCookies=true", {
    method: "POST",
    body: JSON.stringify({ email, password })
  }, "Login failed. Please check email and password");
}

export async function logout() {
  return request("/api/auth/logout", { method: "POST" });
}

export async function getCurrentUser(): Promise<CurrentUser> {
  return request<CurrentUser>("/api/auth/me");
}

export async function getVehicles(): Promise<Vehicle[]> {
  return getWithNetworkFallback("/api/vehicles", [sampleVehicle]);
}

export async function getVehiclesStrict(): Promise<Vehicle[]> {
  return request<Vehicle[]>("/api/vehicles");
}

export async function getVehicleCatalogModels(): Promise<VehicleCatalogModel[]> {
  return getWithNetworkFallback("/api/vehicle-catalog/models", []);
}

export type WhatsAppQueueItem = {
  id: string; recipient: string; eventKind: string; businessReference: string;
  templateVersion: string; language: string; state: string; attempts: number;
  createdAt: number; canRetry: boolean; canSuppress: boolean;
};
export type WhatsAppQueue = { captureEnabled: boolean; sendingEnabled: boolean; items: WhatsAppQueueItem[]; totalCount?: number };
export type WhatsAppConsentInput = { recipient: string; optedIn: boolean; language: "ms" | "en_US"; evidence: string };

export async function getWhatsAppQueue(state = "", page = 1, pageSize = 10): Promise<WhatsAppQueue> {
  return request<WhatsAppQueue>(`/api/whatsapp/queue?state=${encodeURIComponent(state)}&page=${page}&pageSize=${pageSize}`);
}

export async function saveWhatsAppConsent(input: WhatsAppConsentInput): Promise<void> {
  await request("/api/whatsapp/consent", { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(input) });
}

export async function actOnWhatsAppQueue(id: string, action: "retry" | "suppress"): Promise<void> {
  const path = action === "retry" ? `/api/whatsapp/queue/${encodeURIComponent(id)}/retry` : `/api/whatsapp/queue/${encodeURIComponent(id)}/suppress`;
  await request(path, { method: "POST" });
}

export async function getVehicleLookup(): Promise<VehicleLookup[]> {
  return getWithNetworkFallback("/api/vehicle-lookup", [vehicleLookupFromVehicle(sampleVehicle)]);
}

export async function getFinanceVehicleOptions(): Promise<FinanceVehicleOption[]> {
  return request<FinanceVehicleOption[]>("/api/finance/vehicle-options");
}

export function mergeFinanceVehicleOptions(vehicles: VehicleLookup[], financeOptions: FinanceVehicleOption[]): VehicleLookup[] {
  const financeOptionById = new Map(financeOptions.map((option) => [option.id, option]));
  return vehicles.map((vehicle) => {
    const financeOption = financeOptionById.get(vehicle.id);
    return financeOption
      ? {
          ...vehicle,
          plateNumber: financeOption.plateNumber,
          make: financeOption.make,
          model: financeOption.model,
          status: financeOption.status,
          customerId: financeOption.customerId,
          sellingPrice: financeOption.sellingPrice,
          additionalCharges: financeOption.additionalCharges
        }
      : {
          ...vehicle,
          sellingPrice: undefined,
          additionalCharges: undefined
        };
  });
}

export async function getCustomers(): Promise<Customer[]> {
  return getWithNetworkFallback("/api/customers", []);
}

export async function getCustomerProfileOptions(): Promise<CustomerProfileOption[]> {
  return request<CustomerProfileOption[]>("/api/customers/profile-options");
}

export async function getCustomerProfile(customerId: string): Promise<CustomerProfile> {
  return request<CustomerProfile>(`/api/customers/${customerId}/profile`);
}

export async function getOwners(): Promise<Owner[]> {
  return getWithNetworkFallback("/api/owners", []);
}

export async function getPurchaseInvoices(): Promise<PurchaseInvoice[]> {
  return getWithNetworkFallback("/api/purchase-invoices", fallbackPurchaseInvoices());
}

export async function getPurchaseInvoicesStrict(): Promise<PurchaseInvoice[]> {
  return request<PurchaseInvoice[]>("/api/purchase-invoices");
}

export async function getSuppliers(): Promise<SupplierSummary[]> {
  return getWithNetworkFallback("/api/suppliers", []);
}

export async function getSupplierMaster(): Promise<Supplier[]> {
  return getWithNetworkFallback("/api/supplier-master", []);
}

export async function getSupplierInvoices(): Promise<SupplierInvoice[]> {
  return getWithNetworkFallback("/api/supplier-invoices", fallbackSupplierInvoices());
}

export async function getSupplierInvoiceAging(): Promise<SupplierInvoiceAgingView[]> {
  return getWithNetworkFallback("/api/supplier-invoices/aging", []);
}

export async function getRepairs(): Promise<RepairJob[]> {
  return getWithNetworkFallback("/api/repairs", []);
}

export async function getLoans(): Promise<LoanApplication[]> {
  return getWithNetworkFallback("/api/loans", fallbackLoans());
}

export async function getDeliveries(): Promise<DeliverySchedule[]> {
  return getWithNetworkFallback("/api/deliveries", fallbackDeliveries());
}

export async function getDeliveryWorkboard(): Promise<DeliveryWorkboardItem[]> {
  return request<DeliveryWorkboardItem[]>("/api/deliveries/workboard");
}

export async function getDeliveryPicOptions(): Promise<DeliveryPicOption[]> {
  return request<DeliveryPicOption[]>("/api/deliveries/pic-options");
}

export async function getDeliveryActivity(deliveryId: string): Promise<DeliveryActivity[]> {
  return request<DeliveryActivity[]>(`/api/deliveries/${deliveryId}/activity`);
}

export async function getInspections(): Promise<InspectionRecord[]> {
  return request<InspectionRecord[]>("/api/inspections");
}

export async function checkInspectionInvoiceNumber(invoiceNumber: string): Promise<{ available: boolean; suggestedInvoiceNumber: string | null }> {
  return request(`/api/inspections/invoice-number-check?invoiceNumber=${encodeURIComponent(invoiceNumber)}`);
}

export async function exportInspectionAutoCountWorkbook(company: InspectionCompany, from: string, to: string): Promise<Blob> {
  const query = new URLSearchParams({ company, from, to });
  const response = await fetch(`${apiBaseUrl}/api/inspections/export-autocount?${query}`, { credentials: "include" });
  if (!response.ok) {
    throw new Error(await responseErrorMessage(response, `Inspection AutoCount export failed with status ${response.status}`));
  }
  return response.blob();
}

export async function createInspection(payload: CreateInspectionRequest): Promise<InspectionRecord> {
  return request<InspectionRecord>("/api/inspections", {
    method: "POST",
    body: JSON.stringify(payload)
  }, "Unable to create inspection booking");
}

export async function updateInspection(id: string, payload: UpdateInspectionRequest): Promise<InspectionRecord> {
  return request<InspectionRecord>(`/api/inspections/${id}`, {
    method: "PUT",
    body: JSON.stringify(payload)
  }, "Unable to update inspection booking");
}

export async function updateInspectionPaperwork(id: string, payload: UpdateInspectionPaperworkRequest): Promise<InspectionRecord> {
  return request<InspectionRecord>(`/api/inspections/${id}/paperwork`, {
    method: "PUT",
    body: JSON.stringify(payload)
  }, "Unable to update inspection paperwork");
}

export async function getPayments(): Promise<PaymentRecord[]> {
  return request<PaymentRecord[]>("/api/payments", {}, "Unable to load finance records");
}

export async function getCashHandovers(): Promise<CashHandover[]> {
  return request<CashHandover[]>("/api/cash-handovers", {}, "Unable to load cash custody records");
}

export async function getCashHandoverPaymentLookup(): Promise<CashHandoverPaymentLookup[]> {
  return request<CashHandoverPaymentLookup[]>("/api/cash-handovers/payment-lookup", {}, "Unable to load cash custody payment choices");
}

export async function exportPaymentsCsv(): Promise<string> {
  const response = await fetch(`${apiBaseUrl}/api/payments/export`, { credentials: "include" });
  if (!response.ok) {
    throw new Error(await responseErrorMessage(response, `Export failed with status ${response.status}`));
  }
  return response.text();
}

export async function exportAutoCountWorkbook(from?: string, to?: string): Promise<Blob> {
  const query = new URLSearchParams();
  if (from) query.set("from", from);
  if (to) query.set("to", to);
  const suffix = query.toString() ? `?${query.toString()}` : "";
  const response = await fetch(`${apiBaseUrl}/api/payments/export-autocount${suffix}`, { credentials: "include" });
  if (!response.ok) {
    throw new Error(await responseErrorMessage(response, `AutoCount export failed with status ${response.status}`));
  }
  return response.blob();
}

export async function getSettlementReminders(): Promise<SettlementReminder[]> {
  return request("/api/settlement-reminders");
}

export async function getSettlementDrafts(): Promise<SettlementDraft[]> {
  return request("/api/settlement-drafts");
}

export async function getDailySpends(): Promise<DailySpend[]> {
  return request<DailySpend[]>("/api/daily-spends");
}

export async function getBrokerCommissions(): Promise<BrokerCommission[]> {
  return request<BrokerCommission[]>("/api/broker-commissions");
}

export async function getDebtRecoveries(): Promise<DebtRecoveryCase[]> {
  return request<DebtRecoveryCase[]>("/api/debt-recoveries");
}

export type DebtRecoveryReminderSchedule = {
  dayOfMonth: number;
  localMinuteOfDay: number;
  effectiveMonth: string | null;
};

export function getDebtRecoveryReminderSchedule() {
  return request<DebtRecoveryReminderSchedule>("/api/settings/debt-recovery-reminder-schedule");
}

export function updateDebtRecoveryReminderSchedule(input: Pick<DebtRecoveryReminderSchedule, "dayOfMonth" | "localMinuteOfDay">) {
  return request<DebtRecoveryReminderSchedule>("/api/settings/debt-recovery-reminder-schedule", {
    method: "PUT",
    body: JSON.stringify(input)
  });
}

export type DebtRecoveryMonthlyReminder = {
  debtRecoveryId: string;
  vehicleId: string;
  vehiclePlate: string;
  dueDate: string;
  monthlyRepaidAmount: number | null;
  outstandingAmount: number;
};

export type DebtReminderMonth = {
  availability: "Available" | "NotYetAvailable" | "Unavailable";
  reminderDate: string;
  localMinuteOfDay: number;
  reminders: DebtRecoveryMonthlyReminder[];
};

export function getDebtReminderMonth(month: string) {
  return request<DebtReminderMonth>(`/api/debt-recoveries/monthly-reminders?month=${encodeURIComponent(month)}`);
}

export async function getPaymentVouchers(): Promise<PaymentVoucher[]> {
  return request<PaymentVoucher[]>("/api/payment-vouchers");
}

export async function getDeliveryAccountingCharges(): Promise<DeliveryAccountingCharge[]> {
  return request<DeliveryAccountingCharge[]>("/api/delivery-accounting-charges");
}

export async function confirmDeliveryAccountingCharge(chargeId: string): Promise<DeliveryAccountingCharge> {
  return request<DeliveryAccountingCharge>(`/api/delivery-accounting-charges/${chargeId}/confirm`, { method: "POST" });
}

export async function getLeads(): Promise<Lead[]> {
  return getWithNetworkFallback("/api/leads", fallbackLeads());
}

export async function getSalesWorkboard(agentUserId?: string): Promise<SalesWorkboard> {
  const query = agentUserId ? `?agentUserId=${encodeURIComponent(agentUserId)}` : "";
  const path = "/api/sales/workboard";
  return request<SalesWorkboard>(`${path}${query}`);
}

export async function updateActualSellingPrice(vehicleId: string, amount: number, dealDate?: string | null): Promise<{ id: string; vehicleId: string; amount: number; brokerUserId: string; brokerName: string; dealDate?: string | null; updatedAt: string }> {
  return request(`/api/sales/workboard/${encodeURIComponent(vehicleId)}/actual-selling-price`, {
    method: "PUT",
    body: JSON.stringify({ amount, ...(dealDate !== undefined ? { dealDate } : {}) })
  });
}

export async function getSalesCommissionClaims(): Promise<SalesCommissionClaim[]> {
  return request<SalesCommissionClaim[]>("/api/sales/commission-claims");
}

export async function getSalesCommissionClaimVehicles(): Promise<SalesCommissionClaimVehicle[]> {
  return request<SalesCommissionClaimVehicle[]>("/api/sales/commission-claims/vehicles");
}

export async function getSalesCommissionMonthly(month: string): Promise<CommissionMonthlySummary> {
  return request<CommissionMonthlySummary>(`/api/sales/commission-claims/monthly?month=${encodeURIComponent(month)}`);
}

export async function getBrokerCommissionMonthly(brokerUserId: string, month: string): Promise<CommissionMonthlySummary> {
  return request<CommissionMonthlySummary>(`/api/broker-commissions/monthly?brokerUserId=${encodeURIComponent(brokerUserId)}&month=${encodeURIComponent(month)}`);
}

export async function getBrokerRestDayReview(brokerUserId: string, month: string, coverageRange?: { start: string; end: string }): Promise<BrokerMonthlyRestDayReview> {
  const range = coverageRange ? `&coverageStartDate=${encodeURIComponent(coverageRange.start)}&coverageEndDate=${encodeURIComponent(coverageRange.end)}` : "";
  return request<BrokerMonthlyRestDayReview>(`/api/hr/broker-rest-day-reviews?brokerUserId=${encodeURIComponent(brokerUserId)}&month=${encodeURIComponent(month)}${range}`);
}

export async function reviewBrokerRestDays(brokerUserId: string, month: string, input: { reviewNotes?: string; version: number; coverageStartDate?: string; coverageEndDate?: string }): Promise<BrokerMonthlyRestDayReview> {
  return request<BrokerMonthlyRestDayReview>(`/api/hr/broker-rest-day-reviews/${encodeURIComponent(brokerUserId)}/${encodeURIComponent(month)}`, {
    method: "PUT", body: JSON.stringify(input)
  });
}

export async function confirmBrokerRestDayReview(id: string, version: number): Promise<BrokerMonthlyRestDayReview> {
  return request<BrokerMonthlyRestDayReview>(`/api/hr/broker-rest-day-reviews/${encodeURIComponent(id)}/confirm`, {
    method: "POST", body: JSON.stringify({ version })
  });
}

export async function createSalesCommissionClaim(input: SalesCommissionClaimCreateInput): Promise<SalesCommissionClaim> {
  return request<SalesCommissionClaim>("/api/sales/commission-claims", {
    method: "POST",
    body: JSON.stringify(input)
  });
}

export async function approveBrokerCommission(id: string): Promise<BrokerCommission> {
  return request<BrokerCommission>(`/api/broker-commissions/${encodeURIComponent(id)}/approve`, { method: "POST" });
}

export async function payBrokerCommission(id: string): Promise<BrokerCommission> {
  return request<BrokerCommission>(`/api/broker-commissions/${encodeURIComponent(id)}/pay`, { method: "POST" });
}

export async function updateBrokerCommissionMetadata(id: string, input: { dueDate?: string | null; cp58Required: boolean; cp58Prepared: boolean }): Promise<BrokerCommission> {
  return request<BrokerCommission>(`/api/broker-commissions/${encodeURIComponent(id)}/metadata`, {
    method: "PUT",
    body: JSON.stringify(input)
  });
}

export async function getAuditLog(filters: AuditLogFilters = {}, options: AuditLogRequestOptions = {}): Promise<AuditLog[]> {
  const params = new URLSearchParams();
  if (filters.keyword?.trim()) params.set("q", filters.keyword.trim());
  if (filters.actor?.trim()) params.set("actor", filters.actor.trim());
  if (filters.action?.trim()) params.set("action", filters.action.trim());
  if (filters.entityName?.trim()) params.set("entityName", filters.entityName.trim());
  const query = params.toString();
  const path = `/api/audit-log${query ? `?${query}` : ""}`;
  return query || options.strict ? request<AuditLog[]>(path) : getWithNetworkFallback(path, []);
}

export async function getStaffUsers(): Promise<StaffUser[]> {
  return getWithNetworkFallback("/api/admin/users", []);
}

export async function getSalesAgents(): Promise<StaffUser[]> {
  return getWithNetworkFallback("/api/sales-agents", []);
}

export async function getOcrUsageLimit(): Promise<AiUsageLimitSnapshot> {
  return request<AiUsageLimitSnapshot>("/api/admin/ai-limits/ocr");
}

export async function getHrStaffUsers(): Promise<StaffUser[]> {
  return getWithNetworkFallback("/api/hr/staff", fallbackHrStaffUsers(), { onNotFoundFallback: true });
}

export async function getHrAttendance(): Promise<HrAttendanceRecord[]> {
  return getWithNetworkFallback("/api/hr/attendance", fallbackHrAttendance(), { onNotFoundFallback: true });
}

export async function getHrBossCalendar(from: string, to: string, options: { allowLocalFallback?: boolean } = {}): Promise<HrCalendarAvailability[]> {
  if (options.allowLocalFallback === false) {
    return request<HrCalendarAvailability[]>(
      `/api/hr/boss-calendar?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`
    );
  }
  return getWithNetworkFallback(
    `/api/hr/boss-calendar?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`,
    isLocalPreviewHost() ? fallbackHrBossCalendar(from, to) : []
  );
}

export async function getHrAttendanceNetworks(): Promise<HrAttendanceNetwork[]> {
  return getWithNetworkFallback("/api/hr/attendance-networks", []);
}

export async function createHrAttendanceNetwork(network: HrAttendanceNetwork): Promise<HrAttendanceNetwork> {
  return request<HrAttendanceNetwork>("/api/hr/attendance-networks", {
    method: "POST",
    body: JSON.stringify(network)
  });
}

export async function updateHrAttendanceNetwork(network: HrAttendanceNetwork): Promise<HrAttendanceNetwork> {
  return request<HrAttendanceNetwork>(`/api/hr/attendance-networks/${network.id}`, {
    method: "PUT",
    body: JSON.stringify(network)
  });
}

export async function checkInHrAttendance(input: { reason?: string } = {}): Promise<HrAttendanceRecord> {
  return request("/api/hr/attendance/check-in", { method: "POST", body: JSON.stringify(input) });
}

export async function checkOutHrAttendance(input: HrCheckOutInput = {}): Promise<HrAttendanceRecord> {
  return request("/api/hr/attendance/check-out", { method: "POST", body: JSON.stringify(input) });
}

export async function getHrAttendanceDashboard(from?: string, to?: string): Promise<HrAttendanceDashboardSummary> {
  const query = from && to ? `?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}` : "";
  return request<HrAttendanceDashboardSummary>("/api/hr/dashboard" + query);
}

export async function getHrAvailabilityCalendar(): Promise<HrAvailabilityCalendarItem[]> {
  return getWithNetworkFallback("/api/hr/availability-calendar?requestDecisions=true", []);
}

export type OperationsCalendarEvent = {
  id: string;
  kind: "Delivery" | "Busy" | "Task" | "Inspection" | "Holiday" | "OfficeAdminDuty";
  availabilityKind?: "Leave" | "BusinessTrip" | "CompensatoryRest" | null;
  title: string;
  vehicleYear?: number | null;
  vehicleMake?: string | null;
  vehicleModel?: string | null;
  startDate: string;
  endDate: string;
  startTime?: string | null;
  endTime?: string | null;
  time: string | null;
  status: DeliveryStatus | CalendarTaskStatus | InspectionStatus | "CheckRoster" | null;
  customerName?: string | null;
  customerContact?: string | null;
  customerAccess?: "Full" | "Hidden" | "NotLinked" | null;
  assignedToUserId?: string | null;
  assignedToName?: string | null;
  description?: string | null;
};

export type CalendarTaskStatus = "Open" | "Done" | "Cancelled";
export type CalendarTaskRequest = {
  title: string;
  description?: string | null;
  startDate: string;
  endDate: string;
  startTime?: string | null;
  endTime?: string | null;
  assignedToUserId: string;
};

export type CalendarTask = CalendarTaskRequest & {
  id: string;
  assignedToName: string;
  status: CalendarTaskStatus;
  createdByUserId: string;
  createdByName: string;
  createdAt: string;
  completedAt?: string | null;
  completedByUserId?: string | null;
};
export type CalendarTaskNotificationEvent = {
  eventType: "calendar.task.created";
  taskId: string;
  title: string;
  assignedToUserId: string;
  assignedToName: string;
  startDate: string;
  endDate: string;
  startTime?: string | null;
  endTime?: string | null;
};

export async function getOperationsCalendar(from: string, to: string): Promise<OperationsCalendarEvent[]> {
  return request(`/api/operations-calendar?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`);
}

export async function createCalendarTask(input: CalendarTaskRequest): Promise<{ task: CalendarTask; notificationEvent: CalendarTaskNotificationEvent }> {
  return request<{ task: CalendarTask; notificationEvent: CalendarTaskNotificationEvent }>("/api/operations-calendar/tasks", {
    method: "POST",
    body: JSON.stringify(input)
  });
}

export async function updateCalendarTaskStatus(taskId: string, status: CalendarTaskStatus): Promise<CalendarTask> {
  return request<CalendarTask>(`/api/operations-calendar/tasks/${encodeURIComponent(taskId)}/status`, {
    method: "PUT",
    body: JSON.stringify({ status })
  });
}

export async function getHrAttendanceReminderPolicies(): Promise<HrAttendanceReminderPolicy[]> {
  return getWithNetworkFallback("/api/hr/reminder-policies", []);
}

export async function updateHrAttendanceReminderPolicy(type: HrAttendanceReminderType, policy: Pick<HrAttendanceReminderPolicy, "isEnabled" | "leadHours">): Promise<HrAttendanceReminderPolicy> {
  return request<HrAttendanceReminderPolicy>(`/api/hr/reminder-policies/${type}`, { method: "PUT", body: JSON.stringify(policy) });
}

export async function getHrAttendanceReminders(): Promise<HrAttendanceReminderItem[]> {
  return getWithNetworkFallback("/api/hr/reminders", []);
}

export async function createHrAttendanceQrChallenge(): Promise<HrAttendanceQrChallenge> {
  return request<HrAttendanceQrChallenge>("/api/hr/attendance/qr/challenges", { method: "POST" });
}

export async function redeemHrAttendanceQr(requestBody: HrAttendanceQrRedemptionRequest): Promise<HrAttendanceRecord> {
  return request<HrAttendanceRecord>("/api/hr/attendance/qr/redeem", {
    method: "POST",
    body: JSON.stringify(requestBody)
  });
}

export async function getHrBusinessTrips(): Promise<HrBusinessTrip[]> {
  return getWithNetworkFallback("/api/hr/business-trips", []);
}

export async function createHrBusinessTrip(trip: HrBusinessTrip): Promise<HrBusinessTrip> {
  return request<HrBusinessTrip>("/api/hr/business-trips", { method: "POST", body: JSON.stringify(trip) });
}

export async function decideHrBusinessTrip(tripId: string, status: Exclude<HrBusinessTripStatus, "Pending" | "Cancelled">, decisionNotes?: string): Promise<HrBusinessTrip> {
  return request<HrBusinessTrip>(`/api/hr/business-trips/${tripId}/decision`, { method: "PUT", body: JSON.stringify({ status, decisionNotes }) });
}

export async function cancelHrBusinessTrip(tripId: string): Promise<HrBusinessTrip> {
  return request<HrBusinessTrip>(`/api/hr/business-trips/${tripId}/cancel`, { method: "POST" });
}

export async function startHrOutstation(requestBody: HrOutstationAttendanceRequest): Promise<HrAttendanceRecord> {
  return request<HrAttendanceRecord>("/api/hr/attendance/outstation/start", { method: "POST", body: JSON.stringify(requestBody) });
}

export async function endHrOutstation(requestBody: HrOutstationAttendanceRequest): Promise<HrAttendanceRecord> {
  return request<HrAttendanceRecord>("/api/hr/attendance/outstation/end", { method: "POST", body: JSON.stringify(requestBody) });
}

export async function updateHrAttendance(attendance: HrAttendanceRecord): Promise<HrAttendanceRecord> {
  return request<HrAttendanceRecord>(`/api/hr/attendance/${attendance.id}`, {
    method: "PUT",
    body: JSON.stringify(attendance)
  });
}

export async function getHrLeaveRequests(): Promise<HrLeaveRequest[]> {
  return getWithNetworkFallback("/api/hr/leave-requests", fallbackHrLeaveRequests());
}

export async function getHrLeaveRequestsStrict(): Promise<HrLeaveRequest[]> {
  return request<HrLeaveRequest[]>("/api/hr/leave-requests");
}

export function malaysiaHolidayYear(date = new Date()): number {
  return Number(new Intl.DateTimeFormat("en", { timeZone: "Asia/Kuala_Lumpur", year: "numeric" }).format(date));
}

export async function getHrPublicHolidays(year = malaysiaHolidayYear()): Promise<HrPublicHoliday[]> {
  return request<HrPublicHoliday[]>(`/api/hr/public-holidays?year=${year}`);
}

export async function getHrPublicHolidayImportStatus(year = malaysiaHolidayYear()): Promise<HrPublicHolidayImportStatus | null> {
  return request<HrPublicHolidayImportStatus | null>(`/api/hr/public-holidays/import-status?year=${year}`);
}

export type HrPublicHolidayInput = Pick<HrPublicHoliday, "date" | "name" | "isSubstitute" | "sourceTitle" | "sourceUrl"> & { notes?: string };

export async function createHrPublicHoliday(input: HrPublicHolidayInput): Promise<HrPublicHoliday> {
  return request<HrPublicHoliday>("/api/hr/public-holidays", { method: "POST", body: JSON.stringify(input) });
}

export async function updateHrPublicHoliday(id: string, input: HrPublicHolidayInput): Promise<HrPublicHoliday> {
  return request<HrPublicHoliday>(`/api/hr/public-holidays/${encodeURIComponent(id)}`, { method: "PUT", body: JSON.stringify(input) });
}

export async function createHrLeaveRequest(leave: HrLeaveRequest): Promise<HrLeaveRequest> {
  return request<HrLeaveRequest>("/api/hr/leave-requests", {
    method: "POST",
    body: JSON.stringify(leave)
  });
}

export async function previewHrLeaveRequest(input: {
  staffUserId?: string;
  startDate: string;
  endDate: string;
  startSession: "AM" | "PM";
  endSession: "AM" | "PM";
}): Promise<HrLeaveCalculationPreview> {
  return request<HrLeaveCalculationPreview>("/api/hr/leave-requests/preview", {
    method: "POST",
    body: JSON.stringify(input)
  });
}

export async function decideHrLeaveRequest(leaveId: string, status: HrLeaveStatus, decisionNotes?: string): Promise<HrLeaveRequest> {
  return request<HrLeaveRequest>(`/api/hr/leave-requests/${leaveId}/decision`, {
    method: "PUT",
    body: JSON.stringify({ status, decisionNotes })
  });
}

export async function cancelHrLeaveRequest(leaveId: string): Promise<HrLeaveRequest> {
  return request<HrLeaveRequest>(`/api/hr/leave-requests/${leaveId}/cancel`, {
    method: "PUT"
  });
}

export async function uploadHrMedicalCertificate(leaveId: string, file: File) {
  return uploadFile<{ id: string }>(`/api/hr/leave-requests/${leaveId}/mc`, file);
}

export function hrMedicalCertificateContentUrl(leaveId: string) {
  return `${apiBaseUrl}/api/hr/leave-requests/${leaveId}/mc/content`;
}

export async function getHrMedicalCertificateContent(leaveId: string): Promise<Blob> {
  return getProtectedFileContent(hrMedicalCertificateContentUrl(leaveId), "Unable to load medical certificate preview");
}

export async function getHrLeaveBalances(): Promise<HrLeaveBalance[]> {
  return getWithNetworkFallback("/api/hr/leave-balances", fallbackHrLeaveBalances());
}

export async function getHrLeavePolicies(): Promise<HrLeavePolicy[]> {
  return getWithNetworkFallback("/api/hr/leave-policies", fallbackHrLeavePolicies());
}

export async function updateHrLeavePolicy(policy: HrLeavePolicy): Promise<HrLeavePolicy> {
  return request<HrLeavePolicy>(`/api/hr/leave-policies/${encodeURIComponent(policy.role)}`, {
    method: "PUT",
    body: JSON.stringify(policy)
  });
}

export async function updateHrLeaveBalance(balance: HrLeaveBalance): Promise<HrLeaveBalance> {
  return request<HrLeaveBalance>(`/api/hr/leave-balances/${encodeURIComponent(balance.staffUserId)}`, {
    method: "PUT",
    body: JSON.stringify(balance)
  });
}

export async function getHrLeaveAdjustments(): Promise<HrLeaveAdjustment[]> {
  return getWithNetworkFallback("/api/hr/leave-adjustments", fallbackHrLeaveAdjustments());
}

export async function createHrLeaveAdjustment(adjustment: HrLeaveAdjustmentRequest): Promise<HrLeaveAdjustmentResult> {
  return request<HrLeaveAdjustmentResult>("/api/hr/leave-adjustments", {
    method: "POST",
    body: JSON.stringify(adjustment)
  });
}

export async function getHrPayrollProfiles(): Promise<HrPayrollProfile[]> {
  return getWithNetworkFallback("/api/hr/payroll-profiles", fallbackHrPayrollProfiles());
}

export async function updateHrPayrollProfile(profile: HrPayrollProfile): Promise<HrPayrollProfile> {
  return request<HrPayrollProfile>(`/api/hr/payroll-profiles/${encodeURIComponent(profile.staffUserId)}`, {
    method: "PUT",
    body: JSON.stringify(profile)
  });
}

export type HrLoanClaimDocumentRef = { id?: string; fileName?: string; uploadedAt?: string | null; reference?: string | null };
export type HrLoanClaim = { id: string; loanId?: string; vehiclePlate: string; staffName: string; payPeriodId: string; periodName: string; status: "Pending" | "Approved" | "Rejected"; reviewNote?: string | null; amount: number; isSpecialCase?: boolean; documentRefs?: HrLoanClaimDocumentRef[]; eligibilityChanged?: boolean };
export type HrLoanClaimCase = { loanId: string; plate: string; completedAt?: string | null };
export type HrLoanCandidateUploader = { staffUserId: string; staffName: string };
export type HrLoanCandidateBankVersion = { bankOptionId: string; bankName: string; documentId: string; version: string };
export type HrLoanReviewCandidate = {
  loanId: string;
  payPeriodId: string;
  plate: string;
  staffUserId: string;
  staffName: string;
  uploadCount: number;
  uploadFileNames: string[];
  bankNames: string[];
  uploaders: HrLoanCandidateUploader[];
  bankVersions: HrLoanCandidateBankVersion[];
  claimId?: string | null;
  status?: "Pending" | "Approved" | "Rejected" | null;
  amount: number;
};
export type HrLoanCandidateDecision = {
  payPeriodId: string;
  approve: boolean;
  comment: string;
  amount?: number;
  staffUserId?: string;
};
export const getLoanDocumentClaims = () => request<HrLoanClaim[]>("/api/hr/loan-document-claims");
export const findLoanClaimCases = (plate: string) => request<HrLoanClaimCase[]>(`/api/hr/loan-document-claims/cases?plate=${encodeURIComponent(plate)}`);
export const submitLoanDocumentClaim = (loanId: string, payPeriodId: string, isSpecialCase = false) => request("/api/hr/loan-document-claims", { method: "POST", body: JSON.stringify({ loanId, payPeriodId, preparedAllDocuments: true, isSpecialCase }) });
export const toggleLoanSpecialCase = (loanId: string, enabled: boolean) => request(`/api/hr/loan-document-claims/cases/${encodeURIComponent(loanId)}/special-case`, { method: "PUT", body: JSON.stringify({ enabled }) });
export const reviewLoanDocumentClaim = (id: string, approve: boolean, comment: string, amount?: number) => request(`/api/hr/loan-document-claims/${id}/decision`, { method: "PUT", body: JSON.stringify({ approve, comment, ...(amount == null ? {} : { amount }) }) });
export const getHrLoanReviewCandidates = (payPeriodId: string) => request<HrLoanReviewCandidate[]>(`/api/hr/loan-document-claims/review-candidates?payPeriodId=${encodeURIComponent(payPeriodId)}`);
export const reviewHrLoanCandidate = (loanId: string, decision: HrLoanCandidateDecision) => request(`/api/hr/loan-document-claims/review-candidates/${encodeURIComponent(loanId)}`, { method: "POST", body: JSON.stringify(decision) });

export async function getHrPayPeriods({ allowFallback = true } = {}): Promise<HrPayPeriod[]> {
  if (!allowFallback) return request<HrPayPeriod[]>("/api/hr/pay-periods", { cache: "no-store" });
  return getWithNetworkFallback("/api/hr/pay-periods", fallbackHrPayPeriods());
}

export async function createHrPayPeriod(period: HrPayPeriod): Promise<HrPayPeriod> {
  return request<HrPayPeriod>("/api/hr/pay-periods", {
    method: "POST",
    body: JSON.stringify(period)
  });
}

export async function getHrPayslips(): Promise<HrPayslip[]> {
  return getWithNetworkFallback("/api/hr/payslips", fallbackHrPayslips());
}

export type HrPayslipSelection = { staffUserId: string; action: "Prepare" | "Recalculate"; previewToken: string };

export async function generateHrPayslips(payPeriodId: string, selections: HrPayslipSelection[]): Promise<HrPayslip[]> {
  return request<HrPayslip[]>(`/api/hr/pay-periods/${payPeriodId}/generate-payslips`, {
    method: "POST",
    body: JSON.stringify({ selections })
  });
}

export function hrPayslipPdfUrl(payslipId: string) {
  return `${apiBaseUrl}/api/hr/payslips/${encodeURIComponent(payslipId)}/pdf`;
}

export async function downloadHrPayslipPdf(payslipId: string): Promise<Blob> {
  return requestBlob(`/api/hr/payslips/${encodeURIComponent(payslipId)}/pdf`, "Unable to download payslip PDF");
}

export async function createVehicle(vehicle: Vehicle): Promise<Vehicle> {
  return request<Vehicle>("/api/vehicles", {
    method: "POST",
    body: JSON.stringify(vehicle)
  });
}

export type DealerChargeDocumentFiles = Partial<Record<"dealerTrailerFeeDocument" | "dealerParkingFeeDocument" | "dealerLateChargeDocument" | "dealerDiscountDocument", File>>;

export async function createVehicleIntake(input: VehicleIntakeCreateInput, identityCard?: File, voc?: File, settlementEvidence?: File, chargeDocuments?: DealerChargeDocumentFiles): Promise<VehicleIntakeCreateResponse> {
  const formData = new FormData();
  formData.append("request", JSON.stringify(input));
  if (identityCard) formData.append("identityCard", identityCard);
  if (voc) formData.append("voc", voc);
  if (settlementEvidence) formData.append("settlementEvidence", settlementEvidence);
  const uploadedFiles = new Map<File, string>();
  for (const [field, file] of Object.entries(chargeDocuments ?? {})) {
    if (!file) continue;
    const source = uploadedFiles.get(file);
    if (source) formData.append(`${field}Source`, source);
    else { formData.append(field, file); uploadedFiles.set(file, field); }
  }
  const response = await fetch(`${apiBaseUrl}/api/vehicle-intakes`, {
    method: "POST",
    credentials: "include",
    body: formData
  });

  if (!response.ok) {
    throw new Error(await responseErrorMessage(response, `Vehicle intake failed with status (${response.status})`));
  }

  return parseOptionalJson<VehicleIntakeCreateResponse>(response);
}

export async function updateVehicle(vehicle: Vehicle): Promise<Vehicle> {
  return request<Vehicle>(`/api/vehicles/${vehicle.id}`, {
    method: "PUT",
    body: JSON.stringify(vehicle)
  });
}

export async function registerCashSale(vehicleId: string, customerId: string): Promise<Vehicle> {
  return request<Vehicle>(`/api/vehicles/${vehicleId}/cash-sale`, { method: "POST", body: JSON.stringify({ customerId }) });
}

export async function exportStockList(source?: VehiclePurchaseSource, includeSold = false, format: "xlsx" | "pdf" = "xlsx"): Promise<Blob> {
  const query = new URLSearchParams();
  if (source) query.set("source", source);
  if (includeSold) query.set("includeSold", "true");
  if (format === "pdf") query.set("format", "pdf");
  const suffix = query.toString() ? `?${query.toString()}` : "";
  const response = await fetch(`${apiBaseUrl}/api/vehicles/stock-export${suffix}`, { credentials: "include" });
  if (!response.ok) throw new Error(await responseErrorMessage(response, `Stock list export failed with status ${response.status}`));
  return response.blob();
}

export async function requestVehiclePublicationApproval(vehicleId: string): Promise<{ message: string }> {
  return request<{ message: string }>(`/api/vehicles/${vehicleId}/request-publication-approval`, { method: "POST" });
}

export function vehicleFromIntakeValues(values: VehicleIntakeValues, id: string): Vehicle {
  return {
    id,
    plateNumber: values.plateNumber,
    chassisNumber: values.chassisNumber?.trim() || undefined,
    engineNumber: values.engineNumber?.trim() || undefined,
    make: values.make,
    model: values.model,
    year: Number(values.year),
    stockOwner: values.stockOwner,
    purchaseSource: values.purchaseSource || "YSHeng",
    stockLocation: values.stockLocation?.trim() || undefined,
    status: values.status,
    isPublic: values.isPublic,
    publicDescriptionMarkdown: values.publicDescriptionMarkdown?.trim() || undefined,
    purchasePrice: Number(values.purchasePrice ?? 0),
    modifiedPurchasePrice: values.modifiedPurchasePrice == null ? Number(values.purchasePrice ?? 0) : Number(values.modifiedPurchasePrice),
    sellingPrice: Number(values.sellingPrice ?? 0),
    dealerProcessingFee: values.dealerProcessingFee == null ? null : Number(values.dealerProcessingFee),
    dealerTrailerFee: values.dealerTrailerFee == null ? null : Number(values.dealerTrailerFee),
    dealerParkingFee: values.dealerParkingFee == null ? null : Number(values.dealerParkingFee),
    dealerLateCharge: values.dealerLateCharge == null ? null : Number(values.dealerLateCharge),
    dealerDiscount: values.dealerDiscount == null ? null : Number(values.dealerDiscount),
    dealerTrailerFeeDocumentId: values.dealerTrailerFeeDocumentId,
    dealerParkingFeeDocumentId: values.dealerParkingFeeDocumentId,
    dealerLateChargeDocumentId: values.dealerLateChargeDocumentId,
    dealerDiscountDocumentId: values.dealerDiscountDocumentId,
    additionalCharges: Number(values.additionalCharges ?? 0),
    refurbishmentTotal: Number(values.refurbishmentTotal ?? 0),
    commissionTotal: Number(values.commissionTotal ?? 0),
    bossConfirmed: Boolean(values.bossConfirmed),
    contraRangePrice: Number(values.contraRangePrice ?? 0),
    ucdStatus: values.ucdStatus?.trim() || undefined,
    customerId: values.customerId,
    ownerId: values.ownerId,
    hasSpareKey: values.hasSpareKey,
    intakeAt: values.intakeAt,
    outstationPickupAllowance: Number(values.outstationPickupAllowance ?? 0),
    outstationPickupScheduledAt: values.outstationPickupScheduledAt,
    outstationPickupBookingSlip: values.outstationPickupBookingSlip?.trim() || undefined
  };
}

export async function createCustomer(customer: Customer): Promise<Customer> {
  return request<Customer>("/api/customers", {
    method: "POST",
    body: JSON.stringify(customer)
  });
}

export async function updateCustomer(customer: Customer): Promise<Customer> {
  return request<Customer>(`/api/customers/${customer.id}`, {
    method: "PUT",
    body: JSON.stringify(customer)
  });
}

export async function createOwner(owner: Owner): Promise<Owner> {
  return request<Owner>("/api/owners", {
    method: "POST",
    body: JSON.stringify(owner)
  });
}

export async function updateOwner(owner: Owner): Promise<Owner> {
  return request<Owner>(`/api/owners/${owner.id}`, {
    method: "PUT",
    body: JSON.stringify(owner)
  });
}

export async function createPurchaseInvoice(invoice: PurchaseInvoice): Promise<PurchaseInvoice> {
  return request<PurchaseInvoice>("/api/purchase-invoices", {
    method: "POST",
    body: JSON.stringify(invoice)
  });
}

export async function updatePurchaseInvoice(invoice: PurchaseInvoice): Promise<PurchaseInvoice> {
  return request<PurchaseInvoice>(`/api/purchase-invoices/${invoice.id}`, {
    method: "PUT",
    body: JSON.stringify(invoice)
  });
}

export async function generatePurchaseInvoice(vehicleId: string, input: GeneratePurchaseInvoiceInput): Promise<PurchaseInvoice> {
  return request<PurchaseInvoice>(`/api/vehicles/${vehicleId}/purchase-invoice/generate`, {
    method: "POST",
    body: JSON.stringify(input)
  });
}

export async function createPurchaseInvoiceRevision(invoiceId: string, input: CreatePurchaseInvoiceRevisionInput): Promise<PurchaseInvoice> {
  return request<PurchaseInvoice>(`/api/purchase-invoices/${invoiceId}/revisions`, {
    method: "POST",
    body: JSON.stringify(input)
  });
}

export async function getPurchaseInvoiceRevisions(invoiceId: string): Promise<PurchaseInvoiceRevision[]> {
  return request<PurchaseInvoiceRevision[]>(`/api/purchase-invoices/${invoiceId}/revisions`);
}

export function purchaseInvoiceRevisionContentUrl(invoiceId: string, revisionNumber: number) {
  return `${apiBaseUrl}/api/purchase-invoices/${invoiceId}/revisions/${revisionNumber}/content`;
}

export async function getPurchaseInvoiceRevisionContent(invoiceId: string, revisionNumber: number): Promise<Blob> {
  return getProtectedFileContent(purchaseInvoiceRevisionContentUrl(invoiceId, revisionNumber), "Unable to download purchase invoice PDF");
}

export async function confirmPurchaseInvoiceAccounting(invoiceId: string, expectedRevision?: number): Promise<PurchaseInvoice> {
  const confirmationPath = `/api/purchase-invoices/${invoiceId}/confirm-accounting`;
  const suffix = expectedRevision === undefined ? "" : `?expectedRevision=${encodeURIComponent(String(expectedRevision))}`;
  return request<PurchaseInvoice>(`${confirmationPath}${suffix}`, { method: "POST" });
}

export async function recordPurchaseInvoiceAutoCountKey(invoiceId: string, input: RecordAutoCountKeyInput): Promise<PurchaseInvoice> {
  return request<PurchaseInvoice>(`/api/purchase-invoices/${invoiceId}/record-autocount`, {
    method: "POST",
    body: JSON.stringify(input)
  });
}

export function customerFromLead(lead: Lead, id: string): Customer {
  return {
    id,
    name: lead.customerName,
    phone: lead.phone,
    notes: lead.message ? `Lead enquiry: ${lead.message}` : undefined
  };
}

export function customerSelectLabel(customer: Customer) {
  return [customer.name, customer.phone, customer.icNumber, customer.address].filter(Boolean).join(" / ");
}

export async function createSupplierInvoice(invoice: SupplierInvoice): Promise<SupplierInvoice> {
  return request<SupplierInvoice>("/api/supplier-invoices", {
    method: "POST",
    body: JSON.stringify(invoice)
  });
}

export async function updateSupplierInvoice(invoice: SupplierInvoice, expected?: SupplierInvoice): Promise<SupplierInvoice> {
  return request<SupplierInvoice>(`/api/supplier-invoices/${invoice.id}`, {
    method: "PUT",
    headers: expected ? { "X-Expected-Supplier-Invoice": encodeURIComponent(JSON.stringify(expected)) } : undefined,
    body: JSON.stringify(invoice)
  });
}

export async function createSupplier(supplier: Supplier): Promise<Supplier> {
  return request<Supplier>("/api/supplier-master", { method: "POST", body: JSON.stringify(supplier) });
}

export async function updateSupplier(supplier: Supplier): Promise<Supplier> {
  return request<Supplier>(`/api/supplier-master/${supplier.id}`, { method: "PUT", body: JSON.stringify(supplier) });
}

export async function createRepair(repair: RepairJob): Promise<RepairJob> {
  return request<RepairJob>("/api/repairs", {
    method: "POST",
    body: JSON.stringify(repair)
  });
}

export async function updateRepair(repair: RepairJob): Promise<RepairJob> {
  return request<RepairJob>(`/api/repairs/${repair.id}`, {
    method: "PUT",
    body: JSON.stringify(repair)
  });
}

export async function createRepairWithReceipt(requestBody: CreateRepairWithReceiptRequest): Promise<CreateRepairWithReceiptResponse> {
  return request<CreateRepairWithReceiptResponse>("/api/repairs/from-receipt", {
    method: "POST",
    body: JSON.stringify(requestBody)
  });
}

export async function createRepairReceiptBatch(batch: RepairReceiptBatchInput, files: File[]): Promise<RepairReceiptBatchResponse> {
  const formData = new FormData();
  formData.append("batch", JSON.stringify(batch));
  files.forEach((file) => formData.append("files", file));
  const response = await fetch(`${apiBaseUrl}/api/repairs/receipt-batch`, {
    method: "POST",
    credentials: "include",
    body: formData
  });
  if (!response.ok) {
    throw new Error(await responseErrorMessage(response, `Unable to save repair receipts (${response.status})`));
  }
  return parseOptionalJson<RepairReceiptBatchResponse>(response);
}

export function extractRepairReceipt(file: File, onProgress?: UploadProgressHandler) {
  return uploadFileWithProgress<OcrReviewedResult & { warnings?: string[]; ocrPreviewToken?: string }>("/api/repairs/receipt-batch/ocr", file, onProgress);
}

export async function isRepairReceiptReferenceAvailable(supplierId: string, invoiceNumber: string, allocationCount: number) {
  const query = new URLSearchParams({ supplierId, invoiceNumber, allocationCount: String(allocationCount) });
  const result = await request<{ available: boolean }>(`/api/repairs/receipt-batch/availability?${query}`);
  return result.available;
}

export async function approveRepair(repairId: string, notes?: string, expectedCost?: number): Promise<RepairJob> {
  return request<RepairJob>(`/api/repairs/${repairId}/approval`, {
    method: "POST",
    body: JSON.stringify({ notes: notes?.trim() || undefined, expectedCost })
  });
}

export type RepairReviewRow = {
  needsReview: boolean;
  id: string;
  repairId?: string;
  supplierInvoiceId?: string;
  vehicleId: string;
  plateNumber: string;
  invoiceNumber?: string;
  supplierName?: string;
  receiptDate?: string;
  amount: number;
  status: "Submitted" | "Approved" | "Paid" | "Rejected";
};

export const getRepairReview = () => request<RepairReviewRow[]>("/api/repair-review");
export const rejectRepair = (id: string) => request<RepairJob>(`/api/repairs/${id}/reject`, { method: "POST", body: JSON.stringify({}) });
export const recordRepairPayment = (id: string, paidAt: string, expectedAmount: number) => request<void>(`/api/repair-review/${id}/paid`, { method: "POST", body: JSON.stringify({ paidAt, expectedAmount }) });

export async function confirmRepairReceipt(repairId: string, receipt: ConfirmRepairReceiptRequest) {
  return request(`/api/repairs/${repairId}/receipts/confirm`, {
    method: "POST",
    body: JSON.stringify(receipt)
  });
}

export async function getRepairReceipts(repairId: string): Promise<RepairReceiptWithItems[]> {
  return request<RepairReceiptWithItems[]>(`/api/repairs/${repairId}/receipts`);
}

export async function getRepairReceiptList(repairId: string): Promise<RepairReceiptListItem[]> {
  return request<RepairReceiptListItem[]>(`/api/repairs/${encodeURIComponent(repairId)}/receipt-list`);
}

export async function createLoan(loan: LoanApplication): Promise<LoanApplication> {
  return request<LoanApplication>("/api/loans", {
    method: "POST",
    body: JSON.stringify(loan)
  });
}

export async function takeLoan(loanId: string): Promise<LoanApplication> {
  return request<LoanApplication>(`/api/loans/${loanId}/take`, {
    method: "POST"
  });
}

export async function getLoanBankOptions(loanId: string): Promise<LoanBankOption[]> {
  return request<LoanBankOption[]>(`/api/loans/${loanId}/banks`);
}

export type LoanBankOptionInput = Omit<LoanBankOption, "id" | "createdAt" | "updatedAt" | "status" | "submittedAt" | "rejectionReason" | "louDocumentId" | "editedLouDocumentId">;

export async function createLoanBankOption(loanId: string, option: LoanBankOptionInput): Promise<LoanBankOption> {
  return request<LoanBankOption>(`/api/loans/${loanId}/banks`, { method: "POST", body: JSON.stringify(option) });
}

export async function updateLoanBankOption(option: LoanBankOption): Promise<LoanBankOption> {
  return request<LoanBankOption>(`/api/loans/${option.loanApplicationId}/banks/${option.id}`, { method: "PUT", body: JSON.stringify(option) });
}

export async function saveReviewedLoanLou(
  loanId: string,
  documentId: string,
  values: Record<string, string | number | undefined>,
  bankOptionId?: string,
  useAsFinal = false
): Promise<LoanBankOption> {
  return request<LoanBankOption>(`/api/loans/${loanId}/banks/from-document/${documentId}`, {
    method: "POST",
    body: JSON.stringify({
      bankOptionId,
      useAsFinal,
      requireCompleteTerms: true,
      bankName: values.loanBank,
      loanAmount: values.loanAmount,
      interestRate: values.interestRate,
      tenureMonths: values.loanTenureMonths,
      terms: values.loanTerms
    })
  });
}

export async function submitLoanBank(option: LoanBankOption): Promise<LoanBankOption> {
  return request<LoanBankOption>(`/api/loans/${option.loanApplicationId}/banks/${option.id}/submit`, { method: "POST" });
}

export function getLoanBankLouFiles(loanId: string, bankId: string) {
  return request<LoanBankLouFile[]>(`/api/loans/${loanId}/banks/${bankId}/lous`);
}

export function reviewLoanBankLouFile(loanId: string, bankId: string, documentId: string, terms: LoanLouTerms) {
  return request<LoanBankLouFile>(`/api/loans/${loanId}/banks/${bankId}/lous/${documentId}/review`, { method: "POST", body: JSON.stringify(terms) });
}

export function finalizeLoanBankLouFile(loanId: string, bankId: string, file: LoanBankLouFile) {
  return request<LoanApplication>(`/api/loans/${loanId}/banks/${bankId}/lous/${file.documentId}/finalize`, { method: "POST", body: JSON.stringify({ expectedReviewedAt: file.reviewedAt }) });
}

export async function rejectLoanBank(option: LoanBankOption, rejectionReason: string): Promise<LoanBankOption> {
  return request<LoanBankOption>(`/api/loans/${option.loanApplicationId}/banks/${option.id}/reject`, { method: "POST", body: JSON.stringify({ rejectionReason }) });
}

export async function approveLoanBank(option: LoanBankOption): Promise<LoanBankOption> {
  return request<LoanBankOption>(`/api/loans/${option.loanApplicationId}/banks/${option.id}/approve`, { method: "POST" });
}

export async function selectFinalLoanBank(option: LoanBankOption): Promise<LoanBankOption> {
  return request<LoanBankOption>(`/api/loans/${option.loanApplicationId}/banks/${option.id}/select-final`, { method: "POST" });
}

export type LoanBuyerIntakeInput = {
  vehicleId: string;
  cashBuyer: boolean;
  customerId?: string;
  name?: string;
  icNumber?: string;
  phone?: string;
  address?: string;
  email?: string;
  finalSellingPrice?: number;
  tradeInPlateNumber?: string;
  identityCardDocumentId?: string;
  newLoanId?: string;
};

export type LoanBuyerIntakeVehicleOption = Pick<Vehicle, "id" | "plateNumber" | "year" | "make" | "model">;

export async function getEligibleLoanBuyerVehicles(): Promise<LoanBuyerIntakeVehicleOption[]> {
  return request<LoanBuyerIntakeVehicleOption[]>("/api/loans/intake/eligible-vehicles");
}

export async function createLoanBuyerIntake(input: LoanBuyerIntakeInput, identityCard?: File): Promise<{ customer: Customer; loan?: LoanApplication }> {
  const body = new FormData();
  body.append("input", JSON.stringify(input));
  if (identityCard) body.append("identityCard", identityCard);
  const response = await fetch(`${apiBaseUrl}/api/loans/intake`, { method: "POST", credentials: "include", body });
  if (!response.ok) {
    if (response.status === 401) notifySessionExpired();
    throw new Error(await responseErrorMessage(response, "Unable to save buyer details."));
  }
  return parseOptionalJson<{ customer: Customer; loan?: LoanApplication }>(response);
}

export async function createDelivery(delivery: DeliverySchedule): Promise<DeliverySchedule> {
  return request<DeliverySchedule>("/api/deliveries", {
    method: "POST",
    body: JSON.stringify(delivery)
  });
}

export async function createPayment(payment: PaymentRecord): Promise<PaymentRecord> {
  return request<PaymentRecord>("/api/payments", {
    method: "POST",
    body: JSON.stringify(payment)
  });
}

export function recordLoanAgreementSigningDate(loanId: string, agreementSignedAt: string, reason: string): Promise<LoanApplication> {
  return request<LoanApplication>(`/api/loans/${encodeURIComponent(loanId)}/agreement-signing-date`, {
    method: "POST", body: JSON.stringify({ agreementSignedAt, reason })
  });
}

export async function decideLoan(loanId: string, status: LoanDecisionStatus, rejectionReason?: string): Promise<LoanApplication> {
  return request<LoanApplication>(`/api/loans/${loanId}/decision`, {
    method: "POST",
    body: JSON.stringify({ status, rejectionReason })
  });
}

export async function createFinanceSale(input: FinanceSaleInput): Promise<PaymentRecord> {
  return request<PaymentRecord>("/api/payments/finance-sale", {
    method: "POST",
    body: JSON.stringify(input)
  });
}

export async function createStaffUser(user: CreateStaffUserRequest): Promise<StaffUser> {
  return request<StaffUser>("/api/admin/users", {
    method: "POST",
    body: JSON.stringify(user)
  });
}

export async function updateStaffUser(userId: string, requestBody: UpdateStaffUserRequest): Promise<StaffUser> {
  return request<StaffUser>(`/api/admin/users/${userId}`, {
    method: "PUT",
    body: JSON.stringify(requestBody)
  });
}

export async function resetStaffUserPassword(userId: string, requestBody: ResetStaffPasswordRequest): Promise<StaffUser> {
  return request<StaffUser>(`/api/admin/users/${userId}/password`, {
    method: "PUT",
    body: JSON.stringify(requestBody)
  });
}

export async function updateStaffUserStatus(userId: string, requestBody: UpdateStaffUserStatusRequest): Promise<StaffUser> {
  return request<StaffUser>(`/api/admin/users/${userId}/status`, {
    method: "PUT",
    body: JSON.stringify(requestBody)
  });
}

export async function updateStaffUserRoles(userId: string, roles: StaffRole[]): Promise<StaffUser> {
  return request<StaffUser>(`/api/admin/users/${userId}/roles`, {
    method: "PUT",
    body: JSON.stringify({ roles } satisfies UpdateStaffUserRolesRequest)
  });
}

export async function updateStaffBrokerGrade(userId: string, brokerGrade: BrokerGrade | null): Promise<StaffUser> {
  return request<StaffUser>(`/api/admin/users/${encodeURIComponent(userId)}/broker-grade`, {
    method: "PUT",
    body: JSON.stringify({ brokerGrade })
  });
}

export async function updateLoan(loan: LoanApplication): Promise<LoanApplication> {
  return request<LoanApplication>(`/api/loans/${loan.id}`, {
    method: "PUT",
    body: JSON.stringify(loan)
  });
}

export async function updateLead(lead: Lead): Promise<Lead> {
  return request<Lead>(`/api/leads/${lead.id}`, {
    method: "PUT",
    body: JSON.stringify(lead)
  });
}

export async function linkLeadVehicle(id: string, vehicleId: string): Promise<Lead> {
  return request<Lead>(`/api/leads/${id}/vehicle/${vehicleId}`, { method: "POST" });
}

export async function updateDelivery(delivery: DeliverySchedule): Promise<DeliverySchedule> {
  return request<DeliverySchedule>(`/api/deliveries/${delivery.id}`, {
    method: "PUT",
    body: JSON.stringify(delivery)
  });
}

export async function releaseDelivery(deliveryId: string): Promise<DeliverySchedule> {
  return request<DeliverySchedule>(`/api/deliveries/${deliveryId}/release`, {
    method: "POST"
  });
}

export async function cancelDelivery(deliveryId: string, reason: string): Promise<DeliverySchedule> {
  return request<DeliverySchedule>(`/api/deliveries/${deliveryId}/cancel`, {
    method: "POST",
    body: JSON.stringify({ reason })
  });
}

export async function requestDeliveryInvoiceUpdate(deliveryId: string, reason: string): Promise<DeliverySchedule> {
  return request<DeliverySchedule>(`/api/deliveries/${deliveryId}/request-invoice-update`, {
    method: "POST",
    body: JSON.stringify({ reason })
  });
}

export async function correctDeliveryBuyer(deliveryId: string, customerId: string, reason: string): Promise<DeliverySchedule> {
  return request<DeliverySchedule>(`/api/deliveries/${deliveryId}/correct-buyer`, {
    method: "POST",
    body: JSON.stringify({ customerId, reason })
  });
}

export async function getDeliveryInvoiceUpdateRequests(): Promise<DeliveryInvoiceUpdateRequestItem[]> {
  return request<DeliveryInvoiceUpdateRequestItem[]>("/api/deliveries/invoice-update-requests");
}

export async function resolveDeliveryInvoiceUpdate(deliveryId: string): Promise<{ id: string; resolvedAt: string }> {
  return request<{ id: string; resolvedAt: string }>(`/api/deliveries/${deliveryId}/resolve-invoice-update`, {
    method: "POST"
  });
}

export async function updatePayment(payment: PaymentRecord): Promise<PaymentRecord> {
  return request<PaymentRecord>(`/api/payments/${payment.id}`, {
    method: "PUT",
    body: JSON.stringify(payment)
  });
}

export async function approvePaymentManagementReview(paymentId: string): Promise<PaymentRecord> {
  return request<PaymentRecord>(`/api/payments/${paymentId}/management-review`, {
    method: "POST"
  });
}

export async function approveNettPriceOverride(paymentId: string): Promise<PaymentRecord> {
  return request<PaymentRecord>(`/api/payments/${paymentId}/nett-price-override/approve`, { method: "POST" });
}

export async function issueFinanceInvoice(paymentId: string): Promise<PaymentRecord> {
  return request<PaymentRecord>(`/api/payments/${paymentId}/invoice`, { method: "POST" });
}

export function getTradeInCreditOptions(paymentId: string, signal?: AbortSignal): Promise<TradeInCreditOption[]> {
  return request<TradeInCreditOption[]>(`/api/payments/${encodeURIComponent(paymentId)}/trade-in-options`, { signal }, "Unable to load eligible trade-in vehicles");
}

export async function createCollection(paymentId: string, input: CollectionCreateInput): Promise<PaymentRecord> {
  return request<PaymentRecord>(`/api/payments/${paymentId}/collections`, {
    method: "POST",
    body: JSON.stringify(input)
  });
}

export async function updateCollectionFinancingStatus(collectionId: string, status: FinancingStatus): Promise<PaymentRecord> {
  return request<PaymentRecord>(`/api/collection-transactions/${collectionId}/financing-status`, {
    method: "POST",
    body: JSON.stringify({ status })
  });
}

export async function reconcileCollection(collectionId: string): Promise<PaymentRecord> {
  return request<PaymentRecord>(`/api/collection-transactions/${collectionId}/reconcile`, { method: "POST" });
}

export async function reverseCollection(collectionId: string, reason: string): Promise<PaymentRecord> {
  return request<PaymentRecord>(`/api/collection-transactions/${collectionId}/reverse`, {
    method: "POST",
    body: JSON.stringify({ reason })
  });
}

export function collectionOfficialReceiptContentUrl(collectionId: string) {
  return `${apiBaseUrl}/api/collection-transactions/${collectionId}/official-receipt/content`;
}

export function financeInvoiceContentUrl(invoiceId: string) {
  return `${apiBaseUrl}/api/finance-invoices/${invoiceId}/content`;
}

export function paymentVoucherPdfUrl(voucherId: string) {
  return `${apiBaseUrl}/api/payment-vouchers/${voucherId}/pdf`;
}

export async function updateOcrUsageLimit(requestBody: UpdateAiServiceLimitRequest): Promise<AiUsageLimitSnapshot> {
  return request<AiUsageLimitSnapshot>("/api/admin/ai-limits/ocr", {
    method: "PUT",
    body: JSON.stringify(requestBody)
  });
}

export async function createVehicleCatalogModel(model: VehicleCatalogModelInput): Promise<VehicleCatalogModel> {
  return request<VehicleCatalogModel>("/api/vehicle-catalog/models", {
    method: "POST",
    body: JSON.stringify(model)
  });
}

export async function updateVehicleCatalogModel(id: string, model: VehicleCatalogModelInput): Promise<VehicleCatalogModel> {
  return request<VehicleCatalogModel>(`/api/vehicle-catalog/models/${id}`, {
    method: "PUT",
    body: JSON.stringify(model)
  });
}

export async function createCashHandover(paymentRecordId: string, amount: number, notes?: string, idempotencyKey?: string): Promise<CashHandover> {
  return request<CashHandover>("/api/cash-handovers", {
    method: "POST",
    body: JSON.stringify({ paymentRecordId, amount, notes, idempotencyKey })
  });
}

export async function requestCashHandover(id: string): Promise<CashHandover> {
  return request<CashHandover>(`/api/cash-handovers/${id}/request-handover`, { method: "POST" });
}

export async function recordCashHandover(id: string): Promise<CashHandover> {
  return request<CashHandover>(`/api/cash-handovers/${id}/hand-over`, { method: "POST" });
}

export async function acceptCashHandover(id: string): Promise<CashHandover> {
  return request<CashHandover>(`/api/cash-handovers/${id}/accept`, { method: "POST" });
}

export async function rejectCashHandover(id: string, reason: string): Promise<CashHandover> {
  return request<CashHandover>(`/api/cash-handovers/${id}/reject`, {
    method: "POST",
    body: JSON.stringify({ reason })
  });
}

export async function createSettlementReminder(reminder: SettlementCreateInput): Promise<SettlementReminder> {
  return request<SettlementReminder>("/api/settlement-reminders", {
    method: "POST",
    body: JSON.stringify(reminder)
  });
}

export async function updateSettlementReminder(reminder: SettlementUpdateInput): Promise<SettlementReminder> {
  return request<SettlementReminder>(`/api/settlement-reminders/${reminder.id}`, {
    method: "PUT",
    body: JSON.stringify(reminder)
  });
}

export async function createDailySpend(spend: DailySpend): Promise<DailySpend> {
  return request<DailySpend>("/api/daily-spends", {
    method: "POST",
    body: JSON.stringify(spend)
  });
}

export async function updateDailySpend(spend: DailySpend): Promise<DailySpend> {
  return request<DailySpend>(`/api/daily-spends/${spend.id}`, {
    method: "PUT",
    body: JSON.stringify(spend)
  });
}

export async function createBrokerCommission(commission: BrokerCommission): Promise<BrokerCommission> {
  return request<BrokerCommission>("/api/broker-commissions", {
    method: "POST",
    body: JSON.stringify(commission)
  });
}

export async function updateBrokerCommission(commission: BrokerCommission): Promise<BrokerCommission> {
  return request<BrokerCommission>(`/api/broker-commissions/${commission.id}`, {
    method: "PUT",
    body: JSON.stringify(commission)
  });
}

export async function createDebtRecovery(debt: DebtRecoveryCase): Promise<DebtRecoveryCase> {
  return request<DebtRecoveryCase>("/api/debt-recoveries", {
    method: "POST",
    body: JSON.stringify(debt)
  });
}

export async function updateDebtRecovery(debt: DebtRecoveryCase, unlinkPaymentRecord = false): Promise<DebtRecoveryCase> {
  const path = `/api/debt-recoveries/${debt.id}`;
  return request<DebtRecoveryCase>(unlinkPaymentRecord ? `${path}?unlinkPaymentRecord=true` : path, {
    method: "PUT",
    body: JSON.stringify(debt)
  });
}

export async function createPaymentVoucher(voucher: PaymentVoucher): Promise<PaymentVoucher> {
  return request<PaymentVoucher>("/api/payment-vouchers", {
    method: "POST",
    body: JSON.stringify(voucher)
  });
}

export async function updatePaymentVoucher(voucher: PaymentVoucher): Promise<PaymentVoucher> {
  return request<PaymentVoucher>(`/api/payment-vouchers/${voucher.id}`, {
    method: "PUT",
    body: JSON.stringify(voucher)
  });
}

export async function approvePaymentVoucher(voucherId: string): Promise<PaymentVoucher> {
  return request<PaymentVoucher>(`/api/payment-vouchers/${voucherId}/approve`, { method: "POST" });
}

export function classifyVoucherSellerPayment(voucherId: string, input: { paysVehicleSeller: boolean; reason: string }): Promise<PaymentVoucher> {
  return request<PaymentVoucher>(`/api/payment-vouchers/${encodeURIComponent(voucherId)}/classify-seller-payment`, {
    method: "POST",
    body: JSON.stringify(input)
  });
}

export async function markPaymentVoucherPaid(voucherId: string, paymentEvidenceReference: string): Promise<PaymentVoucher> {
  return request<PaymentVoucher>(`/api/payment-vouchers/${voucherId}/mark-paid`, {
    method: "POST",
    body: JSON.stringify({ paymentEvidenceReference })
  });
}

export async function getVehicleDocuments(vehicleId: string): Promise<VehicleDocument[]> {
  try {
    const response = await fetch(`${apiBaseUrl}/api/vehicles/${vehicleId}/documents`, { credentials: "include" });
    if (response.ok) return response.json();
  } catch {
    return [];
  }
  return [];
}

export async function getVehicleDocumentsStrict(vehicleId: string, errorMessage = "Unable to load finance evidence"): Promise<VehicleDocument[]> {
  return request<VehicleDocument[]>(`/api/vehicles/${vehicleId}/documents`, {}, errorMessage);
}

export async function deleteLoanDocument(vehicleId: string, documentId: string): Promise<void> {
  await request<void>(`/api/vehicles/${vehicleId}/loan-documents/${documentId}`, { method: "DELETE" }, "Unable to remove loan document");
}

export async function getVehicleOcrJobs(vehicleId: string): Promise<VehicleOcrJob[]> {
  try {
    const response = await fetch(`${apiBaseUrl}/api/vehicles/${vehicleId}/ocr-jobs`, { credentials: "include" });
    if (response.ok) return response.json();
  } catch {
    return [];
  }
  return [];
}

export async function updateSettlementStatus(input: SettlementStatusInput): Promise<SettlementReminder> {
  return request(`/api/settlement-reminders/${input.id}/status`, { method: "POST", body: JSON.stringify(input) });
}

export async function getVehicleOcrJobsStrict(vehicleId: string): Promise<VehicleOcrJob[]> {
  return request<VehicleOcrJob[]>(`/api/vehicles/${vehicleId}/ocr-jobs`, {}, "Unable to load OCR review history");
}

export async function getStockMovements(vehicleId: string): Promise<StockMovement[]> {
  try {
    const response = await fetch(`${apiBaseUrl}/api/vehicles/${vehicleId}/stock-movements`, { credentials: "include" });
    if (response.ok) return response.json();
  } catch {
    return [];
  }
  return [];
}

export async function getVehiclePhotos(vehicleId: string): Promise<VehiclePhoto[]> {
  try {
    const response = await fetch(`${apiBaseUrl}/api/vehicles/${vehicleId}/photos`, { credentials: "include" });
    if (response.ok) return response.json();
  } catch {
    return [];
  }
  return [];
}

export async function getVehiclePhotosStrict(vehicleId: string): Promise<VehiclePhoto[]> {
  return request<VehiclePhoto[]>(`/api/vehicles/${vehicleId}/photos`, {}, "Unable to load vehicle photos");
}

export function vehicleDocumentContentUrl(vehicleId: string, documentId: string) {
  return `${apiBaseUrl}/api/vehicles/${vehicleId}/documents/${documentId}/content`;
}

export async function getVehicleDocumentContent(vehicleId: string, documentId: string): Promise<Blob> {
  return getProtectedFileContent(vehicleDocumentContentUrl(vehicleId, documentId), "Unable to load document preview");
}

export function officialReceiptContentUrl(cashHandoverId: string) {
  return `${apiBaseUrl}/api/cash-handovers/${cashHandoverId}/official-receipt/content`;
}

export function vehiclePhotoContentUrl(vehicleId: string, photoId: string) {
  return `${apiBaseUrl}/api/vehicles/${vehicleId}/photos/${photoId}/content`;
}

export async function uploadVehiclePhoto(vehicleId: string, file: File) {
  return uploadFile(`/api/vehicles/${vehicleId}/photos`, file, {
    isRepresentativeImage: "false"
  });
}

export async function deleteVehiclePhoto(vehicleId: string, photoId: string): Promise<void> {
  await request<void>(`/api/vehicles/${vehicleId}/photos/${photoId}`, { method: "DELETE" }, "Unable to delete vehicle photo");
}

export async function reorderVehiclePhotos(vehicleId: string, photoIds: string[]): Promise<void> {
  await request<void>(`/api/vehicles/${vehicleId}/photos/order`, {
    method: "PUT",
    body: JSON.stringify({ photoIds })
  }, "Unable to save vehicle photo order");
}

export async function uploadVehicleDocument(vehicleId: string, file: File, category: DocumentCategory, owner?: DocumentUploadOwner): Promise<VehicleDocument> {
  return uploadFile<VehicleDocument>(documentUploadPath(vehicleId, category, owner), file);
}

export async function uploadVehicleDocumentWithProgress(vehicleId: string, file: File, category: DocumentCategory, onProgress?: UploadProgressHandler, owner?: DocumentUploadOwner): Promise<VehicleDocument> {
  return uploadFileWithProgress<VehicleDocument>(documentUploadPath(vehicleId, category, owner), file, onProgress);
}

export async function previewOwnerIdentityCard(file: File, onProgress?: UploadProgressHandler): Promise<OwnerIdentityCardPreview> {
  return uploadFileWithProgress<OwnerIdentityCardPreview>("/api/owner-intakes/identity-card-preview", file, onProgress);
}

export async function previewVehicleIntakeVoc(file: File, onProgress?: UploadProgressHandler): Promise<VehicleIntakeVocPreview> {
  return uploadFileWithProgress<VehicleIntakeVocPreview>("/api/vehicle-intakes/voc-preview", file, onProgress);
}

function documentUploadPath(vehicleId: string, category: DocumentCategory, owner?: DocumentUploadOwner) {
  const query = new URLSearchParams({ category });
  if (owner?.ownershipType) query.set("ownershipType", owner.ownershipType);
  if (owner?.customerId) query.set("customerId", owner.customerId);
  if (owner?.ownerId) query.set("ownerId", owner.ownerId);
  if (owner?.repairJobId) query.set("repairJobId", owner.repairJobId);
  if (owner?.paymentRecordId) query.set("paymentRecordId", owner.paymentRecordId);
  if (owner?.collectionTransactionId) query.set("collectionTransactionId", owner.collectionTransactionId);
  if (owner?.deliveryScheduleId) query.set("deliveryScheduleId", owner.deliveryScheduleId);
  if (owner?.inspectionId) query.set("inspectionId", owner.inspectionId);
  if (owner?.loanApplicationId) query.set("loanApplicationId", owner.loanApplicationId);
  if (owner?.loanBankOptionId) query.set("loanBankOptionId", owner.loanBankOptionId);
  if (owner?.louPreview) query.set("louPreview", "true");
  if (owner?.louEdited) query.set("louEdited", "true");
  return `/api/vehicles/${vehicleId}/documents?${query.toString()}`;
}

export async function startOcrJob(documentId: string): Promise<OcrJob> {
  return request<OcrJob>(`/api/documents/${documentId}/ocr-jobs`, { method: "POST" });
}

export async function getOcrJob(jobId: string): Promise<OcrJob> {
  return request<OcrJob>(`/api/ocr-jobs/${jobId}`);
}

export async function reviewOcrJob(jobId: string, result: OcrReviewedResult, notes?: string): Promise<OcrJob> {
  return request<OcrJob>(`/api/ocr-jobs/${jobId}/review`, {
    method: "PUT",
    body: JSON.stringify({ result, notes })
  });
}

export async function request<T = unknown>(path: string, init: RequestInit = {}, errorMessage = `Request failed with status`): Promise<T> {
  const headers = {
    ...(init.body && !(init.body instanceof FormData) ? { "Content-Type": "application/json" } : {}),
    ...init.headers
  };
  const response = await fetch(`${apiBaseUrl}${path}`, {
    ...init,
    credentials: "include",
    ...(Object.keys(headers).length ? { headers } : {})
  });

  if (!response.ok) {
    const authPath = path.split("?")[0];
    throw new Error(await responseErrorMessage(response, `${errorMessage} (${response.status})`, authPath === "/api/auth/login" || authPath === "/api/auth/me"));
  }

  return parseOptionalJson<T>(response);
}

async function requestBlob(path: string, errorMessage = "Request failed with status"): Promise<Blob> {
  const response = await fetch(`${apiBaseUrl}${path}`, { credentials: "include" });
  if (!response.ok) {
    throw new Error(await responseErrorMessage(response, `${errorMessage} (${response.status})`));
  }

  return response.blob();
}

export async function getProtectedFileContent(url: string, errorMessage = "Unable to load file preview"): Promise<Blob> {
  const response = await fetch(url, { credentials: "include" });
  if (!response.ok) {
    throw new Error(await responseErrorMessage(response, `${errorMessage} (${response.status})`));
  }

  return response.blob();
}

export async function getProtectedFileDownload(url: string, errorMessage = "Unable to download file"): Promise<{ blob: Blob; fileName?: string }> {
  const response = await fetch(url, { credentials: "include" });
  if (!response.ok) {
    throw new Error(await responseErrorMessage(response, `${errorMessage} (${response.status})`));
  }

  const disposition = response.headers.get("Content-Disposition") ?? "";
  const plainName = /(?:^|;)\s*filename\s*=\s*(?:"([^"]*)"|([^;]*))/i.exec(disposition);
  const encodedName = /(?:^|;)\s*filename\*\s*=\s*(?:UTF-8'[^']*')?([^;]+)/i.exec(disposition);
  let fileName = plainName?.[1] ?? plainName?.[2];
  if (encodedName) {
    try {
      fileName = decodeURIComponent(encodedName[1].trim().replace(/^"|"$/g, ""));
    } catch {
      // Keep the ordinary filename when the server's encoded value is malformed.
    }
  }
  fileName = fileName?.replace(/[\u0000-\u001f\u007f/\\]/g, "").trim() || undefined;
  return { blob: await response.blob(), fileName };
}

async function requestWithNetworkFallback<T = unknown>(
  path: string,
  init: RequestInit = {},
  fallback: T,
  errorMessage = `Request failed with status`
): Promise<T> {
  const headers = {
    ...(init.body && !(init.body instanceof FormData) ? { "Content-Type": "application/json" } : {}),
    ...init.headers
  };
  let response: Response | null = null;

  try {
    response = await fetch(`${apiBaseUrl}${path}`, {
      ...init,
      credentials: "include",
      ...(Object.keys(headers).length ? { headers } : {})
    });

    if (response.ok) {
      return parseOptionalJson<T>(response);
    }

    if (response.status === 404) {
      return fallback;
    }
  } catch {
    return fallback;
  }

  throw new Error(await responseErrorMessage(response, `${errorMessage} (${response.status})`));
}

async function uploadFile<T = unknown>(path: string, file: File, fields?: Record<string, string>): Promise<T> {
  const formData = new FormData();
  formData.append("file", file);
  Object.entries(fields ?? {}).forEach(([name, value]) => formData.append(name, value));
  const response = await fetch(`${apiBaseUrl}${path}`, {
    method: "POST",
    credentials: "include",
    body: formData
  });

  if (!response.ok) {
    throw new Error(await responseErrorMessage(response, `Upload failed with status ${response.status}`));
  }

  return parseOptionalJson<T>(response);
}

async function uploadFileWithProgress<T = unknown>(path: string, file: File, onProgress?: UploadProgressHandler): Promise<T> {
  const formData = new FormData();
  formData.append("file", file);

  return new Promise<T>((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open("POST", `${apiBaseUrl}${path}`);
    xhr.withCredentials = true;
    xhr.upload.onprogress = (event) => {
      if (event.lengthComputable) {
        onProgress?.(Math.round((event.loaded / event.total) * 100));
      }
    };
    xhr.onload = () => {
      if (xhr.status >= 200 && xhr.status < 300) {
        onProgress?.(100);
        resolve(xhr.responseText.trim() ? JSON.parse(xhr.responseText) as T : undefined as T);
        return;
      }
      if (xhr.status === 401) notifySessionExpired();
      const responseMessage = extractErrorMessage(xhr.responseText);
      reject(new Error(humanizeApiError(new Error(responseMessage ?? `Upload failed with status (${xhr.status})`), "Upload failed. Please check the file and try again.")));
    };
    xhr.onerror = () => reject(new Error("Upload failed. Please check the file and try again."));
    xhr.send(formData);
  });
}

async function getWithNetworkFallback<T>(path: string, fallback: T, options: { onNotFoundFallback?: boolean } = {}): Promise<T> {
  try {
    const response = await fetch(`${apiBaseUrl}${path}`, { credentials: "include" });
    if (response.ok) return response.json();
    if (response.status === 404 && options.onNotFoundFallback) return fallback;
    if (response.status === 401) {
      notifySessionExpired();
      return emptyLike(fallback);
    }
    if (response.status === 403) return emptyLike(fallback);
  } catch {
    return fallback;
  }
  return emptyLike(fallback);
}

function emptyLike<T>(value: T): T {
  return Array.isArray(value) ? ([] as T) : value;
}

async function parseOptionalJson<T>(response: Response): Promise<T> {
  const text = await response.text();
  if (!text.trim()) return undefined as T;
  return JSON.parse(text) as T;
}

async function responseErrorMessage(response: Response, fallback: string, isLoginRequest = false) {
  if (response.status === 401 && !isLoginRequest) notifySessionExpired();
  const text = await response.text();
  const extractedMessage = extractErrorMessage(text);
  if (extractedMessage) return extractedMessage;
  if (response.status === 401) {
    return isLoginRequest
      ? "Login failed. Please check your email and password."
      : "Your session could not be verified. Please sign in again.";
  }
  if (response.status === 400) {
    return `${fallback} (empty or malformed request payload).`;
  }
  return fallback;
}

function extractErrorMessage(text: string) {
  if (!text.trim()) return null;

  try {
    const body = JSON.parse(text);
    const firstError = Array.isArray(body?.errors) ? body.errors[0] : undefined;
    if (firstError?.message) return String(firstError.message);
    if (body?.message) return String(body.message);
    if (body?.detail) return String(body.detail);
    if (body?.title) return String(body.title);
    if (body?.error) return String(body.error);
    if (body?.errors && typeof body.errors === "object" && !Array.isArray(body.errors)) {
      const values = Object.values(body.errors)
        .map((value) => (Array.isArray(value) ? value[0] : value))
        .filter((value) => typeof value === "string" && value.trim());
      if (values[0]) return String(values[0]);
    }
  } catch {
    if (!/^\s*<!doctype html|^\s*<html/i.test(text)) return text.trim();
  }

  return null;
}

function fallbackSupplierInvoices(): SupplierInvoice[] {
  return [
    {
      id: "329980d0-2e38-4d8c-872e-85ae013b8275",
      vehicleId: sampleVehicle.id,
      supplierName: "ABC Spray",
      invoiceNumber: "INV-1001",
      plateNumberOnInvoice: sampleVehicle.plateNumber,
      amount: 800,
      dueDate: "2026-06-07"
    }
  ];
}

function fallbackPurchaseInvoices(): PurchaseInvoice[] {
  return [
    {
      id: "1c8ff681-b827-41a8-8358-c05bdfbe8f18",
      vehicleId: sampleVehicle.id,
      invoiceNumber: "PI-1001",
      amount: 42000
    }
  ];
}

function fallbackLoans(): LoanApplication[] {
  return [
    {
      id: "66fa62b8-2f50-4499-9a65-3e93061bb84b",
      vehicleId: sampleVehicle.id,
      customerId: "863a9059-aac6-42f0-8616-f452c9221770",
      status: "Pending",
      louApproved: true,
      louDone: false,
      submittedAt: "2026-05-30"
    }
  ];
}

function fallbackDeliveries(): DeliverySchedule[] {
  return [
    {
      id: "e352ce93-6b76-49e3-9f91-804f99066f45",
      vehicleId: sampleVehicle.id,
      pic: "Ah Ming",
      status: "ReadyForRelease",
      scheduledDate: "2026-06-03",
      polishDone: true,
      tintedDone: true,
      washDone: false,
      documentsPrepared: true,
      inspectionDone: true,
      inspectionBookingReference: "BOOK-DEMO-1001",
      inspectionReportReference: "INSPECT-DEMO-1001",
      notificationSent: true,
      twoDayNoticeSent: true,
      insuranceHandled: true,
      insurancePolicyReference: "POL-DEMO-1001",
      insuranceExpiryDate: "2026-06-30",
      roadTaxHandled: true,
      roadTaxReceiptReference: "RT-DEMO-1001",
      roadTaxExpiryDate: "2026-06-30",
      windscreenInsuranceHandled: true,
      windscreenPolicyReference: "WS-DEMO-1001",
      windscreenInsuranceExpiryDate: "2026-06-30",
      handoverPhotoCaptured: true,
      signedHandoverReceived: true,
      customerAcknowledged: true,
      finalChecklistConfirmed: true
    }
  ];
}

function fallbackLeads(): Lead[] {
  return [
    {
      id: "1b5c8091-e3ee-4f5b-b23c-0375ea0eac1d",
      vehicleId: sampleVehicle.id,
      customerName: "Tan Wei Sheng",
      phone: "012-345 6789",
      message: "Wants to view after work in Kluang and check loan monthly payment.",
      sourcePage: "/vehicles/9f5d6f16-9bb5-46b9-bb13-e8a8b3534737?utm_source=facebook&utm_campaign=vios",
      sourceReferrer: "https://facebook.com/",
      sourceCampaign: "utm_source=facebook&utm_campaign=vios",
      status: "New",
      createdAt: "2026-05-30T00:00:00Z"
    },
    {
      id: "0ce6aef4-1b73-4b15-94ce-c3d22f6c6a35",
      vehicleId: sampleVehicle.id,
      customerName: "Nur Aisyah",
      phone: "011-2088 7721",
      message: "Asking if the Vios is still available and whether trade-in is accepted.",
      status: "Contacted",
      createdAt: "2026-05-31T03:30:00Z",
      takenByUserId: "staff-demo-sales",
      takenByName: "Jason Tan",
      takenAt: "2026-05-31T04:00:00Z"
    },
    {
      id: "de365225-747e-4d24-88b2-6ecce073c0f6",
      vehicleId: sampleVehicle.id,
      customerName: "Raj Kumar",
      phone: "016-771 9032",
      message: "Needs a low-maintenance car for daily Johor commute.",
      status: "New",
      createdAt: "2026-06-01T02:15:00Z"
    },
    {
      id: "5ca9381f-1211-4100-a3c5-e053713a4d2d",
      vehicleId: sampleVehicle.id,
      customerName: "Lim Mei Ling",
      phone: "017-662 1180",
      message: "Checking down payment, bank loan options, and viewing slot this weekend.",
      status: "New",
      createdAt: "2026-06-01T07:45:00Z"
    },
    {
      id: "f7c8b995-ddb5-4f6d-9e5d-556e4219294e",
      vehicleId: sampleVehicle.id,
      customerName: "Ahmad Faiz",
      phone: "013-904 5527",
      message: "Interested for family use; wants road tax and insurance estimate.",
      status: "Closed",
      createdAt: "2026-06-02T01:00:00Z"
    }
  ];
}

function fallbackHrStaffUsers(): StaffUser[] {
  return [
    {
      id: "staff-demo-hr",
      email: "hr@ysheng.local",
      displayName: "Mei Ling",
      roles: ["HrSalary"],
      isActive: true
    },
    {
      id: "staff-demo-sales",
      email: "sales@ysheng.local",
      displayName: "Jason Tan",
      roles: ["Sales"],
      isActive: true
    },
    {
      id: "staff-demo-delivery",
      email: "delivery@ysheng.local",
      displayName: "Ah Ming",
      roles: ["Delivery"],
      isActive: true
    }
  ];
}

function fallbackHrAttendance(): HrAttendanceRecord[] {
  return [
    {
      id: "attendance-demo-1",
      staffUserId: "staff-demo-sales",
      attendanceDate: "2026-06-06",
      checkInAt: "2026-06-06T01:03:00Z",
      checkOutAt: "2026-06-06T10:16:00Z",
      status: "Present",
      verificationMethod: "OfficeIp",
      officeNetworkLabel: "Showroom",
      notes: "Showroom duty"
    },
    {
      id: "attendance-demo-2",
      staffUserId: "staff-demo-delivery",
      attendanceDate: "2026-06-06",
      checkInAt: "2026-06-06T01:28:00Z",
      status: "Late",
      verificationMethod: "OfficeIp",
      officeNetworkLabel: "Showroom",
      notes: "JPJ runner queue"
    },
    {
      id: "attendance-demo-3",
      staffUserId: "staff-demo-hr",
      attendanceDate: "2026-06-05",
      checkInAt: "2026-06-05T00:55:00Z",
      checkOutAt: "2026-06-05T09:42:00Z",
      status: "Present",
      verificationMethod: "OfficeIp",
      officeNetworkLabel: "Showroom",
      notes: "Payroll review completed"
    }
  ];
}

function fallbackHrClockState(): { today: string; now: string } {
  const now = new Date();
  return { today: now.toISOString().slice(0, 10), now: now.toISOString() };
}



function fallbackHrBossCalendar(from: string, to: string): HrCalendarAvailability[] {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(from) || !/^\d{4}-\d{2}-\d{2}$/.test(to)) return [];

  const month = from.slice(0, 7);
  return [
    { staffUserId: "staff-demo-sales", staffName: "Jason Tan", date: `${month}-04`, status: "Unavailable" as const },
    { staffUserId: "staff-demo-delivery", staffName: "Ah Ming", date: `${month}-05`, status: "Unavailable" as const },
    { staffUserId: "staff-demo-hr", staffName: "Mei Ling", date: `${month}-05`, status: "Unavailable" as const },
    { staffUserId: "staff-demo-sales", staffName: "Jason Tan", date: `${month}-14`, status: "Unavailable" as const },
    { staffUserId: "staff-demo-delivery", staffName: "Ah Ming", date: `${month}-20`, status: "Unavailable" as const }
  ].filter((item) => item.date >= from && item.date <= to);
}

function isLocalPreviewHost(): boolean {
  if (typeof window === "undefined") return false;
  return ["localhost", "127.0.0.1"].includes(window.location.hostname.toLowerCase());
}

function fallbackHrLeaveRequests(): HrLeaveRequest[] {
  return [
    {
      id: "leave-demo-1",
      staffUserId: "staff-demo-sales",
      type: "AnnualLeave",
      status: "Pending",
      startDate: "2026-06-10",
      endDate: "2026-06-11",
      days: 2,
      reason: "Family appointment",
      createdAt: "2026-06-05T03:20:00Z"
    },
    {
      id: "leave-demo-2",
      staffUserId: "staff-demo-delivery",
      type: "MedicalLeave",
      status: "Approved",
      startDate: "2026-06-04",
      endDate: "2026-06-04",
      days: 1,
      reason: "Clinic visit",
      medicalCertificateDocumentId: "mc-demo-1",
      approvedBy: "staff-demo-hr",
      approvedAt: "2026-06-04T08:30:00Z",
      decisionNotes: "MC received",
      createdAt: "2026-06-04T02:10:00Z"
    },
    {
      id: "leave-demo-3",
      staffUserId: "staff-demo-hr",
      type: "UnpaidLeave",
      status: "Rejected",
      startDate: "2026-06-14",
      endDate: "2026-06-14",
      days: 1,
      reason: "Personal errand",
      approvedBy: "staff-demo-hr",
      approvedAt: "2026-06-05T07:10:00Z",
      decisionNotes: "Payroll closing week",
      createdAt: "2026-06-05T05:45:00Z"
    }
  ];
}

function fallbackHrLeaveBalances(): HrLeaveBalance[] {
  return [
    {
      id: "balance-demo-1",
      staffUserId: "staff-demo-sales",
      annualLeaveDays: 10,
      medicalLeaveDays: 13,
      notes: "Two AL days pending approval"
    },
    {
      id: "balance-demo-2",
      staffUserId: "staff-demo-delivery",
      annualLeaveDays: 8,
      medicalLeaveDays: 12,
      notes: "One MC used in June"
    },
    {
      id: "balance-demo-3",
      staffUserId: "staff-demo-hr",
      annualLeaveDays: 12,
      medicalLeaveDays: 14,
      notes: "Full-year entitlement"
    }
  ];
}

function fallbackHrLeavePolicies(): HrLeavePolicy[] {
  return staffRoleValues.filter(role => role !== "OfficeAdmin").map((role) => ({
    id: `policy-demo-${role}`,
    role,
    annualLeaveDays: 12,
    medicalLeaveDays: 14,
    notes: "Default full-time entitlement"
  }));
}

function fallbackHrLeaveAdjustments(): HrLeaveAdjustment[] {
  return [
    {
      id: "leave-adjustment-demo-1",
      staffUserId: "staff-demo-sales",
      type: "AnnualLeave",
      direction: "Increase",
      days: 1,
      annualLeaveBefore: 9,
      medicalLeaveBefore: 13,
      annualLeaveAfter: 10,
      medicalLeaveAfter: 13,
      reason: "Carry forward approved",
      adjustedBy: "admin@ysheng.local",
      createdAt: "2026-06-06T02:20:00Z"
    }
  ];
}

function fallbackHrPayrollProfiles(): HrPayrollProfile[] {
  return [
    {
      id: "profile-demo-1",
      staffUserId: "staff-demo-sales",
      employmentType: "Monthly",
      monthlyBaseSalary: 3200,
      hourlyRate: 0,
      overtimeHours: 4,
      overtimeRate: 18,
      allowances: 250,
      manualDeductions: 0,
      notes: "Sales floor allowance"
    },
    {
      id: "profile-demo-2",
      staffUserId: "staff-demo-delivery",
      employmentType: "Monthly",
      monthlyBaseSalary: 2800,
      hourlyRate: 0,
      overtimeHours: 6,
      overtimeRate: 16,
      allowances: 180,
      manualDeductions: 50,
      notes: "Runner allowance, uniform deduction"
    },
    {
      id: "profile-demo-3",
      staffUserId: "staff-demo-hr",
      employmentType: "Monthly",
      monthlyBaseSalary: 3600,
      hourlyRate: 0,
      overtimeHours: 2,
      overtimeRate: 20,
      allowances: 200,
      manualDeductions: 0,
      notes: "HR administration"
    }
  ];
}

function fallbackHrPayPeriods(): HrPayPeriod[] {
  return [
    {
      id: "period-demo-2026-06",
      name: "June 2026",
      startDate: "2026-06-01",
      endDate: "2026-06-30",
      workingDays: 22,
      createdAt: "2026-06-01T00:00:00Z"
    },
    {
      id: "period-demo-2026-05",
      name: "May 2026",
      startDate: "2026-05-01",
      endDate: "2026-05-31",
      workingDays: 22,
      createdAt: "2026-05-01T00:00:00Z"
    }
  ];
}

function fallbackHrPayslips(): HrPayslip[] {
  return [
    {
      id: "payslip-demo-1",
      staffUserId: "staff-demo-sales",
      payPeriodId: "period-demo-2026-05",
      status: "Generated",
      employmentType: "Monthly",
      baseSalary: 3200,
      hourlyRate: 0,
      workedHours: 0,
      attendancePay: 0,
      workingDays: 22,
      dailySalary: 145.45,
      unpaidLeaveDays: 0,
      unpaidLeaveDeduction: 0,
      overtimePay: 72,
      allowances: 250,
      manualDeductions: 0,
      grossPay: 3522,
      netPay: 3522,
      generatedAt: "2026-05-31T10:00:00Z"
    },
    {
      id: "payslip-demo-2",
      staffUserId: "staff-demo-delivery",
      payPeriodId: "period-demo-2026-05",
      status: "Generated",
      employmentType: "Monthly",
      baseSalary: 2800,
      hourlyRate: 0,
      workedHours: 0,
      attendancePay: 0,
      workingDays: 22,
      dailySalary: 127.27,
      unpaidLeaveDays: 1,
      unpaidLeaveDeduction: 127.27,
      overtimePay: 96,
      allowances: 180,
      manualDeductions: 50,
      grossPay: 3076,
      netPay: 2898.73,
      generatedAt: "2026-05-31T10:05:00Z"
    },
    {
      id: "payslip-demo-3",
      staffUserId: "staff-demo-hr",
      payPeriodId: "period-demo-2026-05",
      status: "Generated",
      employmentType: "Monthly",
      baseSalary: 3600,
      hourlyRate: 0,
      workedHours: 0,
      attendancePay: 0,
      workingDays: 22,
      dailySalary: 163.64,
      unpaidLeaveDays: 0,
      unpaidLeaveDeduction: 0,
      overtimePay: 40,
      allowances: 200,
      manualDeductions: 0,
      grossPay: 3840,
      netPay: 3840,
      generatedAt: "2026-05-31T10:10:00Z"
    }
  ];
}

function vehicleLookupFromVehicle(vehicle: Vehicle): VehicleLookup {
  return {
    id: vehicle.id,
    plateNumber: vehicle.plateNumber,
    make: vehicle.make,
    model: vehicle.model,
    year: vehicle.year,
    stockOwner: vehicle.stockOwner,
    status: vehicle.status,
    customerId: vehicle.customerId,
    salesAgentUserId: vehicle.salesAgentUserId
  };
}


export type HrCheckOutInput = { confirmEarly?: boolean; reason?: string };
export type HrCheckOutPreview = { attendanceId: string; isEarly: boolean; scheduledEndAt?: string };
export type HrWorkSchedule = { id: string; staffUserId: string; attendanceDate: string; startAt: string; endAt: string };
export type HrWorkScheduleGenerationRequest = { startDate: string; endDate: string };
export type HrWorkScheduleSwapRequest = { firstStaffUserId: string; firstAttendanceDate: string; secondStaffUserId: string; secondAttendanceDate: string };
export type HrCorrectionRequest = { attendanceRecordId?: string; staffUserId: string; attendanceDate: string; checkInAt: string; checkOutAt?: string; reason: string };
export type HrAttendanceCorrection = HrCorrectionRequest & { id: string; originalCheckInAt?: string; originalCheckOutAt?: string; status: "Pending" | "Approved" | "Rejected"; requestedBy: string; requestedAt: string; decidedBy?: string; decisionNotes?: string };
export type HrAttendanceNotificationItem = { id: string; type: HrAttendanceReminderType | "BrokerShiftSwap"; attendanceCorrectionId?: string; message: string; createdAt: string; readAt?: string };
export type HrStatutoryPreview = { employeeEpf: number; employerEpf: number; employeeSocso: number; employerSocso: number; employeeEis: number; employerEis: number; reference: string; epfWages: number; socsoWages: number };
export type HrStatutoryInput = { eligibilityConfirmed?: boolean; version: number; employeeEpf: number; employerEpf: number; employeeSocso: number; employerSocso: number; employeeEis: number; employerEis: number; pcb: number; reference: string };
export type HrPayrollAction = "Submit" | "BossApprove" | "Return";
export const getHrCheckInPreview = () => request<{ isLate: boolean }>("/api/hr/attendance/check-in-preview");
export const getHrCheckOutPreview = () => request<HrCheckOutPreview>("/api/hr/attendance/check-out-preview");
export const getHrWorkSchedules = () => request<HrWorkSchedule[]>("/api/hr/work-schedules");
export const getHrOfficeAdminCalendar = (from: string, to: string) =>
  request<HrOfficeAdminCalendar>(`/api/hr/office-admin-duty?${new URLSearchParams({ from, to })}`);
export const setHrOfficeAdminRosterMember = (staffUserId: string, included: boolean) =>
  request<void>(`/api/hr/office-admin-duty/roster/${encodeURIComponent(staffUserId)}`, { method: "PUT", body: JSON.stringify({ included }) });
export const generateHrOfficeAdminDuties = (startDate: string, endDate: string) =>
  request<HrOfficeAdminGeneration>("/api/hr/office-admin-duty/generate", { method: "POST", body: JSON.stringify({ startDate, endDate }) });
export const reassignHrOfficeAdminDuty = (id: string, staffUserId: string) =>
  request<HrOfficeAdminDuty>(`/api/hr/office-admin-duty/duties/${encodeURIComponent(id)}/assignee`, { method: "PUT", body: JSON.stringify({ staffUserId }) });
export const exchangeHrOfficeAdminDuties = (id: string, input: { otherDutyId: string; expectedStaffUserId: string; expectedOtherStaffUserId: string }) =>
  request<HrOfficeAdminDuty[]>(`/api/hr/office-admin-duty/duties/${encodeURIComponent(id)}/exchange`, { method: "PUT", body: JSON.stringify(input) });
export const saveHrOfficeAdminRestDay = (id: string, restDate: string) =>
  request<HrOfficeAdminDuty>(`/api/hr/office-admin-duty/duties/${encodeURIComponent(id)}/rest-day`, { method: "PUT", body: JSON.stringify({ restDate }) });
export const saveHrWorkSchedule = (input: Omit<HrWorkSchedule, "id">) => request<HrWorkSchedule>("/api/hr/work-schedules", { method: "PUT", body: JSON.stringify(input) });
export const generateHrWorkSchedules = (input: HrWorkScheduleGenerationRequest) => request<{ created: number; skipped: number; staffCount: number; uncoveredDates: string[] }>("/api/hr/work-schedules/generate", { method: "POST", body: JSON.stringify(input) });
export type HrBrokerSwapChoice = { shiftId: string; staffName: string; startAt: string };
export type HrBrokerSwapItem = { id: string; peerName: string; ownStartAt: string; peerStartAt: string; incoming: boolean; status: "Pending" | "Accepted" | "Declined" };
export const getHrBrokerShiftSwaps = () => request<HrBrokerSwapItem[]>("/api/hr/work-schedules/swaps");
export const getHrBrokerShiftSwapOptions = (shiftId: string) => request<HrBrokerSwapChoice[]>(`/api/hr/work-schedules/swaps/options/${shiftId}`);
export const requestHrBrokerShiftSwap = (ownShiftId: string, peerShiftId: string) =>
  request<void>("/api/hr/work-schedules/swaps", { method: "POST", body: JSON.stringify({ ownShiftId, peerShiftId }) });
export const decideHrBrokerShiftSwap = (id: string, accept: boolean) =>
  request<void>(`/api/hr/work-schedules/swaps/${id}/${accept}`, { method: "PUT" });
export const swapHrWorkSchedules = (input: HrWorkScheduleSwapRequest) => request<HrWorkSchedule[]>("/api/hr/work-schedules/swap", { method: "POST", body: JSON.stringify(input) });
export const getHrAttendanceCorrections = () => request<HrAttendanceCorrection[]>("/api/hr/attendance-corrections");
export const createHrAttendanceCorrection = (input: HrCorrectionRequest) => request<HrAttendanceCorrection>("/api/hr/attendance-corrections", { method: "POST", body: JSON.stringify(input) });
export const decideHrAttendanceCorrection = (id: string, approve: boolean, notes?: string) => request<HrAttendanceCorrection>(`/api/hr/attendance-corrections/${id}/decision`, { method: "PUT", body: JSON.stringify({ approve, notes }) });
export const getHrAttendanceNotifications = () => request<HrAttendanceNotificationItem[]>("/api/hr/notifications");
export const markHrAttendanceNotificationRead = (id: string) => request<HrAttendanceNotificationItem>(`/api/hr/notifications/${id}/read`, { method: "PUT" });
export const previewHrPayslips = (id: string) => request<HrPayrollCandidate[]>(`/api/hr/pay-periods/${id}/preview`);
export const saveHrBonus = (id: string, version: number, amount: number) => request<HrPayslip>(`/api/hr/payslips/${id}/bonus`, { method: "PUT", body: JSON.stringify({ version, amount }) });
export const getHrStatutoryPreview = (id: string) => request<HrStatutoryPreview>(`/api/hr/payslips/${encodeURIComponent(id)}/statutory-preview`);
export const saveHrStatutory = (id: string, input: HrStatutoryInput) => request<HrPayslip>(`/api/hr/payslips/${id}/statutory`, { method: "PUT", body: JSON.stringify(input) });
export const decideHrPayroll = (id: string, version: number, action: HrPayrollAction, notes?: string) => request<HrPayslip>(`/api/hr/payslips/${id}/decision`, { method: "PUT", body: JSON.stringify({ version, action, notes }) });

export type DashboardUpdate = {
  id: string; kind: string; title: string; status: string; occurredAt?: string;
  vehicleId?: string; plate?: string; broker?: string; recordedBy?: string;
  date?: string; time?: string; daysOpen?: number; askingPrice?: number;
  path?: string; louDocumentId?: string;
};
export type PendingDocumentReview = {
  jobId: string;
  documentId: string;
  vehicleId: string;
  plate: string;
  fileName: string;
  category: DocumentCategory;
  createdAt: string;
  source: "Repair" | "Loan";
  recordId: string;
  path: string;
};
export function getPendingDocumentReview(jobId: string): Promise<PendingDocumentReview> {
  return request(`/api/dashboard/document-reviews/${encodeURIComponent(jobId)}`, {}, "This document review is no longer available. Refresh the queue.");
}

export type DashboardUpdatesResponse = { news: DashboardUpdate[]; reminders: DashboardUpdate[] };
export function getDashboardUpdates(): Promise<DashboardUpdatesResponse> {
  return request("/api/dashboard/updates", {}, "Unable to load dashboard updates");
}


export type InsuranceCase = {
  version: number; renewedByCaseId?: string | null; id: string; plateNumber: string; customerName: string; customerPhone?: string | null;
  identityNumber?: string | null; caseType: "New" | "Renewal" | "BankArranged";
  company: "Automotive" | "Auto"; insurer: string; coverage: string; ncd?: number | null;
  remark?: string | null; expiryDate: string; coverStartDate?: string | null; policyNumber?: string | null;
  renewalDeclined: boolean; roadTaxMethod: "None" | "JPJ" | "EAuto"; roadTaxMonths: number;
  roadTaxExpiryDate?: string | null; roadTaxCompleted: boolean; insuranceAmount: number;
  roadTaxAmount: number; runnerFee: number; discount: number;
  otherCharges: { itemCode: string; description: string; amount: number }[];
  invoiceNumber?: string | null; insurerInvoiceNumber?: string | null;
  intercompanyInvoiceNumber?: string | null; bankCreditorName?: string | null; bankInvoiceNumber?: string | null; specialJpjSale: boolean;
};
export type InsuranceAttachment = { id: string; kind: "Policy" | "RoadTaxReceipt" | "Windscreen" | "PaymentEvidence" | "Other"; fileName: string; mimeType: string; uploadedAt: string };
export type InsuranceReceiptInput = { idempotencyKey: string; amount: number; paymentType: "Cash" | "TNG" | "Transfer" | "Card"; receivedDate: string; depositAccount: "Cash" | "PBB"; evidenceAttachmentId?: string | null; invoiceNumber: string };
export type InsuranceReceipt = InsuranceReceiptInput & { id: string; caseId: string; status: "Pending" | "Confirmed" };
export type InsuranceInsurerPayment = { id: string; amount: number; paidDate: string; reference: string };
export type InsuranceCaseView = { record: InsuranceCase; receipts: InsuranceReceipt[]; insurerPayments: InsuranceInsurerPayment[]; attachments: InsuranceAttachment[]; total: number; received: number; outstanding: number; renewalDue: boolean; paymentAlert: boolean; commission?: number | null };
export type InsuranceImportInput = { headers: string[]; rows: string[][] };
export type InsuranceImportPreview = { records: InsuranceCase[]; errors: string[] };
export function getInsuranceChargeItems() { return request<{ itemCode: string; description: string }[]>("/api/insurance/charge-items"); }
export type InsuranceIdentityCase = {
  id: string;
  plateNumber: string;
  customerName: string;
  identityNumber: string | null;
  expiryDate: string;
  version: number;
};

export function getInsuranceIdentityCases() {
  return request<InsuranceIdentityCase[]>("/api/insurance/identity");
}

export function updateInsuranceIdentity(id: string, input: { identityNumber: string | null; version: number }) {
  return request<InsuranceIdentityCase>(`/api/insurance/identity/${encodeURIComponent(id)}`, { method: "PATCH", body: JSON.stringify(input) });
}

export function getInsuranceCases() { return request<InsuranceCaseView[]>("/api/insurance"); }
export function getInsuranceCase(id: string) { return request<InsuranceCaseView>(`/api/insurance/${encodeURIComponent(id)}`); }
export function saveInsuranceCase(record: InsuranceCase, existing: boolean) { return request<InsuranceCaseView>(existing ? `/api/insurance/${encodeURIComponent(record.id)}` : "/api/insurance", { method: existing ? "PUT" : "POST", body: JSON.stringify(record) }); }
export function previewInsuranceReceipt(id: string, receipt: InsuranceReceiptInput) { return request<InsuranceReceipt>(`/api/insurance/${encodeURIComponent(id)}/receipts/preview`, { method: "POST", body: JSON.stringify(receipt) }); }
export function confirmInsuranceReceipt(id: string, receiptId: string) { return request<InsuranceReceipt>(`/api/insurance/${encodeURIComponent(id)}/receipts/${encodeURIComponent(receiptId)}/confirm`, { method: "POST", body: JSON.stringify({ confirmed: true }) }); }
export function recordInsuranceInsurerPayment(id: string, payment: { idempotencyKey: string; amount: number; paidDate: string; reference: string }) { return request(`/api/insurance/${encodeURIComponent(id)}/insurer-payments`, { method: "POST", body: JSON.stringify(payment) }); }
export function uploadInsuranceAttachment(id: string, kind: InsuranceAttachment["kind"], file: File) { return uploadFile<InsuranceAttachment>(`/api/insurance/${encodeURIComponent(id)}/attachments`, file, { kind }); }
export function readInsurancePolicy(id: string, attachmentId: string) {
  return request<{ fields: Record<string, string | null>; warnings: string[] }>(
    `/api/insurance/${encodeURIComponent(id)}/attachments/${encodeURIComponent(attachmentId)}/policy-preview`, { method: "POST" }
  );
}
export function getInsuranceAttachment(id: string, attachmentId: string) { return requestBlob(`/api/insurance/${encodeURIComponent(id)}/attachments/${encodeURIComponent(attachmentId)}`); }
export function previewInsuranceImport(input: InsuranceImportInput) { return request<InsuranceImportPreview>("/api/insurance/import/preview", { method: "POST", body: JSON.stringify(input) }); }
export function confirmInsuranceImport(input: InsuranceImportInput & { idempotencyKey: string }) { return request("/api/insurance/import/confirm", { method: "POST", body: JSON.stringify(input) }); }

export type InsuranceAutoCountPreview = { fingerprint: string; columns: string[]; rows: string[][]; clipboard: string; blockers: string[]; headers: Record<string, string>; book: string; notes: string[] };
export type InsuranceAutoCountKind = "PurchaseInsurance" | "PurchaseRoadTax" | "PurchaseOther" | "CustomerSales" | "AutomotiveAP" | "Receipt";
export function getInsuranceAutoCount(id: string, kind: InsuranceAutoCountKind, receiptId?: string) { return request<InsuranceAutoCountPreview>(`/api/insurance/${encodeURIComponent(id)}/autocount?kind=${kind}${receiptId ? `&receiptId=${encodeURIComponent(receiptId)}` : ""}`); }
export function getInsuranceMonthlyAutoCount(month: string) { return request<InsuranceAutoCountPreview>(`/api/insurance/autocount-monthly?month=${encodeURIComponent(month)}`); }
export function exportInsuranceMonthlyAutoCountWorkbook(month: string, expectedFingerprint: string) { return requestBlob(`/api/insurance/autocount-monthly.xlsx?month=${encodeURIComponent(month)}&expectedFingerprint=${encodeURIComponent(expectedFingerprint)}`, "Unable to export monthly intercompany rows"); }
export function sendInsuranceDocuments(id: string, snapshot: { caseVersion: number; customerPhone: string; attachmentIds: string[] }) { return request<{ items: { id: string; state: string }[]; message: string }>(`/api/insurance/${encodeURIComponent(id)}/send-documents`, { method: "POST", body: JSON.stringify(snapshot) }); }

export function renewInsuranceCase(id: string, version: number) { return request<InsuranceCaseView>(`/api/insurance/${encodeURIComponent(id)}/renew`, { method: "POST", body: JSON.stringify({ version, confirmed: true }) }); }

export const saveHrPayrollDayReview = (periodId: string, staffUserId: string, input: { creditedDays: number; notes: string }) => request(`/api/hr/pay-periods/${periodId}/day-reviews/${encodeURIComponent(staffUserId)}`, { method: "PUT", body: JSON.stringify(input) });

export type FacebookReelDetails = {
  videoId: string;
  lifetimePlays: number | null;
  lastSuccessAt: string | null;
  lastAttemptAt: string | null;
  syncStatus: string;
};

export type FacebookReelModel = {
  id: string;
  make: string;
  model: string;
  reelCount: number;
  reportedCount: number;
  lifetimePlays: number | null;
  reels: FacebookReelDetails[];
};

export function getFacebookReelAnalytics() {
  return request<{ configured: boolean; models: FacebookReelModel[] }>("/api/dashboard/facebook-reels");
}

export function getFacebookReelMappingOptions() {
  return request<{ configured: boolean; models: Pick<VehicleCatalogModel, "id" | "make" | "model">[] }>("/api/facebook-reels/mapping-options");
}

export function mapFacebookReel(input: { reel: string; modelId: string }) {
  return request<{ message: string }>("/api/facebook-reels/mappings", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(input),
  });
}

export type BookingBook = "YSHengAuto" | "YSHengAutomotive";
export type BookingDeposit = {
  id: string; vehicleId: string; plateNumber: string; customerId: string; customerName: string;
  accountingBook: BookingBook; method: "Cash" | "BankTransfer"; amount: number; receivedDate: string; reference: string;
  status: "Pending" | "Confirmed" | "Linked" | "Reversed" | "Cancelled"; createdBy: string;
  cancellationOutcome?: "Refunded" | "Forfeited"; cancellationAlreadyPosted?: boolean; cancellationReference?: string; cancellationReason?: string;
  hasEvidence?: boolean; cashHandoverId?: string; cashHandoverStatus?: CashHandoverStatus; cashReceivedBy?: string;
  paymentRecordId?: string; financeInvoiceId?: string; officialReceiptNumber?: string; officialReceiptId?: string;
};
export type BankInvoice = {
  id?: string; loanId: string; vehicleId: string; version: number; status: "Draft" | "Issued" | "Posted" | "Disbursed";
  invoiceNumber?: string; invoiceDate: string; issuerName: string; issuerAddress?: string; bankName: string; bankAddress?: string; bankReference?: string;
  buyerName: string; buyerAddress?: string; buyerPhone?: string; plateNumber: string; vehicleDescription: string;
  vehicleYear?: number; chassisNumber?: string; engineNumber?: string; salesPrice: number; loanAmount: number;
  depositAmount: number; downPaymentAmount?: number; insuranceAmount: number; roadTaxAmount: number; otherCharges: number; discountAmount: number;
  registrationFee: number; insuranceIncludedInPrice: boolean; roadTaxIncludedInPrice: boolean; remarks?: string; postedDate?: string; followUpDate?: string; isFollowUpDue?: boolean;
};
export type LoanBookingDepositOptions = {
  deposits: { id: string; amount: number; receivedDate: string; accountingBook: BookingBook }[];
  invoices: { paymentRecordId: string; invoiceNumber: string; accountingBook: BookingBook | null }[];
};
export const loanBookingDepositOptions = (loanId: string) => request<LoanBookingDepositOptions>(`/api/loan-booking-deposits/${encodeURIComponent(loanId)}`);
export const linkLoanBookingDeposit = (loanId: string, depositId: string, paymentRecordId: string, accountingBook: BookingBook) =>
  request<BookingDeposit>(`/api/loan-booking-deposits/${encodeURIComponent(loanId)}/${encodeURIComponent(depositId)}/link`, { method: "POST", body: JSON.stringify({ paymentRecordId, accountingBook }) });
export const vehicleBookingDepositOptions = (vehicleId: string) => request<LoanBookingDepositOptions>(`/api/vehicle-booking-deposits/${encodeURIComponent(vehicleId)}`);
export const linkVehicleBookingDeposit = (vehicleId: string, depositId: string, paymentRecordId: string, accountingBook: BookingBook) =>
  request<BookingDeposit>(`/api/vehicle-booking-deposits/${encodeURIComponent(vehicleId)}/${encodeURIComponent(depositId)}/link`, { method: "POST", body: JSON.stringify({ paymentRecordId, accountingBook }) });
export const bookingDepositList = () => request<BookingDeposit[]>("/api/booking-deposits");
export const createBookingDeposit = (data: FormData) => request<BookingDeposit>("/api/booking-deposits", { method: "POST", body: data });
export function updateBookingDeposit(id: string, action: "confirm" | "link" | "reverse" | "cancel", values: object = {}) {
  const path = { confirm: `/api/booking-deposits/${id}/confirm`, link: `/api/booking-deposits/${id}/link`, reverse: `/api/booking-deposits/${id}/reverse`, cancel: `/api/booking-deposits/${id}/cancel` }[action];
  return request<BookingDeposit>(path, { method: "POST", body: JSON.stringify(values) });
}
export const bankInvoiceList = () => request<BankInvoice[]>("/api/bank-invoices");
export const bankInvoiceDefaults = (loanId: string) => request<BankInvoice>("/api/bank-invoices/defaults?loanId=" + encodeURIComponent(loanId));
export const saveBankInvoice = (values: BankInvoice) => request<BankInvoice>("/api/bank-invoices", { method: "POST", body: JSON.stringify(values) });
export function updateBankInvoice(id: string, action: "issue" | "post", values: { version: number; postedDate?: string }) {
  const path = action === "issue" ? `/api/bank-invoices/${id}/issue` : `/api/bank-invoices/${id}/post`;
  return request<BankInvoice>(path, { method: "POST", body: JSON.stringify(values) });
}
export const bankInvoiceFile = (id: string) => apiBaseUrl + `/api/bank-invoices/${id}/content`;
export const bookingDepositFile = (id: string, kind: "receipt" | "evidence") => apiBaseUrl + (kind === "receipt" ? `/api/booking-deposits/${id}/receipt/content` : `/api/booking-deposits/${id}/evidence/content`);

export type BankInvoiceLoan = { loanId: string; plateNumber: string; bankName?: string; loanAmount?: number };
export const eligibleBankInvoiceLoans = () => request<BankInvoiceLoan[]>("/api/bank-invoices/eligible-loans");
export type SalesBankStatus = {
  paymentRecordId: string;
  source?: "BankInvoice" | "Loan" | "InvoiceSnapshot" | "Ambiguous" | "Unavailable";
  bankName?: string | null;
  loanAmount?: number | null;
  status: "Pending" | "Posted" | "Disbursed" | null;
  statusDate?: string | null;
};
export const getSalesBankStatuses = () => request<SalesBankStatus[]>("/api/bank-invoices/sales-status");
