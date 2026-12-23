import { expect } from "playwright/test";
import { mkdir, writeFile } from "node:fs/promises";

const baseURL = process.env.RESPONSIVE_BASE_URL ?? "http://127.0.0.1:4176";
if (!["localhost", "127.0.0.1"].includes(new URL(baseURL).hostname)) throw new Error("Use a local test server only.");
export const routes = (process.env.RESPONSIVE_ROUTES ?? "dashboard,vehicles,repairs,loans,delivery,finance,customer-360,leads,audit-log,hr-salary,admin").split(",");
export const widths = (process.env.RESPONSIVE_WIDTHS ?? "360,390,720,721,767,768,820,1024,1025,1440").split(",").map(Number);
const vehicle = { id: "test-vehicle", plateNumber: "TEST1234", make: "Toyota", model: "Corolla Cross Hybrid Premium", year: 2024, stockOwner: "YSHeng", customerId: "test-customer", status: "Available", isPublic: false, purchasePrice: 80000, sellingPrice: 98000, additionalCharges: 0, refurbishmentTotal: 0, commissionTotal: 0, bossConfirmed: true };
const fixtures = {
  "/api/debt-recoveries/monthly-reminders": { availability: "Available", localMinuteOfDay: 570, reminders: [] },
  "/api/settings/debt-recovery-reminder-schedule": { dayOfMonth: 18, localMinuteOfDay: 570, effectiveMonth: "2026-09" },
  "/api/dashboard/updates": {
    news: Array.from({ length: 7 }, (_, index) => ({
      id: `news-${index}`, kind: "NewStock", plate: `STOCK${index + 1}`, title: "Synthetic vehicle",
      status: "Available", date: `2026-11-${19 - index}`, askingPrice: 45000, recordedBy: "Synthetic Staff", path: "/vehicles"
    })),
    reminders: Array.from({ length: 6 }, (_, index) => ({ id: `update-${index}`, kind: "Loan", plate: `TEST${index}`, title: "Loan case / 贷款个案", status: "Pending", date: "2026-11-01", daysOpen: 17, recordedBy: "Synthetic Staff", path: "/loans" }))
  },
  "/api/auth/me": { isAuthenticated: true, id: "responsive-test", name: "Layout Test", roles: ["BossAdmin"] },
  "/api/vehicles": [vehicle],
  "/api/vehicle-lookup": [vehicle],
  "/api/finance/vehicle-options": [vehicle],
  "/api/repair-review": [{ id: "test-invoice", repairId: "test-repair", supplierInvoiceId: "test-invoice", vehicleId: vehicle.id, plateNumber: vehicle.plateNumber, invoiceNumber: "SYNTHETIC-RECEIPT-123", supplierName: "Synthetic supplier", receiptDate: "2026-11-01", amount: 1200, status: "Approved", needsReview: false }],
  "/api/repairs": [{ id: "test-repair", vehicleId: vehicle.id, repairPart: "Air conditioning compressor and condenser", whatToDo: "Inspect and replace the damaged assembly after review", cost: 1200, checklistDone: false, approvalStatus: "Approved" }],
  "/api/loans": [{ id: "test-loan", vehicleId: vehicle.id, customerId: "test-customer", status: "Pending", louApproved: false, louDone: false, submittedAt: "2026-09-01" }],
  "/api/loans/intake/eligible-vehicles": [{ id: "eligible-bmw", plateNumber: "BMW2020", year: 2020, make: "BMW", model: "2 Series Gran Coupe M Sport" }],
  "/api/loans/test-loan/banks": [{ id: "test-bank", loanApplicationId: "test-loan", bankName: "Example Bank", status: "Pending", isSelected: false, loanAmount: 80000, interestRate: 3.2, tenureMonths: 60 }],
  "/api/loans/test-loan/banks/test-bank/lous": [],
  "/api/loans/test-loan/document-check": { isComplete: false, missingCategories: ["LoanOriginalDocument"] },
  "/api/customers": [{ id: "test-customer", name: "Synthetic Customer With A Longer Display Name", phone: "0000000000" }],
  "/api/leads": [{ id: "test-lead", vehicleId: vehicle.id, customerName: "Synthetic Customer With A Longer Display Name", phone: "0000000000", status: "New", createdAt: "2026-09-01T10:00:00Z", message: "Please arrange a viewing and explain the available finance options." }],
  "/api/deliveries/workboard": [{ id: "test-delivery", vehicleId: vehicle.id, plateNumber: vehicle.plateNumber, vehicleLabel: "2024 Toyota Corolla Cross Hybrid Premium", customerName: "Synthetic Customer With A Longer Display Name", picName: "Layout Test", status: "PreparingDocuments", stage: "ClearDocuments", stageLabel: "Clear documents", nextAction: "Check insurance and road tax documents", scheduledDate: "2026-09-20", deliveryType: "Standard", financeCleared: false, canRelease: false, terminal: false, missingCategories: ["Policy", "RoadTaxReceipt"], evidence: [], polishDone: true, tintedDone: true, washDone: true, documentsPrepared: false, inspectionDone: true, notificationSent: false, twoDayNoticeSent: false, insuranceHandled: false, roadTaxHandled: false, windscreenInsuranceHandled: false }],
  "/api/dashboard/summary": { totalStock: 1, pendingLoan: 1, outstandingPayment: 0, settlementDue: 0, repairCost: 1200, estimatedProfit: 16800, vehicleAging: 0, agingBuckets: [], topSupplier: "Synthetic supplier", salesPerformance: 0, stockStatusMix: [], stockOwnerMix: [], moneyRiskBreakdown: [], workflowBlockers: { byType: [], dueBuckets: [] }, salesFunnel: { stages: [], conversionRate: 0 }, topEnquiredVehicles: [], repairCostByVehicle: [], topSellingModels: [], leadTrend: [], leadsAwaitingFirstResponse: 1, repairWorkInProgress: [], realisedProfit: 0, monthlyProfitTrend: [], profitBreakdown: [], supplierSpendTop: [], totalSales: 0, actualProfit: 0, outstandingCollection: 0, settlementDueAmount: 0, refurbishment: { finalRepairSpend: 1200, vehicleCount: 1, averageSpendPerVehicle: 1200, workInProgressCount: 1, overdueWorkCount: 0, highestCostVehicles: [] } },
  "/api/hr/attendance-minutes": { category: "OfficeAdmin", rows: [], pending: [], lateMinutes: 0, approvedOtMinutes: 0 },
  "/api/hr/dashboard": { checkedInToday: 0, checkedOutToday: 0, openSessionsToday: 0, officeQrSessionsToday: 0, manualSessionsToday: 0, outstationSessionsToday: 0, pendingBusinessTripRequests: 0, activeOutstationToday: 0, upcomingApprovedTrips: 0 },
  "/api/hr/notifications": [{ id: "test-attendance-notice", message: "Synthetic correction approved.", createdAt: "2026-11-01T08:00:00Z" }],
  "/api/hr/broker-rest-day-reviews": [],
  "/api/hr/public-holidays": [
    { id: "holiday-1", stateCode: "JHR", year: 2026, date: "2026-09-16", name: "Hari Malaysia", isSubstitute: false, sourceTitle: "Cuti Umum Johor 2026", sourceUrl: "https://www.johor.gov.my/rakyat/cuti-umum-2", createdBy: "system", createdAt: "2026-01-01T00:00:00Z", updatedBy: "system", updatedAt: "2026-01-01T00:00:00Z" }
  ],
  "/api/hr/public-holidays/import-status": { id: "holiday-import-status", stateCode: "JHR", year: 2026, status: "Succeeded", lastAttemptAt: "2026-09-01T00:00:00Z", lastSuccessAt: "2026-09-01T00:01:00Z", nextAttemptAt: "2026-09-08T00:01:00Z", consecutiveFailures: 0, importedCount: 21, skippedManualCount: 0, sourceTitle: "Cuti Umum Johor 2026", sourceUrl: "https://www.johor.gov.my/rakyat/cuti-umum-2", updatedBy: "system", updatedAt: "2026-09-01T00:01:00Z" },
  "/api/admin/ai-limits/ocr": { limit: { isEnabled: true, monthlyRequestLimit: 100, perStaffDailyRequestLimit: 10, updatedAt: "2026-09-01T00:00:00Z", updatedBy: "Layout Test" }, usedThisMonth: 0, remainingThisMonth: 100 },
  "/api/sales/workboard": { soldThisMonth: 0, inProgressCount: 0, availableAgents: [], items: [] }
};
Object.assign(fixtures["/api/dashboard/summary"], {
  outstandingPayment: 12000, outstandingCollection: 15000,
  moneyRiskBreakdown: [{ label: "Outstanding Payment", amount: 12000 }, { label: "Open Debt Recovery", amount: 3000 }],
  salesFunnel: { stages: [{ label: "New", count: 8 }, { label: "Contacted", count: 3 }, { label: "Closed", count: 1 }], conversionRate: 8.3 },
  leadTrend: [{ label: "May 26", count: 2 }, { label: "Jun 26", count: 3 }],
  monthlyProfitTrend: [{ label: "May 26", estimatedProfit: 5000, soldProfit: -6000, soldCount: 1 }, { label: "Jun 26", estimatedProfit: -2000, soldProfit: 4000, soldCount: 1 }]
});
fixtures["/api/dashboard/summary"].agingBuckets = [{ label: "0-30", count: 16 }, { label: "31-60", count: 1 }, { label: "61+", count: 0 }];
fixtures["/api/dashboard/summary"].aiDocumentProcessing = {
  scanCount: 8, reviewedCount: 4, comparedFieldCount: 10, correctFieldCount: 9, correctedFieldCount: 1, accuracyPercent: 90,
  lowConfidenceCount: 0, failedCount: 0, pendingReviewCount: 4, usedThisMonth: 8, monthlyRequestLimit: 100, remainingThisMonth: 92,
  categories: ["Identity card", "Vehicle ownership certificate"].map((label, index) => ({ category: index ? "Voc" : "IdentityCard", label, scanCount: 4, reviewedCount: 2, comparedFieldCount: 5, correctFieldCount: 4, correctedFieldCount: 1, accuracyPercent: 80, lowConfidenceCount: 0, failedCount: 0 }))
};
fixtures["/api/vehicle-catalog/models"] = [
  { id: "catalog-hidden", make: "TOYOTA", model: "COROLLA CROSS HYBRID PREMIUM WITH A LONG MODEL LABEL", isActive: false },
  ...Array.from({ length: 9 }, (_, index) => ({ id: `catalog-${index}`, make: index ? "SYNTHETIC LONG MAKE NAME FOR RESPONSIVE REVIEW" : "HONDA", model: `SYNTHETIC MODEL ${index}`, isActive: true }))
];
fixtures["/api/dashboard/facebook-reels"] = {
  configured: true,
  models: [
    {
      id: "catalog-reel-1", make: "Toyota", model: "Corolla Cross Hybrid Premium",
      reelCount: 2, reportedCount: 1, lifetimePlays: 24380,
      reels: [
        { videoId: "123456", lifetimePlays: 24380, lastSuccessAt: "2026-12-01T00:00:00Z", lastAttemptAt: "2026-12-01T06:00:00Z", syncStatus: "AuthorizationFailed" },
        { videoId: "123457", lifetimePlays: null, lastSuccessAt: null, lastAttemptAt: null, syncStatus: "Pending" }
      ]
    }
  ]
};
fixtures["/api/facebook-reels/mapping-options"] = {
  configured: true,
  models: [{ id: "catalog-reel-1", make: "Toyota", model: "Corolla Cross Hybrid Premium" }]
};
const dashboardDate = "2026-09-01";
fixtures["/api/operations-calendar"] = [
  { id: "test-delivery", kind: "Delivery", title: "TEST1234", vehicleYear: 2024, vehicleMake: "Toyota", vehicleModel: "Corolla Cross Hybrid Premium", startDate: dashboardDate, endDate: dashboardDate, time: "10:30", status: "PreparingDocuments", customerName: "Synthetic Customer With A Longer Display Name", customerContact: "0000000000", customerAccess: "Full" },
  { id: "test-availability", kind: "Busy", title: "Synthetic Staff", startDate: dashboardDate, endDate: dashboardDate, time: null, status: null },
  { id: "holiday-1", kind: "Holiday", title: "Hari Malaysia", startDate: dashboardDate, endDate: dashboardDate, time: null, status: null, description: "Cuti Umum Johor 2026" }
];
fixtures["/api/priority-actions"] = [{ type: "SettlementDue", title: "Settlement deadline due", target: "Finance", dueDate: "2026-01-01", subject: "TEST0001", amount: 20000 }];
// These collection endpoints intentionally exercise empty states. Unknown paths
// fail the run rather than silently turning a missing fixture into an empty page.
const emptyCollections = new Set([
  "/api/bank-invoices/sales-status",
  "/api/vehicle-catalog/models", "/api/customers/profile-options", "/api/owners",
  "/api/purchase-invoices", "/api/suppliers", "/api/supplier-master", "/api/supplier-invoices",
  "/api/supplier-invoices/aging", "/api/deliveries", "/api/deliveries/pic-options",
  "/api/payments", "/api/cash-handovers", "/api/cash-handovers/payment-lookup",
  "/api/settlement-reminders", "/api/settlement-drafts", "/api/daily-spends",
  "/api/broker-commissions", "/api/debt-recoveries", "/api/payment-vouchers",
  "/api/delivery-accounting-charges", "/api/deliveries/invoice-update-requests",
  "/api/audit-log", "/api/admin/users", "/api/sales-agents", "/api/priority-actions",
  "/api/dashboard/reminders", "/api/hr/staff", "/api/hr/attendance", "/api/hr/boss-calendar",
  "/api/hr/attendance-networks", "/api/hr/availability-calendar", "/api/hr/reminders",
  "/api/hr/attendance-corrections", "/api/hr/work-schedules",
  "/api/hr/reminder-policies", "/api/hr/business-trips", "/api/hr/leave-requests",
  "/api/hr/leave-balances", "/api/hr/leave-policies", "/api/hr/leave-adjustments",
  "/api/hr/payroll-profiles", "/api/hr/pay-periods", "/api/hr/payslips",
  "/api/vehicles/test-vehicle/documents", "/api/vehicles/test-vehicle/photos",
  "/api/vehicles/test-vehicle/ocr-jobs", "/api/vehicles/test-vehicle/stock-movements",
  "/api/deliveries/test-delivery/activity", "/api/operations-calendar", "/api/repairs/test-repair/receipts"
]);
// Populated paid/confirmed cards expose mobile action wrapping that empty lists cannot.
fixtures["/api/daily-spends"] = [{ id: "test-spend", description: "Electricity bill", amount: 480, dueDate: "2026-09-01", isPaid: true }];
fixtures["/api/settlement-reminders"] = [{ id: "test-settlement", vehicleId: vehicle.id, amount: 80000, deadline: "2026-09-01", isPaid: true, direction: "PaySeller" }];
fixtures["/api/purchase-invoices"] = [{ id: "test-invoice", vehicleId: vehicle.id, invoiceNumber: "TEST-PINV-2026-000002", sourceType: "OwnerAcquisition", amount: 80000, invoiceDate: "2026-09-01", purchaseDate: "2026-09-01", accountingStatus: "FinanceConfirmed", currentRevisionNumber: 1, lines: [{ lineType: "VehiclePurchase", amount: 80000 }] }];
fixtures["/api/leads"].push({ ...fixtures["/api/leads"][0], id: "test-contacted-lead", customerName: "Second Synthetic Customer", status: "Contacted", takenByUserId: "responsive-test", takenByName: "Layout Test With A Much Longer Staff Display Name" });
fixtures["/api/leads"].push({ ...fixtures["/api/leads"][1], id: "test-other-staff-lead", customerName: "Third Synthetic Customer", takenByUserId: "other-staff" });
fixtures["/api/supplier-master"] = [{ id: "test-supplier", companyName: "Synthetic supplier with a long registered name", address: "Synthetic address", phone: "0000000000", status: "Active" }];
fixtures["/api/broker-commissions"] = [{ id: "test-commission", vehicleId: vehicle.id, brokerName: "Synthetic broker", amount: 500, isPaid: false, cp58Required: true, cp58Prepared: false }];
fixtures["/api/debt-recoveries"] = [{ id: "test-debt", vehicleId: vehicle.id, customerId: "test-customer", balanceAmount: 500, status: "Open", followUpDate: "2026-09-01", notes: "Synthetic follow-up note" }];
fixtures["/api/payment-vouchers"] = [{ id: "test-voucher", vehicleId: vehicle.id, payeeName: "Synthetic payee", amount: 300, purpose: "Synthetic expense", status: "Pending", issuedDate: "2026-09-01" }];
fixtures["/api/admin/users"] = [{ id: "responsive-test", displayName: "Layout Test With A Longer Staff Name", email: "layout@example.test", roles: ["BossAdmin"], isActive: true }];
fixtures["/api/admin/users"].push(
  { id: "responsive-pending", displayName: "Synthetic Staff Awaiting Verification", email: "pending@example.test", roles: ["Sales"], isActive: true },
  { id: "responsive-disconnected", displayName: "Synthetic Staff Without A Connection", email: "disconnected@example.test", roles: ["Delivery"], isActive: true }
);
fixtures["/api/whatsapp/staff/connections"] = [
  { staffUserId: "responsive-test", state: "Connected", maskedNumber: "***6789", verifiedAt: 1791334800 },
  { staffUserId: "responsive-pending", state: "AwaitingVerification" },
  { staffUserId: "responsive-disconnected", state: "Disconnected" }
];
fixtures["/api/sales-agents"] = [{ id: "test-sales-agent", displayName: "Synthetic salesperson", email: "sales@example.test", roles: ["Sales"], isActive: true }];
fixtures["/api/hr/staff"] = fixtures["/api/admin/users"];
fixtures["/api/hr/business-trips"] = [
  { id: "trip-approved", status: "Approved", startDate: "2099-09-20", endDate: "2099-09-20", location: "Future approved trip" },
  { id: "trip-pending", status: "Pending", startDate: "2099-09-20", endDate: "2099-09-20", location: "Future pending trip" },
  { id: "trip-past", status: "Approved", startDate: "2020-09-19", endDate: "2020-09-19", location: "Past approved trip" },
  { id: "trip-rejected", status: "Rejected", startDate: "2099-09-20", endDate: "2099-09-20", location: "Rejected trip", decisionNotes: "Synthetic rejection note" }
].map(trip => ({ staffUserId: "responsive-test", purpose: "Synthetic customer visit", isUrgentException: false, requestedAt: "2026-09-20T00:00:00Z", ...trip }));
fixtures["/api/hr/attendance"] = [{ id: "test-attendance", staffUserId: "responsive-test", attendanceDate: "2026-09-01", checkInAt: "2026-09-01T01:00:00Z", status: "Present", verificationMethod: "OfficeQr" }];
fixtures["/api/hr/leave-requests"] = [{ id: "test-leave", staffUserId: "responsive-test", type: "AnnualLeave", status: "Pending", startDate: "2026-09-01", endDate: "2026-09-02", days: 2, createdAt: "2026-09-01T00:00:00Z" }];
fixtures["/api/hr/availability-calendar?requestDecisions=true"] = [
  { requestId: "availability-approved-am", staffUserId: "responsive-test", staffDisplayName: "Synthetic Staff Alpha", kind: "Leave", status: "Approved", startDate: "2026-09-01", endDate: "2026-09-01", startSession: "AM", endSession: "AM" },
  { requestId: "availability-rejected-pm", staffUserId: "responsive-test", staffDisplayName: "Synthetic Staff Alpha", kind: "Leave", status: "Rejected", startDate: "2026-09-01", endDate: "2026-09-01", startSession: "PM", endSession: "PM" },
  { requestId: "availability-rejected-outstation", staffUserId: "responsive-test", staffDisplayName: "Synthetic Staff Alpha", kind: "Outstation", status: "Rejected", startDate: "2026-09-02", endDate: "2026-09-03" }
];
fixtures["/api/hr/leave-requests/preview"] = { staffUserId: "responsive-test", days: 1, scheduledDates: [], holidayDates: [] };
fixtures["/api/hr/leave-policies"] = [{ id: "test-policy", role: "Sales", annualLeaveDays: 14, medicalLeaveDays: 14 }];
fixtures["/api/hr/leave-balances"] = [{ id: "test-balance", staffUserId: "responsive-test", annualLeaveDays: 14, medicalLeaveDays: 14 }];
fixtures["/api/audit-log"] = [{ id: "test-audit", actor: "Layout Test", action: "Update", entityType: "Vehicle", entityId: vehicle.id, createdAt: "2026-09-01T00:00:00Z", summary: "Synthetic audit entry with a longer description" }];
fixtures["/api/sales/workboard"].items = [{ vehicleId: vehicle.id, plateNumber: vehicle.plateNumber, vehicleLabel: "2024 Toyota Corolla Cross Hybrid Premium", salesAgentUserId: "responsive-test", salesAgentName: "Layout Test", process: "Available", responsibleDepartment: "Sales", nextAction: "Follow up with the customer" }];
fixtures["/api/customers/profile-options"] = fixtures["/api/customers"].map(({ id, name, phone }) => ({ id, name, phone }));
fixtures["/api/customers/test-customer/profile"] = {
  contact: fixtures["/api/customers"][0], vehicles: [vehicle], loans: fixtures["/api/loans"], deliveries: fixtures["/api/deliveries/workboard"],
  payments: [], invoices: [{ id: "test-sales-invoice", paymentRecordId: "test-payment", vehicleId: vehicle.id, invoiceNumber: "TEST-SINV-2026-000001", invoiceDate: "2026-09-01", amount: 98000 }],
  officialReceipts: [], enquiries: fixtures["/api/leads"], missingDocuments: [{ vehicleId: vehicle.id, category: "Voc", message: "Synthetic missing vehicle ownership document", sourceModule: "Vehicles", sourceRecordId: vehicle.id, isActiveBlocker: true }],
  documents: [{ id: "test-document", vehicleId: vehicle.id, category: "IdentityCard", fileName: "synthetic-identity-document-with-a-long-file-name.pdf", mimeType: "application/pdf", checksum: "synthetic", uploadedBy: "Layout Test", uploadedAt: "2026-09-01T00:00:00Z" }],
  permissions: { canViewIdentity: true, canViewLoans: true, canViewDelivery: true, canViewFinance: true, canViewDocuments: true, canViewEnquiries: true }
};
for (let index = 0; index < 9; index++) {
  for (const resource of ["photos", "documents", "ocr-jobs"]) emptyCollections.add(`/api/vehicles/test-vehicle-${index}/${resource}`);
}
fixtures["/api/whatsapp/queue"] = { captureEnabled: false, sendingEnabled: false, items: [] };
fixtures["/api/whatsapp/staff/policies"] = ["OutstandingDigest", "AttendanceSummary", "LeaveApproval", "OcrUsage", "VehicleEvent", "DeliveryEvent", "FinanceEvent"].map(category => ({
  category, enabled: false, localMinuteOfDay: category === "AttendanceSummary" ? 600 : ["OutstandingDigest", "LeaveApproval"].includes(category) ? 540 : 0,
  leadDays: category === "OutstandingDigest" ? 3 : 0, thresholdPercent: category === "OcrUsage" ? 90 : 0,
  senderReady: false, templateReady: true, categoryReady: true,
  senderIssues: ["Staff sending is disabled.", "Sender approval evidence is missing.", "A positive daily provider-attempt limit is required."],
  templateReadiness: [
    { language: "ms", ready: false, issues: ["No approved staff-notice template is configured for this language."] },
    { language: "en_US", ready: true, issues: [] }
  ]
}));
fixtures["/api/whatsapp/staff/diagnostics"] = { missingRequiredDate: 2, unassignedDelivery: 1, missingCommissionDate: 1, eligibleStaff: 4, connectedStaff: 2, unroutableWorkflowEvents: 1 };
fixtures["/api/whatsapp/staff/limits"] = { dailyAttemptLimit: 50, dailyAttempts: 0, dailyRemainingAttempts: 50, adminConfigured: true, updatedAt: 1792771200, blockedReason: null };
fixtures["/api/whatsapp/staff/history"] = { page: 1, total: 1, items: [{ id: "synthetic-message", staffUserId: "responsive-test", staffName: "Layout Test With A Longer Staff Name", maskedNumber: "***6789", category: "OutstandingDigest", state: "Delivered", scheduledAt: 1791334800, acceptedAt: 1791334801, sentAt: 1791334802, deliveredAt: 1791334803, readAt: null, failedAt: null, suppressedAt: null, failureReason: null, submittedBody: "Synthetic due reminder. No real customer or financial data.", submittedTemplateName: "synthetic_staff_notice", submittedLanguage: "en_US", canRetry: false }] };
fixtures["/api/whatsapp/staff/history"].items.push({
  ...fixtures["/api/whatsapp/staff/history"].items[0], id: "synthetic-daily-limit-held", state: "Queued",
  acceptedAt: null, sentAt: null, deliveredAt: null, submittedBody: null,
  submittedTemplateName: null, submittedLanguage: null,
  waitingReason: "Daily sending attempt limit reached. Ask an operator to review the limit; reminders expire at midnight."
});
for (const [id, state, waitingReason] of [
  ["synthetic-in-progress", "Sending", "Provider submission is in progress. Do not retry."],
  ["synthetic-expired", "Queued", "This reminder has expired and will not be sent."]
]) fixtures["/api/whatsapp/staff/history"].items.push({
  ...fixtures["/api/whatsapp/staff/history"].items[1], id, state, waitingReason
});
fixtures["/api/whatsapp/staff/history"].total = fixtures["/api/whatsapp/staff/history"].items.length;
fixtures["/api/whatsapp/staff/history"].items[0].category = "DebtRecoveryMonthly";
fixtures["/api/dashboard/collection-ageing"] = {
  asOfDate: "2026-09-01", timeZone: "Asia/Singapore", totalAmount: 15000, totalCount: 2,
  buckets: ["NotYetDue", "Overdue1To7", "Overdue8To30", "OverdueOver30", "UnknownDueDate"].map(key => ({ key, amount: key === "UnknownDueDate" ? 15000 : 0, count: key === "UnknownDueDate" ? 2 : 0 }))
};
fixtures["/api/insurance"] = [{
  record: { id: "insurance-layout-case", version: 1, plateNumber: "TEST1234", customerName: "Synthetic Customer With A Longer Display Name / 测试客户", customerPhone: "0000000000", identityNumber: "SYNTHETIC-IC", caseType: "Renewal", company: "Automotive", insurer: "Synthetic Insurer", coverage: "Comprehensive", expiryDate: "2026-12-10", coverStartDate: "2026-11-01", policyNumber: "SYNTHETIC-POLICY", roadTaxMethod: "JPJ", roadTaxMonths: 12, roadTaxCompleted: false, insuranceAmount: 1230.23, roadTaxAmount: 90, runnerFee: 20, discount: 0, otherCharges: [], invoiceNumber: "SYNTHETIC-IV", renewalDeclined: false, specialJpjSale: false },
  receipts: [{ id: "synthetic-pending-receipt", caseId: "insurance-layout-case", amount: 100, status: "Pending", paymentType: "TNG", depositAccount: "PBB", receivedDate: "2026-11-21", invoiceNumber: "SYNTHETIC-IV" }],
  insurerPayments: [{ id: "synthetic-insurer-payment", amount: 1117.25, paidDate: "2026-11-10", reference: "SYNTHETIC-PAYMENT" }],
  attachments: [{ id: "synthetic-policy", kind: "Policy", fileName: "Synthetic long insurance policy filename for responsive review.pdf", mimeType: "application/pdf", uploadedAt: "2026-11-21T00:00:00Z" }], total: 1340.23, received: 0, outstanding: 1340.23, renewalDue: true, paymentAlert: true, commission: 112.98
}];
fixtures["/api/insurance/charge-items"] = [
  { itemCode: "LICENSE", description: "DRIVER LICENSE" }, { itemCode: "INTERCHANGE NUMBER", description: "INTERCHANGE NUMBER" },
  { itemCode: "STMS/E-SERAHAN", description: "TUNTUTAN HAK MILIK" }, { itemCode: "SAMAN", description: "SAMAN" }, { itemCode: "TENDER", description: "TENDER NUMBER" }
];
fixtures["/api/insurance/autocount-monthly"] = {
  fingerprint: "A".repeat(64), book: "YS Heng Auto", columns: ["Item Code", "Acc. No.", "Description", "Further", "UOM", "Qty", "Unit Price", "Discount", "Total"],
  rows: [["INS-MV", "4001-I001", "INSURANCE FOR M/V - TEST1234", "", "UNIT", "1", "1230.23", "", "1230.23"], ["ROAD TAX", "4001-R001", "ROAD TAX - TEST1234", "", "UNIT", "1", "90.00", "", "90.00"]],
  clipboard: "INS-MV\t4001-I001\tINSURANCE FOR M/V - TEST1234\t\tUNIT\t1\t1230.23\t\t1230.23\nROAD TAX\t4001-R001\tROAD TAX - TEST1234\t\tUNIT\t1\t90.00\t\t90.00", blockers: [], headers: { Debtor: "YS HENG AUTOMOTIVE SDN BHD" }, notes: ["Review the selected month and individual vehicle lines before use."]
};
export const fixtureTemplate = fixtures;
export const emptyCollectionTemplate = emptyCollections;

