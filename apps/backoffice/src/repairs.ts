import type { RepairJob, Supplier, SupplierInvoice, VehicleLookup } from "./api";

export function isSupplierUsable(supplier: Pick<Supplier, "status"> | undefined) {
  return supplier?.status === "Active";
}

export const repairDocumentCategories = ["RepairInvoice"] as const;
export const repairApprovalThreshold = 1000;

export type RefurbishmentRecord =
  | { key: string; kind: "repair"; repair: RepairJob }
  | { key: string; kind: "supplierInvoice"; invoice: SupplierInvoice };

export type RefurbishmentFilters = {
  keyword?: string;
  kind?: "All" | "Repair" | "SupplierInvoice";
  state?: "All" | "Open" | "Done";
};

export function refurbishmentDetailsSelection(record: RefurbishmentRecord) {
  return record.kind === "repair"
    ? { repairId: record.repair.id, supplierInvoiceId: undefined }
    : { repairId: undefined, supplierInvoiceId: record.invoice.id };
}

export function filterRefurbishmentRecords(
  repairs: RepairJob[],
  supplierInvoices: SupplierInvoice[],
  vehicles: VehicleLookup[],
  filters: RefurbishmentFilters
): RefurbishmentRecord[] {
  const keyword = normalizeReference(filters.keyword);
  const records: RefurbishmentRecord[] = [
    ...repairs.map((repair) => ({ key: `repair-${repair.id}`, kind: "repair" as const, repair })),
    ...supplierInvoices.map((invoice) => ({ key: `supplier-${invoice.id}`, kind: "supplierInvoice" as const, invoice }))
  ];

  return records.filter((record) => {
    const vehicleId = record.kind === "repair" ? record.repair.vehicleId : record.invoice.vehicleId;
    const vehicle = vehicles.find((item) => item.id === vehicleId);
    const done = record.kind === "repair" ? record.repair.checklistDone : Boolean(record.invoice.paidAt);
    const matchesKeyword = !keyword || matchesRefurbishmentKeyword(record, vehicle?.plateNumber, keyword);
    const matchesKind = !filters.kind || filters.kind === "All" ||
      (filters.kind === "Repair" ? record.kind === "repair" : record.kind === "supplierInvoice");
    const matchesState = !filters.state || filters.state === "All" ||
      (filters.state === "Done" ? done : !done);

    return matchesKeyword && matchesKind && matchesState;
  });
}

export function supplierInvoiceCreateBlockReason(invoice: SupplierInvoice, existing: SupplierInvoice[] = [], vehicles: VehicleLookup[] = []) {
  if (!invoice.supplierName?.trim()) {
    return "Supplier name is required.";
  }

  if (!invoice.invoiceNumber?.trim()) {
    return "Supplier invoice number is required.";
  }

  if (!Number.isFinite(invoice.amount) || invoice.amount <= 0) {
    return "Supplier invoice amount must be greater than zero.";
  }

  if (!hasAtMostTwoDecimalPlaces(invoice.amount)) {
    return "Supplier invoice amount cannot have more than two decimal places.";
  }

  const dateBlockReason = supplierInvoiceDateBlockReason(invoice);
  if (dateBlockReason) {
    return dateBlockReason;
  }

  const vehicle = vehicles.find((item) => item.id === invoice.vehicleId);
  if (invoice.plateNumberOnInvoice?.trim() && vehicle && normalizePlate(invoice.plateNumberOnInvoice) !== normalizePlate(vehicle.plateNumber)) {
    return "Supplier invoice plate does not match the selected car plate.";
  }

  if (existing.some((item) =>
    item.id !== invoice.id &&
    normalizeReference(item.supplierName) === normalizeReference(invoice.supplierName) &&
    normalizeReference(item.invoiceNumber) === normalizeReference(invoice.invoiceNumber)
  )) {
    return "Supplier invoice number is already used for this supplier.";
  }

  return undefined;
}

export function isReceiptTotalInputText(value: string) {
  return /^\d*(?:\.\d{0,2})?$/.test(value);
}

export function receiptTotalFromInput(value: string) {
  if (!isReceiptTotalInputText(value) || !value || value === ".") return undefined;

  const amount = Number(value);
  return Number.isFinite(amount) && amount >= 0 ? amount : undefined;
}

export function hasAtMostTwoDecimalPlaces(value: number) {
  return Number.isFinite(value) && Math.round(value * 100) / 100 === value;
}

export function supplierInvoiceDateBlockReason(invoice: Pick<SupplierInvoice, "invoiceDate" | "dueDate" | "paidAt">) {
  if (!invoice.invoiceDate) return undefined;
  if (invoice.dueDate && invoice.dueDate < invoice.invoiceDate) {
    return "Payment due date cannot be before the invoice date.";
  }
  if (invoice.paidAt && invoice.paidAt < invoice.invoiceDate) {
    return "Paid date cannot be before the invoice date.";
  }
  return undefined;
}

export function repairCreateBlockReason(repair: RepairJob) {
  if (!repair.whatToDo?.trim()) {
    return "Repair task is required.";
  }

  if (repair.cost < 0) {
    return "Repair cost cannot be negative.";
  }

  if (repair.cost >= repairApprovalThreshold && repair.checklistDone && repair.approvalStatus !== "Approved") {
    return "High-cost repair must be approved before it is completed or treated as final.";
  }

  return undefined;
}

export function isRepairCostFinal(repair: RepairJob) {
  return repair.cost < repairApprovalThreshold || repair.approvalStatus === "Approved";
}

