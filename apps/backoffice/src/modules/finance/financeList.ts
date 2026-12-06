import { singaporeTodayIsoDate } from "../../dashboard";
import type { CollectionTransaction, PaymentRecord } from "../../api";
export const FINANCE_LIST_PAGE_SIZE = 10;

export function financeStatusLabel(status: string) {
  return status === "FollowedUp" ? "Followed Up / 已跟进" : status;
}

export function filterFinanceRows<T>(
  rows: T[],
  keyword: string,
  status: string | undefined,
  searchValues: (row: T) => Array<string | undefined | null>,
  rowStatus: (row: T) => string | string[]
) {
  const normalizedKeyword = keyword.trim().toLocaleLowerCase();
  const compactKeyword = compactSearchValue(normalizedKeyword);

  return rows.filter((row) => {
    const matchesKeyword = !normalizedKeyword || searchValues(row).some((value) => {
      const normalizedValue = value?.toLocaleLowerCase() ?? "";
      return normalizedValue.includes(normalizedKeyword)
        || (Boolean(compactKeyword) && compactSearchValue(normalizedValue).includes(compactKeyword));
    });
    const statuses = rowStatus(row);
    const matchesStatus = !status || (Array.isArray(statuses) ? statuses.includes(status) : statuses === status);
    return matchesKeyword && matchesStatus;
  });
}

export function filterFinanceRowsByFields<T>(
  rows: T[],
  filters: Record<string, unknown>,
  searchValues: (row: T) => Record<string, string | undefined | null>
) {
  const activeFilters = Object.entries(filters)
    .map(([name, value]) => [name, String(value ?? "").trim().toLocaleLowerCase()] as const)
    .filter(([, value]) => Boolean(value));

  if (activeFilters.length === 0) return rows;
  return rows.filter((row) => {
    const values = searchValues(row);
    return activeFilters.every(([name, filter]) => {
      const value = values[name]?.toLocaleLowerCase() ?? "";
      return value.includes(filter) || compactSearchValue(value).includes(compactSearchValue(filter));
    });
  });
}

function compactSearchValue(value: string) {
  return value.replace(/[^a-z0-9]/gi, "").toLocaleLowerCase();
}

export function financePageFor(totalRows: number, page: number, pageSize = FINANCE_LIST_PAGE_SIZE) {
  return Math.min(Math.max(1, page), Math.max(1, Math.ceil(totalRows / pageSize)));
}

export function pageFinanceRows<T>(rows: T[], page: number, pageSize = FINANCE_LIST_PAGE_SIZE) {
  const currentPage = financePageFor(rows.length, page, pageSize);
  const start = (currentPage - 1) * pageSize;
  return rows.slice(start, start + pageSize);
}

export function financeEmptyText(totalRows: number, filteredRows: number, itemName: string) {
  return totalRows === 0
    ? `No ${itemName} yet.`
    : filteredRows === 0
      ? `No ${itemName} match the current filters.`
      : `No ${itemName} yet.`;
}

type InvoiceAge = Pick<PaymentRecord, "receivableStatus" | "balanceAmount"> & {
  collections?: readonly Pick<CollectionTransaction, "status" | "reconciledAt">[];
};

export function settledInvoiceHidden(payment: InvoiceAge, today: string) {
  if (payment.receivableStatus !== "Paid" || payment.balanceAmount !== 0) return false;
  const reconciled = payment.collections?.filter(row => row.status === "Reconciled");
  if (!reconciled?.length) return false;
  let lastReconciled = 0;
  for (const row of reconciled) {
    const time = Date.parse(row.reconciledAt ?? "");
    if (!Number.isFinite(time)) return false;
    lastReconciled = Math.max(lastReconciled, time);
  }
  const paidDate = singaporeTodayIsoDate(new Date(lastReconciled));
  return Date.parse(today) >= Date.parse(paidDate) + 7 * 86400000;
}

export function canAddInvoicePayment(payment: PaymentRecord) {
  return Boolean(payment.invoice && (payment.availableToAllocate ?? 0) > 0 &&
    (payment.receivableStatus === "ReadyToCollect" || payment.receivableStatus === "PartiallyPaid"));
}