export async function runResponsiveWidth({ page, context, width, output, visualEvidence = false }) {
  const fixtureState = structuredClone(fixtureTemplate);
  const fixtures = fixtureState;
  fixtures["/api/hr/pay-periods"] = ["08", "09"].map(month => ({
    id: `period-${month}`, name: `2024-${month}`, startDate: `2024-${month}-01`,
    endDate: `2024-${month}-${month === "08" ? 31 : 30}`, workingDays: 22, createdAt: "2024-08-01T00:00:00Z"
  }));
  // Match Calendar's browser-local day, including UTC CI runs around midnight.
  const browserToday = await page.evaluate(() => {
    const now = new Date();
    return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(now.getDate()).padStart(2, "0")}`;
  });
  const malaysiaToday = await page.evaluate(() => new Intl.DateTimeFormat("en-CA", {
    timeZone: "Asia/Kuala_Lumpur", year: "numeric", month: "2-digit", day: "2-digit"
  }).format(new Date()));
  fixtures["/api/hr/weekly-schedules"] = ["responsive-test", "other-shift-staff"].map(staffUserId => ({
    staffUserId, staffDisplayName: staffUserId === "responsive-test" ? "Layout Test With A Longer Staff Name" : "Other Broker", workSchedule: "BrokerRotation"
  }));
  fixtures["/api/hr/work-schedules"] = ["responsive-test", "other-shift-staff"].map(staffUserId => ({
    id: `shift-${staffUserId}`, staffUserId, attendanceDate: malaysiaToday,
    startAt: `${malaysiaToday}T01:30:00Z`, endAt: `${malaysiaToday}T10:00:00Z`
  }));
  fixtures["/api/hr/work-schedules/swaps"] = [{
    id: "pending-swap", peerName: "Synthetic peer", ownStartAt: `${malaysiaToday}T01:00:00Z`,
    peerStartAt: `${malaysiaToday}T02:00:00Z`, incoming: true, status: "Pending"
  }];
  fixtures["/api/hr/boss-calendar"] = ["Alpha", "Beta", "Gamma", "Alpha"].map(name => ({
    staffUserId: "responsive-leave-" + name, staffName: "Synthetic Staff " + name,
    date: malaysiaToday, status: "Unavailable"
  }));
  fixtures["/api/operations-calendar"] = fixtures["/api/operations-calendar"].map(event => ({ ...event, startDate: browserToday, endDate: browserToday }));
  const attendancePeople = [
    { staffUserId: "responsive-test", staffDisplayName: "Layout Test With A Longer Staff Name", checkedIn: true, checkedOut: false, fullDayLeave: false, outstation: false, needsCheckInReview: false, firstCheckInAt: `${browserToday}T01:03:00Z`, verificationMethod: "OfficeQr" },
    { staffUserId: "responsive-leave", staffDisplayName: "Synthetic Staff On Full-Day Leave", checkedIn: false, checkedOut: false, fullDayLeave: true, outstation: false, needsCheckInReview: false },
    { staffUserId: "responsive-trip", staffDisplayName: "Synthetic Outstation Staff", checkedIn: false, checkedOut: false, fullDayLeave: false, outstation: true, needsCheckInReview: false },
    { staffUserId: "responsive-review", staffDisplayName: "Synthetic Scheduled Staff Needing Review", checkedIn: false, checkedOut: false, fullDayLeave: false, outstation: false, needsCheckInReview: true, scheduledStartAt: `${browserToday}T01:00:00Z`, scheduledEndAt: `${browserToday}T09:00:00Z` }
  ];
  const attendanceDays = Array.from({ length: 30 }, (_, index) => {
    const date = new Date(`${browserToday}T12:00:00Z`);
    date.setUTCDate(date.getUTCDate() - (29 - index));
    const dateString = date.toISOString().slice(0, 10);
    const isToday = dateString === browserToday;
    const isYesterday = index === 28;
    const people = isToday ? attendancePeople : isYesterday ? [{
      ...attendancePeople[0], firstCheckInAt: `${dateString}T01:15:00Z`, lastCheckOutAt: `${dateString}T09:15:00Z`, checkedOut: true, verificationMethod: "OfficeIp"
    }] : [];
    return { date: dateString, checkedIn: isToday || isYesterday ? 1 : 0, fullDayLeave: isToday ? 1 : 0, outstation: isToday ? 1 : 0, scheduledReview: isToday ? 1 : 0, people };
  });
  fixtures["/api/hr/dashboard"] = { today: browserToday, checkedInToday: 1, checkedOutToday: 0, openSessionsToday: 1, officeQrSessionsToday: 1, manualSessionsToday: 0, outstationSessionsToday: 0, pendingBusinessTripRequests: 1, activeOutstationToday: 0, upcomingApprovedTrips: 1, fullDayLeaveToday: 1, outstationToday: 1, scheduledReviewToday: 1, days: attendanceDays };
  const emptyCollectionState = new Set(emptyCollectionTemplate);
  const emptyCollections = emptyCollectionState;
  const unknownRequests = new Set();
  const diagnostics = { consoleErrors: [], failedRequests: [] };
  const errors = [];
  const results = [];
  await mkdir(output, { recursive: true });
  await context.addInitScript(({ routes }) => {
  for (const role of ["BossAdmin", "HrSalary", "Sales"])
    for (const route of routes) localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent(`responsive-test:${role}`)}:${encodeURIComponent(`/${route}`)}`, "seen");
  }, { routes: [...new Set([...routes, "loans", "delivery"])] });
