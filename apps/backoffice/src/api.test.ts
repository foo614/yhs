import { describe, expect, it, vi } from "vitest";
import {
  getStaffWhatsAppConnection,
  getStaffWhatsAppConnections,
  getStaffWhatsAppHistory,
  getStaffWhatsAppDiagnostics,
  getStaffWhatsAppLimits,
  getStaffWhatsAppPolicies,
  updateStaffWhatsAppLimits,
  updateStaffWhatsAppPolicy,
  connectStaffWhatsApp,
  disconnectStaffWhatsApp,
  resendStaffWhatsAppInvitation,
  getWhatsAppQueue,
  actOnWhatsAppQueue,
  saveWhatsAppConsent,
  approveNettPriceOverride,
  approvePaymentManagementReview,
  approveRepair,
  cancelDelivery,
  correctDeliveryBuyer,
  createDelivery,
  createCustomer,
  createBrokerCommission,
  getSalesCommissionClaims,
  getSalesCommissionClaimVehicles,
  getSalesCommissionMonthly,
  getBrokerCommissionMonthly,
  createSalesCommissionClaim,
  approveBrokerCommission,
  payBrokerCommission,
  updateBrokerCommissionMetadata,
  createCashHandover,
  createCollection,
  getTradeInCreditOptions,
  createFinanceSale,
  createDailySpend,
  createDebtRecovery,
  createLoan,
  createOwner,
  createPayment,
  createPaymentVoucher,
  classifyVoucherSellerPayment,
  createPurchaseInvoice,
  createPurchaseInvoiceRevision,
  createRepair,
  createStaffUser,
  createSettlementReminder,
  createSupplier,
  createSupplierInvoice,
  createVehicle,
  createVehicleIntake,
  checkInHrAttendance,
  checkOutHrAttendance,
  cancelHrLeaveRequest,
  createHrAttendanceNetwork,
  createHrLeaveAdjustment,
  createHrLeaveRequest,
  createHrPayPeriod,
  customerFromLead,
  customerSelectLabel,
  decideHrLeaveRequest,
  decideLoan,
  recordLoanAgreementSigningDate,
  exportAutoCountWorkbook,
  exportPaymentsCsv,
  generateHrPayslips,
  getAuditLog,
  getCurrentUser,
  getFinanceVehicleOptions,
  getCustomers,
  getCustomerProfile,
  getCustomerProfileOptions,
  getBrokerCommissions,
  getCashHandovers,
  getCashHandoverPaymentLookup,
  getDailySpends,
  getDashboard,
  getCollectionAgeing,
  getCollectionAgeingRecords,
  getDashboardReminders,
  getPriorityActions,
  getDebtRecoveries,
  getDeliveries,
  getDeliveryAccountingCharges,
  getDeliveryActivity,
  getDeliveryInvoiceUpdateRequests,
  getDeliveryPicOptions,
  getLeads,
  getDeliveryReleaseReadiness,
  getDeliveryWorkboard,
  getHrAttendance,
  getHrAttendanceNetworks,
  getHrBossCalendar,
  getHrLeaveAdjustments,
  getHrLeaveBalances,
  getHrLeavePolicies,
  getHrLeaveRequests,
  getHrPublicHolidays,
  getHrPublicHolidayImportStatus,
  malaysiaHolidayYear,
  getHrPayPeriods,
  getHrPayrollProfiles,
  getHrPayslips,
  getHrStaffUsers,
  getLoanDocumentCheck,
  getLoanDocumentCheckStrict,
  getEligibleLoanBuyerVehicles,
  getLoans,
  getHrLoanReviewCandidates,
  reviewHrLoanCandidate,
  toggleLoanSpecialCase,
  reviewLoanDocumentClaim,
  getOperationsCalendar,
  getOwners,
  getPayments,
  getPaymentVouchers,
  getPurchaseInvoices,
  getPurchaseInvoicesStrict,
  getPurchaseInvoiceRevisionContent,
  getPurchaseInvoiceRevisions,
  getProtectedFileDownload,
  getRepairs,
  getSettlementReminders,
  getSettlementDrafts,
  getSupplierInvoiceAging,
  getSupplierInvoices,
  getSuppliers,
  getOcrJob,
  getVehicleLookup,
  getStaffUsers,
  getVehicleDocuments,
  getVehicleDocumentContent,
  getVehicleOcrJobs,
  getVehiclePhotos,
  getVehiclePhotosStrict,
  getSalesWorkboard,
  humanizeApiError,
  issueFinanceInvoice,
  collectionOfficialReceiptContentUrl,
  generatePurchaseInvoice,
  vehicleDocumentContentUrl,
  officialReceiptContentUrl,
  vehiclePhotoContentUrl,
  deleteVehiclePhoto,
  reorderVehiclePhotos,
  deleteLoanDocument,
  login,
  logout,
  mergeFinanceVehicleOptions,
  getHrMedicalCertificateContent,
  hrMedicalCertificateContentUrl,
  acceptCashHandover,
  recordCashHandover,
  reconcileCollection,
  rejectCashHandover,
  reverseCollection,
  releaseDelivery,
  sessionExpiredEventName,
  requestCashHandover,
  requestDeliveryInvoiceUpdate,
  resolveDeliveryInvoiceUpdate,
  updateHrLeaveBalance,
  updateHrAttendanceNetwork,
  updateHrLeavePolicy,
  updateHrPayrollProfile,
  updateDelivery,
  updateBrokerCommission,
  updateCustomer,
  updateDailySpend,
  updateDebtRecovery,
  updateLead,
  updateLoan,
  updateOwner,
  updatePayment,
  updatePaymentVoucher,
  updateCollectionFinancingStatus,
  updatePurchaseInvoice,
  confirmPurchaseInvoiceAccounting,
  updateRepair,
  updateSettlementReminder,
  updateSettlementStatus,
  updateStaffUserRoles,
  updateStaffUserStatus,
  updateStaffBrokerGrade,
  updateSupplierInvoice,
  updateSupplier,
  updateVehicle,
  requestVehiclePublicationApproval,
  startOcrJob,
  reviewOcrJob,
  uploadVehicleDocument,
  uploadVehiclePhoto,
  type DeliverySchedule,
  type AuditLog,
  type BrokerCommission,
  type Customer,
  type DailySpend,
  type DashboardReminder,
  type DebtRecoveryCase,
  type FinanceVehicleOption,
  type Lead,
  type HrAttendanceRecord,
  type HrAttendanceNetwork,
  type HrLeavePolicy,
  type HrLeaveRequest,
  type HrPayPeriod,
  type LoanApplication,
  type DeliveryReleaseReadiness,
  type LoanDocumentCheck,
  type PaymentRecord,
  type PaymentVoucher,
  type Owner,
  type PurchaseInvoice,
  type RepairJob,
  type SettlementReminder,
  type StaffUser,
  type Supplier,
  type SupplierInvoice,
  type Vehicle,
  type VehicleLookup,
  vehicleFromIntakeValues
} from "./api";

