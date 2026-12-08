import type { StaffRole } from "./api";

export type AppRoutePath = "/dashboard" | "/vehicles" | "/repairs" | "/loans" | "/delivery" | "/inspection" | "/insurance" | "/finance" | "/customer-360" | "/leads" | "/audit-log" | "/hr-salary" | "/admin";
export type BackOfficeDataKey =
  | "dashboard"
  | "reminders"
  | "vehicles"
  | "vehicleLookup"
  | "financeVehicleOptions"
  | "customers"
  | "owners"
  | "purchaseInvoices"
  | "supplierInvoices"
  | "repairs"
  | "loans"
  | "deliveries"
  | "payments"
  | "cashHandovers"
  | "cashHandoverPaymentLookup"
  | "settlements"
  | "dailySpends"
  | "brokerCommissions"
  | "debtRecoveries"
  | "paymentVouchers"
  | "leads"
  | "auditLog"
  | "staffUsers"
  | "hrStaffUsers"
  | "hrAttendance"
  | "hrDashboard"
  | "hrAvailabilityCalendar"
  | "hrReminders"
  | "hrReminderPolicies"
  | "hrBusinessTrips"
  | "hrBossCalendar"
  | "hrAttendanceNetworks"
  | "hrLeaveRequests"
  | "hrPublicHolidays"
  | "hrLeaveBalances"
  | "hrLeavePolicies"
  | "hrLeaveAdjustments"
  | "hrPayrollProfiles"
  | "hrPayPeriods"
  | "hrPayslips";

const operationalStaffRoles: StaffRole[] = ["BossAdmin", "Sales", "Loan", "Delivery", "Finance", "Repair", "HrSalary"];
export const assignableStaffRoles: StaffRole[] = [...operationalStaffRoles, "OfficeAdmin"];

export type RouteAccess = {
  path: AppRoutePath;
  roles: StaffRole[];
};

export const routeAccess: RouteAccess[] = [
  { path: "/dashboard", roles: operationalStaffRoles },
  { path: "/vehicles", roles: ["BossAdmin", "Sales"] },
  { path: "/repairs", roles: ["BossAdmin", "Repair"] },
  { path: "/loans", roles: ["BossAdmin", "Loan", "Sales"] },
  { path: "/delivery", roles: ["BossAdmin", "Delivery"] },
  { path: "/inspection", roles: ["BossAdmin", "Delivery"] },
  { path: "/insurance", roles: ["BossAdmin", "OfficeAdmin"] },
  { path: "/finance", roles: ["BossAdmin", "Sales", "Finance"] },
  { path: "/customer-360", roles: ["BossAdmin", "Sales", "Loan", "Delivery", "Finance"] },
  { path: "/leads", roles: ["BossAdmin", "Sales"] },
  { path: "/audit-log", roles: ["BossAdmin"] },
  { path: "/hr-salary", roles: assignableStaffRoles },
  { path: "/admin", roles: ["BossAdmin", "HrSalary"] }
];

export function isRouteVisibleInNavigation(_path: AppRoutePath) {
  return true;
}

const allDataKeys: BackOfficeDataKey[] = [
  "dashboard",
  "reminders",
  "vehicles",
  "vehicleLookup",
  "financeVehicleOptions",
  "customers",
  "owners",
  "purchaseInvoices",
  "supplierInvoices",
  "repairs",
  "loans",
  "deliveries",
  "payments",
  "cashHandovers",
  "cashHandoverPaymentLookup",
  "settlements",
  "dailySpends",
  "brokerCommissions",
  "debtRecoveries",
  "paymentVouchers",
  "leads",
  "auditLog",
  "staffUsers",
  "hrStaffUsers",
  "hrAttendance",
  "hrDashboard",
  "hrAvailabilityCalendar",
  "hrReminders",
  "hrReminderPolicies",
  "hrBusinessTrips",
  "hrBossCalendar",
  "hrAttendanceNetworks",
  "hrLeaveRequests",
  "hrPublicHolidays",
  "hrLeaveBalances",
  "hrLeavePolicies",
  "hrLeaveAdjustments",
  "hrPayrollProfiles",
  "hrPayPeriods",
  "hrPayslips"
];

const hrSelfServiceDataKeys: BackOfficeDataKey[] = [
  "hrAttendance",
  "hrDashboard",
  "hrAvailabilityCalendar",
  "hrReminders",
  "hrReminderPolicies",
  "hrBusinessTrips",
  "hrLeaveRequests",
  "hrPublicHolidays",
  "hrLeaveBalances",
  "hrLeaveAdjustments",
  "hrPayrollProfiles",
  "hrPayPeriods",
  "hrPayslips"
];

const hrManagementDataKeys: BackOfficeDataKey[] = [
  ...hrSelfServiceDataKeys,
  "hrStaffUsers",
  "hrLeavePolicies"
];

export const roleDataKeys: Record<StaffRole, BackOfficeDataKey[]> = {
  BossAdmin: allDataKeys,
  Sales: ["vehicles", "vehicleLookup", "customers", "owners", "purchaseInvoices", "cashHandovers", "cashHandoverPaymentLookup", "leads", "loans", ...hrSelfServiceDataKeys],
  Loan: ["vehicleLookup", "customers", "loans", ...hrSelfServiceDataKeys],
  Delivery: ["vehicleLookup", "deliveries", ...hrSelfServiceDataKeys],
  Finance: ["vehicleLookup", "financeVehicleOptions", "customers", "owners", "payments", "cashHandovers", "cashHandoverPaymentLookup", "dailySpends", "brokerCommissions", "debtRecoveries", "paymentVouchers", ...hrSelfServiceDataKeys],
  Repair: ["vehicleLookup", "supplierInvoices", "repairs", ...hrSelfServiceDataKeys],
  HrSalary: hrManagementDataKeys,
  OfficeAdmin: ["hrAttendance", "hrLeaveRequests", "hrPublicHolidays", "hrLeaveBalances"]
};

export function isOfficeAdminOnly(roles?: readonly string[]) {
  return roles?.length === 1 && roles[0] === "OfficeAdmin";
}

export function canAccessRoute(userRoles: string[] | undefined, path: string) {
  const access = routeAccess.find((item) => item.path === path);
  if (!access) return false;
  if (userRoles?.includes("BossAdmin")) return true;
  return access.roles.some((role) => userRoles?.includes(role));
}

export function firstAccessiblePath(userRoles: string[] | undefined): AppRoutePath {
  return routeAccess.find((item) => ((item.path !== "/dashboard" && item.path !== "/insurance") || userRoles?.includes("BossAdmin")) && canAccessRoute(userRoles, item.path))?.path ?? "/vehicles";
}

export function canAssignStaffRoles(roles: string[] | undefined) {
  if (!roles?.length) return false;
  return roles.every((role) => assignableStaffRoles.includes(role as StaffRole));
}

export function canApproveVehicles(roles: string[] | undefined) {
  return roles?.includes("BossAdmin") ?? false;
}

export function backOfficeDataKeysForRoles(userRoles: string[] | undefined): BackOfficeDataKey[] {
  if (userRoles === undefined) return allDataKeys;
  const keys = userRoles.flatMap((role) => roleDataKeys[role as StaffRole] ?? []);
  return allDataKeys.filter((key) => keys.includes(key));
}