fixtures["/api/whatsapp/assistant/connection"] = { enabled: false, state: "Disabled", language: "ms" };
let connectionChecks = false;
const connectionMutations = [];
let catalogChecks = false;
const catalogMutations = [];
// Requests never reach a real API. Only explicitly selected synthetic flows accept mutations.
await context.route("**/api/**", async route => {
  const request = route.request();
  const url = new URL(request.url());
  const path = url.pathname === "/api/hr/availability-calendar" ? url.pathname + url.search : url.pathname;
  if (path === "/api/debt-recoveries/monthly-reminders" && request.method() === "GET") {
    const reminderDate = `${url.searchParams.get("month")}-18`;
    await route.fulfill({ json: { ...fixtures[path], reminderDate } });
    return;
  }
  if (path === "/api/hr/dashboard" && request.method() === "GET") {
    const dashboard = fixtures[path];
    const from = url.searchParams.get("from");
    const to = url.searchParams.get("to");
    await route.fulfill({ json: { ...dashboard, days: dashboard.days.filter(day => (!from || day.date >= from) && (!to || day.date <= to)) } });
    return;
  }
  if (path === "/api/hr/leave-requests/preview" && request.method() === "POST") {
    const body = request.postDataJSON() ?? {};
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ ...fixtures[path], staffUserId: body.staffUserId ?? "responsive-test" }) });
    return;
  }
  if (connectionChecks && request.method() === "POST" && ["/api/whatsapp/assistant/connection", "/api/whatsapp/assistant/disconnect"].includes(path)) {
    connectionMutations.push({ path, body: request.postDataJSON() });
    const linking = path.endsWith("/connection");
    const manual = request.postDataJSON()?.manualLink === true;
    fixtures["/api/whatsapp/assistant/connection"] = { enabled: true, invitationAvailable: true, state: linking ? "AwaitingVerification" : "Disconnected", language: "ms", ...(linking ? { maskedNumber: "***6789", invitationState: "Queued", expiresAt: Math.floor(Date.now() / 1000) + 600 } : {}) };
    if (manual) Object.assign(fixtures["/api/whatsapp/assistant/connection"], { invitationAvailable: false, manualLinkAvailable: true, invitationState: "NotRequested" });
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(linking ? { command: "link " + "A".repeat(32), invitationState: manual ? "NotRequested" : "Queued", businessDisplayNumber: "60111111111", expiresAt: Math.floor(Date.now() / 1000) + 600 } : { message: "Synthetic disconnect" }) });
    return;
  }
  if (catalogChecks && ["POST", "PUT"].includes(request.method()) && /^\/api\/vehicle-catalog\/models(?:\/[^/]+)?$/.test(path)) {
    const body = request.postDataJSON();
    catalogMutations.push({ path, method: request.method(), body });
    if (body.model === "DUPLICATE") {
      diagnostics.catalogDuplicateCheck = true;
      await route.fulfill({ status: 400, contentType: "application/json", body: JSON.stringify({ message: "This make and model already exists." }) });
      return;
    }
    const saved = { ...body, id: request.method() === "POST" ? `catalog-created-${catalogMutations.length}` : path.split("/").at(-1) };
    fixtures["/api/vehicle-catalog/models"] = request.method() === "POST"
      ? [...fixtures["/api/vehicle-catalog/models"], saved]
      : fixtures["/api/vehicle-catalog/models"].map(item => item.id === saved.id ? saved : item);
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify(saved) });
    return;
  }
  const known = path in fixtures || emptyCollections.has(path);
  if (request.method() === "GET" && !known) unknownRequests.add(path);
  const status = request.method() !== "GET" ? 422 : known ? 200 : 404;
  await route.fulfill({ status, contentType: "application/json", body: JSON.stringify(status === 200 ? (path in fixtures ? fixtures[path] : []) : { message: "Synthetic test response: no record was saved." }) });
});
page.setDefaultTimeout(15000);
page.setDefaultNavigationTimeout(45000);
page.on("pageerror", error => errors.push(error.message));
const expectedHrErrors = new Map();
page.on("console", message => {
  if (message.type() !== "error") return;
  const source = message.location().url;
  const endpoint = source.startsWith("http") ? new URL(source).pathname : "";
  if (expectedHrErrors.get(endpoint) === message.text()) {
    expectedHrErrors.delete(endpoint);
    return;
  }
  diagnostics.consoleErrors.push(message.text());
});
page.on("requestfailed", request => { if (request.failure()?.errorText !== "net::ERR_ABORTED") diagnostics.failedRequests.push({ url: request.url(), error: request.failure()?.errorText }); });
async function inspect(name, width) {
  await page.evaluate(async () => {
    // Drawers start their transition on the next paint after React commits.
    // Observe the settled panel, not the transient off-screen entrance frame.
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    const animations = document.getAnimations().filter(animation => {
      // Native details can keep a descendant animation running without painting it.
      // Only visible motion needs to settle before inspecting the current view.
      const target = animation.effect?.target;
      if (target instanceof Element) {
        const closedDetails = target.closest("details:not([open])");
        if (closedDetails && !closedDetails.querySelector(":scope > summary")?.contains(target)) return false;
        if (!target.getClientRects().length || !target.checkVisibility()) return false;
      }
      const duration = animation.effect?.getComputedTiming().activeDuration;
      if (animation.playState !== "running" || !Number.isFinite(duration)) return false;
      // Ant Design's absolute, pointer-free click ripple fades for two seconds.
      // Capture its settled state without charging every layout check that delay.
      if (target instanceof Element && target.closest(".ant-wave")) {
        animation.finish();
        return false;
      }
      return true;
    });
    await Promise.all(animations.map(animation => animation.finished.catch(() => undefined)));
    await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
  });
  const layout = await page.evaluate(() => {
    const viewport = document.documentElement.clientWidth;
    const visible = element => element.getClientRects().length
      && (() => {
        const drawer = element.closest(".ant-drawer");
        if (drawer && !drawer.classList.contains("ant-drawer-open")) return false;
        const wrapper = element.closest(".ant-drawer-content-wrapper");
        if (!wrapper) return true;
        const rect = wrapper.getBoundingClientRect();
        return rect.right > -1 && rect.left < document.documentElement.clientWidth + 1;
      })()
      && (element.checkVisibility?.() ?? true)
      && getComputedStyle(element).visibility !== "hidden";
    const outside = [...document.querySelectorAll("button,a,input,.ant-select,.ant-picker,.ant-form-item,.moduleCommandBar,.mobileRecordCard > *,.ant-picker-panel-container,.ant-modal-container")].filter(visible).filter(element => {
      if (!element.matches(".ant-picker-panel-container") && element.closest(".ant-table,.ant-tabs-nav-list,.ant-select-dropdown,.ant-picker-dropdown")) return false;
      const r = element.getBoundingClientRect();
      return r.width > 0 && (r.left < -1 || r.right > viewport + 1);
    }).map(element => ({ tag: element.tagName, class: element.className, text: (element.textContent ?? "").slice(0, 60), left: Math.round(element.getBoundingClientRect().left), right: Math.round(element.getBoundingClientRect().right) }));
    const overlappingSelects = [...document.querySelectorAll(".ant-select")].filter(visible).filter(element => {
      const selector = element.querySelector('[role="combobox"]');
      return selector && selector.getBoundingClientRect().bottom > element.getBoundingClientRect().bottom + 1;
    }).map(element => ({ class: element.className, height: element.getBoundingClientRect().height, selectorHeight: element.querySelector('[role="combobox"]').getBoundingClientRect().height, top: element.getBoundingClientRect().top, selectorTop: element.querySelector('[role="combobox"]').getBoundingClientRect().top }));
    const searchGeometry = viewport <= 1024 ? [...document.querySelectorAll(".ant-input-search")].filter(visible).flatMap(search => {
      const field = search.querySelector(".ant-input-affix-wrapper") ?? search.querySelector("input.ant-input");
      const button = search.querySelector(".ant-input-search-btn");
      if (!field || !button) return [];
      const a = field.getBoundingClientRect();
      const b = button.getBoundingClientRect();
      const input = search.querySelector("input.ant-input").getBoundingClientRect();
      return Math.abs(a.top - b.top) > 2 || Math.abs(a.height - b.height) > 2 || a.height < 44 || input.top < a.top || input.bottom > a.bottom
        ? [{ placeholder: search.querySelector("input").placeholder, fieldHeight: a.height, buttonHeight: b.height, fieldTop: a.top, buttonTop: b.top }]
        : [];
    }) : [];
    const creationActions = viewport <= 1024 ? [...document.querySelectorAll(".ant-pro-card-extra .ant-btn,.tableToolbar > .ant-btn")].filter(visible).filter(button => /^(New |Prepare sales invoice|Manual loan record|Record cash handover|Record Cash Received|Generate 5-minute QR)/.test(button.textContent.trim())).map(button => {
      const box = button.getBoundingClientRect();
      const parent = button.closest(".ant-pro-card-extra,.tableToolbar").getBoundingClientRect();
      return { text: button.textContent.trim(), width: box.width, height: box.height, rightGap: parent.right - box.right, parentWidth: parent.width };
    }) : [];
    const invalidCreationActions = creationActions.filter(action => Math.abs(action.rightGap) > 2 || action.height < 44 || (action.text.length < 30 && action.parentWidth > 240 && action.width >= action.parentWidth - 2));
    const oversizedSearchForms = viewport <= 720 ? [...document.querySelectorAll(".operationsProTable .ant-pro-query-filter")].filter(visible).filter(form => form.getBoundingClientRect().height > 220).map(form => ({ height: Math.round(form.getBoundingClientRect().height), text: form.textContent.slice(0, 100) })) : [];
    const controlIssues = [];
    if (viewport <= 1024) {
      const controls = [...document.querySelectorAll(".ant-btn,.ant-radio-button-wrapper")].filter(visible);
      for (const control of controls) {
        const box = control.getBoundingClientRect();
        const walker = document.createTreeWalker(control, NodeFilter.SHOW_TEXT);
        let textNode;
        while ((textNode = walker.nextNode())) {
          if (!textNode.textContent.trim() || textNode.parentElement.closest("svg,.anticon")) continue;
          const range = document.createRange();
          range.selectNodeContents(textNode);
          if ([...range.getClientRects()].some(rect => rect.left < box.left - 2 || rect.right > box.right + 2 || rect.top < box.top - 2 || rect.bottom > box.bottom + 2)) {
            controlIssues.push({ kind: "text-outside-control", text: control.textContent.trim() });
            break;
          }
        }
      }
      const actions = [...document.querySelectorAll(".mobileRecordFooter .ant-btn,.leadMobileActions .ant-btn")].filter(visible);
      const canvas = document.createElement("canvas").getContext("2d");
      for (const action of actions) {
        const box = action.getBoundingClientRect();
        const text = action.textContent.trim();
        canvas.font = getComputedStyle(action).font;
        if (box.height < 43) controlIssues.push({ kind: "small-touch-target", text, height: box.height });
        if (text.length < 30 && box.width > Math.max(120, canvas.measureText(text).width + 48)) controlIssues.push({ kind: "stretched-action", text, width: box.width });
      }
      for (const group of [...document.querySelectorAll(".mobileRecordFooter .tableActionGroup,.leadMobileActions .leadActionGroup")].filter(visible)) {
        const buttons = [...group.querySelectorAll(".ant-btn")].filter(visible);
        if (!buttons.length) continue;
        const container = group.closest(".mobileRecordFooter,.leadMobileActions").getBoundingClientRect();
        if (Math.abs(container.right - Math.max(...buttons.map(button => button.getBoundingClientRect().right))) > 2) controlIssues.push({ kind: "actions-not-right-aligned", text: group.textContent.trim() });
      }
      for (const footer of [...document.querySelectorAll(".hrMobileActions")].filter(visible)) {
        const rows = new Map();
        for (const button of [...footer.querySelectorAll(".ant-btn")].filter(visible)) {
          const box = button.getBoundingClientRect();
          const row = Math.round(box.top);
          rows.set(row, Math.max(rows.get(row) ?? 0, box.right));
        }
        if ([...rows.values()].some(right => Math.abs(footer.getBoundingClientRect().right - right) > 2)) controlIssues.push({ kind: "hr-actions-not-right-aligned", text: footer.textContent.trim() });
      }
      for (let i = 0; i < actions.length; i++) for (let j = i + 1; j < actions.length; j++) {
        const a = actions[i].getBoundingClientRect();
        const b = actions[j].getBoundingClientRect();
        if (Math.min(a.right, b.right) - Math.max(a.left, b.left) > 2 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 2) controlIssues.push({ kind: "overlapping-actions", text: [actions[i].textContent.trim(), actions[j].textContent.trim()] });
      }
    }
    return { viewport, scrollWidth: document.documentElement.scrollWidth, outside, overlappingSelects, searchGeometry, creationActions, invalidCreationActions, oversizedSearchForms, controlIssues };
  });
  const currentErrors = errors.splice(0);
  results.push({ name, width, ...layout, errors: currentErrors });
  const hasLayoutFailure = layout.outside.length || layout.overlappingSelects.length || layout.scrollWidth > layout.viewport + 1 || layout.controlIssues.length || currentErrors.length;
  if ((visualEvidence && [320, 360, 390, 719, 720, 721, 820, 1024, 1025, 1440].includes(width)) || hasLayoutFailure) await page.screenshot({ path: `${output}/${name}-${width}.png`, fullPage: true });
  if (visualEvidence && routes.includes(name)) await page.screenshot({ path: `${output}/${name}-${width}-entry.png` });
}
async function activateSection(label) {
  const picker = page.locator(".responsiveSectionPicker .responsiveSectionSelect");
  if (await picker.isVisible()) {
    await picker.click();
    const dropdown = page.locator(".responsiveSectionDropdown:visible");
    await dropdown.locator(".ant-select-item-option").filter({ hasText: label }).click();
    await dropdown.waitFor({ state: "hidden" });
  } else if (await page.locator(".hrMobileSectionPicker .fullWidth").isVisible()) {
    await page.locator(".hrMobileSectionPicker .fullWidth").click();
    const dropdown = page.locator(".hrSectionOptions:visible");
    await dropdown.locator(".ant-select-item-option").filter({ hasText: label }).click();
    await dropdown.waitFor({ state: "hidden" });
  } else {
    const escapedTabLabel = label.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
    const tab = page.getByRole("tab", { name: new RegExp(`${escapedTabLabel}(?:\\s*\\d+)?$`) });
    await tab.focus();
    await tab.press("Enter");
  }
}
function visibleDialogSurface() {
  return page.getByRole("dialog").filter({ visible: true }).or(page.locator(".ant-modal:visible,.ant-drawer:visible")).last();
}
async function closeOverlay() {
  const close = page.locator(".ant-modal-close:visible,.ant-drawer-close:visible").last();
  if (await close.isVisible().catch(() => false)) await close.click();
  else await page.keyboard.press("Escape");
  await expect(page.getByRole("dialog").filter({ visible: true })).toHaveCount(0);
  await expect(page.locator(".ant-drawer-open")).toHaveCount(0);
  await expect(page.locator(".ant-modal-wrap:visible,.ant-modal:visible")).toHaveCount(0);
}
// A backdrop must not invoke cancellation, discard confirmation, or reset a draft.
async function verifyModalBackdropDraft(dialog, input, value) {
  const dialogCount = await page.getByRole("dialog").filter({ visible: true }).count();
  await input.fill(value);
  await page.locator(".ant-modal-wrap:visible").last().click({ position: { x: 2, y: 2 } });
  await expect(dialog).toBeVisible();
  await expect(page.getByRole("dialog").filter({ visible: true })).toHaveCount(dialogCount);
  await expect(input).toHaveValue(value);
}
// Critical mutation coverage: a repeated tap must not create duplicate lead work,
// and a terminal loan transition must require confirmation and retain failed input.
async function verifyLeadRecovery() {
  const original = structuredClone(fixtures["/api/leads"]);
  const lead = original.find(item => item.status === "New" && !item.customerId);
  const writes = [];
  let release;
  const pattern = `**/api/leads/${lead.id}`;
  await page.route(pattern, async route => {
    writes.push(route.request().postDataJSON());
    if (writes.length === 1) {
      await new Promise(resolve => { release = resolve; });
      return route.fulfill({ status: 503, json: { message: "Synthetic lead save failed. Please retry." } });
    }
    const saved = { ...writes.at(-1), takenByUserId: "responsive-test", takenByName: "Layout Test" };
    fixtures["/api/leads"] = fixtures["/api/leads"].map(item => item.id === saved.id ? saved : item);
    return route.fulfill({ status: 200, json: saved });
  });
  try {
    const expandGroup = page.locator(".desktopDataTable .ant-table-row-expand-icon-collapsed").filter({ visible: true }).first();
    if (await expandGroup.isVisible()) await expandGroup.click();
    const button = page.getByRole("button", { name: /Take Lead/ }).filter({ visible: true }).first();
    const feedback = button.locator("xpath=ancestor::div[contains(@class,'leadActionsWithFeedback')][1]");
    await button.click();
    await expect.poll(() => Boolean(release)).toBe(true);
    await expect(button).toBeDisabled();
    await expect(button).toHaveClass(/ant-btn-loading/);
    await button.dispatchEvent("click");
    expect(writes).toHaveLength(1);
    await inspect("lead-save-pending", width);
    release();
    await expect(feedback.getByRole("alert")).toContainText("Synthetic lead save failed");
    await expect(button).toBeEnabled();
    await inspect("lead-save-error", width);
    await button.click();
    await expect.poll(() => writes.length).toBe(2);
    await expect(page.getByRole("button", { name: "Take Lead", exact: true }).filter({ visible: true })).toHaveCount(0);
    expect(writes[0]).toMatchObject({ id: lead.id, status: "Contacted", customerId: "test-customer" });
    diagnostics.leadRecovery = "Pending duplicate blocked; rejected link visible; retry succeeds.";
  } finally {
    release?.();
    await page.unrouteAll({ behavior: "wait" });
    fixtures["/api/leads"] = original;
    await page.reload();
  }
}