function mockFetch(response: unknown, ok = true, status = ok ? 200 : 500) {
  const fetchMock = vi.fn().mockResolvedValue({
    ok,
    status,
    json: vi.fn().mockResolvedValue(response),
    text: vi.fn().mockResolvedValue(JSON.stringify(response))
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

function mockEmptyFetch(ok = true, status = ok ? 200 : 500) {
  const fetchMock = vi.fn().mockResolvedValue({
    ok,
    status,
    json: vi.fn().mockRejectedValue(new SyntaxError("Unexpected end of JSON input")),
    text: vi.fn().mockResolvedValue("")
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

describe("backoffice api client", () => {
  it("loads holiday rows and import status for the same Malaysia year across UTC New Year", async () => {
    vi.useFakeTimers();
    try {
      const fetchMock = mockFetch([]);
      vi.setSystemTime(new Date("2026-12-31T15:59:00Z"));
      expect(malaysiaHolidayYear()).toBe(2026);
      await getHrPublicHolidays();
      await getHrPublicHolidayImportStatus();
      vi.setSystemTime(new Date("2026-12-31T16:05:00Z"));
      expect(malaysiaHolidayYear()).toBe(2027);
      await getHrPublicHolidays();
      await getHrPublicHolidayImportStatus();
      expect(fetchMock.mock.calls.map(([url]) => url)).toEqual([
        "http://localhost:5000/api/hr/public-holidays?year=2026",
        "http://localhost:5000/api/hr/public-holidays/import-status?year=2026",
        "http://localhost:5000/api/hr/public-holidays?year=2027",
        "http://localhost:5000/api/hr/public-holidays/import-status?year=2027"
      ]);
      // A server failure must not appear to be an empty successful calendar.
      mockFetch({ message: "Unavailable" }, false, 503);
      await expect(getHrPublicHolidays(2027)).rejects.toThrow("Unavailable");
      await expect(getHrPublicHolidayImportStatus(2027)).rejects.toThrow("Unavailable");
    } finally {
      vi.useRealTimers();
    }
  });

  it("persists the Boss special-case marker and amount during claim review", async () => {
    const fetchMock = mockFetch({ status: "Approved" });
    await toggleLoanSpecialCase("loan-1", true);
    await reviewLoanDocumentClaim("claim-1", true, "Reviewed before payslip", 75);
    expect(fetchMock.mock.calls[0]).toEqual(["http://localhost:5000/api/hr/loan-document-claims/cases/loan-1/special-case", expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ enabled: true }) })]);
    expect(fetchMock.mock.calls[1]).toEqual(["http://localhost:5000/api/hr/loan-document-claims/claim-1/decision", expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ approve: true, comment: "Reviewed before payslip", amount: 75 }) })]);
  });
  it("loads monthly special-loan candidates and posts a per-case Boss decision", async () => {
    const fetchMock = mockFetch([{ loanId: "loan-1", payPeriodId: "period-1", plate: "ABC123", staffUserId: "staff-1", staffName: "Alicia", uploadCount: 1, uploadFileNames: ["LOU.pdf"], bankNames: ["MBB"], uploaders: [{ staffUserId: "staff-1", staffName: "Alicia" }], bankVersions: [], status: null, amount: 100 }]);
    await getHrLoanReviewCandidates("period-1");
    await reviewHrLoanCandidate("loan-1", { payPeriodId: "period-1", approve: true, comment: "Reviewed before payslip", amount: 100, staffUserId: "staff-1" });
    expect(fetchMock.mock.calls[0]).toEqual(["http://localhost:5000/api/hr/loan-document-claims/review-candidates?payPeriodId=period-1", { credentials: "include" }]);
    expect(fetchMock.mock.calls[1]).toEqual(["http://localhost:5000/api/hr/loan-document-claims/review-candidates/loan-1", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ payPeriodId: "period-1", approve: true, comment: "Reviewed before payslip", amount: 100, staffUserId: "staff-1" }) })]);
  });
  const financeRegisters = [
    ["daily spends", getDailySpends, "/api/daily-spends"],
    ["broker commissions", getBrokerCommissions, "/api/broker-commissions"],
    ["debt recoveries", getDebtRecoveries, "/api/debt-recoveries"],
    ["payment vouchers", getPaymentVouchers, "/api/payment-vouchers"],
    ["purchase invoices", getPurchaseInvoicesStrict, "/api/purchase-invoices"],
    ["delivery accounting charges", getDeliveryAccountingCharges, "/api/delivery-accounting-charges"]
  ] as const;

  it.each(financeRegisters)("surfaces unavailable %s instead of reporting empty finance records", async (_name, load) => {
    mockFetch({ message: "Finance register unavailable" }, false, 503);
    await expect(load()).rejects.toThrow("Finance register unavailable");

    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));
    await expect(load()).rejects.toThrow("Failed to fetch");
  });

  it.each(financeRegisters)("accepts an authoritative empty %s register with authenticated requests", async (_name, load, endpoint) => {
    const fetchMock = mockFetch([]);
    await expect(load()).resolves.toEqual([]);
    expect(fetchMock).toHaveBeenCalledWith(`http://localhost:5000${endpoint}`, { credentials: "include" });
  });

  it("loads authoritative masked staff connection statuses and never replaces denied access with disconnected demo data", async () => {
    const summaries = [{ staffUserId: "staff-1", state: "Connected", maskedNumber: "***1234", verifiedAt: 1800000000 }];
    const fetchMock = mockFetch(summaries);
    await expect(getStaffWhatsAppConnections()).resolves.toEqual(summaries);
    expect(fetchMock.mock.calls[0]).toEqual(["http://localhost:5000/api/whatsapp/staff/connections", expect.objectContaining({ credentials: "include" })]);
    mockFetch({ message: "Admin access required" }, false, 403);
    await expect(getStaffWhatsAppConnections()).rejects.toThrow("Admin access required");
    mockFetch({ items: [{ state: "Queued", waitingReason: "Daily sending attempt limit reached. Ask an operator to review the limit; reminders expire at midnight." }], page: 1, total: 1 });
    await expect(getStaffWhatsAppHistory()).resolves.toMatchObject({ items: [{ state: "Queued", waitingReason: expect.stringContaining("Daily sending attempt limit") }] });
  });

  it("keeps staff WhatsApp management authenticated and preserves authorization failures", async () => {
    const fetchMock = mockFetch({ enabled: true, state: "Disconnected" });
    await getStaffWhatsAppConnection("staff & other");
    expect(fetchMock.mock.calls[0][0]).toContain("/api/whatsapp/assistant/connection?staffUserId=staff%20%26%20other");
    expect(fetchMock.mock.calls[0][1]).toMatchObject({ credentials: "include" });
    const input = { recipient: "60123456789", language: "ms" as const, consentConfirmed: true, staffUserId: "synthetic" };
    await connectStaffWhatsApp(input);
    expect(fetchMock.mock.calls[1][1]).toMatchObject({ credentials: "include", method: "POST", body: JSON.stringify(input) });
    await disconnectStaffWhatsApp("synthetic");
    expect(fetchMock.mock.calls[2][1]).toMatchObject({ credentials: "include", method: "POST", body: JSON.stringify({ staffUserId: "synthetic" }) });
    await resendStaffWhatsAppInvitation("synthetic");
    expect(fetchMock.mock.calls[3][0]).toContain("/api/whatsapp/assistant/connection/invitation/resend");
    expect(fetchMock.mock.calls[3][1]).toMatchObject({ credentials: "include", method: "POST", body: JSON.stringify({ staffUserId: "synthetic" }) });
    mockFetch({ message: "Staff access denied" }, false, 403);
    await expect(getStaffWhatsAppConnection()).rejects.toThrow("Staff access denied");
    await expect(connectStaffWhatsApp(input)).rejects.toThrow("Staff access denied");
    await expect(disconnectStaffWhatsApp()).rejects.toThrow("Staff access denied");
    await expect(resendStaffWhatsAppInvitation()).rejects.toThrow("Staff access denied");
  });
  it("preserves WhatsApp authorization failures instead of returning demo notifications", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue({ ok: false, status: 403, text: async () => JSON.stringify({ message: "Admin access required" }) }));
    await expect(getWhatsAppQueue()).rejects.toThrow("Admin access required");
  });

  it("uses the BossAdmin staff WhatsApp contract and returns the save acknowledgement", async () => {
    const fetchMock = mockFetch({ message: "Policy saved" });
    expect(await updateStaffWhatsAppPolicy("LeaveApproval", {
      enabled: true, localMinuteOfDay: 540, leadDays: 0, thresholdPercent: 0
    })).toEqual({ message: "Policy saved" });
    expect(fetchMock.mock.calls[0]).toEqual([
      "http://localhost:5000/api/whatsapp/staff/policies/LeaveApproval",
      expect.objectContaining({
        method: "PUT", credentials: "include",
        body: JSON.stringify({ enabled: true, localMinuteOfDay: 540, leadDays: 0, thresholdPercent: 0 })
      })
    ]);
    await getStaffWhatsAppPolicies();
    expect(fetchMock.mock.calls[1][0]).toBe("http://localhost:5000/api/whatsapp/staff/policies");
    await getStaffWhatsAppHistory({ from: "2026-10-01", to: "2026-10-07", staffUserId: "staff & one", category: "LeaveApproval", status: "Accepted", page: 2 });
    expect(fetchMock.mock.calls[2][0]).toContain("staffUserId=staff+%26+one");
    expect(fetchMock.mock.calls[2][0]).toContain("status=Accepted");
    await getStaffWhatsAppDiagnostics();
    expect(fetchMock.mock.calls[3]).toEqual(["http://localhost:5000/api/whatsapp/staff/diagnostics", expect.objectContaining({ credentials: "include" })]);
    const limitsResponse = { dailyAttemptLimit: 25, dailyAttempts: 4, dailyRemainingAttempts: 21, adminConfigured: true, updatedAt: 1800000000, blockedReason: null };
    fetchMock.mockResolvedValueOnce({ ok: true, status: 200, json: vi.fn().mockResolvedValue(limitsResponse), text: vi.fn().mockResolvedValue(JSON.stringify(limitsResponse)) });
    await expect(getStaffWhatsAppLimits()).resolves.toEqual(limitsResponse);
    expect(fetchMock.mock.calls[4][0]).toBe("http://localhost:5000/api/whatsapp/staff/limits");
    const limitsInput = { dailyAttemptLimit: 25 };
    await updateStaffWhatsAppLimits(limitsInput);
    expect(fetchMock.mock.calls[5]).toEqual([
      "http://localhost:5000/api/whatsapp/staff/limits",
      expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify(limitsInput) })
    ]);
    mockFetch({ message: "Admin access required" }, false, 403);
    await expect(getStaffWhatsAppPolicies()).rejects.toThrow("Admin access required");
    await expect(getStaffWhatsAppHistory()).rejects.toThrow("Admin access required");
    await expect(getStaffWhatsAppDiagnostics()).rejects.toThrow("Admin access required");
    await expect(getStaffWhatsAppLimits()).rejects.toThrow("Admin access required");
    await expect(updateStaffWhatsAppLimits(limitsInput)).rejects.toThrow("Admin access required");
  });

  it("uses authenticated WhatsApp mutations with explicit consent and action", async () => {
    const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 200, text: async () => "{}" });
    vi.stubGlobal("fetch", fetchMock);
    await saveWhatsAppConsent({ recipient: "60123456789", optedIn: false, language: "ms", evidence: "withdrawal" });
    await actOnWhatsAppQueue("test-id", "suppress");
    expect(fetchMock.mock.calls[0][1]).toMatchObject({ credentials: "include", method: "POST", body: JSON.stringify({ recipient: "60123456789", optedIn: false, language: "ms", evidence: "withdrawal" }) });
    expect(fetchMock.mock.calls[1][0]).toContain("/api/whatsapp/queue/test-id/suppress");
    expect(fetchMock.mock.calls[1][1]).toMatchObject({ credentials: "include", method: "POST" });
  });
  it("turns technical API failures into clear staff messages", () => {
    expect(humanizeApiError(new Error("Failed to fetch"))).toBe("We could not connect to the server. Please check your connection and try again.");
    expect(humanizeApiError(new Error("Request failed with status (500)"))).toContain("The server could not complete this request.");
    expect(humanizeApiError(new Error("Request failed with status (403)"))).toBe("You do not have permission to perform this action.");
    expect(humanizeApiError(new Error("Purchase invoice version is stale (409). Reload the reviewed version and try again."))).toBe("Purchase invoice version is stale (409). Reload the reviewed version and try again.");
    expect(humanizeApiError(new Error("This formal invoice was revised after the reviewed version. Refresh and review the current revision."))).toBe("This formal invoice was revised after the reviewed version. Refresh and review the current revision.");
    expect(humanizeApiError(new Error("SYNTHETIC correction conflict; review and retry."))).toBe("SYNTHETIC correction conflict; review and retry.");
    expect(humanizeApiError(new Error("Request failed with status (409)"))).toBe("This record conflicts with existing data. Please check for duplicates and try again.");
    expect(humanizeApiError(new Error("Car plate is required."))).toBe("Car plate is required.");
  });

  it("logs in using the identity endpoint with cookie credentials", async () => {
    const fetchMock = mockFetch({ tokenType: "Bearer" });

    await login("admin@ysheng.local", "ChangeMe123!");

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/auth/login?useCookies=true",
      expect.objectContaining({
        method: "POST",
        credentials: "include",
        body: JSON.stringify({ email: "admin@ysheng.local", password: "ChangeMe123!" })
      })
    );
  });

  it("treats empty successful identity responses as successful requests", async () => {
    const fetchMock = mockEmptyFetch();

    await expect(login("admin@ysheng.local", "ChangeMe123!")).resolves.toBeUndefined();

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/auth/login?useCookies=true",
      expect.objectContaining({
        method: "POST",
        credentials: "include"
      })
    );
  });

  it("does not describe a rejected signed-in workboard request as a bad password", async () => {
    mockEmptyFetch(false, 401);

    await expect(getSalesWorkboard()).rejects.toThrow("Your session could not be verified. Please sign in again.");
  });

  it("keeps credential guidance scoped to a failed login request", async () => {
    mockEmptyFetch(false, 401);

    await expect(login("staff@example.test", "invalid-test-password")).rejects.toThrow("Login failed. Please check your email and password.");
  });

  it("emits session expiry only for an established-session 401", async () => {
    const browserWindow = new EventTarget();
    let expiryEvents = 0;
    browserWindow.addEventListener(sessionExpiredEventName, () => expiryEvents++);
    vi.stubGlobal("window", browserWindow);

    mockEmptyFetch(false, 401);
    await expect(getSalesWorkboard()).rejects.toThrow();
    expect(expiryEvents).toBe(1);

    mockEmptyFetch(false, 401);
    await expect(getCurrentUser()).rejects.toThrow();
    await expect(login("staff@example.test", "invalid-test-password")).rejects.toThrow();
    mockEmptyFetch(false, 403);
    await expect(getSalesWorkboard()).rejects.toThrow();
    mockEmptyFetch();
    await logout();

    expect(expiryEvents).toBe(1);
    vi.unstubAllGlobals();
  });

  it("loads and logs out the current user through authenticated endpoints", async () => {
    const fetchMock = mockFetch({ isAuthenticated: true, name: "admin@ysheng.local", roles: ["BossAdmin"] });

    await getCurrentUser();
    await logout();

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/auth/me", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/auth/logout", {
      method: "POST",
      credentials: "include"
    });
  });

  it("loads vehicle lookup data without requiring full vehicle financial fields", async () => {
    const lookup: VehicleLookup = {
      id: "vehicle-1",
      plateNumber: "VPK1234",
      make: "Toyota",
      model: "Vios",
      year: 2022,
      stockOwner: "YSHeng",
      status: "Available"
    };
    const fetchMock = mockFetch([lookup]);

    await expect(getVehicleLookup()).resolves.toEqual([lookup]);

    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/vehicle-lookup", { credentials: "include" });
  });

  it("loads buyer-intake vehicle choices from the dedicated eligible endpoint", async () => {
    const eligible = {
      id: "vehicle-eligible",
      plateNumber: "ABC1234",
      year: 2020,
      make: "BMW",
      model: "2 Series"
    };
    const fetchMock = mockFetch([eligible]);

    await expect(getEligibleLoanBuyerVehicles()).resolves.toEqual([eligible]);

    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/loans/intake/eligible-vehicles", { credentials: "include" });
  });

  it("loads Finance-only vehicle defaults separately and merges them into invoice options", async () => {
    const lookup: VehicleLookup = {
      id: "vehicle-1",
      plateNumber: "VPK1234",
      make: "Toyota",
      model: "Vios",
      stockOwner: "YSHeng",
      status: "Available",
      customerId: "customer-1"
    };
    const financeOption: FinanceVehicleOption = {
      id: lookup.id,
      plateNumber: lookup.plateNumber,
      make: lookup.make,
      model: lookup.model,
      status: lookup.status,
      customerId: lookup.customerId,
      sellingPrice: 58_000,
      additionalCharges: 750
    };
    const fetchMock = mockFetch([financeOption]);

    await expect(getFinanceVehicleOptions()).resolves.toEqual([financeOption]);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/finance/vehicle-options", { credentials: "include" });
    expect(mergeFinanceVehicleOptions([lookup], [financeOption])).toEqual([
      { ...lookup, sellingPrice: 58_000, additionalCharges: 750 }
    ]);

    const unapprovedLookup: VehicleLookup = {
      ...lookup,
      id: "vehicle-unapproved",
      plateNumber: "VPK5678",
      sellingPrice: 55_000,
      additionalCharges: 400
    };
    expect(mergeFinanceVehicleOptions([lookup, unapprovedLookup], [financeOption])).toEqual([
      { ...lookup, sellingPrice: 58_000, additionalCharges: 750 },
      { ...unapprovedLookup, sellingPrice: undefined, additionalCharges: undefined }
    ]);
  });

  it("fails closed when Finance vehicle defaults cannot be loaded", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));

    await expect(getFinanceVehicleOptions()).rejects.toThrow("Failed to fetch");
  });

  it("surfaces backend validation result messages for failed JSON requests", async () => {
    const vehicle: Vehicle = {
      id: "00000000-0000-0000-0000-000000000001",
      plateNumber: "",
      make: "Honda",
      model: "City",
      year: 2022,
      stockOwner: "YSHeng",
      status: "Available",
      isPublic: true,
      purchasePrice: 50000,
      sellingPrice: 62000,
      additionalCharges: 650,
      refurbishmentTotal: 0,
      commissionTotal: 0
    };
    mockFetch({
      errors: [
        { code: "plate_required", message: "Car plate is required." }
      ]
    }, false, 400);

    await expect(createVehicle(vehicle)).rejects.toThrow("Car plate is required.");
  });

  it.each([
    ["finance_vehicle_not_approved", "Admin must approve the vehicle selling price before Finance prepares the sale."],
    ["finance_sales_price_mismatch", "The submitted sales price does not match the approved vehicle selling price. Refresh the vehicle price and try again."]
  ])("surfaces the structured %s Finance sale error", async (code, validationMessage) => {
    mockFetch({ errors: [{ code, message: validationMessage }] }, false, 400);

    await expect(createFinanceSale({
      vehicleId: "vehicle-1",
      salesAgentUserId: "sales-1",
      salesPrice: 58_000,
      interestAdditionalCharges: 500,
      ncdAmount: 0,
      windscreenCharges: 0
    })).rejects.toThrow(validationMessage);
  });

  it("creates a vehicle and optional settlement through the atomic intake endpoint", async () => {
    const input = {
      vehicle: {
        id: "00000000-0000-0000-0000-000000000001",
        plateNumber: "BKC3003",
        make: "Honda",
        model: "City E 1.5",
        year: 2018,
        stockOwner: "YSHeng" as const,
        status: "Available" as const,
        isPublic: false,
        purchasePrice: 49_900,
        sellingPrice: 61_100,
        additionalCharges: 0,
        refurbishmentTotal: 0,
        commissionTotal: 0,
        ownerId: "00000000-0000-0000-0000-000000000002"
      },
      settlement: {
        bankDebtAmount: 35_000,
        expectedPurchasePrice: 49_900,
        deadline: "2026-09-01"
      },
      newOwner: {
        id: "00000000-0000-0000-0000-000000000002",
        name: "Lim Owner",
        phone: "0198887777",
        icNumber: "900101-01-1234"
      }
    };
    const fetchMock = mockFetch(input);
    const identityCard = new File(["nric-image"], "seller.png", { type: "image/png" });
    const voc = new File(["%PDF-1.7"], "seller-voc.pdf", { type: "application/pdf" });

    const chargeDocument = new File(["%PDF-1.7"], "dealer.pdf", { type: "application/pdf" });
    await createVehicleIntake(input, identityCard, voc, undefined, { dealerTrailerFeeDocument: chargeDocument, dealerParkingFeeDocument: chargeDocument });

    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/vehicle-intakes", {
      method: "POST",
      credentials: "include",
      body: expect.any(FormData)
    });
    const requestBody = fetchMock.mock.calls[0]?.[1]?.body as FormData;
    expect(requestBody.get("request")).toBe(JSON.stringify(input));
    expect(requestBody.get("identityCard")).toBe(identityCard);
    expect(requestBody.get("voc")).toBe(voc);
    expect(requestBody.get("dealerTrailerFeeDocument")).toBe(chargeDocument);
    expect(requestBody.get("dealerParkingFeeDocument")).toBeNull();
    expect(requestBody.get("dealerParkingFeeDocumentSource")).toBe("dealerTrailerFeeDocument");
  });

  it("creates operational records with authenticated JSON requests", async () => {
    const fetchMock = mockFetch({ id: "created" });
    const vehicle: Vehicle = {
      id: "00000000-0000-0000-0000-000000000001",
      plateNumber: "ABC1234",
      make: "Honda",
      model: "City",
      year: 2022,
      stockOwner: "YSHeng",
      status: "Available",
      isPublic: true,
      purchasePrice: 50000,
      sellingPrice: 62000,
      additionalCharges: 650,
      refurbishmentTotal: 0,
      commissionTotal: 0
    };
    const supplierInvoice: SupplierInvoice = {
      id: "00000000-0000-0000-0000-000000000002",
      vehicleId: vehicle.id,
      supplierName: "ABC Spray",
      invoiceNumber: "INV-2",
      plateNumberOnInvoice: vehicle.plateNumber,
      amount: 300
    };
    const loan: LoanApplication = {
      id: "00000000-0000-0000-0000-000000000003",
      vehicleId: vehicle.id,
      customerId: "00000000-0000-0000-0000-000000000004",
      status: "Pending",
      louApproved: false,
      louDone: false,
      submittedAt: "2026-05-30"
    };
    const delivery: DeliverySchedule = {
      id: "00000000-0000-0000-0000-000000000005",
      vehicleId: vehicle.id,
      pic: "Ah Ming",
      status: "Scheduled",
      scheduledDate: "2026-06-05",
      polishDone: false,
      tintedDone: false,
      washDone: false,
      documentsPrepared: false,
      inspectionDone: false,
      inspectionBookingReference: "BOOK-1001",
      notificationSent: false,
      twoDayNoticeSent: false,
      insuranceHandled: false,
      roadTaxHandled: false,
      windscreenInsuranceHandled: false
    };
    const payment: PaymentRecord = {
      id: "00000000-0000-0000-0000-000000000006",
      vehicleId: vehicle.id,
      nettPrice: 62000,
      status: "Pending",
      receiptNumber: "RCPT-1001",
      invoiceNumber: "INV-1001",
      bossChecked: false,
      documentsPrepared: false,
      checklistValidated: false,
      bankName: "Maybank",
      bankFollowUpDate: "2026-06-01",
      createdAt: "2026-05-30T00:00:00Z"
    };
    const repair: RepairJob = {
      id: "00000000-0000-0000-0000-000000000007",
      vehicleId: vehicle.id,
      repairPart: "Polish compound",
      whatToDo: "Polish and wash",
      cost: 450,
      checklistDone: false
    };

    await createVehicle(vehicle);
    await createRepair(repair);
    await createSupplierInvoice(supplierInvoice);
    await createLoan(loan);
    await createDelivery(delivery);
    await createPayment(payment);

    expect(fetchMock).toHaveBeenCalledTimes(6);
    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/vehicles", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/repairs", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, "http://localhost:5000/api/supplier-invoices", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(4, "http://localhost:5000/api/loans", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(5, "http://localhost:5000/api/deliveries", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(6, "http://localhost:5000/api/payments", expect.objectContaining({ method: "POST", credentials: "include" }));
  });

  it("records loan approval or rejection through the dedicated decision endpoint", async () => {
    const fetchMock = mockFetch({ status: "Rejected", rejectionReason: "Bank declined" });

    await decideLoan("loan-1", "Rejected", "Bank declined");

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/loans/loan-1/decision",
      expect.objectContaining({
        method: "POST",
        credentials: "include",
        body: JSON.stringify({ status: "Rejected", rejectionReason: "Bank declined" })
      })
    );
  });

  it("records a completed loan signing date using the dedicated authenticated endpoint", async () => {
    const fetchMock = mockFetch({ id: "loan-1", agreementSignedAt: "2026-12-06" });
    await recordLoanAgreementSigningDate("loan-1", "2026-12-06", "Signed agreement verified");
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/loans/loan-1/agreement-signing-date", expect.objectContaining({
      method: "POST", credentials: "include", body: JSON.stringify({ agreementSignedAt: "2026-12-06", reason: "Signed agreement verified" })
    }));
  });

  it("uses authenticated Finance V2 invoice and partial-collection endpoints", async () => {
    const aggregate = { id: "payment-v2", vehicleId: "vehicle-1", financeWorkflowVersion: 2 };
    const fetchMock = mockFetch(aggregate);
    const sale = { vehicleId: "vehicle-1", salesPrice: 60000, interestAdditionalCharges: 500, ncdAmount: 100, windscreenCharges: 200 };
    const collection = {
      idempotencyKey: "00000000-0000-0000-0000-000000000123",
      amount: 10000,
      method: "DownPayment" as const,
      financingStatus: "NotApplicable" as const,
      reference: "MB-1001",
      receivedDate: "2026-08-27",
      notes: "First partial payment"
    };

    await createFinanceSale(sale);
    await approveNettPriceOverride("payment-v2");
    await issueFinanceInvoice("payment-v2");
    await createCollection("payment-v2", collection);
    await updateCollectionFinancingStatus("collection-1", "Approved");
    await reconcileCollection("collection-1");
    await reverseCollection("collection-1", "Bank transfer returned");

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/payments/finance-sale", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(sale) }));
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/payments/payment-v2/nett-price-override/approve", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, "http://localhost:5000/api/payments/payment-v2/invoice", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(4, "http://localhost:5000/api/payments/payment-v2/collections", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(collection) }));
    expect(fetchMock).toHaveBeenNthCalledWith(5, "http://localhost:5000/api/collection-transactions/collection-1/financing-status", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ status: "Approved" }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(6, "http://localhost:5000/api/collection-transactions/collection-1/reconcile", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(7, "http://localhost:5000/api/collection-transactions/collection-1/reverse", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ reason: "Bank transfer returned" }) }));
  });

  it("loads authenticated trade-in options and sends the selected vehicle and separate invoice books", async () => {
    const options = [{
      tradeInVehicleId: "old-car",
      plateNumber: "ABC123",
      purchaseInvoiceId: "purchase-1",
      purchaseInvoiceNumber: "PI-1",
      sellerPayableAmount: 7000,
      availableAmount: 5000
    }];
    const fetchMock = mockFetch(options);
    await expect(getTradeInCreditOptions("payment-v2")).resolves.toEqual(options);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/payments/payment-v2/trade-in-options", expect.objectContaining({ credentials: "include" }));

    const credit = {
      idempotencyKey: "offset-1",
      method: "TradeInCredit" as const,
      amount: 5000,
      tradeInVehicleId: "old-car",
      salesAccountingBook: "YSHengAuto" as const,
      purchaseAccountingBook: "YSHengAuto" as const,
      financingStatus: "NotApplicable" as const,
      reference: "AG-10",
      receivedDate: "2026-12-06"
    };
    await createCollection("payment-v2", credit);
    expect(fetchMock).toHaveBeenLastCalledWith("http://localhost:5000/api/payments/payment-v2/collections", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(credit) }));
  });

  it("posts a historical voucher classification without resubmitting the approved financial fields", async () => {
    const input = { paysVehicleSeller: false, reason: "Transport invoice confirms this was a towing expense." };
    const voucher = { id: "voucher-1", status: "Paid", paysVehicleSeller: false, sellerClassificationReason: input.reason };
    const fetchMock = mockFetch(voucher);

    await expect(classifyVoucherSellerPayment(voucher.id, input)).resolves.toEqual(voucher);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/payment-vouchers/voucher-1/classify-seller-payment", expect.objectContaining({
      method: "POST",
      credentials: "include",
      body: JSON.stringify(input)
    }));
  });

  it("builds the protected collection official receipt URL", () => {
    expect(collectionOfficialReceiptContentUrl("collection-1")).toBe("http://localhost:5000/api/collection-transactions/collection-1/official-receipt/content");
  });

  it("updates vehicle status and public visibility with an authenticated PUT request", async () => {
    const vehicle: Vehicle = {
      id: "00000000-0000-0000-0000-000000000001",
      plateNumber: "ABC1234",
      make: "Honda",
      model: "City",
      year: 2022,
      stockOwner: "YSHeng",
      status: "Sold",
      isPublic: false,
      purchasePrice: 50000,
      sellingPrice: 62000,
      additionalCharges: 650,
      refurbishmentTotal: 0,
      commissionTotal: 0
    };
    const fetchMock = mockFetch(vehicle);

    const result = await updateVehicle(vehicle);

    expect(result).toEqual(vehicle);
    expect(fetchMock).toHaveBeenCalledWith(
      `http://localhost:5000/api/vehicles/${vehicle.id}`,
      expect.objectContaining({
        method: "PUT",
        credentials: "include",
        body: JSON.stringify(vehicle)
      })
    );
  });

  it("requests listing approval without changing or publishing the vehicle", async () => {
    const fetchMock = mockFetch({ message: "Approval request recorded." });
    await expect(requestVehiclePublicationApproval("vehicle-1")).resolves.toEqual({ message: "Approval request recorded." });
    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/vehicles/vehicle-1/request-publication-approval",
      expect.objectContaining({ method: "POST", credentials: "include" })
    );
  });

  it("maps vehicle intake values into all dashboard pricing fields", () => {
    const vehicle = vehicleFromIntakeValues({
      plateNumber: "ABC1234",
      chassisNumber: "MMBXY12345678901",
      engineNumber: "4B11T123456",
      make: "Honda",
      model: "City",
      year: 2022,
      stockOwner: "YSHeng",
      status: "Available",
      isPublic: true,
      purchasePrice: 50000,
      sellingPrice: 62000,
      additionalCharges: 650,
      refurbishmentTotal: 1200,
      commissionTotal: 500,
      bossConfirmed: true,
      contraRangePrice: 60000,
      ucdStatus: "Submitted",
      customerId: "00000000-0000-0000-0000-000000000011",
      ownerId: "00000000-0000-0000-0000-000000000012",
      outstationPickupAllowance: 180,
      outstationPickupScheduledAt: "2026-06-03T10:30:00",
      outstationPickupBookingSlip: "BOOK-1001",
      intakeAt: "2026-06-03T10:30:00.000Z"
    }, "00000000-0000-0000-0000-000000000001");

    expect(vehicle.additionalCharges).toBe(650);
    expect(vehicle.chassisNumber).toBe("MMBXY12345678901");
    expect(vehicle.engineNumber).toBe("4B11T123456");
    expect(vehicle.refurbishmentTotal).toBe(1200);
    expect(vehicle.commissionTotal).toBe(500);
    expect(vehicle.bossConfirmed).toBe(true);
    expect(vehicle.contraRangePrice).toBe(60000);
    expect(vehicle.ucdStatus).toBe("Submitted");
    expect(vehicle.customerId).toBe("00000000-0000-0000-0000-000000000011");
    expect(vehicle.ownerId).toBe("00000000-0000-0000-0000-000000000012");
    expect(vehicle.outstationPickupAllowance).toBe(180);
    expect(vehicle.outstationPickupScheduledAt).toBe("2026-06-03T10:30:00");
    expect(vehicle.outstationPickupBookingSlip).toBe("BOOK-1001");
    expect(vehicle.intakeAt).toBe("2026-06-03T10:30:00.000Z");
  });

  it("loads and creates customer and owner intake records", async () => {
    const customer: Customer = {
      id: "00000000-0000-0000-0000-000000000011",
      name: "Ali Tan",
      phone: "0123456789",
      icNumber: "900101-01-1234",
      email: "ali@example.com",
      address: "123 Jalan Demo",
      notes: "Invoice and delivery contact"
    };
    const owner: Owner = {
      id: "00000000-0000-0000-0000-000000000012",
      name: "Used Car Supplier",
      phone: "0198765432"
    };
    const fetchMock = mockFetch([customer]);

    expect(await getCustomers()).toEqual([customer]);
    await createCustomer(customer);
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: vi.fn().mockResolvedValue([owner]),
      text: vi.fn().mockResolvedValue(JSON.stringify([owner]))
    }));
    expect(await getOwners()).toEqual([owner]);
    await createOwner(owner);

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/customers", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/customers", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(customer) }));
    expect(fetch).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/owners", { credentials: "include" });
    expect(fetch).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/owners", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(owner) }));
  });

  it("loads the protected Customer 360 selector and canonical profile endpoint", async () => {
    const customerId = "00000000-0000-0000-0000-000000000011";
    const optionsFetch = mockFetch([{ id: customerId, name: "Ali Tan", phone: "0123456789" }]);
    const profile = {
      contact: { id: customerId, name: "Ali Tan", phone: "0123456789" },
      vehicles: [],
      loans: [],
      deliveries: [],
      payments: [],
      invoices: [],
      officialReceipts: [],
      documents: [],
      enquiries: [],
      missingDocuments: [],
      permissions: { canViewIdentity: true, canViewLoans: false, canViewDelivery: false, canViewFinance: false, canViewDocuments: true, canViewEnquiries: true }
    };

    await expect(getCustomerProfileOptions()).resolves.toEqual([{ id: customerId, name: "Ali Tan", phone: "0123456789" }]);
    expect(optionsFetch).toHaveBeenCalledWith("http://localhost:5000/api/customers/profile-options", { credentials: "include" });

    const profileFetch = mockFetch(profile);
    await expect(getCustomerProfile(customerId)).resolves.toEqual(profile);
    expect(profileFetch).toHaveBeenCalledWith(`http://localhost:5000/api/customers/${customerId}/profile`, expect.objectContaining({ credentials: "include" }));
  });

  it("does not turn Customer 360 selector failures into an empty customer list", async () => {
    for (const [status, message] of [[401, "Unauthorized"], [403, "Forbidden"], [500, "Server error"]] as const) {
      mockFetch({ message }, false, status);
      await expect(getCustomerProfileOptions()).rejects.toThrow(message);
    }

    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));
    await expect(getCustomerProfileOptions()).rejects.toThrow("Failed to fetch");
  });

  it("loads, creates, and updates purchase invoices for vehicle intake", async () => {
    const invoice: PurchaseInvoice = {
      id: "00000000-0000-0000-0000-000000000020",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      invoiceNumber: "PI-1001",
      amount: 50000
    };
    const fetchMock = mockFetch([invoice]);

    expect(await getPurchaseInvoices()).toEqual([invoice]);
    await createPurchaseInvoice(invoice);
    await updatePurchaseInvoice({ ...invoice, amount: 51000 });

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/purchase-invoices", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/purchase-invoices", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(invoice) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, `http://localhost:5000/api/purchase-invoices/${invoice.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ ...invoice, amount: 51000 }) }));
  });

  it("generates owner purchase invoices and sends version-aware correction and accounting requests", async () => {
    const invoice: PurchaseInvoice = {
      id: "00000000-0000-0000-0000-000000000020",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      ownerId: "00000000-0000-0000-0000-000000000011",
      sourceType: "OwnerAcquisition",
      invoiceNumber: "PI-20260906-0001",
      amount: 50000,
      currentRevisionNumber: 1
    };
    const requestBody = {
      expectedRevision: 1,
      reason: "Correct seller TIN",
      invoiceDate: "2026-09-06",
      purchaseDate: "2026-09-05",
      seller: { name: "Previous Owner", phone: "0123456789" },
      lines: [{ lineType: "VehiclePurchase" as const, description: "Vehicle purchase", amount: 50000, capitaliseIntoVehicleCost: true }]
    };
    const fetchMock = vi.fn()
      .mockResolvedValueOnce({ ok: true, status: 200, text: vi.fn().mockResolvedValue(JSON.stringify(invoice)) })
      .mockResolvedValueOnce({ ok: true, status: 200, text: vi.fn().mockResolvedValue(JSON.stringify(invoice)) })
      .mockResolvedValueOnce({ ok: true, status: 200, text: vi.fn().mockResolvedValue(JSON.stringify([])) })
      .mockResolvedValueOnce({ ok: true, status: 200, text: vi.fn().mockResolvedValue(JSON.stringify(invoice)) });
    vi.stubGlobal("fetch", fetchMock);

    await generatePurchaseInvoice(invoice.vehicleId, { expectedOwnerId: invoice.ownerId!, expectedPurchasePrice: 50000, expectedIntakeDate: "2026-09-05" });
    await createPurchaseInvoiceRevision(invoice.id, requestBody);
    await getPurchaseInvoiceRevisions(invoice.id);
    await confirmPurchaseInvoiceAccounting(invoice.id, 1);

    expect(fetchMock).toHaveBeenNthCalledWith(1, `http://localhost:5000/api/vehicles/${invoice.vehicleId}/purchase-invoice/generate`, expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ expectedOwnerId: invoice.ownerId, expectedPurchasePrice: 50000, expectedIntakeDate: "2026-09-05" }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(2, `http://localhost:5000/api/purchase-invoices/${invoice.id}/revisions`, expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(requestBody) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, `http://localhost:5000/api/purchase-invoices/${invoice.id}/revisions`, { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(4, `http://localhost:5000/api/purchase-invoices/${invoice.id}/confirm-accounting?expectedRevision=1`, expect.objectContaining({ method: "POST", credentials: "include" }));
  });

  it("downloads an exact purchase invoice version through the authenticated client", async () => {
    const content = new Blob(["purchase-invoice"], { type: "application/pdf" });
    const fetchMock = vi.fn().mockResolvedValue({ ok: true, status: 200, blob: vi.fn().mockResolvedValue(content) });
    vi.stubGlobal("fetch", fetchMock);

    await expect(getPurchaseInvoiceRevisionContent("invoice-1", 2)).resolves.toBe(content);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/purchase-invoices/invoice-1/revisions/2/content", { credentials: "include" });
  });

  it("loads and updates repair jobs for refurbishment checklist tracking", async () => {
    const repair: RepairJob = {
      id: "00000000-0000-0000-0000-000000000007",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      repairPart: "Polish compound",
      whatToDo: "Polish and wash",
      cost: 450,
      checklistDone: false
    };
    const fetchMock = mockFetch([repair]);

    expect(await getRepairs()).toEqual([repair]);
    await updateRepair({ ...repair, checklistDone: true });

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/repairs", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      `http://localhost:5000/api/repairs/${repair.id}`,
      expect.objectContaining({
        method: "PUT",
        credentials: "include",
        body: JSON.stringify({ ...repair, checklistDone: true })
      })
    );
  });

  it("creates and updates supplier invoices for repair costing", async () => {
    const invoice: SupplierInvoice = {
      id: "00000000-0000-0000-0000-000000000021",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      supplierName: "Demo Workshop",
      invoiceNumber: "SUP-1001",
      plateNumberOnInvoice: "VPK1234",
      amount: 650,
      dueDate: "2026-06-15"
    };
    const fetchMock = mockFetch([invoice]);

    expect(await getSupplierInvoices()).toEqual([invoice]);
    await createSupplierInvoice(invoice);
    await updateSupplierInvoice({ ...invoice, amount: 700 }, invoice);

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/supplier-invoices", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/supplier-invoices", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(invoice) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, `http://localhost:5000/api/supplier-invoices/${invoice.id}`, expect.objectContaining({
      method: "PUT",
      credentials: "include",
      headers: { "Content-Type": "application/json", "X-Expected-Supplier-Invoice": encodeURIComponent(JSON.stringify(invoice)) },
      body: JSON.stringify({ ...invoice, amount: 700 })
    }));
  });

  it("creates suppliers as active records and updates their operational status through the master PUT route", async () => {
    const supplier: Supplier = {
      id: "00000000-0000-0000-0000-000000000022",
      companyName: "Demo Workshop",
      address: "Johor",
      phone: "0123456789",
      status: "Active"
    };
    const fetchMock = mockFetch([supplier, { ...supplier, status: "Inactive" }]);

    await createSupplier(supplier);
    await updateSupplier({ ...supplier, status: "Inactive" });

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/supplier-master", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(supplier) }));
    expect(fetchMock).toHaveBeenNthCalledWith(2, `http://localhost:5000/api/supplier-master/${supplier.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ ...supplier, status: "Inactive" }) }));
  });

  it("loads supplier summaries and invoice aging views", async () => {
    const fetchMock = mockFetch([{ supplierName: "Demo Workshop", invoiceCount: 2, totalAmount: 1300 }]);

    expect(await getSuppliers()).toEqual([{ supplierName: "Demo Workshop", invoiceCount: 2, totalAmount: 1300 }]);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/suppliers", { credentials: "include" });

    const agingFetch = mockFetch([{ invoiceId: "invoice-1", supplierName: "Demo Workshop", invoiceNumber: "SUP-1001", vehicleId: "vehicle-1", status: "DueSoon", dueDate: "2026-06-15", amount: 650 }]);
    expect(await getSupplierInvoiceAging()).toEqual([{ invoiceId: "invoice-1", supplierName: "Demo Workshop", invoiceNumber: "SUP-1001", vehicleId: "vehicle-1", status: "DueSoon", dueDate: "2026-06-15", amount: 650 }]);
    expect(agingFetch).toHaveBeenCalledWith("http://localhost:5000/api/supplier-invoices/aging", { credentials: "include" });
  });

  it("exports payment CSV as authenticated text", async () => {
    const csv = "PaymentId,CarPlate\npayment-1,VPK1234";
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: vi.fn(),
      text: vi.fn().mockResolvedValue(csv)
    });
    vi.stubGlobal("fetch", fetchMock);

    await expect(exportPaymentsCsv()).resolves.toBe(csv);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/payments/export", { credentials: "include" });
  });

  it("exports the AutoCount V2 workbook as an authenticated blob with an optional period", async () => {
    const workbook = new Blob(["xlsx-bytes"], { type: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" });
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: vi.fn(),
      blob: vi.fn().mockResolvedValue(workbook)
    });
    vi.stubGlobal("fetch", fetchMock);

    await expect(exportAutoCountWorkbook("2026-08-01", "2026-08-31")).resolves.toBe(workbook);
    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/payments/export-autocount?from=2026-08-01&to=2026-08-31",
      { credentials: "include" }
    );
  });

  it("uploads vehicle photos and documents as authenticated multipart form data", async () => {
    const fetchMock = mockFetch({ id: "uploaded" });
    const photo = new File(["photo-bytes"], "front.jpg", { type: "image/jpeg" });
    const document = new File(["document-bytes"], "voc.pdf", { type: "application/pdf" });

    await uploadVehiclePhoto("vehicle-1", photo);
    await uploadVehicleDocument("vehicle-1", document, "Voc");

    expect(fetchMock).toHaveBeenNthCalledWith(
      1,
      "http://localhost:5000/api/vehicles/vehicle-1/photos",
      expect.objectContaining({
        method: "POST",
        credentials: "include",
        body: expect.any(FormData)
      })
    );
    const photoRequest = fetchMock.mock.calls[0]?.[1] as RequestInit;
    expect((photoRequest.body as FormData).get("isRepresentativeImage")).toBe("false");
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      "http://localhost:5000/api/vehicles/vehicle-1/documents?category=Voc",
      expect.objectContaining({
        method: "POST",
        credentials: "include",
        body: expect.any(FormData)
      })
    );
    expect(fetchMock.mock.calls[0][1].headers).toBeUndefined();
    expect(fetchMock.mock.calls[1][1].headers).toBeUndefined();
  });

  it("uses dedicated server-owned approval transitions", async () => {
    const repairId = "00000000-0000-0000-0000-000000000007";
    const paymentId = "00000000-0000-0000-0000-000000000006";
    const fetchMock = mockFetch({ id: repairId });

    await approveRepair(repairId, "Checked quotation");
    await approvePaymentManagementReview(paymentId);

    expect(fetchMock).toHaveBeenNthCalledWith(
      1,
      `http://localhost:5000/api/repairs/${repairId}/approval`,
      expect.objectContaining({
        method: "POST",
        credentials: "include",
        body: JSON.stringify({ notes: "Checked quotation" })
      })
    );
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      `http://localhost:5000/api/payments/${paymentId}/management-review`,
      expect.objectContaining({ method: "POST", credentials: "include" })
    );
  });

  it("uses the protected cash-custody endpoints and official receipt URL", async () => {
    const handover = { id: "handover-1", status: "ReceivedBySales" };
    const fetchMock = mockFetch(handover);

    await createCashHandover("payment-1", 58000, "Showroom cash");
    await getCashHandovers();
    await getCashHandoverPaymentLookup();
    await requestCashHandover("handover-1");
    await recordCashHandover("handover-1");
    await acceptCashHandover("handover-1");
    await rejectCashHandover("handover-1", "Amount counted incorrectly");

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/cash-handovers", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ paymentRecordId: "payment-1", amount: 58000, notes: "Showroom cash" }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/cash-handovers", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(3, "http://localhost:5000/api/cash-handovers/payment-lookup", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(4, "http://localhost:5000/api/cash-handovers/handover-1/request-handover", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(5, "http://localhost:5000/api/cash-handovers/handover-1/hand-over", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(6, "http://localhost:5000/api/cash-handovers/handover-1/accept", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(7, "http://localhost:5000/api/cash-handovers/handover-1/reject", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ reason: "Amount counted incorrectly" }) }));
    expect(officialReceiptContentUrl("handover-1")).toBe("http://localhost:5000/api/cash-handovers/handover-1/official-receipt/content");
  });

  it("links repair and payment documents to their selected workflow record", async () => {
    const fetchMock = mockFetch({ id: "uploaded" });
    const document = new File(["document-bytes"], "evidence.pdf", { type: "application/pdf" });

    await uploadVehicleDocument("vehicle-1", document, "RepairInvoice", { repairJobId: "repair-1" });
    await uploadVehicleDocument("vehicle-1", document, "PaymentReceipt", { paymentRecordId: "payment-1", collectionTransactionId: "collection-1" });

    expect(fetchMock).toHaveBeenNthCalledWith(
      1,
      "http://localhost:5000/api/vehicles/vehicle-1/documents?category=RepairInvoice&repairJobId=repair-1",
      expect.objectContaining({ method: "POST", credentials: "include", body: expect.any(FormData) })
    );
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      "http://localhost:5000/api/vehicles/vehicle-1/documents?category=PaymentReceipt&paymentRecordId=payment-1&collectionTransactionId=collection-1",
      expect.objectContaining({ method: "POST", credentials: "include", body: expect.any(FormData) })
    );
  });

  it("uses the server-owned delivery workboard actions and the sales-safe workboard", async () => {
    const fetchMock = mockFetch([]);

    await getDeliveryWorkboard();
    await getDeliveryPicOptions();
    await getDeliveryActivity("delivery-1");
    await releaseDelivery("delivery-1");
    await cancelDelivery("delivery-1", "Customer postponed the purchase");
    await requestDeliveryInvoiceUpdate("delivery-1", "Correct customer address");
    await correctDeliveryBuyer("delivery-1", "customer-1", "Repair legacy buyer lock");
    await getDeliveryInvoiceUpdateRequests();
    await resolveDeliveryInvoiceUpdate("delivery-1");
    await getSalesWorkboard("agent-1");

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/deliveries/workboard", expect.objectContaining({ credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/deliveries/pic-options", expect.objectContaining({ credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, "http://localhost:5000/api/deliveries/delivery-1/activity", expect.objectContaining({ credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(4, "http://localhost:5000/api/deliveries/delivery-1/release", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(5, "http://localhost:5000/api/deliveries/delivery-1/cancel", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ reason: "Customer postponed the purchase" }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(6, "http://localhost:5000/api/deliveries/delivery-1/request-invoice-update", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ reason: "Correct customer address" }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(7, "http://localhost:5000/api/deliveries/delivery-1/correct-buyer", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ customerId: "customer-1", reason: "Repair legacy buyer lock" }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(8, "http://localhost:5000/api/deliveries/invoice-update-requests", expect.objectContaining({ credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(9, "http://localhost:5000/api/deliveries/delivery-1/resolve-invoice-update", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(10, "http://localhost:5000/api/sales/workboard?agentUserId=agent-1", expect.objectContaining({ credentials: "include" }));
  });

  it("binds delivery evidence to the selected delivery and locked buyer", async () => {
    const fetchMock = mockFetch({ id: "uploaded" });
    const document = new File(["document-bytes"], "inspection.pdf", { type: "application/pdf" });

    await uploadVehicleDocument("vehicle-1", document, "InspectionReport", {
      ownershipType: "Buyer",
      customerId: "customer-1",
      deliveryScheduleId: "delivery-1"
    });

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/vehicles/vehicle-1/documents?category=InspectionReport&ownershipType=Buyer&customerId=customer-1&deliveryScheduleId=delivery-1",
      expect.objectContaining({ method: "POST", credentials: "include", body: expect.any(FormData) })
    );
  });

  it("sends explicit vehicle document ownership and linked party", async () => {
    const fetchMock = mockFetch({ id: "uploaded" });
    const document = new File(["document-bytes"], "purchase-invoice.pdf", { type: "application/pdf" });

    await uploadVehicleDocument("vehicle-1", document, "PurchaseInvoice", { ownershipType: "Seller", ownerId: "owner-1" });

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/vehicles/vehicle-1/documents?category=PurchaseInvoice&ownershipType=Seller&ownerId=owner-1",
      expect.objectContaining({ method: "POST", credentials: "include", body: expect.any(FormData) })
    );
  });

  it("starts and reads OCR jobs for uploaded documents", async () => {
    const ocrJob = {
      id: "ocr-1",
      documentId: "doc-1",
      category: "PaymentReceipt",
      status: "NeedsReview",
      progress: 100,
      result: {
        documentCategory: "PaymentReceipt",
        confidence: 0.82,
        fieldConfidence: { receiptNumber: 0.8 },
        fields: { receiptNumber: "RCPT-1001" },
        rawText: "Receipt RCPT-1001",
        warnings: []
      },
      warnings: [],
      createdAt: "2026-06-08T00:00:00Z"
    };
    const fetchMock = mockFetch(ocrJob);

    expect(await startOcrJob("doc-1")).toEqual(ocrJob);
    expect(await getOcrJob("ocr-1")).toEqual(ocrJob);
    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/documents/doc-1/ocr-jobs", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/ocr-jobs/ocr-1", expect.objectContaining({ credentials: "include" }));
  });

  it("sends staff-reviewed OCR values for server-side accuracy comparison", async () => {
    const fetchMock = mockFetch({ id: "ocr-1", status: "Reviewed", reviewDecision: "Reviewed" });

    await reviewOcrJob("ocr-1", {
      fields: { receiptNumber: "RCPT-1002", amount: "320.00" },
      lineItems: [{ description: "Repair", quantity: "1", amount: "320.00" }]
    });

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/ocr-jobs/ocr-1/review",
      expect.objectContaining({
        method: "PUT",
        credentials: "include",
        body: JSON.stringify({
          result: {
            fields: { receiptNumber: "RCPT-1002", amount: "320.00" },
            lineItems: [{ description: "Repair", quantity: "1", amount: "320.00" }]
          }
        })
      })
    );
  });

  it("loads public website enquiries for the back office leads module", async () => {
    const leads: Lead[] = [
      {
        id: "00000000-0000-0000-0000-000000000008",
        vehicleId: "00000000-0000-0000-0000-000000000001",
        customerName: "Ali Tan",
        phone: "0123456789",
        message: "Interested in test drive",
        status: "New",
        createdAt: "2026-05-30T00:00:00Z"
      }
    ];
    const fetchMock = mockFetch(leads);

    const result = await getLeads();

    expect(result).toEqual(leads);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/leads", { credentials: "include" });
  });

  it("uses Malaysia-market demo leads when the leads API is unavailable", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new Error("offline")));

    const result = await getLeads();

    expect(result.map((lead) => lead.customerName)).toEqual([
      "Tan Wei Sheng",
      "Nur Aisyah",
      "Raj Kumar",
      "Lim Mei Ling",
      "Ahmad Faiz"
    ]);
    expect(result.map((lead) => lead.phone)).toEqual([
      "012-345 6789",
      "011-2088 7721",
      "016-771 9032",
      "017-662 1180",
      "013-904 5527"
    ]);
    expect(result.every((lead) => lead.vehicleId === "9f5d6f16-9bb5-46b9-bb13-e8a8b3534737")).toBe(true);
  });

  it("loads dashboard reminder inbox items", async () => {
    const reminders: DashboardReminder[] = [
      {
        type: "SettlementDue",
        title: "Settlement deadline due",
        vehiclePlate: "VPK1234",
        vehicleId: "00000000-0000-0000-0000-000000000001",
        dueDate: "2026-06-01",
        amount: 25000
      },
      {
        type: "PaymentBankFollowUp",
        title: "Bank payment follow-up",
        vehiclePlate: "VPK1234",
        vehicleId: "00000000-0000-0000-0000-000000000001",
        dueDate: "2026-06-01",
        amount: 58000
      },
      {
        type: "PaymentStatusFollowUp",
        title: "Payment status follow-up: Approved",
        vehiclePlate: "VPK1234",
        vehicleId: "00000000-0000-0000-0000-000000000001",
        dueDate: "2026-06-01",
        amount: 58000
      },
      {
        type: "DailySpendDue",
        title: "Daily spend due: Electric Bill",
        vehiclePlate: "General",
        vehicleId: "00000000-0000-0000-0000-000000000000",
        dueDate: "2026-06-15",
        amount: 480
      },
      {
        type: "DebtRecoveryFollowUp",
        title: "Customer balance follow-up",
        vehiclePlate: "VPK1234",
        vehicleId: "00000000-0000-0000-0000-000000000001",
        dueDate: "2026-06-01",
        amount: 3200
      },
      {
        type: "PaymentVoucherFollowUp",
        title: "Payment voucher follow-up: Approved",
        vehiclePlate: "VPK1234",
        vehicleId: "00000000-0000-0000-0000-000000000001",
        dueDate: "2026-06-03",
        amount: 180
      }
    ];
    const fetchMock = mockFetch(reminders);

    expect(await getDashboardReminders()).toEqual({ reminders });
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/dashboard/reminders", { credentials: "include" });
  });

  it("loads filtered dashboard reminders with encoded query params", async () => {
    const reminders: DashboardReminder[] = [
      {
        type: "PaymentBankFollowUp",
        title: "Bank payment follow-up",
        vehiclePlate: "VPK1234",
        vehicleId: "00000000-0000-0000-0000-000000000001",
        dueDate: "2026-05-30",
        amount: 52000
      }
    ];
    const fetchMock = mockFetch(reminders);

    expect(await getDashboardReminders({ type: "PaymentBankFollowUp", due: "Overdue" })).toEqual({ reminders });
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/dashboard/reminders?type=PaymentBankFollowUp&due=Overdue", { credentials: "include" });
  });

  it("omits all-reminder filters from dashboard reminder queries", async () => {
    const fetchMock = mockFetch([]);

    await getDashboardReminders({ type: "All", due: "All" });

    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/dashboard/reminders", { credentials: "include" });
  });

  it("loads the signed-in staff member's priority actions", async () => {
    const fetchMock = mockFetch([{ type: "LeaveApproval", title: "Leave request awaiting decision", target: "HrSalary", dueDate: "2026-06-01", subject: "AnnualLeave" }]);

    await expect(getPriorityActions()).resolves.toMatchObject({ actions: [{ type: "LeaveApproval" }] });
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/priority-actions", { credentials: "include" });
  });

  it("reports a dashboard reminder failure instead of presenting an empty inbox as success", async () => {
    mockFetch({ message: "Reminder service unavailable" }, false, 503);

    await expect(getDashboardReminders()).resolves.toEqual({
      reminders: [],
      error: "Reminder service unavailable"
    });
  });

  it("reports a priority-action failure instead of presenting an empty queue as success", async () => {
    mockFetch({ message: "Priority action service unavailable" }, false, 503);

    await expect(getPriorityActions()).resolves.toEqual({
      actions: [],
      error: "Priority action service unavailable"
    });
  });

  it("loads dashboard summary with vehicle aging buckets", async () => {
    const summary = {
      totalStock: 3,
      pendingLoan: 1,
      outstandingPayment: 58000,
      settlementDue: 1,
      repairCost: 3500,
      estimatedProfit: 11900,
      totalProfit: 11900,
      vehicleAging: 1,
      agingBuckets: [
        { label: "0-30", count: 1 },
        { label: "31-60", count: 1 },
        { label: "61+", count: 1 }
      ],
      topSupplier: "ABC Spray",
      salesPerformance: 2,
      stockStatusMix: [
        { label: "Available", count: 2 },
        { label: "LoanProcessing", count: 1 },
        { label: "Sold", count: 0 }
      ],
      stockOwnerMix: [
        { label: "YSHeng", count: 2 },
        { label: "KS", count: 1 }
      ],
      moneyRiskBreakdown: [
        { label: "Outstanding Payment", amount: 58000 },
        { label: "Unpaid Settlement", amount: 25000 },
        { label: "Open Debt Recovery", amount: 3200 },
        { label: "Unpaid Daily Spend", amount: 480 },
        { label: "Open Payment Voucher", amount: 180 }
      ],
      workflowBlockers: {
        byType: [
          { label: "LoanFollowUp", count: 1 },
          { label: "SettlementDue", count: 1 }
        ],
        dueBuckets: [
          { label: "Overdue", count: 1 },
          { label: "DueToday", count: 1 },
          { label: "Upcoming", count: 0 }
        ]
      },
      salesFunnel: {
        stages: [
          { label: "New", count: 2 },
          { label: "Contacted", count: 1 },
          { label: "Closed", count: 2 }
        ],
        conversionRate: 40
      },
      topEnquiredVehicles: [
        { label: "JQK 8821 · Toyota Vios", count: 4 },
        { label: "VCD 3188 · Honda City", count: 2 }
      ],
      repairCostByVehicle: [
        { label: "JQK 8821 · Toyota Vios", amount: 3500 },
        { label: "VCD 3188 · Honda City", amount: 1200 }
      ],
      topSellingModels: [
        { label: "Toyota Vios", count: 3 },
        { label: "Honda City", count: 2 }
      ],
      leadTrend: [
        { label: "Jan 26", count: 1 },
        { label: "Feb 26", count: 2 },
        { label: "Mar 26", count: 1 },
        { label: "Apr 26", count: 3 },
        { label: "May 26", count: 4 },
        { label: "Jun 26", count: 5 }
      ],
      profitBreakdown: [
        { label: "Selling + Charges", amount: 120000 },
        { label: "Purchase Cost", amount: 84000 },
        { label: "Repair Cost", amount: 3500 },
        { label: "Commission", amount: 2400 },
        { label: "Pickup Allowance", amount: 180 },
        { label: "Estimated Profit", amount: 11900 }
      ],
      supplierSpendTop: [
        { label: "ABC Spray", amount: 1500 },
        { label: "Tint Shop", amount: 1200 }
      ],
      totalSales: 5,
      actualProfit: 9200,
      outstandingCollection: 61200,
      settlementDueAmount: 25000,
      refurbishment: {
        finalRepairSpend: 4700,
        vehicleCount: 2,
        averageSpendPerVehicle: 2350,
        workInProgressCount: 1,
        overdueWorkCount: 1,
        highestCostVehicles: [{ label: "JQK 8821 · Toyota Vios", amount: 3500 }]
      }
    };
    const fetchMock = mockFetch(summary);

    expect(await getDashboard()).toEqual({ dashboard: summary });
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/dashboard/summary", { credentials: "include" });
  });

  it("adds inclusive analytics dates to dashboard summary requests", async () => {
    const fetchMock = mockFetch({});

    await getDashboard({ from: "2026-06-01", to: "2026-06-30" });

    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/dashboard/summary?from=2026-06-01&to=2026-06-30", { credentials: "include" });
  });

  it("keeps collection ageing reads authenticated and binds the selected bucket", async () => {
    const summary = { asOfDate: "2026-10-25", totalAmount: 50, totalCount: 1, buckets: [{ key: "UnknownDueDate", amount: 50, count: 1 }] };
    let fetchMock = mockFetch(summary);
    expect(await getCollectionAgeing()).toEqual(summary);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/dashboard/collection-ageing", { credentials: "include" });
    const records = { asOfDate: "2026-10-25", bucket: "UnknownDueDate", totalAmount: 50, records: [{ sourceType: "PaymentRecord", sourceId: "synthetic", vehicleId: "vehicle", amount: 50, dueDate: null }] };
    fetchMock = mockFetch(records);
    expect(await getCollectionAgeingRecords("UnknownDueDate")).toEqual(records);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/finance/collection-ageing?bucket=UnknownDueDate", { credentials: "include" });
    mockFetch({ message: "Access denied" }, false, 403);
    await expect(getCollectionAgeingRecords("UnknownDueDate")).rejects.toThrow("Access denied");
    mockFetch({ message: "Balance read unavailable" }, false, 503);
    await expect(getCollectionAgeing()).rejects.toThrow("Balance read unavailable");
  });

  it("reports a dashboard summary failure instead of leaving the dashboard in an indefinite loading state", async () => {
    mockFetch({ message: "Dashboard service unavailable" }, false, 503);

    await expect(getDashboard()).resolves.toEqual({
      dashboard: null,
      error: "Dashboard service unavailable"
    });
  });

  it("loads loan document checklist status for loan follow-up", async () => {
    const check: LoanDocumentCheck = {
      isComplete: false,
      missingCategories: ["StatusReceipt", "LoanDocument"]
    };
    const fetchMock = mockFetch(check);

    expect(await getLoanDocumentCheck("loan-1")).toEqual(check);

    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/loans/loan-1/document-check", { credentials: "include" });
  });

  it("surfaces a failed loan document checklist request instead of treating it as incomplete", async () => {
    mockFetch({ message: "Loan document check unavailable" }, false, 503);

    await expect(getLoanDocumentCheckStrict("loan-1")).rejects.toThrow("Loan document check unavailable");
  });

  it("loads delivery release readiness with missing handover document categories", async () => {
    const readiness: DeliveryReleaseReadiness = {
      isReady: false,
      financeCleared: false,
      missingCategories: ["RoadTaxReceipt"],
      missingEvidence: ["Signed handover document"],
      expiredDocuments: ["Road tax expired before scheduled delivery"],
      evidence: [
        {
          category: "Policy",
          isPresent: true,
          documentId: "document-1",
          fileName: "policy.pdf",
          mimeType: "application/pdf",
          checksum: "policy-checksum",
          uploadedBy: "delivery@ysheng.local",
          uploadedAt: "2026-06-02T08:00:00Z"
        },
        {
          category: "RoadTaxReceipt",
          isPresent: false
        }
      ]
    };
    const fetchMock = mockFetch(readiness);

    expect(await getDeliveryReleaseReadiness("delivery-1")).toEqual(readiness);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/deliveries/delivery-1/release-readiness", { credentials: "include" });
  });

  it("maps a public enquiry into a customer intake record", () => {
    const lead: Lead = {
      id: "00000000-0000-0000-0000-000000000008",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      customerId: "00000000-0000-0000-0000-000000000099",
      customerName: "Ali Tan",
      phone: "0123456789",
      message: "Interested in test drive",
      status: "New",
      createdAt: "2026-05-30T00:00:00Z"
    };

    expect(customerFromLead(lead, "00000000-0000-0000-0000-000000000099")).toEqual({
      id: "00000000-0000-0000-0000-000000000099",
      name: "Ali Tan",
      phone: "0123456789",
      notes: "Lead enquiry: Interested in test drive"
    });
  });

  it("formats customer labels for loan selection", () => {
    const customer: Customer = {
      id: "customer-1",
      name: "Ali Tan",
      phone: "0123456789",
      icNumber: "900101-01-1234",
      address: "123 Jalan Demo"
    };

    expect(customerSelectLabel(customer)).toBe("Ali Tan / 0123456789 / 900101-01-1234 / 123 Jalan Demo");
  });

  it("does not return demo fallback records for forbidden department endpoints", async () => {
    mockFetch({ message: "Forbidden" }, false, 403);

    await expect(getSupplierInvoices()).resolves.toEqual([]);
    await expect(getLoans()).resolves.toEqual([]);
    await expect(getDeliveries()).resolves.toEqual([]);
    await expect(getPayments()).rejects.toThrow("Forbidden");
    await expect(getBrokerCommissions()).rejects.toThrow("Forbidden");
    await expect(getDebtRecoveries()).rejects.toThrow("Forbidden");
    await expect(getPaymentVouchers()).rejects.toThrow("Forbidden");
    await expect(getLeads()).resolves.toEqual([]);
    await expect(getAuditLog()).resolves.toEqual([]);
  });

  it("updates sales lead follow-up status with an authenticated PUT request", async () => {
    const lead: Lead = {
      id: "00000000-0000-0000-0000-000000000008",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      customerId: "00000000-0000-0000-0000-000000000099",
      customerName: "Ali Tan",
      phone: "0123456789",
      message: "Interested in test drive",
      status: "Contacted",
      createdAt: "2026-05-30T00:00:00Z"
    };
    const fetchMock = mockFetch(lead);

    const result = await updateLead(lead);

    expect(result).toEqual(lead);
    expect(fetchMock).toHaveBeenCalledWith(
      `http://localhost:5000/api/leads/${lead.id}`,
      expect.objectContaining({
        method: "PUT",
        credentials: "include",
        body: JSON.stringify(lead)
      })
    );
  });

  it("loads audit history for the admin module", async () => {
    const auditLog: AuditLog[] = [
      {
        id: "00000000-0000-0000-0000-000000000009",
        actor: "admin@ysheng.local",
        action: "vehicle.created",
        entityName: "Vehicle",
        entityId: "00000000-0000-0000-0000-000000000001",
        createdAt: "2026-05-30T00:00:00Z"
      }
    ];
    const fetchMock = mockFetch(auditLog);

    const result = await getAuditLog();

    expect(result).toEqual(auditLog);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/audit-log", { credentials: "include" });
  });

  it("loads filtered audit history with encoded query params", async () => {
    const fetchMock = mockFetch([]);

    await getAuditLog({ keyword: "  vehicle  ", actor: " admin@ysheng.local ", action: "vehicle.updated", entityName: "Vehicle" });

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/audit-log?q=vehicle&actor=admin%40ysheng.local&action=vehicle.updated&entityName=Vehicle",
      { credentials: "include" }
    );
  });

  it("does not replace failed filtered audit searches with demo records", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new Error("Failed to fetch")));

    await expect(getAuditLog({ keyword: "definitely-no-match" })).rejects.toThrow("Failed to fetch");
  });

  it("rejects a failed unfiltered audit reset when strict loading is requested", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new Error("Failed to fetch")));

    await expect(getAuditLog({}, { strict: true })).rejects.toThrow("Failed to fetch");
  });

  it("preserves the empty fallback for ordinary unfiltered audit loading", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new Error("Failed to fetch")));

    await expect(getAuditLog()).resolves.toEqual([]);
  });

  it("loads and creates staff users for role management", async () => {
    const staffUsers: StaffUser[] = [
      {
        id: "admin-user",
        email: "admin@ysheng.local",
        displayName: "Boss Admin",
        roles: ["BossAdmin"],
        isActive: true
      }
    ];
    const fetchMock = mockFetch(staffUsers);

    const result = await getStaffUsers();
    await createStaffUser({
      email: "sales@ysheng.local",
      displayName: "Sales Team",
      password: "ChangeMe123!",
      role: "Sales"
    });

    expect(result).toEqual(staffUsers);
    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/admin/users", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      "http://localhost:5000/api/admin/users",
      expect.objectContaining({
        method: "POST",
        credentials: "include",
        body: JSON.stringify({
          email: "sales@ysheng.local",
          displayName: "Sales Team",
          password: "ChangeMe123!",
          role: "Sales"
        })
      })
    );
  });

  it("updates staff user roles for department access control", async () => {
    const user: StaffUser = {
      id: "admin-user",
      email: "admin@ysheng.local",
      displayName: "Boss Admin",
      roles: ["BossAdmin", "Finance"],
      isActive: true
    };
    const fetchMock = mockFetch(user);

    const result = await updateStaffUserRoles("admin-user", ["BossAdmin", "Finance"]);

    expect(result).toEqual(user);
    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/admin/users/admin-user/roles",
      expect.objectContaining({
        method: "PUT",
        credentials: "include",
        body: JSON.stringify({ roles: ["BossAdmin", "Finance"] })
      })
    );
  });

  it("updates staff user active status for account control", async () => {
    const user: StaffUser = {
      id: "sales-user",
      email: "sales@ysheng.local",
      displayName: "Sales Team",
      roles: ["Sales"],
      isActive: false
    };
    const fetchMock = mockFetch(user);

    const result = await updateStaffUserStatus("sales-user", { isActive: false });

    expect(result).toEqual(user);
    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/admin/users/sales-user/status",
      expect.objectContaining({
        method: "PUT",
        credentials: "include",
        body: JSON.stringify({ isActive: false })
      })
    );
  });

  it("updates the optional Sales broker grade through its dedicated route", async () => {
    const user: StaffUser = {
      id: "sales-user",
      email: "sales@ysheng.local",
      displayName: "Sales Team",
      roles: ["Sales"],
      isActive: true,
      brokerGrade: "Senior"
    };
    const fetchMock = mockFetch(user);

    expect(await updateStaffBrokerGrade("sales-user", "Senior")).toEqual(user);
    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/admin/users/sales-user/broker-grade",
      expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ brokerGrade: "Senior" }) })
    );
  });

  it("loads and mutates HR self-service and management records", async () => {
    const attendance: HrAttendanceRecord = {
      id: "attendance-1",
      staffUserId: "staff-1",
      attendanceDate: "2026-06-06",
      checkInAt: "2026-06-06T01:00:00Z",
      status: "Present",
      verificationMethod: "OfficeIp",
      officeNetworkLabel: "Showroom"
    };
    const leave: HrLeaveRequest = {
      id: "leave-1",
      staffUserId: "staff-1",
      type: "UnpaidLeave",
      status: "Pending",
      startDate: "2026-06-06",
      endDate: "2026-06-06",
      days: 1,
      createdAt: "2026-06-06T00:00:00Z"
    };
    const period: HrPayPeriod = {
      id: "period-1",
      name: "June 2026",
      startDate: "2026-06-01",
      endDate: "2026-06-30",
      workingDays: 22,
      createdAt: "2026-06-06T00:00:00Z"
    };
    const policy: HrLeavePolicy = {
      id: "policy-1",
      role: "Sales",
      annualLeaveDays: 12,
      medicalLeaveDays: 14
    };
    const fetchMock = mockFetch([attendance]);

    await getHrStaffUsers();
    await getHrAttendance();
    await checkInHrAttendance();
    await checkOutHrAttendance();
    await getHrLeaveRequests();
    await createHrLeaveRequest(leave);
    await decideHrLeaveRequest("leave-1", "Approved", "ok");
    await cancelHrLeaveRequest("leave-1");
    await getHrLeaveBalances();
    await updateHrLeaveBalance({ id: "balance-1", staffUserId: "staff-1", annualLeaveDays: 8, medicalLeaveDays: 12 });
    await getHrLeavePolicies();
    await updateHrLeavePolicy(policy);
    await getHrLeaveAdjustments();
    await createHrLeaveAdjustment({ staffUserId: "staff-1", type: "AnnualLeave", direction: "Increase", days: 1, reason: "Carry forward" });
    await getHrPayrollProfiles();
    await updateHrPayrollProfile({ id: "profile-1", staffUserId: "staff-1", employmentType: "Monthly", hourlyRate: 0, monthlyBaseSalary: 2200, overtimeHours: 2, overtimeRate: 15, allowances: 100, manualDeductions: 20 });
    await getHrPayPeriods();
    await createHrPayPeriod(period);
    await getHrPayslips();
    await generateHrPayslips("period-1", [{ staffUserId: "staff-1", action: "Prepare", previewToken: "preview-token" }]);

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/hr/staff", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/hr/attendance", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(3, "http://localhost:5000/api/hr/attendance/check-in", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(4, "http://localhost:5000/api/hr/attendance/check-out", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(6, "http://localhost:5000/api/hr/leave-requests", expect.objectContaining({ method: "POST", body: JSON.stringify(leave) }));
    expect(fetchMock).toHaveBeenNthCalledWith(7, "http://localhost:5000/api/hr/leave-requests/leave-1/decision", expect.objectContaining({ method: "PUT", body: JSON.stringify({ status: "Approved", decisionNotes: "ok" }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(8, "http://localhost:5000/api/hr/leave-requests/leave-1/cancel", expect.objectContaining({ method: "PUT" }));
    expect(fetchMock).toHaveBeenNthCalledWith(10, "http://localhost:5000/api/hr/leave-balances/staff-1", expect.objectContaining({ method: "PUT" }));
    expect(fetchMock).toHaveBeenNthCalledWith(12, "http://localhost:5000/api/hr/leave-policies/Sales", expect.objectContaining({ method: "PUT", body: JSON.stringify(policy) }));
    expect(fetchMock).toHaveBeenNthCalledWith(14, "http://localhost:5000/api/hr/leave-adjustments", expect.objectContaining({ method: "POST", body: JSON.stringify({ staffUserId: "staff-1", type: "AnnualLeave", direction: "Increase", days: 1, reason: "Carry forward" }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(16, "http://localhost:5000/api/hr/payroll-profiles/staff-1", expect.objectContaining({ method: "PUT" }));
    expect(fetchMock).toHaveBeenNthCalledWith(18, "http://localhost:5000/api/hr/pay-periods", expect.objectContaining({ method: "POST", body: JSON.stringify(period) }));
    expect(fetchMock).toHaveBeenNthCalledWith(20, "http://localhost:5000/api/hr/pay-periods/period-1/generate-payslips", expect.objectContaining({ method: "POST", body: JSON.stringify({ selections: [{ staffUserId: "staff-1", action: "Prepare", previewToken: "preview-token" }] }) }));
    expect(hrMedicalCertificateContentUrl("leave-1")).toBe("http://localhost:5000/api/hr/leave-requests/leave-1/mc/content");
  });

  it("loads protected medical certificate content for preview", async () => {
    const content = new Blob(["medical-certificate"], { type: "application/pdf" });
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      blob: vi.fn().mockResolvedValue(content)
    });
    vi.stubGlobal("fetch", fetchMock);

    await expect(getHrMedicalCertificateContent("leave-1")).resolves.toBe(content);
    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/hr/leave-requests/leave-1/mc/content",
      { credentials: "include" }
    );
  });

  it("uses protected Boss calendar and office-network HR endpoints", async () => {
    const network: HrAttendanceNetwork = { id: "network-1", label: "Showroom", cidr: "203.0.113.0/24", isActive: true, createdAt: "2026-06-01T00:00:00Z" };
    const fetchMock = mockFetch(network);

    await getHrBossCalendar("2026-06-01", "2026-06-30");
    await getHrAttendanceNetworks();
    await createHrAttendanceNetwork(network);
    await updateHrAttendanceNetwork({ ...network, isActive: false });

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/hr/boss-calendar?from=2026-06-01&to=2026-06-30", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/hr/attendance-networks", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(3, "http://localhost:5000/api/hr/attendance-networks", expect.objectContaining({ method: "POST", body: JSON.stringify(network) }));
    expect(fetchMock).toHaveBeenNthCalledWith(4, "http://localhost:5000/api/hr/attendance-networks/network-1", expect.objectContaining({ method: "PUT", body: JSON.stringify({ ...network, isActive: false }) }));
  });

  it("loads the operations calendar event contract with nullable status", async () => {
    const response = [
      { id: "delivery-1", kind: "Delivery", title: "VPK 1234", startDate: "2026-09-06", endDate: "2026-09-06", time: "10:00", status: "Scheduled" },
      { id: "busy-1", kind: "Busy", title: "Staff", startDate: "2026-09-06", endDate: "2026-09-06", time: null, status: null }
    ];
    const fetchMock = mockFetch(response);

    await expect(getOperationsCalendar("2026-09-01", "2026-09-30")).resolves.toEqual(response);

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/operations-calendar?from=2026-09-01&to=2026-09-30",
      { credentials: "include" }
    );
  });

  it("does not report a successful clock action when the attendance API is unavailable", async () => {
    mockFetch({ message: "not found" }, false, 404);
    await expect(checkInHrAttendance()).rejects.toThrow();
    await expect(checkOutHrAttendance()).rejects.toThrow();
  });

  it("shows fictional calendar availability when the local API is unavailable", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));
    vi.stubGlobal("window", { location: { hostname: "localhost" } });

    const availability = await getHrBossCalendar("2026-08-01", "2026-08-31");

    expect(availability).toEqual(expect.arrayContaining([
      expect.objectContaining({ staffName: "Jason Tan", date: "2026-08-04", status: "Unavailable" }),
      expect.objectContaining({ staffName: "Mei Ling", date: "2026-08-05", status: "Unavailable" }),
      expect.objectContaining({ staffName: "Ah Ming", date: "2026-08-05", status: "Unavailable" })
    ]));

    vi.unstubAllGlobals();
  });

  it("does not substitute fictional availability during a strict calendar load", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new TypeError("Failed to fetch")));
    vi.stubGlobal("window", { location: { hostname: "localhost" } });

    await expect(getHrBossCalendar("2026-08-01", "2026-08-31", { allowLocalFallback: false })).rejects.toThrow();

    vi.unstubAllGlobals();
  });

  it("updates workflow records with authenticated PUT requests", async () => {
    const fetchMock = mockFetch({ id: "updated" });
    const loan: LoanApplication = {
      id: "00000000-0000-0000-0000-000000000003",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      customerId: "00000000-0000-0000-0000-000000000004",
      status: "Approved",
      louApproved: true,
      louDone: false,
      submittedAt: "2026-05-30"
    };
    const delivery: DeliverySchedule = {
      id: "00000000-0000-0000-0000-000000000005",
      vehicleId: loan.vehicleId,
      pic: "Ah Ming",
      status: "ReadyForRelease",
      scheduledDate: "2026-06-05",
      polishDone: true,
      tintedDone: true,
      washDone: true,
      documentsPrepared: true,
      inspectionDone: true,
      inspectionBookingReference: "BOOK-1001",
      inspectionReportReference: "INSPECT-1001",
      notificationSent: true,
      twoDayNoticeSent: true,
      insuranceHandled: true,
      roadTaxHandled: true,
      windscreenInsuranceHandled: true
    };
    const payment: PaymentRecord = {
      id: "00000000-0000-0000-0000-000000000006",
      vehicleId: loan.vehicleId,
      nettPrice: 62000,
      status: "Reconciled",
      receiptNumber: "RCPT-1001",
      invoiceNumber: "INV-1001",
      bossChecked: true,
      documentsPrepared: true,
      checklistValidated: true,
      bankName: "Maybank",
      bankFollowUpDate: "2026-06-01",
      createdAt: "2026-05-30T00:00:00Z"
    };

    await updateLoan(loan);
    await updateDelivery(delivery);
    await updatePayment(payment);

    expect(fetchMock).toHaveBeenNthCalledWith(1, `http://localhost:5000/api/loans/${loan.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify(loan) }));
    expect(fetchMock).toHaveBeenNthCalledWith(2, `http://localhost:5000/api/deliveries/${delivery.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify(delivery) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, `http://localhost:5000/api/payments/${payment.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify(payment) }));
  });

  it("loads, creates, and updates settlement reminders for finance tracking", async () => {
    const settlement: SettlementReminder = {
      id: "00000000-0000-0000-0000-000000000013",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      ownerId: "00000000-0000-0000-0000-000000000014",
      amount: 25000,
      deadline: "2026-06-01",
      isPaid: false
    };
    const fetchMock = mockFetch([settlement]);

    expect(await getSettlementReminders()).toEqual([settlement]);
    const input = { vehicleId: settlement.vehicleId, bankDebtAmount: 5000, expectedPurchasePrice: 30000, deadline: settlement.deadline };
    await createSettlementReminder(input);
    const expectedState = { expectedAmount: 25000, expectedDirection: "LegacyPaySeller" as const, expectedBankDebtAmount: null, expectedDeadline: settlement.deadline, expectedIsPaid: false };
    const update = { id: settlement.id, ...expectedState, deadline: "2026-06-02" };
    const status = { id: settlement.id, ...expectedState, isPaid: true };
    await updateSettlementReminder(update);
    await updateSettlementStatus(status);

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/settlement-reminders", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/settlement-reminders", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(input) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, `http://localhost:5000/api/settlement-reminders/${settlement.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify(update) }));
    expect(fetchMock).toHaveBeenNthCalledWith(4, `http://localhost:5000/api/settlement-reminders/${settlement.id}/status`, expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(status) }));
  });

  it("does not turn failed settlement or source-price requests into an empty queue", async () => {
    const fetchMock = vi.spyOn(globalThis, "fetch").mockRejectedValue(new TypeError("Network failed"));
    await expect(getSettlementReminders()).rejects.toThrow();
    await expect(getSettlementDrafts()).rejects.toThrow();
    fetchMock.mockImplementation(async () => new Response(JSON.stringify({ message: "Settlement access denied" }), { status: 403 }));
    await expect(getSettlementReminders()).rejects.toThrow("Settlement access denied");
    await expect(getSettlementDrafts()).rejects.toThrow("Settlement access denied");
  });

  it("loads, creates, and updates daily spends for finance tracking", async () => {
    const dailySpend: DailySpend = {
      id: "00000000-0000-0000-0000-000000000014",
      description: "Electric Bill",
      amount: 480,
      dueDate: "2026-06-15",
      isPaid: false
    };
    const fetchMock = mockFetch([dailySpend]);

    expect(await getDailySpends()).toEqual([dailySpend]);
    await createDailySpend(dailySpend);
    await updateDailySpend({ ...dailySpend, isPaid: true });

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/daily-spends", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/daily-spends", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(dailySpend) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, `http://localhost:5000/api/daily-spends/${dailySpend.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ ...dailySpend, isPaid: true }) }));
  });

  it("loads, creates, and updates broker commissions for profit tracking", async () => {
    const commission: BrokerCommission = {
      id: "00000000-0000-0000-0000-000000000015",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      brokerName: "Ah Chong",
      amount: 1200,
      isPaid: false,
      cp58Required: true,
      cp58Prepared: false
    };
    const fetchMock = mockFetch([commission]);

    expect(await getBrokerCommissions()).toEqual([commission]);
    await createBrokerCommission(commission);
    await updateBrokerCommission({ ...commission, isPaid: true, cp58Prepared: true });

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/broker-commissions", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/broker-commissions", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(commission) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, `http://localhost:5000/api/broker-commissions/${commission.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ ...commission, isPaid: true, cp58Prepared: true }) }));
  });

  it("uses the sales commission claim routes and payload shape", async () => {
    const claim = { id: "claim-1", vehicleId: "vehicle-1", deliveryDate: "2026-11-18", amount: 1200, status: "Submitted" as const };
    const fetchMock = mockFetch([claim]);

    expect(await getSalesCommissionClaims()).toEqual([claim]);
    expect(await getSalesCommissionClaimVehicles()).toEqual([claim]);
    await createSalesCommissionClaim({ vehicleId: "vehicle-1", deliveryDate: "2026-11-18", amount: 1200 });
    await approveBrokerCommission("claim-1");
    await payBrokerCommission("claim-1");
    await updateBrokerCommissionMetadata("claim-1", { dueDate: "2026-12-01", cp58Required: true, cp58Prepared: false });
    expect(await getSalesCommissionMonthly("2026-11")).toEqual([claim]);
    expect(await getBrokerCommissionMonthly("broker-1", "2026-11")).toEqual([claim]);

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/sales/commission-claims", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/sales/commission-claims/vehicles", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(3, "http://localhost:5000/api/sales/commission-claims", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ vehicleId: "vehicle-1", deliveryDate: "2026-11-18", amount: 1200 }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(4, "http://localhost:5000/api/broker-commissions/claim-1/approve", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(5, "http://localhost:5000/api/broker-commissions/claim-1/pay", expect.objectContaining({ method: "POST", credentials: "include" }));
    expect(fetchMock).toHaveBeenNthCalledWith(6, "http://localhost:5000/api/broker-commissions/claim-1/metadata", expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ dueDate: "2026-12-01", cp58Required: true, cp58Prepared: false }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(7, "http://localhost:5000/api/sales/commission-claims/monthly?month=2026-11", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(8, "http://localhost:5000/api/broker-commissions/monthly?brokerUserId=broker-1&month=2026-11", { credentials: "include" });
  });

  it("loads, creates, and updates debt recovery cases for balance follow-up", async () => {
    const debt: DebtRecoveryCase = {
      id: "00000000-0000-0000-0000-000000000016",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      customerId: "00000000-0000-0000-0000-000000000004",
      balanceAmount: 3200,
      status: "Open",
      followUpDate: "2026-06-01",
      notes: "Monthly balance reminder"
    };
    const fetchMock = mockFetch([debt]);

    expect(await getDebtRecoveries()).toEqual([debt]);
    await createDebtRecovery(debt);
    await updateDebtRecovery({ ...debt, status: "Closed" });

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/debt-recoveries", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/debt-recoveries", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(debt) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, `http://localhost:5000/api/debt-recoveries/${debt.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ ...debt, status: "Closed" }) }));
  });

  it("loads, creates, and updates payment vouchers for outstation pickup allowance", async () => {
    const voucher: PaymentVoucher = {
      id: "00000000-0000-0000-0000-000000000017",
      vehicleId: "00000000-0000-0000-0000-000000000001",
      payeeName: "Ah Ming",
      amount: 180,
      purpose: "Outstation Pickup Allowance",
      status: "Pending",
      issuedDate: "2026-06-03",
      notes: "Booking slip BOOK-1001"
    };
    const fetchMock = mockFetch([voucher]);

    expect(await getPaymentVouchers()).toEqual([voucher]);
    await createPaymentVoucher(voucher);
    await updatePaymentVoucher({ ...voucher, status: "Paid" });

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/payment-vouchers", { credentials: "include" });
    expect(fetchMock).toHaveBeenNthCalledWith(2, "http://localhost:5000/api/payment-vouchers", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(voucher) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, `http://localhost:5000/api/payment-vouchers/${voucher.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ ...voucher, status: "Paid" }) }));
  });

  it("builds the protected payment voucher PDF URL", async () => {
    const { paymentVoucherPdfUrl } = await import("./api");

    expect(paymentVoucherPdfUrl("voucher-123")).toBe("http://localhost:5000/api/payment-vouchers/voucher-123/pdf");
  });

  it("creates and updates customer and owner contact records", async () => {
    const customer: Customer = {
      id: "00000000-0000-0000-0000-000000000030",
      name: "Ali Tan",
      phone: "012-3456789",
      icNumber: "900101-10-1234",
      email: "ali@example.com",
      address: "123 Jalan Demo",
      notes: "Invoice contact"
    };
    const owner: Owner = {
      id: "00000000-0000-0000-0000-000000000031",
      name: "Lim Owner",
      phone: "019-8887777"
    };
    const fetchMock = mockFetch(customer);

    await createCustomer(customer);
    await updateCustomer({ ...customer, notes: "Updated invoice contact" });
    await createOwner(owner);
    await updateOwner({ ...owner, phone: "019-0001111" });

    expect(fetchMock).toHaveBeenNthCalledWith(1, "http://localhost:5000/api/customers", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(customer) }));
    expect(fetchMock).toHaveBeenNthCalledWith(2, `http://localhost:5000/api/customers/${customer.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ ...customer, notes: "Updated invoice contact" }) }));
    expect(fetchMock).toHaveBeenNthCalledWith(3, "http://localhost:5000/api/owners", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(owner) }));
    expect(fetchMock).toHaveBeenNthCalledWith(4, `http://localhost:5000/api/owners/${owner.id}`, expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ ...owner, phone: "019-0001111" }) }));
  });

  it("loads vehicle document metadata and builds a download url", async () => {
    const documents = [
      {
        id: "00000000-0000-0000-0000-000000000010",
        fileName: "voc.pdf",
        mimeType: "application/pdf",
        category: "Voc",
        uploadedBy: "admin@ysheng.local",
        checksum: "ABCDEF0123456789",
        uploadedAt: "2026-05-30T00:00:00Z"
      }
    ];
    const fetchMock = mockFetch(documents);

    const result = await getVehicleDocuments("vehicle-1");

    expect(result).toEqual(documents);
    expect(result[0].checksum).toBe("ABCDEF0123456789");
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/vehicles/vehicle-1/documents", { credentials: "include" });
    expect(vehicleDocumentContentUrl("vehicle-1", documents[0].id)).toBe("http://localhost:5000/api/vehicles/vehicle-1/documents/00000000-0000-0000-0000-000000000010/content");
  });

  it("loads protected document content as a blob for preview", async () => {
    const content = new Blob(["preview"], { type: "application/pdf" });
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      blob: vi.fn().mockResolvedValue(content)
    });
    vi.stubGlobal("fetch", fetchMock);

    await expect(getVehicleDocumentContent("vehicle-1", "document-1")).resolves.toBe(content);
    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/vehicles/vehicle-1/documents/document-1/content",
      { credentials: "include" }
    );
  });

  it.each([
    ["attachment; filename=\"fallback.pdf\"; filename*=UTF-8''PV%20%2F001%5C%00.pdf", "PV 001.pdf"],
    ["attachment; filename=\"PV-002.pdf\"; filename*=UTF-8''%E0%A4%A", "PV-002.pdf"],
    ["attachment; filename=\"PV-003.pdf\"", "PV-003.pdf"],
    ["attachment", undefined]
  ])("downloads authenticated file bytes and safely reads filename metadata: %s", async (disposition, fileName) => {
    const content = new Blob(["official finance document"], { type: "application/pdf" });
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      headers: new Headers({ "Content-Disposition": disposition }),
      blob: vi.fn().mockResolvedValue(content)
    });
    vi.stubGlobal("fetch", fetchMock);

    await expect(getProtectedFileDownload("http://localhost:5000/api/payment-vouchers/voucher-1/pdf")).resolves.toEqual({ blob: content, fileName });
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/payment-vouchers/voucher-1/pdf", { credentials: "include" });
  });

  it("rejects protected file download denials and expires only unauthenticated sessions", async () => {
    const browserWindow = new EventTarget();
    let expiryEvents = 0;
    browserWindow.addEventListener(sessionExpiredEventName, () => expiryEvents++);
    vi.stubGlobal("window", browserWindow);
    try {
      mockFetch({ message: "Sign in again to download" }, false, 401);
      await expect(getProtectedFileDownload("http://localhost:5000/api/payment-vouchers/voucher-1/pdf")).rejects.toThrow("Sign in again to download");
      expect(expiryEvents).toBe(1);

      mockFetch({ message: "Finance access required" }, false, 403);
      await expect(getProtectedFileDownload("http://localhost:5000/api/payment-vouchers/voucher-1/pdf")).rejects.toThrow("Finance access required");
      expect(expiryEvents).toBe(1);
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it("surfaces protected document preview errors without returning a fallback blob", async () => {
    const fetchMock = vi.fn().mockResolvedValue({
      ok: false,
      status: 403,
      text: vi.fn().mockResolvedValue(JSON.stringify({ message: "Payment evidence is not available to this role." }))
    });
    vi.stubGlobal("fetch", fetchMock);

    await expect(getVehicleDocumentContent("vehicle-1", "document-1")).rejects.toThrow("Payment evidence is not available to this role.");
    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/vehicles/vehicle-1/documents/document-1/content",
      { credentials: "include" }
    );
  });

  it("loads captured OCR data for a vehicle", async () => {
    const jobs = [
      {
        id: "ocr-1",
        documentId: "doc-1",
        category: "PurchaseInvoice",
        status: "NeedsReview",
        progress: 100,
        result: {
          documentCategory: "PurchaseInvoice",
          confidence: 0.82,
          fieldConfidence: { invoiceNumber: 0.8, amount: 0.8 },
          fields: { invoiceNumber: "PI-1001", amount: "25000.00", plateNumber: "VPK1234" },
          rawText: "Purchase Invoice PI-1001 Amount RM 25000",
          warnings: []
        },
        warnings: [],
        createdAt: "2026-06-08T00:00:00Z",
        document: {
          id: "doc-1",
          fileName: "purchase-invoice.pdf",
          mimeType: "application/pdf",
          category: "PurchaseInvoice",
          uploadedBy: "sales@ysheng.local",
          checksum: "ABCDEF0123456789",
          uploadedAt: "2026-06-08T00:00:00Z"
        }
      }
    ];
    const fetchMock = mockFetch(jobs);

    const result = await getVehicleOcrJobs("vehicle-1");

    expect(result).toEqual(jobs);
    expect(result[0].result?.fields.invoiceNumber).toBe("PI-1001");
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/vehicles/vehicle-1/ocr-jobs", { credentials: "include" });
  });

  it("loads vehicle photo metadata and builds a photo content url", async () => {
    const photos = [
      {
        id: "00000000-0000-0000-0000-000000000020",
        fileName: "front.jpg",
        mimeType: "image/jpeg",
        uploadedBy: "admin@ysheng.local",
        checksum: "FFEEDDCCBBAA0099",
        uploadedAt: "2026-05-30T00:00:00Z"
      }
    ];
    const fetchMock = mockFetch(photos);

    const result = await getVehiclePhotos("vehicle-1");

    expect(result).toEqual(photos);
    expect(result[0].checksum).toBe("FFEEDDCCBBAA0099");
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/vehicles/vehicle-1/photos", { credentials: "include" });
    expect(vehiclePhotoContentUrl("vehicle-1", photos[0].id)).toBe("http://localhost:5000/api/vehicles/vehicle-1/photos/00000000-0000-0000-0000-000000000020/content");
  });

  it("deletes a saved vehicle photo with authenticated DELETE credentials", async () => {
    const fetchMock = mockEmptyFetch(true, 204);

    await deleteVehiclePhoto("vehicle-1", "photo-1");

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/vehicles/vehicle-1/photos/photo-1",
      expect.objectContaining({ method: "DELETE", credentials: "include" })
    );
  });

  it("links a checklist upload to the selected loan", async () => {
    const fetchMock = mockFetch({ id: "uploaded" });
    const document = new File(["document-bytes"], "status.pdf", { type: "application/pdf" });

    await uploadVehicleDocument("vehicle-1", document, "StatusReceipt", { loanApplicationId: "loan-1" });

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/vehicles/vehicle-1/documents?category=StatusReceipt&loanApplicationId=loan-1",
      expect.objectContaining({ method: "POST", credentials: "include", body: expect.any(FormData) })
    );
  });

  it("saves the complete vehicle photo order", async () => {
    const fetchMock = mockEmptyFetch(true, 204);
    await reorderVehiclePhotos("vehicle-1", ["photo-2", "photo-1"]);
    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/vehicles/vehicle-1/photos/order",
      expect.objectContaining({ method: "PUT", credentials: "include", body: JSON.stringify({ photoIds: ["photo-2", "photo-1"] }) })
    );
  });

  it("deletes a Loan document through the selected vehicle route", async () => {
    const fetchMock = mockEmptyFetch(true, 204);

    await deleteLoanDocument("vehicle-1", "document-1");

    expect(fetchMock).toHaveBeenCalledWith(
      "http://localhost:5000/api/vehicles/vehicle-1/loan-documents/document-1",
      expect.objectContaining({ method: "DELETE", credentials: "include" })
    );
  });

  it("propagates the structured vehicle photo not-found error", async () => {
    mockFetch({ errors: [{ code: "vehicle_photo_not_found", message: "Vehicle photo was not found for this vehicle." }] }, false, 404);

    await expect(deleteVehiclePhoto("vehicle-1", "photo-1")).rejects.toThrow("Vehicle photo was not found for this vehicle.");
  });

  it("throws when strict vehicle photo verification cannot load", async () => {
    mockFetch({ message: "Photo list unavailable" }, false, 503);

    await expect(getVehiclePhotosStrict("vehicle-1")).rejects.toThrow("Photo list unavailable");
  });
});


