import { describe, expect, it } from "vitest";
import { backOfficeDataKeysForRoles, canAccessRoute, canApproveVehicles, canAssignStaffRoles, firstAccessiblePath, isRouteVisibleInNavigation } from "./access";

describe("backoffice role access", () => {
  it("restricts standalone insurance financial and identity records to Boss/Admin", () => {
    expect(canAccessRoute(["BossAdmin"], "/insurance")).toBe(true);
    for (const role of ["Sales", "Loan", "Delivery", "Finance", "Repair", "HrSalary"]) expect(canAccessRoute([role], "/insurance")).toBe(false);
    expect(canAccessRoute([], "/insurance")).toBe(false);
  });
  it("opens operational Dashboard without loading management finance data", () => {
    for (const role of ["Sales", "Loan", "Delivery", "Finance", "Repair", "HrSalary"]) {
      expect(canAccessRoute([role], "/dashboard")).toBe(true);
      expect(backOfficeDataKeysForRoles([role])).not.toContain("dashboard");
      expect(backOfficeDataKeysForRoles([role])).not.toContain("reminders");
    }
    expect(canAccessRoute([], "/dashboard")).toBe(false);
  });

  it("shows Customer 360 in module navigation for authorized roles", () => {
    expect(isRouteVisibleInNavigation("/customer-360")).toBe(true);
    expect(isRouteVisibleInNavigation("/vehicles")).toBe(true);
    expect(canAccessRoute(["BossAdmin"], "/customer-360")).toBe(true);
    for (const role of ["Sales", "Loan", "Delivery", "Finance"]) {
      expect(canAccessRoute([role], "/customer-360")).toBe(true);
    }
    expect(canAccessRoute(["Repair"], "/customer-360")).toBe(false);
    expect(canAccessRoute(["HrSalary"], "/customer-360")).toBe(false);
  });

  it("allows Boss/Admin to access every implemented module", () => {
    for (const path of ["/dashboard", "/vehicles", "/repairs", "/loans", "/delivery", "/finance", "/customer-360", "/leads", "/audit-log", "/hr-salary", "/admin"]) {
      expect(canAccessRoute(["BossAdmin"], path)).toBe(true);
    }
  });

  it("limits department users to their operational modules", () => {
    expect(canAccessRoute(["Sales"], "/vehicles")).toBe(true);
    expect(canAccessRoute(["Sales"], "/leads")).toBe(true);
    expect(canAccessRoute(["Sales"], "/audit-log")).toBe(false);
    expect(canAccessRoute(["Sales"], "/finance")).toBe(true);
    expect(canAccessRoute(["Sales"], "/loans")).toBe(true);
    expect(canAccessRoute(["Sales"], "/cash-custody")).toBe(false);
    expect(canAccessRoute(["Sales"], "/customer-360")).toBe(true);
    expect(canAccessRoute(["Finance"], "/finance")).toBe(true);
    expect(canAccessRoute(["Finance"], "/loans")).toBe(false);
    expect(canAccessRoute(["Loan"], "/loans")).toBe(true);
    expect(canAccessRoute(["Loan"], "/customer-360")).toBe(true);
    expect(canAccessRoute(["Repair"], "/repairs")).toBe(true);
    expect(canAccessRoute(["Repair"], "/customer-360")).toBe(false);
    expect(canAccessRoute(["Delivery"], "/delivery")).toBe(true);
    expect(canAccessRoute(["Delivery"], "/customer-360")).toBe(true);
    expect(canAccessRoute(["HrSalary"], "/hr-salary")).toBe(true);
    expect(canAccessRoute(["HrSalary"], "/vehicles")).toBe(false);
    expect(canAccessRoute(["HrSalary"], "/admin")).toBe(true);
    expect(canAccessRoute(["Sales"], "/admin")).toBe(false);
    expect(canAccessRoute(["Finance"], "/admin")).toBe(false);
    expect(canAccessRoute(["Sales"], "/hr-salary")).toBe(true);
  });

  it("chooses the first accessible module as the landing page", () => {
    expect(firstAccessiblePath(["BossAdmin"])).toBe("/dashboard");
    expect(firstAccessiblePath(["Sales"])).toBe("/vehicles");
    expect(firstAccessiblePath(["Finance"])).toBe("/finance");
    expect(firstAccessiblePath(["HrSalary"])).toBe("/hr-salary");
  });

  it("requires at least one known department role before updating staff access", () => {
    expect(canAssignStaffRoles(["Sales"])).toBe(true);
    expect(canAssignStaffRoles(["HrSalary"])).toBe(true);
    expect(canAssignStaffRoles(["Finance", "Loan"])).toBe(true);
    expect(canAssignStaffRoles([])).toBe(false);
    expect(canAssignStaffRoles(["Unknown"])).toBe(false);
  });

  it("restricts office clerks to self-service and combines separately assigned departments", () => {
    expect(canAssignStaffRoles(["OfficeAdmin"])).toBe(true);
    expect(firstAccessiblePath(["OfficeAdmin"])).toBe("/hr-salary");
    expect(canAccessRoute(["OfficeAdmin"], "/hr-salary")).toBe(true);
    expect(canAccessRoute(["OfficeAdmin"], "/insurance")).toBe(true);
    expect(canAccessRoute(["OfficeAdmin", "Loan"], "/insurance")).toBe(true);
    expect(canAccessRoute(["Loan"], "/insurance")).toBe(false);
    for (const path of ["/dashboard", "/loans", "/delivery", "/finance", "/admin"]) {
      expect(canAccessRoute(["OfficeAdmin"], path)).toBe(false);
    }
    expect(canAccessRoute(["OfficeAdmin", "Loan"], "/loans")).toBe(true);
    expect(canAccessRoute(["OfficeAdmin", "Loan"], "/finance")).toBe(false);
    expect(backOfficeDataKeysForRoles(["OfficeAdmin"])).toEqual(["hrAttendance", "hrLeaveRequests", "hrPublicHolidays", "hrLeaveBalances"]);
  });

  it("allows only Boss/Admin to approve vehicle intake", () => {
    expect(canApproveVehicles(["BossAdmin"])).toBe(true);
    expect(canApproveVehicles(["Sales"])).toBe(false);
    expect(canApproveVehicles(undefined)).toBe(false);
  });

  it("loads only the data sets needed by department roles", () => {
      expect(backOfficeDataKeysForRoles(["Finance"])).toEqual(["vehicleLookup", "financeVehicleOptions", "customers", "owners", "payments", "cashHandovers", "cashHandoverPaymentLookup", "dailySpends", "brokerCommissions", "debtRecoveries", "paymentVouchers", "hrAttendance", "hrDashboard", "hrAvailabilityCalendar", "hrReminders", "hrReminderPolicies", "hrBusinessTrips", "hrLeaveRequests", "hrPublicHolidays", "hrLeaveBalances", "hrLeaveAdjustments", "hrPayrollProfiles", "hrPayPeriods", "hrPayslips"]);
      expect(backOfficeDataKeysForRoles(["Loan"])).toEqual(["vehicleLookup", "customers", "loans", "hrAttendance", "hrDashboard", "hrAvailabilityCalendar", "hrReminders", "hrReminderPolicies", "hrBusinessTrips", "hrLeaveRequests", "hrPublicHolidays", "hrLeaveBalances", "hrLeaveAdjustments", "hrPayrollProfiles", "hrPayPeriods", "hrPayslips"]);
      expect(backOfficeDataKeysForRoles(["Repair"])).toEqual(["vehicleLookup", "supplierInvoices", "repairs", "hrAttendance", "hrDashboard", "hrAvailabilityCalendar", "hrReminders", "hrReminderPolicies", "hrBusinessTrips", "hrLeaveRequests", "hrPublicHolidays", "hrLeaveBalances", "hrLeaveAdjustments", "hrPayrollProfiles", "hrPayPeriods", "hrPayslips"]);
      expect(backOfficeDataKeysForRoles(["Delivery"])).toEqual(["vehicleLookup", "deliveries", "hrAttendance", "hrDashboard", "hrAvailabilityCalendar", "hrReminders", "hrReminderPolicies", "hrBusinessTrips", "hrLeaveRequests", "hrPublicHolidays", "hrLeaveBalances", "hrLeaveAdjustments", "hrPayrollProfiles", "hrPayPeriods", "hrPayslips"]);
      expect(backOfficeDataKeysForRoles(["Sales"])).toEqual(["vehicles", "vehicleLookup", "customers", "owners", "purchaseInvoices", "loans", "cashHandovers", "cashHandoverPaymentLookup", "leads", "hrAttendance", "hrDashboard", "hrAvailabilityCalendar", "hrReminders", "hrReminderPolicies", "hrBusinessTrips", "hrLeaveRequests", "hrPublicHolidays", "hrLeaveBalances", "hrLeaveAdjustments", "hrPayrollProfiles", "hrPayPeriods", "hrPayslips"]);
    expect(backOfficeDataKeysForRoles(["HrSalary"])).toEqual(["hrStaffUsers", "hrAttendance", "hrDashboard", "hrAvailabilityCalendar", "hrReminders", "hrReminderPolicies", "hrBusinessTrips", "hrLeaveRequests", "hrPublicHolidays", "hrLeaveBalances", "hrLeavePolicies", "hrLeaveAdjustments", "hrPayrollProfiles", "hrPayPeriods", "hrPayslips"]);
  });

  it("keeps Boss/Admin and unauthenticated demo sessions broad while empty authenticated roles load nothing", () => {
    expect(backOfficeDataKeysForRoles(["BossAdmin"])).toContain("auditLog");
    expect(backOfficeDataKeysForRoles(["BossAdmin"])).toContain("financeVehicleOptions");
    expect(backOfficeDataKeysForRoles(["Sales"])).not.toContain("financeVehicleOptions");
    expect(backOfficeDataKeysForRoles(["BossAdmin"])).toContain("hrBossCalendar");
    expect(backOfficeDataKeysForRoles(["BossAdmin"])).toContain("hrAttendanceNetworks");
    expect(backOfficeDataKeysForRoles(["HrSalary"])).not.toContain("hrBossCalendar");
    expect(backOfficeDataKeysForRoles(["HrSalary"])).not.toContain("hrAttendanceNetworks");
    expect(backOfficeDataKeysForRoles(undefined)).toContain("staffUsers");
    expect(backOfficeDataKeysForRoles([])).toEqual([]);
  });
});