async function verifyLoanCompletion() {
  const original = structuredClone(fixtures["/api/loans"]);
  const originalCheck = fixtures["/api/loans/test-loan/document-check"];
  fixtures["/api/loans"] = [{ ...original[0], status: "Approved", louApproved: true, louDone: false }];
  fixtures["/api/loans/test-loan/document-check"] = { isComplete: true, missingCategories: [] };
  const writes = [];
  let release;
  const pattern = "**/api/loans/test-loan";
  await page.route(pattern, async route => {
    writes.push(route.request().postDataJSON());
    if (writes.length === 1) {
      await new Promise(resolve => { release = resolve; });
      return route.fulfill({ status: 503, json: { message: "Synthetic loan completion failed. Please retry." } });
    }
    fixtures["/api/loans"] = [writes.at(-1)];
    return route.fulfill({ status: 200, json: writes.at(-1) });
  });
  try {
    await page.reload();
    const action = page.getByRole("button", { name: "Mark Done", exact: true }).filter({ visible: true });
    const dialog = page.getByRole("dialog", { name: "Complete loan / 完成贷款", exact: true });
    await expect(action).toBeEnabled();
    await action.click();
    await expect(dialog).toBeVisible();
    expect(writes).toHaveLength(0);
    await dialog.getByRole("button", { name: "Cancel", exact: true }).click();
    expect(writes).toHaveLength(0);
    await action.click();
    const confirm = dialog.getByRole("button", { name: /Confirm completion/ });
    await confirm.click();
    await expect.poll(() => Boolean(release)).toBe(true);
    await expect(confirm).toHaveClass(/ant-btn-loading/);
    await confirm.dispatchEvent("click");
    expect(writes).toHaveLength(1);
    release();
    await expect(dialog.getByRole("alert").filter({ hasText: "Synthetic loan completion failed" })).toBeVisible();
    await inspect("loan-completion-error", width);
    await confirm.click();
    await expect(dialog).toBeHidden();
    expect(writes).toHaveLength(2);
    expect(writes[1]).toMatchObject({ id: "test-loan", status: "Done", louDone: true });
    diagnostics.loanConfirmation = "Cancel writes nothing; pending duplicate blocked; failure retained; confirmed retry sends Done.";
  } finally {
    release?.();
    await page.unrouteAll({ behavior: "wait" });
    fixtures["/api/loans"] = original;
    fixtures["/api/loans/test-loan/document-check"] = originalCheck;
    await page.reload();
  }
}
async function inspectDetailTabs(route, width) {
  const overlay = visibleDialogSurface();
  if (!await overlay.isVisible().catch(() => false)) return;
  const visited = new Set();
  while (true) {
    const ids = await overlay.getByRole("tab").evaluateAll(tabs => tabs.filter(tab => tab.getClientRects().length).map(tab => tab.id));
    const id = ids.find(value => value && !visited.has(value));
    if (!id) break;
    visited.add(id);
    const tab = overlay.locator(`[id="${id}"]`);
    const label = await tab.innerText();
    await tab.focus();
    await tab.press("Enter");
    await inspect(`${route}-detail-tab-${visited.size}-${label.replace(/[^a-zA-Z0-9]+/g, "-")}`, width);
    if (route === "vehicles" && label === "Leads") {
      if (width <= 720) {
        const search = page.getByRole("searchbox", { name: "Search leads for this vehicle", exact: true });
        await search.fill("NO-MATCH");
        await page.locator(".vehicleLeadMobileList").getByText("No leads match these filters.", { exact: true }).waitFor();
        await inspect("vehicles-leads-empty-search", width);
        await search.fill("");
        await page.locator(".vehicleLeadMobileList .mobileRecordCard").first().waitFor();
      }
      if (visualEvidence) await page.locator("#vehicle-leads-card").screenshot({ path: `${output}/vehicle-leads-detail-${width}.png` });
    }
  }
}
async function verifyDashboardActionIdentity() {
  // A wrong deep link can select another application for the same vehicle.
  const paths = ["/api/priority-actions", "/api/dashboard/reminders", "/api/loans", "/api/customers", "/api/deliveries/workboard"];
  const original = Object.fromEntries(paths.map(path => [path, fixtures[path]]));
  const dueDate = "2026-01-01";
  fixtures["/api/customers"] = [...original["/api/customers"], { id: "second-borrower", name: "Second Application Borrower", phone: "0000000001" }];
  fixtures["/api/loans"] = [...original["/api/loans"], { ...original["/api/loans"][0], id: "second-loan", customerId: "second-borrower" }];
  fixtures["/api/loans/second-loan/banks"] = [];
  fixtures["/api/loans/second-loan/document-check"] = fixtures["/api/loans/test-loan/document-check"];
  fixtures["/api/deliveries/workboard"] = [...original["/api/deliveries/workboard"], { ...original["/api/deliveries/workboard"][0], id: "second-delivery", picName: "Second Delivery PIC" }];
  fixtures["/api/deliveries/second-delivery/activity"] = [];
  const recordActions = [
    ...["test-loan", "second-loan"].map(sourceId => ({ type: "LoanFollowUp", title: "Loan follow-up", target: "Loans", sourceType: "LoanApplication", sourceId })),
    ...["test-delivery", "second-delivery"].map(sourceId => ({ type: "DeliveryPreparation", title: "Delivery preparation", target: "Delivery", sourceType: "DeliverySchedule", sourceId }))
  ].map(action => ({ ...action, dueDate, subject: vehicle.plateNumber, vehicleId: vehicle.id }));
  fixtures["/api/priority-actions"] = [
    ...recordActions,
    ...["leave-one", "leave-two"].map(sourceId => ({ type: "LeaveApproval", title: "Leave request awaiting decision", target: "HrSalary", sourceType: "HrLeaveRequest", sourceId, dueDate, subject: "AnnualLeave" }))
  ];
  fixtures["/api/dashboard/reminders"] = recordActions.map(action => ({ ...action, vehiclePlate: vehicle.plateNumber }));
  await page.reload();
  const queue = page.locator(".dashboardPriorityCard").first();
  for (const title of ["Loan follow-up", "Delivery preparation", "Leave request awaiting decision"]) {
    await expect(queue.getByRole("button", { name: `Open ${title}`, exact: true }).filter({ visible: true })).toHaveCount(2);
  }
  await inspect("dashboard-distinct-source-actions", width);
  await expect(queue.getByRole("status").filter({ hasText: "Showing 6 of 6" })).toBeVisible();
  const filters = queue.locator(".dashboardFilterToggle");
  if (await filters.isVisible()) await filters.click();
  await queue.getByRole("button", { name: "Loans: 2 actions", exact: true }).click();
  await expect(queue.getByRole("status").filter({ hasText: "Showing 2 of 6" })).toBeVisible();
  await queue.getByRole("combobox", { name: "Priority action date", exact: true }).press("ArrowDown");
  await page.getByTitle("Today / 今日", { exact: true }).click();
  await expect(queue.getByRole("status").filter({ hasText: "Showing 0 of 6" })).toBeVisible();
  await expect(queue.getByText("No actions match these filters. Reset filters to see the full queue.", { exact: true }).filter({ visible: true })).toBeVisible();
  await expect(queue.getByText("6 need attention / 6 项需处理", { exact: true })).toBeVisible();
  await queue.getByRole("button", { name: "Delivery: 2 actions", exact: true }).click();
  await expect(queue.getByRole("button", { name: "Delivery: 2 actions", exact: true })).toHaveAttribute("aria-pressed", "true");
  await expect(queue.getByRole("button", { name: "Loans: 2 actions", exact: true })).toHaveAttribute("aria-pressed", "false");
  await expect(queue.getByRole("status").filter({ hasText: "Showing 0 of 6" })).toBeVisible();
  await queue.getByRole("button", { name: "Reset filters / 重置", exact: true }).click();
  await expect(queue.getByRole("button", { name: "All: 6 actions", exact: true })).toHaveAttribute("aria-pressed", "true");
  await queue.getByRole("button", { name: "Loans: 2 actions", exact: true }).click();
  await expect(queue.getByRole("status").filter({ hasText: "Showing 2 of 6" })).toBeVisible();

  await expect(queue.getByRole("button", { name: "Open Loan follow-up", exact: true }).filter({ visible: true })).toHaveCount(2);
  await expect(queue.getByRole("button", { name: "Open Delivery preparation", exact: true }).filter({ visible: true })).toHaveCount(0);
  await inspect("dashboard-filtered-workload", width);
  if (visualEvidence) await queue.screenshot({ path: `${output}/dashboard-filtered-workload-detail-${width}.png` });
  await queue.getByRole("button", { name: "Reset filters / 重置", exact: true }).filter({ visible: true }).first().click();

  await queue.getByRole("button", { name: "Open Loan follow-up", exact: true }).filter({ visible: true }).nth(1).click();
  await expect(page).toHaveURL(/loans\?loanId=second-loan$/);
  await expect(page.locator(".ant-descriptions").first()).toContainText("Second Application Borrower");
  await inspect("dashboard-exact-loan", width);
  await page.goBack();
  await queue.getByRole("button", { name: "Open Delivery preparation", exact: true }).filter({ visible: true }).nth(1).click();
  await expect(page).toHaveURL(/delivery\?deliveryId=second-delivery$/);
  await expect(page.getByRole("dialog")).toContainText("Second Delivery PIC");
  await inspect("dashboard-exact-delivery", width);
  await page.goBack();
  for (const path of paths) {
    if (original[path] === undefined) delete fixtures[path];
    else fixtures[path] = original[path];
  }
  delete fixtures["/api/loans/second-loan/document-check"];
  delete fixtures["/api/loans/second-loan/banks"];
  delete fixtures["/api/deliveries/second-delivery/activity"];
  await page.reload();
  diagnostics.dashboardActionIdentity = "Six distinct actions retained; duplicate reminder/action sources merged; second Loan and Delivery on one vehicle opened their exact records.";
}

async function verifyDashboardPendingWork() {
  const pendingWork = page.locator(".dashboardPending");
  const news = page.getByRole("region", { name: "Recent business activity / 近期业务动态" });
  await expect(pendingWork.locator(".ant-list-item")).toHaveCount(5);
  await expect(news.locator("article")).toHaveCount(5);
  if (visualEvidence) await page.locator(".dashboardUpdates").screenshot({ path: `${output}/updates-${width}.png` });
  if (width >= 1280) {
    const pendingBounds = await pendingWork.boundingBox();
    const newsBounds = await news.boundingBox();
    expect(Math.abs(pendingBounds.width - newsBounds.width)).toBeLessThanOrEqual(2);
    const pendingPager = await pendingWork.locator(".ant-pagination").boundingBox();
    const newsPager = await news.locator(".ant-pagination").boundingBox();
    expect(Math.abs(pendingPager.y - newsPager.y), "Both pagers share a baseline").toBeLessThanOrEqual(2);
    const lastRow = await pendingWork.locator(".ant-list-item").last().boundingBox();
    expect(pendingPager.y - lastRow.y - lastRow.height, "No empty half-panel below the pending rows").toBeLessThanOrEqual(32);
    expect(lastRow.y + lastRow.height).toBeLessThanOrEqual(pendingPager.y);
  }
  const lastNewsAction = news.locator("article").last().getByRole("button", { name: "Open / 查看" });
  await lastNewsAction.scrollIntoViewIfNeeded();
  await expect(lastNewsAction).toBeInViewport();
  await news.locator(".ant-pagination-next button").click();
  await expect(news.locator("article")).toHaveCount(2);
  await expect(news.locator("article").first()).toContainText("STOCK6");
  await news.locator(".ant-pagination-prev button").click();
  await expect(pendingWork.getByText("Pending / 待处理", { exact: true })).toHaveCount(5);
  await expect(pendingWork.getByText("Approved / 已批准", { exact: true })).toHaveCount(0);
  await pendingWork.locator(".ant-pagination-next button").click();
  await expect(pendingWork.locator(".ant-list-item")).toHaveCount(1);
  await expect(pendingWork).toContainText("TEST5");
  if (width >= 1280) {
    const row = await pendingWork.locator(".ant-list-item").boundingBox();
    const pager = await pendingWork.locator(".ant-pagination").boundingBox();
    expect(pager.y - row.y - row.height, "A short pending page stays compact").toBeLessThanOrEqual(96);
  }
  await pendingWork.locator(".ant-pagination-prev button").click();
  if (width === 1440) {
    const updates = fixtures["/api/dashboard/updates"];
    const refresh = page.locator(".dashboardUpdates").getByRole("button", { name: "Refresh / 刷新" });
    try {
      fixtures["/api/dashboard/updates"] = { news: updates.news, reminders: [] };
      await refresh.click();
      await expect(pendingWork).toContainText("No open follow-ups");
      await expect(news.locator("article")).toHaveCount(5);
      fixtures["/api/dashboard/updates"] = { news: [], reminders: updates.reminders };
      await refresh.click();
      await expect(news).toContainText("No recent activity");
      await expect(pendingWork.locator(".ant-list-item")).toHaveCount(5);
    } finally {
      fixtures["/api/dashboard/updates"] = updates;
      await refresh.click();
    }
  }
}

async function verifyDashboardClarity() {
  const status = label => page.getByRole("status", { name: `${label} data status`, exact: true });
  const updated = label => status(label).locator("time").getAttribute("datetime");
  await status("Calendar").locator("time").waitFor();
  await expect(page.locator("#operations-month-grid")).toBeVisible();
  if (width < 768) {
    await expect(page.locator(".operationsCalendarDesktopAgenda")).toContainText("Synthetic Customer With A Longer Display Name");
    if (visualEvidence) await page.locator(".operationsCalendar").screenshot({ path: `${output}/dashboard-calendar-month-detail-${width}.png` });
    await expect(page.getByRole("button", { name: "Hide month / 收起月历", exact: true })).toHaveAttribute("aria-expanded", "true");
    const eventCount = fixtures["/api/operations-calendar"].length;
    await page.locator(".operationsCalendar .ant-picker-cell").filter({ has: page.getByRole("img", { name: new RegExp(`^${eventCount} events:`) }) }).first().click();
    await expect(page.getByRole("dialog")).toContainText("Synthetic Customer With A Longer Display Name");
    await inspect("dashboard-populated-day-agenda", width);
    await closeOverlay();
  } else {
    await expect(page.locator(".operationsCalendarDesktopAgenda")).toContainText("Synthetic Customer With A Longer Display Name");
  }
  const actionTime = await updated("Actions");
  let calendarTime = await updated("Calendar");
  const summaryTime = await updated("Summary");
  await expect(page.locator(".dashboardLeadFollowUp")).toContainText("12 enquiries created in all time");
  // Losses must remain inside the actual rendered chart viewport.
  const bars = await page.locator(".dashboardMarginTrend-sold .dashboardTrendBar").evaluateAll(bars => bars.map(bar => ({ y: Number(bar.getAttribute("y")), height: Number(bar.getAttribute("height")), viewportHeight: Number(bar.closest("svg").getAttribute("height")) })));
  if (!bars.length || bars.some(bar => bar.y < 0 || bar.y + bar.height > bar.viewportHeight)) throw new Error("A financial loss was missing or clipped from the chart.");
  await page.getByRole("button", { name: /Outstanding Collection/ }).click();
  const dialog = page.getByRole("dialog");
  await expect(dialog).toContainText("12,000");
  await expect(dialog).toContainText("3,000");
  const payments = dialog.getByRole("button", { name: /Open Outstanding Payment/ });
  const debt = dialog.getByRole("button", { name: /Open Open Debt Recovery/ });
  await expect(payments).toBeVisible();
  await expect(debt).toBeVisible();
  await inspect("dashboard-collection-categories", width);
  await payments.click();
  await expect(page).toHaveURL(/finance\?tab=payments&attention=open/);
  await page.goBack();
  await page.getByRole("button", { name: /Outstanding Collection/ }).click();
  await page.getByRole("dialog").getByRole("button", { name: /Open Open Debt Recovery/ }).click();
  await expect(page).toHaveURL(/finance\?tab=debt&attention=open/);
  await page.goBack();
  await status("Calendar").locator("time").waitFor();
  calendarTime = await updated("Calendar");
  const extraRequests = [];
  const recordRequest = request => { const path = new URL(request.url()).pathname; if (["/api/dashboard/reminders", "/api/priority-actions", "/api/operations-calendar"].includes(path)) extraRequests.push(path); };
  page.on("request", recordRequest);
  await page.locator(".dashboardAnalyticsControls .ant-select").first().click();
  await page.getByText("Last month", { exact: true }).last().click();
  await expect.poll(() => updated("Summary")).not.toBe(summaryTime);
  await expect(status("Summary")).not.toContainText("Loading");
  expect(await updated("Actions")).toBe(actionTime);
  expect(await updated("Calendar")).toBe(calendarTime);
  expect(extraRequests).toEqual([]);
  page.off("request", recordRequest);
  // A failing summary cannot hide an independently loaded action or calendar.
  const fail = route => route.fulfill({ status: 503, contentType: "application/json", body: JSON.stringify({ message: "Synthetic panel unavailable" }) });
  const summaryPattern = "**/api/dashboard/summary*";
  await page.route(summaryPattern, fail);
  await page.locator(".dashboardSnapshotActions").getByRole("button", { name: "Refresh summary", exact: true }).click();
  await expect(status("Summary")).toContainText("Update failed");
  expect(await updated("Actions")).toBe(actionTime);
  expect(await updated("Calendar")).toBe(calendarTime);
  await expect(page.getByRole("button", { name: "Open Settlement deadline due" }).filter({ visible: true })).toBeVisible();
  await expect(page.locator(".operationsCalendar")).toBeVisible();
  await inspect("dashboard-summary-unavailable", width);
  await page.unroute(summaryPattern, fail);
  await page.locator(".dashboardSnapshotActions").getByRole("button", { name: "Refresh summary", exact: true }).click();
  await expect(status("Summary")).not.toContainText("Update failed");
  await expect(status("Summary")).not.toContainText("Loading");
  await expect(status("Summary").locator("time")).toBeVisible();
  // A failed action refresh preserves its last complete timestamp, never all clear.
  await page.route("**/api/priority-actions", fail);
  await page.getByRole("button", { name: "Refresh actions", exact: true }).click();
  await expect(status("Actions")).toContainText("Update failed");
  expect(await updated("Actions")).toBe(actionTime);
  await expect(page.locator(".dashboardPriorityCard").first()).toContainText("Check incomplete");
  await expect(page.locator(".dashboardPriorityCard").first()).not.toContainText("All clear");
  await inspect("dashboard-actions-unavailable", width);
  await page.unroute("**/api/priority-actions", fail);
  await page.getByRole("button", { name: "Refresh actions", exact: true }).click();
  await expect(status("Actions")).not.toContainText("Update failed");
  await expect.poll(() => updated("Actions")).not.toBe(actionTime);
  const goodSummaryTime = await updated("Summary");
  // Calendar failure must not manufacture an empty schedule or alter other clocks.
  await page.route("**/api/operations-calendar*", fail);
  await page.locator(".operationsCalendar").getByRole("button", { name: "Refresh calendar", exact: true }).click();
  await expect(status("Calendar")).toContainText("Update failed");
  expect(await updated("Calendar")).toBe(calendarTime);
  expect(await updated("Summary")).toBe(goodSummaryTime);
  await expect(page.locator(".operationsCalendar")).not.toContainText("No scheduled events");
  await inspect("dashboard-calendar-unavailable", width);
  await page.unroute("**/api/operations-calendar*", fail);
  await page.locator(".operationsCalendar").getByRole("button", { name: "Refresh calendar", exact: true }).click();
  await expect(status("Calendar")).not.toContainText("Update failed");
  await expect.poll(() => updated("Calendar")).not.toBe(calendarTime);
  diagnostics.dashboardFailureChecks = "Summary, actions and calendar failures were injected as HTTP 503; unaffected panels and last successful timestamps verified.";
}