describe("standalone insurance receipt boundary", () => {
  it("keeps receipt preview separate from explicit actual-funds confirmation", async () => {
    const { previewInsuranceReceipt, confirmInsuranceReceipt } = await import("./api");
    const input = { idempotencyKey: "test-idempotency", amount: 25.50, paymentType: "TNG" as const, receivedDate: "2026-11-21", depositAccount: "PBB" as const, invoiceNumber: "SYNTHETIC-IV", evidenceAttachmentId: "evidence-1" };
    const fetchMock = mockFetch({ id: "receipt-1", status: "Pending" });
    await previewInsuranceReceipt("case-1", input);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/insurance/case-1/receipts/preview", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(input) }));
    mockFetch({ id: "receipt-1", status: "Confirmed" });
    await confirmInsuranceReceipt("case-1", "receipt-1");
    expect(fetch).toHaveBeenCalledWith("http://localhost:5000/api/insurance/case-1/receipts/receipt-1/confirm", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ confirmed: true }) }));
  });
  it("surfaces insurance payment validation errors without mutation fallbacks", async () => {
    const { confirmInsuranceReceipt } = await import("./api");
    mockFetch({ message: "Receipt exceeds remaining outstanding." }, false, 409);
    await expect(confirmInsuranceReceipt("case-1", "receipt-1")).rejects.toThrow("Receipt exceeds remaining outstanding.");
  });
});


