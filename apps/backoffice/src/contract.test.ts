import { existsSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

const apiTypeByDomainEnum = {
  StockOwner: "StockOwner",
  VehicleStatus: "VehicleStatus",
  LeadStatus: "LeadStatus",
  LoanStatus: "LoanStatus",
  DeliveryStatus: "DeliveryStatus",
  PaymentStatus: "PaymentStatus",
  PaymentVoucherStatus: "PaymentVoucherStatus",
  DebtRecoveryStatus: "DebtRecoveryStatus",
  SupplierStatus: "SupplierStatus",
  RepairApprovalStatus: "RepairApprovalStatus",
  SupplierInvoiceAgingStatus: "SupplierInvoiceAgingStatus",
  HrAttendanceStatus: "HrAttendanceStatus",
  HrLeaveType: "HrLeaveType",
  HrLeaveStatus: "HrLeaveStatus",
  HrPayslipStatus: "HrPayslipStatus",
  OcrJobStatus: "OcrJobStatus",
  OcrReviewDecision: "OcrReviewDecision"
} as const;

describe("backoffice API contract types", () => {
  it("keeps workflow enum unions aligned with backend domain enums", () => {
    const root = findRepositoryRoot();
    const domainModels = readFileSync(join(root, "services", "api", "src", "YSHeng.Api", "Domain", "Models.cs"), "utf8");
    const apiClient = readFileSync(join(root, "apps", "backoffice", "src", "api.ts"), "utf8");

    for (const [domainEnum, apiType] of Object.entries(apiTypeByDomainEnum)) {
      expect(extractDomainEnumValues(domainModels, domainEnum)).toEqual(extractTypeUnionValues(apiClient, apiType));
    }
  });

  it("keeps upload document categories aligned with backend file categories except VehiclePhoto", () => {
    const root = findRepositoryRoot();
    const domainModels = readFileSync(join(root, "services", "api", "src", "YSHeng.Api", "Domain", "Models.cs"), "utf8");
    const apiClient = readFileSync(join(root, "apps", "backoffice", "src", "api.ts"), "utf8");

    const uploadCategories = extractDomainEnumValues(domainModels, "FileCategory")
      .filter((category) => category !== "VehiclePhoto");

    expect(uploadCategories).toEqual(extractTypeUnionValues(apiClient, "DocumentCategory"));
  });

  it("keeps staff role unions aligned with backend identity seed roles", () => {
    const root = findRepositoryRoot();
    const seedData = readFileSync(join(root, "services", "api", "src", "YSHeng.Api", "Data", "SeedData.cs"), "utf8");
    const apiClient = readFileSync(join(root, "apps", "backoffice", "src", "api.ts"), "utf8");

    expect(extractSeedRoles(seedData)).toEqual(extractTypeUnionValues(apiClient, "StaffRole"));
  });

  it("keeps back-office API client paths mapped by the backend", () => {
    const root = findRepositoryRoot();
    const apiClient = readFileSync(join(root, "apps", "backoffice", "src", "api.ts"), "utf8");
    const program = readFileSync(join(root, "services", "api", "src", "YSHeng.Api", "Program.cs"), "utf8");
    const backendRoutes = extractBackendRoutes(program);
    for (const feature of ["LoanBankWorkflow", "LoanBuyerIntake", "PendingDocumentReviews"]) {
      expect(program).toContain(`backOffice.Map${feature}()`);
      const source = readFileSync(join(root, "services", "api", "src", "YSHeng.Api", "Features", `${feature}.cs`), "utf8");
      for (const route of extractBackendRoutes(source.replaceAll("routes.Map", "backOffice.Map"))) backendRoutes.add(route);
    }
    for (const feature of ["InsuranceModule", "InsuranceAutoCount", "WhatsAppInsurance"]) {
      const featurePath = join(root, "services", "api", "src", "YSHeng.Api", "Features", `${feature}.cs`);
      expect(program).toContain(`${feature}.MapRoutes(backOffice)`);
      const source = readFileSync(featurePath, "utf8");
      for (const match of source.matchAll(/(?:group|insurance)\.Map(?:Get|Post|Put|Delete)\("(?<path>[^"\n]*)"/g)) backendRoutes.add(normalizeRoute(`/api/insurance${match.groups!.path}`));
      if (feature === "InsuranceModule") {
        expect(source).toContain('backOffice.MapGroup("/insurance/identity")');
        for (const match of source.matchAll(/identity\.Map(?:Get|Patch)\("(?<path>[^"\n]*)"/g)) {
          backendRoutes.add(normalizeRoute(`/api/insurance/identity${match.groups!.path}`));
        }
      }
      for (const route of extractBackendRoutes(source.replaceAll("api.Map", "backOffice.Map"))) backendRoutes.add(route);
    }
    for (const [file, prefix, registration] of [
      ["BankInvoices", "/bank-invoices", "MapBankInvoices()"],
      ["BookingDeposits", "/booking-deposits", "BookingDeposits.MapRoutes(backOffice)"]
    ]) {
      expect(program).toContain(registration);
      const source = readFileSync(join(root, "services", "api", "src", "YSHeng.Api", "Features", file + ".cs"), "utf8");
      expect(source).toContain('"' + prefix + '"');
      for (const match of source.matchAll(/group\.Map(?:Get|Post)\("([^"]*)"/g)) backendRoutes.add(normalizeRoute("/api" + prefix + match[1]));
    }
    const deposits = readFileSync(join(root, "services", "api", "src", "YSHeng.Api", "Features", "BookingDeposits.cs"), "utf8");
    for (const group of deposits.matchAll(/var (\w+) = backOffice\.MapGroup\("([^"]+)"\)/g)) {
      const routePattern = new RegExp(group[1] + '\\.Map(?:Get|Post)\\("([^"]*)"', "g");
      for (const route of deposits.matchAll(routePattern)) backendRoutes.add(normalizeRoute("/api" + group[2] + route[1]));
    }
    expect(program).toContain("hr.MapLoanCommissionClaims()");
    const loanClaims = readFileSync(join(root, "services", "api", "src", "YSHeng.Api", "Features", "HrLoanCommissionClaims.cs"), "utf8");
    for (const route of extractBackendRoutes(loanClaims)) backendRoutes.add(route);
    expect(program).toContain("hr.MapOfficeAdminDuty()");
    const officeAdmin = readFileSync(join(root, "services", "api", "src", "YSHeng.Api", "Features", "HrOfficeAdminDutyEndpoints.cs"), "utf8");
    expect(officeAdmin).toContain('hr.MapGroup("/office-admin-duty")');
    for (const match of officeAdmin.matchAll(/roster\.Map(?:Get|Post|Put)\("([^"]*)"/g)) {
      backendRoutes.add(normalizeRoute("/api/hr/office-admin-duty" + match[1]));
    }
    const identityRoutes = new Set(["/api/auth/login"]);

    const missingRoutes = extractClientApiPaths(apiClient)
      .filter((path) => !backendRoutes.has(path) && !identityRoutes.has(path));

    expect(missingRoutes).toEqual([]);
  });
});

function extractDomainEnumValues(source: string, enumName: string) {
  const match = new RegExp(`public enum ${enumName} \\{ (?<values>[^}]+) \\}`).exec(source);
  expect(match?.groups?.values, `Missing backend enum ${enumName}`).toBeTruthy();

  return match!.groups!.values.split(",")
    .map((value) => value.trim().split(/\s*=\s*/)[0])
    .filter(Boolean);
}

function extractTypeUnionValues(source: string, typeName: string) {
  const match = new RegExp(`export type ${typeName} = (?<values>[^;]+);`).exec(source);
  expect(match?.groups?.values, `Missing backoffice API type ${typeName}`).toBeTruthy();

  return [...match!.groups!.values.matchAll(/"(?<value>[^"]+)"/g)]
    .map((valueMatch) => valueMatch.groups!.value);
}

function extractSeedRoles(source: string) {
  const operational = /string\[\] OperationalRoles = \[([^\]]+)\];/.exec(source);
  const assignable = /string\[\] Roles = \[\.\. OperationalRoles, ([^\]]+)\];/.exec(source);
  expect(operational, "Missing backend operational roles").toBeTruthy();
  expect(assignable, "Missing backend self-service roles").toBeTruthy();
  return [...(operational![1] + ", " + assignable![1]).matchAll(/"([^"]+)"/g)].map(match => match[1]);
}

function extractClientApiPaths(source: string) {
  return [...source.matchAll(/(?:"|`)(?<path>\/api\/[^"`]+)(?:"|`)/g)]
    .map((match) => normalizeRoute(match.groups!.path))
    .filter((path) => !path.includes("$"))
    .filter((path, index, paths) => paths.indexOf(path) === index)
    .sort();
}

function extractBackendRoutes(program: string) {
  const routes = new Set<string>();

  for (const match of program.matchAll(/app\.Map(?:Get|Post|Put|Delete)\("(?<path>\/[^"]+)"/g)) {
    routes.add(normalizeRoute(match.groups!.path));
  }

  for (const match of program.matchAll(/backOffice\.Map(?:Get|Post|Put|Delete)\("(?<path>\/[^"]+)"/g)) {
    routes.add(normalizeRoute(`/api${match.groups!.path}`));
  }

  for (const match of program.matchAll(/admin\.Map(?:Get|Post|Put|Delete)\("(?<path>\/[^"]+)"/g)) {
    routes.add(normalizeRoute(`/api/admin${match.groups!.path}`));
  }

  for (const match of program.matchAll(/hr\.Map(?:Get|Post|Put|Delete)\("(?<path>\/[^"]+)"/g)) {
    routes.add(normalizeRoute(`/api/hr${match.groups!.path}`));
  }

  return routes;
}

function normalizeRoute(route: string) {
  return route
    .split("?")[0]
    .replaceAll(/\$\{[^}]+\}/g, "{}")
    .replaceAll(/\{[^}]+\}/g, "{}");
}

function findRepositoryRoot() {
  let directory = dirname(fileURLToPath(import.meta.url));

  while (true) {
    if (
      existsSync(join(directory, "docs", "API.md")) &&
      existsSync(join(directory, "services", "api", "src", "YSHeng.Api", "Domain", "Models.cs"))
    ) {
      return directory;
    }

    const parent = dirname(directory);
    if (parent === directory) {
      throw new Error("Could not locate repository root.");
    }

    directory = parent;
  }
}