async function verifyRepairReviewTotal() {
  const pattern = "**/api/repair-review";
  const rows = Array.from({ length: 25 }, (_, index) => ({ ...fixtures["/api/repair-review"][0], id: `review-${index}`, supplierInvoiceId: `invoice-${index}`, plateNumber: index < 15 ? "GROUPA" : "GROUPB", amount: 100.01, needsReview: index === 0 }));
  await page.route(pattern, route => route.fulfill({ json: rows }));
  await page.reload({ waitUntil: "domcontentloaded" });
  const panel = page.locator(".repairReviewPanel");
  const total = panel.getByText(/Total amount \/ 总金额/).filter({ visible: true });
  await expect(total).toContainText("RM 2,500.25");
  const records = width <= 720 ? panel.locator(".mobileRecordCard:visible") : panel.locator("tbody tr.ant-table-row:visible");
  await expect(records).toHaveCount(10);
  await expect(records.first().getByRole("button", { name: "Record payment", exact: false })).toHaveCount(0);
  await expect(records.nth(1).getByRole("button", { name: "Record payment", exact: false })).toBeVisible();
  const chooser = panel.locator(".ant-pagination-options:visible .ant-select");
  await expect(chooser).toBeVisible();
  await chooser.click();
  await page.locator(".ant-select-item-option").filter({ hasText: /^20 \/ page$/ }).click();
  await expect(records).toHaveCount(20);
  await expect(total).toContainText("RM 2,500.25");
  await chooser.click();
  await page.locator(".ant-select-item-option").filter({ hasText: /^10 \/ page$/ }).click();
  await expect(records).toHaveCount(10);
  if (width <= 720) await panel.getByRole("textbox", { name: "Car plate", exact: true }).fill("GROUPA");
  else {
    await panel.locator('input[id$="plate"]').fill("GROUPA");
    await panel.getByRole("button", { name: "Search", exact: true }).click();
  }
  await expect(total).toContainText("RM 1,500.15");
  const footerLayout = await total.evaluate(element => {
    const footer = element.closest(".ant-pagination");
    const footerRect = footer.getBoundingClientRect();
    const totalRect = element.getBoundingClientRect();
    const controlsRect = footer.querySelector(".ant-pagination-prev").getBoundingClientRect();
    return {
      leftInset: totalRect.left - footerRect.left - parseFloat(getComputedStyle(footer).paddingLeft),
      withinViewport: footerRect.right <= document.documentElement.clientWidth,
      controlsAtRight: controlsRect.left > totalRect.right,
      sameRow: Math.abs(controlsRect.top - totalRect.top) < 16
    };
  });
  expect(Math.abs(footerLayout.leftInset)).toBeLessThanOrEqual(2);
  expect(footerLayout.withinViewport).toBe(true);
  if (width >= 1025) {
    expect(footerLayout.controlsAtRight).toBe(true);
    expect(footerLayout.sameRow).toBe(true);
  }
  await inspect("repair-filtered-total", width);
  await page.unroute(pattern);
  let releaseReceipts;
  const receiptsPending = new Promise(resolve => { releaseReceipts = resolve; });
  await page.route(pattern, async route => {
    await receiptsPending;
    await route.fulfill({ status: 503, json: { message: "Synthetic receipt load failure" } });
  });
  await page.reload({ waitUntil: "domcontentloaded" });
  await expect(total).toContainText("Loading");
  releaseReceipts();
  await expect(panel.getByText("Unable to load repair receipts", { exact: false })).toBeVisible();
  await expect(total).toContainText("Unavailable");
  await expect(total).not.toContainText("RM");
  diagnostics.repairTotalFailureCheck = true;
  await page.unroute(pattern);
  await page.reload({ waitUntil: "domcontentloaded" });
  await expect(total).toContainText("RM 1,200.00");
}

async function verifyRepairReceiptBatch() {
  const secondVehicle = { ...vehicle, id: "second-car", plateNumber: "TEST5678" };
  fixtures["/api/vehicle-lookup"] = [vehicle, secondVehicle];
  fixtures["/api/supplier-master"] = [
    { id: "batch-supplier", companyName: "Synthetic Batch Workshop", status: "Active" },
    { id: "other-supplier", companyName: "Synthetic Bodyworks", tinNumber: "TEST-ID-02", status: "Active" }
  ];
  await page.reload({ waitUntil: "domcontentloaded" });
  const mutations = [];
  const ocrUploads = [];
  await page.route("**/api/repairs/receipt-batch/ocr", route => {
    const upload = route.request().postData() ?? "";
    const name = upload.includes("first.pdf") ? "first.pdf" : upload.includes("second.jpg") ? "second.jpg" : "replacement.jpg";
    ocrUploads.push(name);
    const fields = upload.includes("first.pdf")
      ? { invoiceNumber: "R-100", invoiceDate: "2026-11-01", plateNumberOnInvoice: "TEST1234", amount: "100.05" }
      : { receiptNumber: "R-200", invoiceDate: "2026-11-02", amount: "25.45", ...(upload.includes("second.jpg")
        ? { supplierName: "Unlisted Workshop" }
        : { supplierName: "Synthetic Batch Workshop", supplierTinNumber: "TEST-ID-02" }) };
    const ocrPreviewToken = name === "first.pdf" ? "first-token" : name === "second.jpg" ? "old-second-token" : undefined;
    const warnings = name === "replacement.jpg" ? ["OCR history could not be retained for this file."] : [];
    return route.fulfill({ json: { fields, lineItems: [], ocrPreviewToken, warnings } });
  });
  await page.route("**/api/repairs/receipt-batch/availability?*", route => route.fulfill({
    json: { available: new URL(route.request().url()).searchParams.get("invoiceNumber") !== "R-100" }
  }));
  await page.route("**/api/repairs/receipt-batch", async route => {
    const request = route.request();
    const form = await new Request(request.url(), {
      method: "POST",
      headers: { "content-type": request.headers()["content-type"] },
      body: request.postDataBuffer()
    }).formData();
    mutations.push({ batch: JSON.parse(form.get("batch")), files: form.getAll("files").map(file => file.name) });
    await route.fulfill({ json: { receipts: [{ allocations: [] }] } });
  });

  await page.getByRole("button", { name: /New Repair/ }).click();
  const dialog = page.getByRole("dialog", { name: /New Repair/ });
  await expect(dialog.getByRole("button", { name: /Upload PDF or photo/ })).toHaveCount(0);
  const supplier = dialog.getByRole("combobox", { name: /Supplier/ });
  await supplier.fill("Synthetic Batch Workshop");
  await supplier.press("ArrowDown");
  await supplier.press("Enter");
  await dialog.locator('input[type="file"]').setInputFiles({ name: "first.pdf", mimeType: "application/pdf", buffer: Buffer.from("%PDF-1.4 synthetic") });
  const first = dialog.getByRole("region", { name: /Receipt 1/ });
  const firstNumber = first.getByRole("textbox", { name: /Receipt or invoice number/ });
  await expect(firstNumber).toHaveValue("R-100");
  await expect(first.getByRole("combobox", { name: /Car plate/ })).toHaveValue("TEST1234");
  await expect(first.getByRole("spinbutton", { name: /Allocated amount/ })).toHaveCount(0);
  await expect(first.getByRole("checkbox", { name: /Use Synthetic Batch Workshop/ })).toHaveCount(0);
  await inspect("repair-receipt-single", width);
  if (visualEvidence) await dialog.screenshot({ path: `${output}/repair-receipt-single-form-${width}.png` });
  const review = dialog.getByRole("button", { name: /Review & save/ });
  await review.click();
  await expect(first.getByText(/This reference is already in use/)).toBeVisible();
  await firstNumber.fill("R-101");
  await first.getByText("Payment terms / 付款条款", { exact: true }).click();
  const firstDueDate = first.getByRole("textbox", { name: /Payment due date/ });
  await firstDueDate.fill("2026-10-31");
  await firstDueDate.press("Enter");
  await review.click();
  await expect(first.getByText(/Payment due date cannot be before/)).toBeVisible();
  await firstDueDate.fill("2026-11-15");
  await firstDueDate.press("Enter");
  await first.getByRole("button", { name: /Add vehicle/ }).click();
  const firstPlates = first.getByRole("combobox", { name: /Car plate/ });
  const amounts = first.getByRole("spinbutton", { name: /Allocated amount/ });
  await firstPlates.nth(1).fill("UNKNOWN9");
  await expect(first.getByText(/does not match a unique vehicle/)).toBeVisible();
  await firstPlates.nth(1).fill("TEST5678");
  await amounts.nth(0).fill("60.02");
  await amounts.nth(1).fill("40.02");
  await review.click();
  await expect(first.getByText(/Vehicle amounts must add up/)).toBeVisible();
  await amounts.nth(1).fill("40.03");

  await dialog.getByRole("button", { name: /Add another receipt/ }).click();
  const second = dialog.getByRole("region", { name: /Receipt 2/ });
  await second.locator('input[type="file"]').setInputFiles({ name: "second.jpg", mimeType: "image/jpeg", buffer: Buffer.from("synthetic photograph") });
  await expect(second.getByRole("textbox", { name: /Receipt or invoice number/ })).toHaveValue("R-200");
  await second.getByRole("combobox", { name: /Car plate/ }).fill("TEST5678");
  await expect(second.getByText(/Scanned supplier.*Unlisted Workshop/)).toBeVisible();
  await review.click();
  await expect(second.getByText(/Confirm the supplier mismatch/)).toBeVisible();
  await second.getByRole("checkbox", { name: /Use Synthetic Batch Workshop/ }).check();
  await second.locator('input[type="file"]').setInputFiles({ name: "replacement.jpg", mimeType: "image/jpeg", buffer: Buffer.from("synthetic replacement photograph") });
  await expect(second.getByText("OCR history could not be retained for this file.")).toBeVisible();
  await expect(second.getByText(/Scanned supplier.*Synthetic Batch Workshop.*TEST-ID-02/)).toBeVisible();
  const acknowledge = second.getByRole("checkbox", { name: /Use Synthetic Batch Workshop/ });
  await expect(acknowledge).not.toBeChecked();
  await second.getByRole("combobox", { name: /Car plate/ }).fill("TEST5678");
  await review.click();
  await expect(second.getByText(/Confirm the supplier mismatch/)).toBeVisible();
  await acknowledge.check();
  await expect(dialog.getByText(/Batch total.*125\.50/)).toBeVisible();
  await inspect("repair-receipt-batch", width);
  await review.click();
  const confirmation = page.getByRole("dialog", { name: /Confirm repair receipts/ });
  await expect(confirmation.getByText(/Batch total.*125\.50/)).toBeVisible();
  await expect(confirmation.getByText(/Payment due date.*2026-11-15/)).toBeVisible();
  expect(mutations).toHaveLength(0);
  await inspect("repair-receipt-batch-confirmation", width);
  await confirmation.getByRole("button", { name: /Save receipts/ }).click();
  await expect(dialog).toBeHidden();
  expect(mutations).toHaveLength(1);
  expect(mutations[0].files).toEqual(["first.pdf", "replacement.jpg"]);
  expect(ocrUploads).toEqual(["first.pdf", "second.jpg", "replacement.jpg"]);
  expect(mutations[0].batch.receipts.map(receipt => receipt.ocrPreviewToken)).toEqual(["first-token", undefined]);
  expect(mutations[0].batch.supplierId).toBe("batch-supplier");
  expect(mutations[0].batch.receipts.map(receipt => receipt.dueDate)).toEqual(["2026-11-15", undefined]);
  expect(mutations[0].batch.receipts.map(receipt => [receipt.invoiceNumber, receipt.invoiceDate, receipt.totalAmount, receipt.allocations.map(({ vehicleId, amount }) => [vehicleId, amount])])).toEqual([
    ["R-101", "2026-11-01", 100.05, [[vehicle.id, 60.02], [secondVehicle.id, 40.03]]],
    ["R-200", "2026-11-02", 25.45, [[secondVehicle.id, 25.45]]]
  ]);
}