describe("insurance customer document send snapshot", () => {
  it("sends the reviewed case version, recipient and exact document IDs for server revalidation", async () => {
    const { sendInsuranceDocuments } = await import("./api");
    const snapshot = { caseVersion: 3, customerPhone: "0000000000", attachmentIds: ["policy-2", "jpj-2"] };
    const fetchMock = mockFetch({ items: [], message: "Queued" });
    await sendInsuranceDocuments("case-1", snapshot);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/insurance/case-1/send-documents", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify(snapshot) }));
  });
});


describe("insurance renewal ledger boundary", () => {
  it("creates the next cover case only with explicit confirmation and the reviewed version", async () => {
    const { renewInsuranceCase } = await import("./api");
    const fetchMock = mockFetch({ record: { id: "next-renewal" } });
    await renewInsuranceCase("previous-case", 4);
    expect(fetchMock).toHaveBeenCalledWith("http://localhost:5000/api/insurance/previous-case/renew", expect.objectContaining({ method: "POST", credentials: "include", body: JSON.stringify({ version: 4, confirmed: true }) }));
  });
});


describe("insurance monthly workbook boundary", () => {
  it("downloads the selected month only with its reviewed server fingerprint and staff credentials", async () => {
    const { exportInsuranceMonthlyAutoCountWorkbook } = await import("./api");
    const fingerprint = "A".repeat(64);
    const fetchMock = vi.fn().mockResolvedValue(new Response(new Uint8Array([80, 75]), { status: 200, headers: { "Content-Type": "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" } }));
    vi.stubGlobal("fetch", fetchMock);
    const blob = await exportInsuranceMonthlyAutoCountWorkbook("2026-11", fingerprint);
    expect(fetchMock).toHaveBeenCalledWith(`http://localhost:5000/api/insurance/autocount-monthly.xlsx?month=2026-11&expectedFingerprint=${fingerprint}`, { credentials: "include" });
    expect(blob.type).toBe("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    expect(Array.from(new Uint8Array(await blob.arrayBuffer()))).toEqual([80, 75]);
  });
  it("surfaces changed-row export guards instead of returning a fake workbook", async () => {
    const { exportInsuranceMonthlyAutoCountWorkbook } = await import("./api");
    mockFetch({ message: "Monthly sales changed since the preview." }, false, 409);
    await expect(exportInsuranceMonthlyAutoCountWorkbook("2026-11", "B".repeat(64))).rejects.toThrow("Monthly sales changed since the preview.");
  });
});