export function supplierInvoiceAgingStatus(invoice: SupplierInvoice, today = todayIsoDate()) {
  if (invoice.paidAt) return "Paid";
  if (!invoice.dueDate) return "Unmatched";
  if (invoice.dueDate < today) return "Overdue";
  return dateDistanceInDays(today, invoice.dueDate) <= 7 ? "DueSoon" : "Unmatched";
}

export function normalizeReference(value?: string) {
  return value?.trim().toLowerCase() ?? "";
}

function matchesRefurbishmentKeyword(record: RefurbishmentRecord, plateNumber: string | undefined, keyword: string) {
  const values = record.kind === "repair"
    ? [plateNumber, record.repair.whatToDo, record.repair.repairPart]
    : [plateNumber, record.invoice.supplierName, record.invoice.invoiceNumber, record.invoice.plateNumberOnInvoice];

  const compactKeyword = normalizeCompactSearchValue(keyword);

  return values.some((value) => {
    const normalizedValue = normalizeReference(value);
    return normalizedValue.includes(keyword) ||
      (Boolean(compactKeyword) && normalizeCompactSearchValue(normalizedValue).includes(compactKeyword));
  });
}

function normalizeCompactSearchValue(value: string) {
  return value.replace(/[^a-z0-9]/gi, "").toLowerCase();
}

export function normalizePlate(value: string) {
  return value.replace(/[^a-z0-9]/gi, "").toUpperCase();
}

export function repairReceiptCents(amount: number | null | undefined) {
  return typeof amount === "number" && Number.isFinite(amount) && amount > 0 && hasAtMostTwoDecimalPlaces(amount)
    ? Math.round(amount * 100)
    : 0;
}

export function repairReceiptPlateError(plate: string, vehicleId: string | undefined, vehicles: VehicleLookup[]) {
  if (!plate.trim()) return undefined;
  const match = receiptVehicleMatchFromOcr(vehicles, vehicleId, plate);
  if (!match || match.kind === "notFound") return `Confirm the printed plate “${plate}”. It does not match a unique vehicle. / 请确认收据车牌。`;
  return vehicleId && match.kind === "different"
    ? `Printed plate belongs to ${match.vehicle.plateNumber}. Select that car or correct the plate. / 请选择对应车辆或更正车牌。`
    : undefined;
}

function todayIsoDate() {
  return new Date().toISOString().slice(0, 10);
}

function dateDistanceInDays(from: string, to: string) {
  const fromDate = new Date(`${from}T00:00:00Z`);
  const toDate = new Date(`${to}T00:00:00Z`);
  return Math.round((toDate.getTime() - fromDate.getTime()) / 86_400_000);
}

export type SupplierOcrMatchInput = Pick<Supplier, "companyName"> & Partial<Pick<Supplier, "registrationNumber" | "tinNumber" | "address" | "phone" | "contactPerson">>;

export function supplierMasterMatchFromOcr(suppliers: Supplier[], source: SupplierOcrMatchInput | string | undefined): Supplier | undefined {
  const receiptSupplier = typeof source === "string" ? { companyName: source } : source;
  if (!receiptSupplier) return undefined;

  const identifiers = [
    [receiptSupplier.tinNumber, (supplier: Supplier) => supplier.tinNumber],
    [receiptSupplier.registrationNumber, (supplier: Supplier) => supplier.registrationNumber],
    [receiptSupplier.phone, (supplier: Supplier) => supplier.phone]
  ] as const;
  const identityMatches = suppliers.filter((supplier) => identifiers.some(([value, supplierValue]) => {
    const normalizedValue = normalizeSupplierIdentifier(value);
    return Boolean(normalizedValue) && normalizedValue === normalizeSupplierIdentifier(supplierValue(supplier));
  }));
  if (identityMatches.length > 1) return undefined;

  const normalizedName = normalizeSupplierIdentifier(receiptSupplier.companyName);
  const nameMatches = normalizedName ? suppliers.filter((supplier) => normalizeSupplierIdentifier(supplier.companyName) === normalizedName) : [];
  const match = identityMatches[0] ?? (nameMatches.length === 1 ? nameMatches[0] : undefined);
  if (!match || (nameMatches.length && !nameMatches.some((supplier) => supplier.id === match.id))) return undefined;

  const conflictingTaxIdentifiers = [
    [receiptSupplier.registrationNumber, match.registrationNumber],
    [receiptSupplier.tinNumber, match.tinNumber]
  ].some(([printed, recorded]) => {
    const printedValue = normalizeSupplierIdentifier(printed);
    const recordedValue = normalizeSupplierIdentifier(recorded);
    return printedValue && recordedValue && printedValue !== recordedValue;
  });
  return conflictingTaxIdentifiers ? undefined : match;
}

function normalizeSupplierIdentifier(value?: string) {
  return value?.toLocaleLowerCase().replace(/[^a-z0-9]/gi, "") ?? "";
}

export type ReceiptVehicleMatch =
  | { kind: "matched"; vehicle: VehicleLookup }
  | { kind: "different"; vehicle: VehicleLookup }
  | { kind: "notFound"; plate: string };

export function receiptVehicleMatchFromOcr(vehicles: VehicleLookup[], selectedVehicleId: string | undefined, receiptPlate: string | undefined): ReceiptVehicleMatch | undefined {
  const plate = receiptPlate?.trim();
  const normalizedPlate = normalizePlate(plate ?? "");
  if (!plate || !normalizedPlate) return undefined;

  const matches = vehicles.filter((vehicle) => normalizePlate(vehicle.plateNumber) === normalizedPlate);
  if (matches.length !== 1) return { kind: "notFound", plate };
  return matches[0].id === selectedVehicleId
    ? { kind: "matched", vehicle: matches[0] }
    : { kind: "different", vehicle: matches[0] };
}