try {
  await page.setViewportSize({ width, height: Number(process.env.RESPONSIVE_HEIGHT ?? 900) });
  for (const route of routes) {
      await page.goto(`${baseURL}/${route}`, { waitUntil: "domcontentloaded" });
      await page.locator(".moduleCommandBar").waitFor({ timeout: 30000 });
      await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
      const spinner = page.locator(".ant-spin-spinning");
      if (await spinner.count()) await spinner.first().waitFor({ state: "hidden" });
      await inspect(route, width);
      if (route === "dashboard") await verifyDashboardPendingWork();
      if (process.env.RESPONSIVE_NEGATIVE_CONTROL === "1" && route === "leads" && width === 360) {
        const oldStyles = await page.addStyleTag({ content: ".salesLeadViewSwitch .ant-radio-button-wrapper { height: 24px !important; min-height: 24px !important; padding-block: 0 !important; } .leadMobileActions .ant-btn { height: 22px !important; min-height: 22px !important; padding-block: 0 !important; }" });
        try {
          await inspect("negative-control-old-mobile-styles", width);
          const rejected = results.pop();
          const kinds = new Set(rejected.controlIssues.map(issue => issue.kind));
          if (!kinds.has("text-outside-control") || !kinds.has("small-touch-target")) throw new Error("Responsive guards did not reject the known broken tab/button styles.");
          diagnostics.negativeControl = "Known broken tab/button styles correctly rejected";
        } finally {
          await oldStyles.evaluate(element => element.remove());
        }
      }
      const checkInteractions = process.env.RESPONSIVE_INTERACTIONS === "1" || (process.env.RESPONSIVE_INTERACTIONS !== "0" && [360, 820, 1440].includes(width));
      if (checkInteractions) {
        if (route === "insurance") {
          await page.getByRole("button", { name: "Details / 详情", exact: true }).filter({ visible: true }).first().click();
          await inspect("insurance-populated-details", width);
          const caseDetailsDialog = page.locator(".businessDialog:visible");
          await expect(caseDetailsDialog.locator(".ant-modal-footer")).toHaveCount(0);
          const caseBounds = await caseDetailsDialog.boundingBox();
          expect(Math.abs(caseBounds.x + caseBounds.width / 2 - width / 2)).toBeLessThanOrEqual(2);
          for (const section of ["Customer receipts / 客户收款", "Insurer payments / 保险公司付款", "AutoCount copy", "Documents / 文件"]) {
            await activateSection(section);
            await inspect(`insurance-section-${section.split(" /")[0].replaceAll(" ", "-")}`, width);
          }
          await page.getByRole("button", { name: "Customer receipt / 客户收款", exact: true }).click();
          await inspect("insurance-receipt-preview-form", width);
          const receiptDialog = page.getByRole("dialog", { name: /Customer receipt/ });
          await verifyModalBackdropDraft(receiptDialog, receiptDialog.getByRole("spinbutton", { name: /Amount received/ }), "42.00");
          await page.locator(".ant-modal-close:visible").last().click();
          await expect(page.locator(".businessDialog:visible")).toHaveCount(1);
          await page.getByRole("button", { name: "Edit case / 编辑个案", exact: true }).click();
          await inspect("insurance-case-editor", width);
          // A migrated editor must keep its draft on background clicks and
          // return focus to the underlying record after the nested dialog closes.
          const caseEditor = page.getByRole("dialog", { name: /Edit insurance case/ });
          await verifyModalBackdropDraft(caseEditor, caseEditor.getByRole("textbox", { name: /Customer name/ }), "Synthetic dialog draft");
          await page.locator(".ant-modal-close:visible").last().click();
          await expect(page.locator(".businessDialog:visible")).toHaveCount(1);
          await expect(page.getByRole("button", { name: "Edit case / 编辑个案", exact: true })).toBeFocused();
          await closeOverlay();
          await page.getByRole("button", { name: "Import listing / 导入旧名单", exact: true }).click();
          await inspect("insurance-import-preview", width);
          const importDialog = page.getByRole("dialog", { name: "Import existing listing / 导入旧名单" });
          await verifyModalBackdropDraft(importDialog, importDialog.getByRole("textbox", { name: "Tab-separated listing including header row" }), "NAME\tIC NO.\tCUSTOMER PHONE NUMBER");
          await closeOverlay();
          await page.getByRole("button", { name: "New case / 新增个案", exact: true }).click();
          await page.getByRole("button", { name: "Review & save / 检查保存", exact: true }).click();
          await page.locator(".ant-form-item-explain-error").first().waitFor();
          await inspect("insurance-case-validation", width);
          const caseDialog = page.getByRole("dialog", { name: /New insurance case/ });
          await verifyModalBackdropDraft(caseDialog, caseDialog.locator("#plateNumber"), "SYNTH123");
          await caseDialog.getByRole("button", { name: "Cancel", exact: true }).click();
          const discardDialog = page.getByRole("dialog", { name: "Discard this new case? / 放弃新个案？" });
          await expect(discardDialog).toBeVisible();
          await discardDialog.getByRole("button", { name: "Cancel", exact: true }).click();
          await expect(discardDialog).toBeHidden();
          await expect(caseDialog.locator("#plateNumber")).toHaveValue("SYNTH123");
          await page.keyboard.press("Escape");
          await expect(discardDialog).toBeVisible();
          await discardDialog.getByRole("button", { name: "Cancel", exact: true }).click();
          await expect(discardDialog).toBeHidden();
          await expect(caseDialog.locator("#plateNumber")).toHaveValue("SYNTH123");
          await caseDialog.getByRole("button", { name: "Cancel", exact: true }).click();
          await discardDialog.getByRole("button", { name: "Discard case / 放弃个案", exact: true }).click();
          await expect(caseDialog).toBeHidden();
          diagnostics.insuranceBackdrop = "Backdrop preserves case, receipt and import drafts; explicit cancel retains its discard flow.";
        }
        if (route === "repairs") {
          await verifyRepairReviewTotal();
          await verifyRepairReceiptBatch();
        }
        if (route === "leads") await verifyLeadRecovery();
        if (route === "loans") await verifyLoanCompletion();
        if (route === "admin" && [360, 820, 1440].includes(width)) {
          connectionChecks = true;
          connectionMutations.length = 0;
          fixtures["/api/whatsapp/assistant/connection"] = { enabled: true, invitationAvailable: true, invitationLanguages: ["en_US"], state: "Disconnected", language: "ms" };
          if (width <= 1024) {
            await page.getByRole("button", { name: "Open navigation", exact: true }).click();
            await page.getByRole("button", { name: "My WhatsApp", exact: true }).click();
          } else await page.getByRole("button", { name: "My WhatsApp", exact: true }).click();
          const drawer = page.getByRole("dialog").filter({ has: page.getByText("My WhatsApp", { exact: true }), visible: true });
          await drawer.getByText("Not connected", { exact: true }).waitFor();
          await drawer.getByRole("textbox", { name: "WhatsApp number (with country code)", exact: true }).fill("60123456789");
          await drawer.getByRole("button", { name: "Send invitation", exact: true }).click();
          await drawer.getByText("Confirm agreement before connecting.", { exact: true }).waitFor();
          if (connectionMutations.length) throw new Error("Missing consent must not issue a connection command.");
          await drawer.getByRole("checkbox").check();
          await drawer.getByRole("button", { name: "Send invitation", exact: true }).click();
          const confirm = page.locator(".ant-modal-confirm").filter({ visible: true });
          await confirm.getByRole("button", { name: "Cancel", exact: true }).click();
          if (connectionMutations.length) throw new Error("Cancelled linking must not issue a command.");
          await drawer.getByRole("button", { name: "Send invitation", exact: true }).click();
          await confirm.getByRole("button", { name: "Queue invitation and create command", exact: true }).click();
          await drawer.getByText("link " + "A".repeat(32), { exact: true }).waitFor();
          if (connectionMutations.length !== 1 || connectionMutations[0].body.consentConfirmed !== true || connectionMutations[0].body.language !== "en_US" || connectionMutations[0].body.staffUserId) throw new Error("Self linking must require consent and choose the available invitation language without assigning another employee.");
          await inspect("whatsapp-connection-command", width);
          fixtures["/api/whatsapp/assistant/connection"] = { enabled: true, state: "Connected", language: "ms", maskedNumber: "***6789" };
          await drawer.getByRole("button", { name: "Refresh status", exact: true }).click();
          await drawer.getByText("Connected", { exact: true }).waitFor();
          if (await drawer.getByText("link " + "A".repeat(32), { exact: true }).count()) throw new Error("Verified connections must clear the command.");
          await drawer.getByRole("button", { name: "Disconnect WhatsApp", exact: true }).click();
          await confirm.getByRole("button", { name: "Cancel", exact: true }).click();
          if (connectionMutations.length !== 1) throw new Error("Cancelled disconnect must preserve the connection.");
          await drawer.getByRole("button", { name: "Disconnect WhatsApp", exact: true }).click();
          await confirm.getByRole("button", { name: "Disconnect", exact: true }).click();
          await drawer.getByText("Not connected", { exact: true }).waitFor();
          if (connectionMutations.length !== 2) throw new Error("Confirmed disconnect must make exactly one request.");
          await inspect("whatsapp-disconnected", width);
          fixtures["/api/whatsapp/assistant/connection"] = { enabled: true, invitationAvailable: false, invitationLanguages: [], manualLinkAvailable: true, state: "Disconnected", language: "ms" };
          await drawer.getByRole("button", { name: "Refresh status", exact: true }).click();
          await drawer.getByRole("button", { name: "Create verification command", exact: true }).waitFor();
          await drawer.getByRole("textbox", { name: "WhatsApp number (with country code)", exact: true }).fill("60123456789");
          await drawer.getByRole("button", { name: "Create verification command", exact: true }).click();
          await drawer.getByText("Confirm agreement before connecting.", { exact: true }).waitFor();
          if (connectionMutations.length !== 2) throw new Error("Manual linking must not bypass consent.");
          await drawer.getByRole("checkbox").check();
          await drawer.getByRole("button", { name: "Create verification command", exact: true }).click();
          await confirm.getByRole("button", { name: "Cancel", exact: true }).click();
          if (connectionMutations.length !== 2) throw new Error("Cancelled manual linking must not create a command.");
          await drawer.getByRole("button", { name: "Create verification command", exact: true }).click();
          await confirm.getByRole("button", { name: "Create verification command", exact: true }).click();
          await drawer.getByText("link " + "A".repeat(32), { exact: true }).waitFor();
          if (connectionMutations.length !== 3 || connectionMutations[2].body.manualLink !== true || connectionMutations[2].body.consentConfirmed !== true || connectionMutations[2].body.staffUserId) throw new Error("Manual linking must be explicit, consented and scoped to self.");
          if (await drawer.getByRole("button", { name: "Resend invitation", exact: true }).count()) throw new Error("Manual linking must not offer invitation resend.");
          const verifyLink = drawer.getByRole("link", { name: "Open WhatsApp & Verify", exact: true });
          if (!(await verifyLink.getAttribute("href"))?.startsWith("https://wa.me/60111111111?text=link")) throw new Error("Manual verification must target the configured business number.");
          await inspect("whatsapp-manual-verification", width);
          await closeOverlay();
          connectionChecks = false;
          fixtures["/api/whatsapp/assistant/connection"] = { enabled: false, state: "Disabled", language: "ms" };
        }
        if (route === "hr-salary") {
          const dashboard = page.locator(".hrAttendanceDashboard");
          await expect(dashboard.getByRole("heading", { name: /Today’s workforce/ })).toBeVisible();
          await expect(page.getByRole("tab", { name: /Attendance Dashboard/ })).toHaveCount(0);
          const roster = dashboard.getByRole("region", { name: /Day roster/ });
          const rosterDays = roster.locator(".hrAttendanceDateButton");
          await expect(rosterDays).toHaveCount(30);
          await expect(rosterDays.first()).toHaveAttribute("aria-expanded", "true");
          await expect(roster.getByRole("combobox")).toHaveCount(0);
          await roster.getByRole("button", { name: "Layout Test With A Longer Staff Name" }).click();
          const staffDialog = page.getByRole("dialog", { name: "Layout Test With A Longer Staff Name" });
          await expect(staffDialog).toContainText("Office QR");
          await inspect("hr-attendance-staff-details", width);
          if (visualEvidence) await staffDialog.screenshot({ path: `${output}/staff-punch-details-${width}.png` });
          await page.keyboard.press("Escape");
          await expect(staffDialog).toBeHidden();
          await dashboard.getByRole("tab", { name: /By staff/ }).click();
          await dashboard.getByRole("button", { name: /Synthetic Staff On Full-Day Leave.*days/ }).click();
          await expect(page.getByRole("dialog")).toContainText("Full-day leave");
          await page.keyboard.press("Escape");
          await dashboard.getByRole("tab", { name: /Punch log/ }).click();
          await dashboard.locator(".hrStaffNameAction:visible").first().click();
          await expect(page.getByRole("dialog")).toContainText("Punch details");
          await page.keyboard.press("Escape");
          await dashboard.getByRole("tab", { name: /By date/ }).click();
          const weeklyRequest = page.waitForRequest(request => {
            const url = new URL(request.url());
            return url.pathname === "/api/hr/dashboard" && url.searchParams.get("from") === attendanceDays.at(-7).date && url.searchParams.get("to") === browserToday;
          });
          await dashboard.getByRole("button", { name: /7 days/ }).click();
          await weeklyRequest;
          await expect(rosterDays).toHaveCount(7);
          expect(await rosterDays.locator("time").evaluateAll(dates => dates.map(date => date.dateTime))).toEqual(attendanceDays.slice(-7).reverse().map(day => day.date));
          await expect(rosterDays.first()).toHaveAttribute("aria-expanded", "true");
          await expect(rosterDays.first()).toContainText("1 To review");
          await rosterDays.nth(1).click();
          await expect(rosterDays.nth(1)).toHaveAttribute("aria-expanded", "true");
          await expect(rosterDays.first()).toHaveAttribute("aria-expanded", "false");
          await roster.getByRole("button", { name: "Layout Test With A Longer Staff Name" }).click();
          await expect(staffDialog.locator(".hrAttendanceSelectedRecord")).toContainText("Office network");
          await expect(staffDialog.locator(".hrAttendanceSelectedRecord time")).toHaveAttribute("datetime", attendanceDays.at(-2).date);
          await page.keyboard.press("Escape");
          await expect(staffDialog).toBeHidden();
          await rosterDays.nth(2).click();
          await expect(roster).toContainText("No attendance, leave, outstation, or schedule records");
          await rosterDays.first().click();
          if (visualEvidence) await dashboard.screenshot({ path: `${output}/attendance-overview-${width}.png` });
          if (width <= 767) {
            await page.locator(".hrMobileSectionPicker .fullWidth").click();
            await page.locator(".hrSectionOptions .ant-select-item-option").filter({ hasText: "Outstation / 外勤" }).click();
          } else {
            await page.getByRole("tab", { name: /Outstation \/ 外勤/ }).click();
          }
          const requestTrip = page.getByRole("button", { name: "Request outstation / 申请外勤" });
          await expect(page.locator("#hrBusinessTrip_location")).toHaveCount(0);
          await requestTrip.click();
          const tripDialog = page.getByRole("dialog", { name: "Request outstation / 申请外勤" });
          await tripDialog.getByRole("button", { name: /Submit request/ }).click();
          await expect(tripDialog.locator(".ant-form-item-explain-error").first()).toBeVisible();
          await tripDialog.getByLabel("Location / 地点").fill("Synthetic site");
          await tripDialog.getByLabel("Purpose / 目的").fill("Site inspection");
          if (visualEvidence) await tripDialog.screenshot({ path: `${output}/outstation-dialog-${width}.png` });
          await tripDialog.getByRole("button", { name: "Cancel / 取消" }).click();
          await expect(tripDialog).toBeHidden();
          const rowSelector = ".mobileRecordCard, .ant-table-tbody > tr";
          const tripRow = location => page.locator(rowSelector).filter({ hasText: location }).filter({ visible: true });
          const cancel = tripRow("Future approved trip").getByRole("button", { name: "Cancel / 取消", exact: true });
          await cancel.waitFor();
          if (await page.getByRole("button", { name: "Cancel / 取消", exact: true }).filter({ visible: true }).count() !== 2) throw new Error("Cancellation must appear only in eligible table/card rows, not the manager's personal strip.");
          for (const location of ["Past approved trip", "Rejected trip"]) {
            if (await tripRow(location).getByRole("button", { name: "Cancel / 取消", exact: true }).count()) throw new Error(`${location} must not offer cancellation.`);
          }
          await cancel.click();
          const confirmation = page.locator(".ant-popconfirm").filter({ visible: true });
          await confirmation.waitFor();
          await inspect("hr-trip-cancel-confirmation", width);
          await confirmation.getByRole("button", { name: "Keep / 保留", exact: true }).click();
          await confirmation.waitFor({ state: "hidden" });
          if (visualEvidence) await page.locator(".ant-pro-card").filter({ has: page.getByText("Business Trip / Outstation Duty / 出差外勤", { exact: true }) }).first().screenshot({ path: `${output}/hr-trips-${width}.png` });
          await activateSection("Staff Availability / 员工忙碌安排");
          const availabilityRow = dates => page.locator(rowSelector).filter({ hasText: dates }).filter({ visible: true });
          await expect(availabilityRow("2026-09-01 (AM)")).toContainText("Approved / 已批准");
          await expect(availabilityRow("2026-09-01 (PM)")).toContainText("Rejected / 已拒绝");
          await expect(availabilityRow("2026-09-02 to 2026-09-03")).toContainText("Rejected / 已拒绝");
          await expect(page.getByRole("columnheader", { name: "Details / 详情", exact: true })).toHaveCount(0);
          await inspect("hr-staff-availability", width);
          for (const row of [availabilityRow("2026-09-01 (AM)"), availabilityRow("2026-09-01 (PM)")]) {
            const statusFits = await row.locator(".ant-tag").evaluate(tag => {
              const container = tag.closest("td, .mobileRecordCard").getBoundingClientRect();
              const bounds = tag.getBoundingClientRect();
              return bounds.right <= container.right + 1 && bounds.right <= window.innerWidth;
            });
            if (!statusFits) throw new Error("The availability decision tag is clipped.");
          }
          if (width === 390) {
            const pattern = "**/api/hr/availability-calendar?requestDecisions=true";
            await page.route(pattern, route => route.fulfill({ json: [] }), { times: 1 });
            await page.reload({ waitUntil: "domcontentloaded" });
            await page.locator(".hrMobileSectionPicker .fullWidth").waitFor();
            await activateSection("Staff Availability / 员工忙碌安排");
            await expect(page.getByText("No leave or outstation decisions / 暂无请假或外勤审批记录", { exact: true })).toBeVisible();
            await inspect("hr-staff-availability-empty", width);
          }
          await activateSection("Office Network / 办公室网络");
          await page.getByRole("button", { name: "Add office network / 新增办公室网络" }).click();
          const networkDialog = page.getByRole("dialog", { name: "Add office network / 新增办公室网络" });
          await networkDialog.getByLabel("Office label / 办公室标签").fill("Synthetic workspace");
          await networkDialog.getByLabel("CIDR range / 网段").fill("192.0.2.0/24");
          expectedHrErrors.set("/api/hr/attendance-networks", "Failed to load resource: the server responded with a status of 422 (Unprocessable Entity)");
          await networkDialog.getByRole("button", { name: "Save / 保存" }).click();
          await expect(networkDialog.getByRole("alert")).toBeVisible();
          await expect(networkDialog.getByLabel("Office label / 办公室标签")).toHaveValue("SYNTHETIC WORKSPACE");
          await page.route("**/api/hr/attendance-networks", async route => {
            if (route.request().method() !== "POST") return route.fallback();
            const newNetwork = { ...route.request().postDataJSON(), id: "synthetic-network" };
            fixtures["/api/hr/attendance-networks"] = [newNetwork];
            await route.fulfill({ status: 201, json: newNetwork });
          }, { times: 1 });
          await networkDialog.getByRole("button", { name: "Save / 保存" }).click();
          await expect(networkDialog).toBeHidden();
          await expect(page.getByText("SYNTHETIC WORKSPACE", { exact: true }).filter({ visible: true })).toBeVisible();

          if (width === 390) {
            await activateSection("Corrections / 打卡更正");
            await expect(page.getByRole("button", { name: /Request correction/ })).toBeVisible();
            await expect(page.getByRole("button", { name: /Notifications/ })).toHaveCount(1);
            await activateSection("Attendance / 打卡记录");
            const inboxButton = page.getByRole("button", { name: /^Notifications \/ 通知/ });
            await expect(inboxButton).toContainText("1 unread");
            await inboxButton.click();
            const inbox = page.getByRole("dialog", { name: /Attendance notifications/ });
            await expect(inbox.getByText("Synthetic correction approved.")).toBeVisible();
            await page.route("**/api/hr/notifications/test-attendance-notice/read", async route => {
              expect(route.request().method()).toBe("PUT");
              const notice = fixtures["/api/hr/notifications"][0];
              notice.readAt = "2026-11-01T09:00:00Z";
              await route.fulfill({ json: notice });
            }, { times: 1 });
            await inbox.getByRole("button", { name: /Mark read/ }).click();
            await expect(inbox.getByRole("button", { name: /Mark read/ })).toHaveCount(0);
            await inbox.getByRole("button", { name: "Close" }).click();
            await expect(inboxButton).not.toContainText("1 unread");
          }

          await activateSection("Staff Calendar / 员工日历");
          await page.getByText("Broker shifts / 经纪人班次", { exact: true }).click();
          const calendar = page.locator(".staffLeaveCalendar");
          const leaveCell = calendar.locator(`[data-leave-date="${malaysiaToday}"]`);
          await expect(leaveCell).toHaveAccessibleName(/3 on approved leave/);
          await leaveCell.click();
          const agenda = calendar.getByRole("region", { name: "Selected day leave / 当日请假" });
          await expect(agenda.getByRole("listitem")).toHaveCount(3);
          await expect(agenda).toContainText("Synthetic Staff Gamma");
          const shiftAgenda = calendar.getByRole("region", { name: "Selected day shifts / 当日班次" });
          await expect(shiftAgenda.getByRole("listitem")).toHaveCount(2);
          await expect(shiftAgenda).toContainText("09:30–18:00");
          await expect(calendar.getByRole("button", { name: /2 scheduled shifts/ })).toBeVisible();
          if (visualEvidence) await calendar.screenshot({ path: `${output}/approved-leave-${width}.png` });
          await inspect("hr-calendar-selected-day", width);
          expectedHrErrors.set("/api/hr/boss-calendar", "Failed to load resource: the server responded with a status of 503 (Service Unavailable)");
          await page.route("**/api/hr/boss-calendar?*", route => route.fulfill({ status: 503, json: { message: "Synthetic calendar unavailable" } }), { times: 1 });
          await calendar.getByRole("button", { name: "Next month" }).click();
          await expect(calendar.getByText(/Approved leave could not be loaded/)).toBeVisible();
          await expect(agenda.getByRole("listitem")).toHaveCount(0);
          await calendar.getByRole("button", { name: /Retry/ }).click();
          await expect(calendar.getByText(/本月没有已批准的请假/)).toBeVisible();
          await calendar.getByRole("button", { name: "Today / 今天" }).click();
          await expect(agenda.getByRole("listitem")).toHaveCount(3);

          if (width === 390) {
            const nextWeek = new Date(`${malaysiaToday}T12:00:00Z`);
            nextWeek.setUTCDate(nextWeek.getUTCDate() + 7);
            const selectedDate = nextWeek.toISOString().slice(0, 10);
            await page.getByRole("button", { name: "Next week" }).click();
            await expect(calendar.locator(`[data-leave-date="${selectedDate}"]`)).toHaveAttribute("aria-pressed", "true");
            await shiftAgenda.getByRole("button", { name: /Add shift/ }).click();
            const shiftDialog = page.getByRole("dialog", { name: /Add shift/ });
            await shiftDialog.getByRole("combobox", { name: "Broker / 经纪人" }).click();
            await page.locator(".ant-select-item-option:visible").filter({ hasText: "Layout Test With A Longer Staff Name" }).click();
            await page.route("**/api/hr/work-schedules", async route => {
              if (route.request().method() !== "PUT") return route.fallback();
              const submitted = route.request().postDataJSON();
              const saved = { ...submitted, id: "new-shift" };
              fixtures["/api/hr/work-schedules"].push(saved);
              await route.fulfill({ json: saved });
            }, { times: 1 });
            const shiftSave = page.waitForRequest(request => request.url().endsWith("/api/hr/work-schedules") && request.method() === "PUT");
            await shiftDialog.getByRole("button", { name: /Save schedule/ }).click();
            expect((await shiftSave).postDataJSON()).toMatchObject({
              staffUserId: "responsive-test", attendanceDate: selectedDate,
              startAt: `${selectedDate}T01:30:00.000Z`, endAt: `${selectedDate}T10:30:00.000Z`
            });
            await expect(shiftDialog).toBeHidden();
            await expect(shiftAgenda).toContainText("09:30–18:30");
            await expect(page.locator(".staffShiftWeekPeople").getByRole("button", { name: /09:30–18:00/ })).toHaveAttribute("aria-pressed", "true");
            await page.getByRole("button", { name: /Auto-generate Broker roster/ }).click();
            const rosterDialog = page.getByRole("dialog", { name: /Auto-generate Broker roster/ });
            await expect(rosterDialog.getByLabel(/Roster from/)).toHaveValue(selectedDate);
            const endDate = rosterDialog.getByLabel(/Roster to/);
            const anniversary = new Date(nextWeek);
            anniversary.setUTCFullYear(anniversary.getUTCFullYear() + 1);
            await endDate.fill(anniversary.toISOString().slice(0, 10));
            await endDate.press("Enter");
            await rosterDialog.getByRole("button", { name: /^Generate roster/ }).click();
            await expect(rosterDialog.getByText(/Choose a roster range of at most one calendar year/)).toBeVisible();

            anniversary.setUTCDate(anniversary.getUTCDate() - 1);
            const maximumEndDate = anniversary.toISOString().slice(0, 10);
            await endDate.fill(maximumEndDate);
            await endDate.press("Enter");
            await page.route("**/api/hr/work-schedules/generate", route => route.fulfill({
              json: { created: 0, skipped: 0, staffCount: 3, uncoveredDates: [] }
            }), { times: 1 });
            const generate = page.waitForRequest(request => request.url().endsWith("/api/hr/work-schedules/generate") && request.method() === "POST");
            await rosterDialog.getByRole("button", { name: /^Generate roster/ }).click();
            expect((await generate).postDataJSON()).toEqual({ startDate: selectedDate, endDate: maximumEndDate });
            await expect(rosterDialog).toBeHidden();
          }

          await activateSection("Leave / MC");
          const requestLeave = page.getByRole("button", { name: /Request leave/ });
          await requestLeave.click();
          const leaveDialog = page.getByRole("dialog", { name: /Request leave/ });
          await expect(leaveDialog.getByLabel(/Start Date/)).toHaveValue(malaysiaToday);
          await expect(leaveDialog.getByLabel(/End Date/)).toHaveValue(malaysiaToday);
          await expect(leaveDialog.getByText("AM / 上午", { exact: true })).toBeVisible();
          await expect(leaveDialog.getByText("PM / 下午", { exact: true })).toBeVisible();
          if (visualEvidence) await leaveDialog.screenshot({ path: `${output}/request-leave-${width}.png` });
          const periods = await leaveDialog.locator(".leaveDateGrid .ant-form-item").evaluateAll(items => items.map(item => {
            const label = item.querySelector("label").getBoundingClientRect();
            const input = item.querySelector(".ant-picker, .ant-select").getBoundingClientRect();
            return { labelTop: label.top, inputTop: input.top, left: input.left };
          }));
          expect(periods).toHaveLength(4);
          for (const [index, field] of periods.entries()) {
            const previous = periods[index - 1];
            if (previous && field.left > previous.left + 2) {
              expect(Math.abs(field.labelTop - previous.labelTop), "Adjacent bilingual labels align").toBeLessThanOrEqual(2);
              expect(Math.abs(field.inputTop - previous.inputTop), "Date and session inputs align").toBeLessThanOrEqual(2);
            }
          }
          if (width >= 1000) {
            expect(periods.every(field => Math.abs(field.inputTop - periods[0].inputTop) <= 2), "Four leave fields fit on one desktop row").toBe(true);
          }
          await leaveDialog.getByLabel(/Reason/).fill("Unsaved draft");
          await leaveDialog.getByRole("button", { name: /Cancel/ }).click();
          await requestLeave.click();
          await expect(leaveDialog.getByLabel(/Reason/)).toHaveValue("");
          await leaveDialog.getByRole("button", { name: /Cancel/ }).click();
          await expect(page.getByText("Holiday Calendar / Johor Default / 假期日历", { exact: true })).toHaveCount(0);
          await expect(page.getByRole("button", { name: /Add supplemental holiday/ })).toHaveCount(0);

          await activateSection("Pay Slip / 薪资单");
          const bar = page.locator(".hrPayslipPeriodBar");
          if (width === 1440) {
            await bar.getByRole("combobox", { name: /Selected pay month/ }).click();
            await page.locator(".ant-select-item-option:visible").filter({ hasText: "2024-09" }).click();
            await expect(bar).toContainText("2024-09");
          }
          const prepare = await bar.getByRole("button", { name: /Prepare new payslips/ }).boundingBox();
          const exportButton = await bar.getByRole("button", { name: /Export attendance/ }).boundingBox();
          expect(Math.abs(prepare.height - exportButton.height), "Payroll actions use the same height").toBeLessThanOrEqual(2);
          await bar.getByRole("combobox", { name: /Selected pay month/ }).click();
          await page.locator(".ant-select-item-option:visible").filter({ hasText: "Choose another month" }).click();
          const pickerDialog = page.getByRole("dialog", { name: /Choose another month|Select pay month/i });
          if (width === 1440 || width === 1008) {
            const writes = [];
            let previewPeriod;
            const concurrentCreate = width === 1008;
            const previewReads = [];
            fixtures["/api/hr/loan-document-claims/review-candidates"] = [];
            await page.route("**/api/hr/pay-periods", async route => {
              if (route.request().method() !== "POST") return route.fallback();
              const saved = { ...route.request().postDataJSON(), id: concurrentCreate ? "other-hr-period" : "new-server-pay-period" };
              writes.push(saved);
              fixtures["/api/hr/pay-periods"] = [...fixtures["/api/hr/pay-periods"], saved];
              if (concurrentCreate) {
                expectedHrErrors.set("/api/hr/pay-periods", "Failed to load resource: the server responded with a status of 409 (Conflict)");
                return route.fulfill({ status: 409, json: { message: "Pay period already exists" } });
              }
              await route.fulfill({ status: 201, json: saved });
            });
            await page.route("**/api/hr/pay-periods/*/preview", async route => {
              previewPeriod = new URL(route.request().url()).pathname.split("/").at(-2);
              previewReads.push(previewPeriod);
              if (concurrentCreate && previewReads.length === 1) {
                expectedHrErrors.set(new URL(route.request().url()).pathname, "Failed to load resource: the server responded with a status of 503 (Service Unavailable)");
                return route.fulfill({ status: 503, json: { message: "Temporary preview failure" } });
              }
              await route.fulfill({ json: [] });
            });
            await pickerDialog.getByLabel("Payroll month / 薪资月份").click();
            const monthPicker = page.locator(".ant-picker-dropdown:visible");
            await monthPicker.locator(".ant-picker-header-super-prev-btn").click();
            await monthPicker.locator('td[title$="-02"]').click();
            await pickerDialog.getByRole("button", { name: /Select month/ }).click();
            await expect(pickerDialog).toBeHidden();
            await expect(bar.getByRole("button", { name: /Export attendance/ })).toBeDisabled();
            await bar.getByRole("button", { name: /Prepare new payslips/ }).click();
            const review = page.getByRole("dialog", { name: /Review pay period/ });
            await expect(review.getByRole("spinbutton")).toBeVisible();
            expect(writes).toHaveLength(0);
            await review.getByRole("button", { name: /Confirm.*continue/i }).click();
            await expect(review).toBeHidden();
            await expect.poll(() => previewPeriod).toBe(concurrentCreate ? "other-hr-period" : "new-server-pay-period");
            if (concurrentCreate) {
              await page.getByRole("button", { name: /Retry preview/ }).click();
              await expect.poll(() => previewReads.length).toBe(2);
              expect(previewReads).toEqual(["other-hr-period", "other-hr-period"]);
            }
            expect(writes).toHaveLength(1);
            expect(writes[0].startDate).toMatch(/-02-01$/);
            await expect(bar).toContainText(writes[0].name);
            await page.keyboard.press("Escape");
          } else {
            await pickerDialog.getByRole("button", { name: /Cancel/ }).click();
          }
        }
        if (route === "loans" && width <= 720) {
          const status = page.locator(".pageFilterMobileOnly .ant-select").first();
          if (!(await status.innerText()).includes("All loan statuses")) throw new Error("Loan status default must be visible.");
        }
        if (route === "customer-360") {
          const customer = fixtures["/api/customers"][0];
          const customerSearch = page.getByRole("searchbox", { name: "Search customers by name or phone" });
          await customerSearch.fill(customer.phone);
          const openProfile = page.getByRole("button", { name: `View profile for ${customer.name}` });
          await expect(openProfile).toBeVisible();
          await inspect("customer-phone-search", width);
          await openProfile.click();
          await expect(page.getByRole("combobox", { name: "Customer profile", exact: true })).toBeVisible();
          await page.getByRole("button", { name: /Back to customer list/ }).click();
          await expect(customerSearch).toBeVisible();
        }
        if (route === "leads") {
          await page.locator(".salesLeadViewSwitch .ant-radio-button-wrapper").filter({ hasText: "Cars I’m Handling" }).click();
          await page.getByText("Follow up with the customer", { exact: true }).filter({ visible: true }).first().waitFor();
          await inspect("leads-my-cars", width);
          await page.locator(".salesLeadViewSwitch .ant-radio-button-wrapper").filter({ hasText: "Leads / 客户询问" }).click();
        }
        if (width <= 1024) {
          await page.getByRole("button", { name: "Open navigation", exact: true }).click();
          await inspect(`${route}-navigation`, width);
          await closeOverlay();
        }
        if (route === "dashboard") {
          await verifyDashboardActionIdentity();
          await verifyDashboardClarity();
          await expect(page.getByText("Facebook Reel rankings / 短视频排名", { exact: true })).toHaveCount(0);
          await expect(page.getByRole("button", { name: "Map Facebook Reel / 关联短视频" })).toHaveCount(0);
          const snapshotActions = page.locator(".dashboardSnapshotActions");
          const refreshBox = await snapshotActions.getByRole("button", { name: "Refresh summary", exact: true }).boundingBox();
          const actionsBox = await snapshotActions.boundingBox();
          if (!refreshBox || !actionsBox || refreshBox.width > 110 || Math.abs(refreshBox.x + refreshBox.width - actionsBox.x - actionsBox.width) > 2) throw new Error("Refresh must be compact and right-aligned.");
          await page.locator(".dashboardAgingCard > summary").click();
          const agingGap = await page.locator(".dashboardAgingCard").evaluate(card => card.querySelector(".agingActionBoard").getBoundingClientRect().top - card.querySelector(".dashboardFocusQueue").getBoundingClientRect().bottom);
          if (agingGap < 10) throw new Error("Aging summary must have space before its cards.");
          for (const [name, selector] of [["snapshot", ".dashboardOverviewCard"], ["aging", ".dashboardAgingCard"], ["priority", ".dashboardPriorityCard"]]) {
            if (visualEvidence) await page.locator(selector).first().screenshot({ path: `${output}/dashboard-${name}-detail-${width}.png` });
          }
          await page.locator(".dashboardMonitoringDetails > summary").click();
          const documentSearch = page.getByRole("searchbox", { name: "Search document types" });
          await documentSearch.fill("NO-MATCH");
          await page.getByText("No document types match your search.", { exact: true }).waitFor();
          await documentSearch.fill("Identity");
          await page.getByRole("cell", { name: "Identity card", exact: true }).waitFor();
          if (await page.getByRole("cell", { name: "Vehicle ownership certificate", exact: true }).count()) throw new Error("Document category search did not filter rows.");
          await inspect("dashboard-document-search", width);
          if (visualEvidence) await documentSearch.locator("xpath=ancestor::*[contains(@class,'ant-pro-card-body')][1]").screenshot({ path: `${output}/dashboard-ocr-detail-${width}.png` });
          await documentSearch.fill("");
          await page.locator(".dashboardAnalyticsControls .ant-select").first().click();
          await page.getByText("Custom dates", { exact: true }).last().click();
          await inspect("dashboard-custom-dates", width);
        }
        if (route === "finance") {
          await page.getByRole("button", { name: "Export sales invoice data", exact: true }).click();
          await page.getByRole("menuitem", { name: "Export for AutoCount (.xlsx)", exact: true }).waitFor();
          await page.getByRole("menuitem", { name: "Legacy export (.csv)", exact: true }).waitFor();
          await inspect("finance-export-menu", width);
          await page.keyboard.press("Escape");
          await page.getByRole("button", { name: "Export sales invoice data", exact: true }).click();
        }
        const range = page.locator(".ant-picker-range:visible input").first();
        if (await range.isVisible().catch(() => false)) {
          await range.click();
          await page.locator(".ant-picker-dropdown:visible").waitFor();
          await inspect(`${route}-date-picker`, width);
          const dates = page.locator(".ant-picker-dropdown:visible .ant-picker-cell-in-view");
          await dates.nth(8).click();
          await dates.nth(10).click();
          const values = await page.locator(".ant-picker-range:visible input").evaluateAll(inputs => inputs.map(input => input.value));
          if (values.some(value => !value)) throw new Error("Range picker did not retain both selected dates.");
          await page.keyboard.press("Escape");
          await inspect(`${route}-selected-dates`, width);
        }
        for (const label of ["New Vehicle", "New Supplier", "New Repair", "Create buyer / 新增买家", "New sales invoice"]) {
          if (route === "repairs" && label === "New Supplier") await page.locator(".secondaryWorkspaceSection > summary").click();
          const button = page.getByRole("button", { name: label, exact: true });
          if (!await button.isVisible().catch(() => false)) continue;
          await button.click();
          await visibleDialogSurface().waitFor({ timeout: 5000 });
          await inspect(`${route}-${label.replaceAll(" ", "-")}`, width);
          if (label === "Create buyer / 新增买家") {
            const vehiclePicker = page.locator(".repairVehicleSelect:visible").last();
            await vehiclePicker.click();
            const vehicleSearch = vehiclePicker.getByRole("combobox");
            await vehicleSearch.fill("BMW");
            const vehicleOption = page.locator(".ant-select-dropdown:visible .repairVehicleOption");
            await expect(vehicleOption).toContainText("BMW2020");
            await expect(vehicleOption).toContainText("2020 BMW 2 Series Gran Coupe M Sport");
            await inspect("loans-create-buyer-vehicle-options", width);
            await page.keyboard.press("Escape");
          }
          if (label === "New sales invoice") {
            await page.getByRole("button", { name: "Review invoice", exact: true }).click();
            await page.locator(".financeInvoiceReviewModal:visible").waitFor();
            await page.getByRole("button", { name: "Generate invoice", exact: true }).waitFor();
            await inspect("finance-invoice-review", width);
            await page.getByRole("button", { name: "Back to edit", exact: true }).click();
          }
          if (label === "New Vehicle") {
            await page.getByRole("button", { name: "Next / 下一步", exact: true }).click();
            await page.locator(".ant-form-item-explain-error").first().waitFor();
            await page.getByText("Enter the chassis number.", { exact: true }).waitFor();
            await page.getByText("Enter the engine number.", { exact: true }).waitFor();
            await inspect(`${route}-validation`, width);
          }
          await closeOverlay();
        }
        if (route === "vehicles") {
          await page.getByRole("button", { name: vehicle.plateNumber, exact: true }).filter({ visible: true }).first().click();
          const dialog = page.getByRole("dialog", { name: /Vehicle Details/ });
          await expect(dialog.getByRole("tab", { name: "Overview", exact: true })).toHaveAttribute("aria-selected", "true");
          await dialog.getByRole("tab", { name: "Documents & photos" }).click();
          await closeOverlay();
        }
        const details = page.getByRole("button", { name: route === "delivery" ? "Continue" : "Details", exact: true }).filter({ visible: true }).first();
        if (await details.isVisible().catch(() => false)) {
          await details.click();
          const detailSurface = page.getByRole("dialog").filter({ visible: true })
            .or(page.getByRole("button", { name: /^Back to .* List$/ }))
            .first();
          await detailSurface.waitFor({ timeout: 5000 });
          await inspect(`${route}-details`, width);
          if (route === "vehicles") {
            await expect(detailSurface.getByRole("tab", { name: "Overview", exact: true })).toHaveAttribute("aria-selected", "true");
            await page.getByText("Documents & photos", { exact: true }).filter({ visible: true }).first().click();
            await page.getByText("Vehicle / 车辆", { exact: true }).filter({ visible: true }).first().click();
            await page.getByText("Saved to this vehicle / 保存至此车辆", { exact: true }).waitFor();
            const documentLayout = await page.locator(".vehicleDocumentFlow").evaluate(flow => {
              const banner = [...flow.querySelectorAll(".ant-alert")].find(element => element.textContent.includes("Saved to this vehicle"));
              const upload = [...flow.querySelectorAll(".ant-form-item")].find(element => element.textContent.includes("Document Upload"));
              return { height: banner.getBoundingClientRect().height, gap: upload.getBoundingClientRect().top - banner.getBoundingClientRect().bottom };
            });
            if (documentLayout.height > 80 || documentLayout.gap < 10) throw new Error("Document banner must be compact and separated from upload.");
            await inspect("vehicles-documents", width);
          }
          await inspectDetailTabs(route, width);
          await closeOverlay();
        }
        if (route === "vehicles" && width <= 720) {
          const search = page.getByPlaceholder("Plate / 车牌", { exact: true }).filter({ visible: true });
          await search.fill("NO-MATCH");
          await search.press("Enter");
          await page.getByText("No vehicles match the current filters.", { exact: true }).filter({ visible: true }).waitFor();
          await inspect("vehicles-empty-search", width);
          await page.getByRole("button", { name: "Clear filters", exact: true }).filter({ visible: true }).click();
          await inspect("vehicles-cleared-search", width);
          fixtures["/api/vehicles"] = Array.from({ length: 11 }, (_, index) => ({ ...vehicle, id: `test-vehicle-${index}`, plateNumber: `TEST${String(index + 1).padStart(4, "0")}` }));
          await page.reload();
          await page.locator(".mobileRecordList .ant-pagination-next").click();
          await page.getByRole("button", { name: "TEST0011", exact: true }).filter({ visible: true }).waitFor();
          await inspect("vehicles-pagination", width);
          fixtures["/api/vehicles"] = [vehicle];
        }
      }
      if (process.env.RESPONSIVE_TABS === "1" || (process.env.RESPONSIVE_TABS !== "0" && [360, 820, 1440].includes(width))) {
        if (route === "hr-salary" && width <= 767) {
          const picker = page.locator(".hrMobileSectionPicker .fullWidth");
          await picker.click();
          const options = page.locator(".hrSectionOptions .ant-select-item-option");
          const labels = await options.allTextContents();
          await page.keyboard.press("Escape");
          for (const [index, label] of labels.entries()) {
            await picker.click();
            await options.filter({ hasText: label }).click();
            await inspect(`${route}-section-${index}`, width);
          }
        }
        if (["finance", "admin"].includes(route) && width <= 767) {
          const picker = page.locator(".responsiveSectionPicker .responsiveSectionSelect");
          await picker.click();
          const labels = await page.locator(".responsiveSectionDropdown .ant-select-item-option").allTextContents();
          await page.keyboard.press("Escape");
          for (const [index, label] of labels.entries()) {
            await activateSection(label);
            await inspect(`${route}-section-${index}`, width);
          }
        }
        const tabs = page.getByRole("tab").filter({ visible: true });
        const tabCount = await tabs.count();
        for (let index = 0; index < tabCount; index += 1) {
          const tab = tabs.nth(index);
          if (!await tab.isVisible().catch(() => false)) continue;
          // Keyboard activation also covers tabs in the horizontal overflow strip.
          await tab.focus();
          await tab.press("Enter");
          if (await tab.getAttribute("aria-selected") !== "true") throw new Error(`Tab did not activate at index ${index}`);
          await inspect(`${route}-tab-${index}`, width);
        }
        if (route === "admin") {
          // Prevent consequential catalogue regressions: wrong-ID edits, stale create values,
          // discarded failed input, and cancellation accidentally writing a record.
          catalogChecks = true;
          await activateSection("Make & Model / 品牌车型");
          await inspect("catalogue-list", width);
          const newOption = () => page.getByRole("button", { name: "New make & model", exact: true }).filter({ visible: true });
          const dialog = page.getByRole("dialog");
          const modelInput = () => dialog.getByLabel("Model / 车型", { exact: true });
          const makeInput = () => dialog.getByLabel("Make / 品牌", { exact: true });
          const chooseMake = async label => {
            await makeInput().click();
            await page.locator(".ant-select-item-option").filter({ hasText: label }).last().click();
          };
          await page.getByRole("button", { name: "Edit", exact: true }).filter({ visible: true }).first().click();
          await expect(modelInput()).toHaveValue("COROLLA CROSS HYBRID PREMIUM WITH A LONG MODEL LABEL");
          await expect(dialog.getByRole("switch")).not.toBeChecked();
          await inspect("catalogue-edit", width);
          await modelInput().fill("edited model");
          await dialog.getByRole("button", { name: "Save changes", exact: true }).click();
          await expect(dialog).toBeHidden();
          await page.locator(".ant-message-notice").waitFor({ state: "hidden" });
          expect(catalogMutations.at(-1)).toEqual({ path: "/api/vehicle-catalog/models/catalog-hidden", method: "PUT", body: { make: "TOYOTA", model: "EDITED MODEL", isActive: false } });
          await newOption().click();
          await expect(modelInput()).toHaveValue("");
          await expect(makeInput()).toHaveValue("");
          await expect(dialog.getByRole("switch")).toBeChecked();
          await chooseMake("HONDA");
          await modelInput().fill("duplicate");
          await dialog.getByRole("button", { name: "Create option", exact: true }).click();
          await expect(dialog.getByText("This make and model already exists.", { exact: true })).toBeVisible();
          await expect(modelInput()).toHaveValue("DUPLICATE");
          await expect(dialog.getByRole("button", { name: "Create option", exact: true })).not.toHaveClass(/\bant-btn-loading\b/);
          await expect(dialog.getByRole("button", { name: "Create option", exact: true })).toHaveAttribute("aria-busy", "false");
          await inspect("catalogue-save-error", width);
          if (visualEvidence) await dialog.screenshot({ path: `${output}/catalogue-error-dialog-${width}.png` });
          await modelInput().fill("new existing make model");
          await dialog.getByRole("button", { name: "Create option", exact: true }).click();
          await expect(dialog).toBeHidden();
          await page.locator(".ant-message-notice").waitFor({ state: "hidden" });
          expect(catalogMutations.at(-1)).toMatchObject({ method: "POST", body: { make: "HONDA", model: "NEW EXISTING MAKE MODEL", isActive: true } });
          await newOption().click();
          await chooseMake("+ Add new make");
          await dialog.getByLabel("New make / 新品牌", { exact: true }).fill("new synthetic make");
          await modelInput().fill("new synthetic model");
          await inspect("catalogue-new-make", width);
          if (visualEvidence) await dialog.screenshot({ path: `${output}/catalogue-new-make-dialog-${width}.png` });
          await dialog.getByRole("button", { name: "Create option", exact: true }).click();
          await expect(dialog).toBeHidden();
          await page.locator(".ant-message-notice").waitFor({ state: "hidden" });
          expect(catalogMutations.at(-1)).toMatchObject({ method: "POST", body: { make: "NEW SYNTHETIC MAKE", model: "NEW SYNTHETIC MODEL", isActive: true } });
          const beforeCancel = catalogMutations.length;
          await page.getByRole("button", { name: "Edit", exact: true }).filter({ visible: true }).first().click();
          await modelInput().fill("discard this edit");
          await dialog.getByRole("button", { name: "Cancel", exact: true }).click();
          await expect(dialog).toBeHidden();
          await newOption().click();
          await expect(modelInput()).toHaveValue("");
          await expect(dialog.getByRole("switch")).toBeChecked();
          await dialog.getByRole("button", { name: "Cancel", exact: true }).click();
          await expect(dialog).toBeHidden();
          await newOption().click();
          await modelInput().focus();
          await inspect("catalogue-keyboard-cancel", width);
          await modelInput().press("Escape");
          await expect(dialog).toBeHidden();
          await page.locator(".ant-message-notice").waitFor({ state: "hidden" });
          expect(catalogMutations).toHaveLength(beforeCancel);
          catalogChecks = false;
          await activateSection("Staff Users / 员工账号");
          for (const label of ["Connected / 已连接", "Awaiting verification / 待验证", "Not connected / 未连接"])
            await page.getByText(label, { exact: true }).filter({ visible: true }).waitFor();
          await inspect("staff-whatsapp-connections", width);
          await activateSection("Staff WhatsApp / 员工 WhatsApp");
          await page.locator(".staffWhatsAppSettings").getByRole("button", { name: "Details", exact: true }).filter({ visible: true }).first().click();
          await page.getByText("Synthetic due reminder. No real customer or financial data.", { exact: true }).waitFor();
          await inspect("whatsapp-history-details", width);
          await closeOverlay();
          await page.locator(".staffWhatsAppSettings").getByRole("button", { name: "Details", exact: true }).filter({ visible: true }).nth(1).click();
          await page.getByText("Sending status / 发送状态", { exact: true }).waitFor();
          await inspect("whatsapp-daily-limit-held-details", width);
          await closeOverlay();
          for (const [index, label] of [[2, "in-progress"], [3, "expired"]]) {
            await page.locator(".staffWhatsAppSettings").getByRole("button", { name: "Details", exact: true }).filter({ visible: true }).nth(index).click();
            await page.getByText("Sending status / 发送状态", { exact: true }).waitFor();
            await page.getByText(fixtures["/api/whatsapp/staff/history"].items[index].waitingReason, { exact: true }).filter({ visible: true }).last().waitFor();
            await inspect(`whatsapp-${label}-details`, width);
            await closeOverlay();
          }
          await page.getByRole("tab", { name: "Reminder settings", exact: true }).click();
          await page.getByLabel(/Day of month/).waitFor();
          await page.getByText("Recipient and data checks", { exact: true }).waitFor();
          await inspect("whatsapp-reminder-diagnostics", width);
          await page.getByRole("button", { name: "Edit settings", exact: true }).first().click();
          await page.getByRole("dialog").filter({ visible: true }).getByRole("button", { name: "Review and save", exact: true }).waitFor();
          await inspect("whatsapp-policy-editor", width);
          await closeOverlay();
          const sendingLimitsTab = page.getByRole("tab", { name: /Sending limits$/ });
          await sendingLimitsTab.focus();
          await page.keyboard.press("Enter");
          await expect(sendingLimitsTab).toHaveAttribute("aria-selected", "true");
          await page.getByRole("spinbutton", { name: /Daily provider attempts/ }).waitFor();
          await inspect("whatsapp-limits", width);
          let limitWrites = 0;
          const countLimitWrite = request => { if (request.method() === "PUT" && new URL(request.url()).pathname === "/api/whatsapp/staff/limits") limitWrites++; };
          page.on("request", countLimitWrite);
          await page.getByRole("button", { name: "Review and save", exact: true }).click();
          await page.getByRole("dialog").getByRole("button", { name: "Confirm and save", exact: true }).waitFor();
          await inspect("whatsapp-limits-confirmation", width);
          await page.getByRole("dialog").getByRole("button", { name: "Cancel", exact: true }).click();
          if (limitWrites !== 0) throw new Error("Sending-limit update must wait for explicit confirmation.");
          page.off("request", countLimitWrite);
        }
        if (route === "finance") {
          await activateSection("Broker Commission / 经纪佣金");
          await page.getByText("Date required", { exact: true }).filter({ visible: true }).first().waitFor();
          await page.getByRole("button", { name: "Details", exact: true }).filter({ visible: true }).first().click();
          await page.getByLabel("Due Date / 到期日", { exact: true }).waitFor();
          await inspect("commission-due-date-editor", width);
          await closeOverlay();
        }
      }
      if (checkInteractions && route === "hr-salary" && width === 390) {
        fixtures["/api/auth/me"] = { ...fixtures["/api/auth/me"], roles: ["Sales"] };
        await page.reload({ waitUntil: "domcontentloaded" });
        await page.locator(".hrMobileSectionPicker .fullWidth").waitFor();
        await activateSection("Staff Calendar / 员工日历");
        const personalCalendar = page.locator(".staffShiftCalendar");
        await expect(personalCalendar.getByRole("region", { name: "Selected day shifts / 当日班次" }).getByRole("listitem")).toHaveCount(1);
        await expect(personalCalendar.getByRole("region", { name: "Selected day leave / 当日请假" })).toHaveCount(0);
        await expect(personalCalendar.getByRole("button", { name: /Add shift/ })).toHaveCount(0);
        await expect(personalCalendar.getByRole("button", { name: /Accept \/ 接受/ })).toBeVisible();
        fixtures["/api/auth/me"] = { ...fixtures["/api/auth/me"], roles: ["BossAdmin"] };
      }
      if (checkInteractions && route === "admin") {
        await activateSection("Holiday Calendar / Johor Default / 假期日历");
        await expect(page.getByText("2026-09-16 · Hari Malaysia", { exact: true })).toBeVisible();
        await expect(page.getByText(/Automatic source sync/)).toBeVisible();
        await inspect("settings-holiday-calendar", width);
        await page.getByRole("button", { name: /Add supplemental holiday/ }).click();
        const holiday = page.getByRole("dialog", { name: /Add Johor holiday/ });
        await expect(holiday.getByLabel(/Source title/)).toHaveValue("Johor official public holiday notice");
        await inspect("settings-holiday-editor", width);
        await holiday.getByRole("button", { name: /Cancel/ }).click();
        await page.getByRole("button", { name: "Edit / 编辑" }).click();
        const holidayEdit = page.getByRole("dialog", { name: /Edit Johor holiday/ });
        await expect(holidayEdit.getByLabel(/Holiday name/)).toHaveValue("Hari Malaysia");
        if (width === 390) {
          const revisedNotes = "Synthetic source note";
          await page.route("**/api/hr/public-holidays/holiday-1", async route => {
            expect(route.request().method()).toBe("PUT");
            const update = route.request().postDataJSON();
            const record = { ...fixtures["/api/hr/public-holidays"][0], ...update };
            fixtures["/api/hr/public-holidays"] = [record];
            await route.fulfill({ json: record });
          }, { times: 1 });
          await holidayEdit.getByLabel(/Notes/).fill(revisedNotes);
          await holidayEdit.getByRole("button", { name: "Save / 保存" }).click();
          await expect(holidayEdit).toBeHidden();
          await expect(page.getByText(revisedNotes, { exact: false })).toBeVisible();
        } else {
          await holidayEdit.getByRole("button", { name: /Cancel/ }).click();
        }
      }
      if (checkInteractions && route === "admin" && width === 390) {
        const requestedAdminData = [];
        const requestListener = request => {
          const path = new URL(request.url()).pathname;
          if (path.startsWith("/api/admin/") || path === "/api/hr/public-holidays/import-status" || path === "/api/audit-log") {
            requestedAdminData.push(path);
          }
        };
        fixtures["/api/auth/me"] = { ...fixtures["/api/auth/me"], roles: ["HrSalary"] };
        page.on("request", requestListener);
        await page.reload({ waitUntil: "domcontentloaded" });
        await expect(page.getByRole("heading", { name: "Settings / 系统设置" })).toBeVisible();
        await expect(page.getByRole("heading", { name: /^2026-09-16 · Hari Malaysia$/i })).toBeVisible();
        await expect(page.getByText(/Synthetic source note/i)).toBeVisible();
        await expect(page.getByRole("button", { name: /Add supplemental holiday|Edit \/ 编辑/ })).toHaveCount(0);
        await expect(page.getByText(/Automatic source sync|Staff Users \/ 员工账号/)).toHaveCount(0);
        await inspect("hr-settings-holiday-calendar", width);
        expect(requestedAdminData).toEqual([]);
        page.off("request", requestListener);
        fixtures["/api/auth/me"] = { ...fixtures["/api/auth/me"], roles: ["BossAdmin"] };
      }
      if (checkInteractions && route === "vehicles") {
        // Exercise the Sales-only request action, without submitting a mutation.
        fixtures["/api/auth/me"] = { ...fixtures["/api/auth/me"], roles: ["Sales"] };
        fixtures["/api/vehicles"] = [{ ...vehicle, bossConfirmed: false }];
        await page.reload();
        await page.getByRole("button", { name: "Request listing approval", exact: true }).filter({ visible: true }).first().click();
        await page.getByRole("button", { name: "Request approval", exact: true }).waitFor();
        await inspect("vehicle-listing-approval-confirmation", width);
        await page.locator(".ant-modal-confirm").getByRole("button", { name: "Cancel", exact: true }).click();
        await inspect("vehicle-listing-approval-action", width);
        fixtures["/api/auth/me"] = { ...fixtures["/api/auth/me"], roles: ["BossAdmin"] };
        fixtures["/api/vehicles"] = [vehicle];
      }
  }
} catch (error) {
  await writeFile(`${output}/failure.txt`, `${error.stack ?? error}\nBrowser errors: ${JSON.stringify(errors)}`);
  await page.screenshot({ path: `${output}/failure.png`, fullPage: true }).catch(() => undefined);
  throw error;
} finally {
  await writeFile(`${output}/results.json`, JSON.stringify(results, null, 2));
  await writeFile(`${output}/diagnostics.json`, JSON.stringify({ ...diagnostics, unknownRequests: [...unknownRequests] }, null, 2));
}
const failed = results.filter(result => result.scrollWidth > result.viewport + 1 || result.outside.length || result.overlappingSelects.length || result.searchGeometry.length || result.invalidCreationActions.length || result.oversizedSearchForms.length || result.controlIssues.length || result.errors.length);
// Existing Ant Design warnings are retained in diagnostics, not silently dropped.
const knownWarnings = new Set([
  "Warning: `disabled` should not set with empty `value`. You should set `allowEmpty` or `value` instead.",
  "Warning: Instance created by `useForm` is not connected to any Form element. Forget to pass `form` prop?"
]);
const knownAntd6DeprecationWarnings = new Set([
  "Warning: [antd: DatePicker.RangePicker] `popupClassName` is deprecated. Please use `classNames.popup.root` instead.",
  "Warning: [antd: Select] `dropdownRender` is deprecated. Please use `popupRender` instead.",
  "Warning: [antd: Notification] `message` is deprecated. Please use `title` instead.",
  "Warning: [antd: InputNumber] `addonAfter` is deprecated. Please use `Space.Compact` instead.",
  "Warning: [antd: Alert] `message` is deprecated. Please use `title` instead.",
  "Warning: [antd: Drawer] `destroyOnClose` is deprecated. Please use `destroyOnHidden` instead.",
  "Warning: [antd: Drawer] `height` is deprecated. Please use `size` instead.",
  "Warning: [antd: Drawer] `width` is deprecated. Please use `size` instead.",
  "Warning: [antd: List] The `List` component is deprecated and will be removed in the next major version. If you're using version 6.6.0 or later, please use `Listy` instead.",
  "Warning: [antd: Modal] `destroyOnClose` is deprecated. Please use `destroyOnHidden` instead.",
  "Warning: [antd: Modal] `maskClosable` is deprecated. Please use `mask.closable` instead.",
  "Warning: [antd: Select] `popupClassName` is deprecated. Please use `classNames.popup.root` instead.",
  "Warning: [antd: Space] `direction` is deprecated. Please use `orientation` instead.",
  "Warning: [antd: Steps] `direction` is deprecated. Please use `orientation` instead.",
  "Warning: [antd: Steps] `items.description` is deprecated. Please use `items.content` instead."
]);
const unexpectedConsoleErrors = diagnostics.consoleErrors.filter(message => !knownWarnings.has(message) && !knownAntd6DeprecationWarnings.has(message) && !(diagnostics.insuranceBackdrop && message === "Warning: [antd: Modal] Static function can not consume context like dynamic theme. Please use 'App' component instead.") && !(diagnostics.catalogDuplicateCheck && message === "Failed to load resource: the server responded with a status of 400 (Bad Request)") && !((diagnostics.dashboardFailureChecks || diagnostics.leadRecovery || diagnostics.loanConfirmation || diagnostics.repairTotalFailureCheck) && message === "Failed to load resource: the server responded with a status of 503 (Service Unavailable)"));
const summary = { width, checks: results.length, failed, unknownRequests: [...unknownRequests], failedRequests: diagnostics.failedRequests, unexpectedConsoleErrors };
console.log(JSON.stringify(summary, null, 2));
if (failed.length || unknownRequests.size || diagnostics.failedRequests.length || unexpectedConsoleErrors.length) {
  throw new Error(`Responsive layout checks failed at ${width}px.`);
}
return summary;
}
