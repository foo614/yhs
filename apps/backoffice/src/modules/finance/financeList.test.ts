import { describe, expect, it } from "vitest";
import { FINANCE_LIST_PAGE_SIZE, filterFinanceRows, filterFinanceRowsByFields, financeEmptyText, financePageFor, settledInvoiceHidden, financeStatusLabel, pageFinanceRows } from "./financeList";

describe("finance list helpers", () => {
  const rows = [
    { plate: "VAA 1234", status: "Pending" },
    { plate: "WBB 5678", status: "Reconciled" }
  ];

  it("filters the shared list by a user-facing keyword and status", () => {
    expect(filterFinanceRows(rows, "wbb", undefined, (row) => [row.plate], (row) => row.status)).toEqual([rows[1]]);
    expect(filterFinanceRows(rows, "VAA1234", undefined, (row) => [row.plate], (row) => row.status)).toEqual([rows[0]]);
    expect(filterFinanceRows(rows, "", "Pending", (row) => [row.plate], (row) => row.status)).toEqual([rows[0]]);
  });

  it("matches nested workflow statuses used by partial collections", () => {
    const collectionRows = [
      { plate: "VAA 1234", statuses: ["PartiallyPaid", "Pending", "Approved"] },
      { plate: "WBB 5678", statuses: ["Paid", "Reconciled", "Disbursed"] }
    ];

    expect(filterFinanceRows(collectionRows, "", "Approved", (row) => [row.plate], (row) => row.statuses)).toEqual([collectionRows[0]]);
    expect(filterFinanceRows(collectionRows, "", "Disbursed", (row) => [row.plate], (row) => row.statuses)).toEqual([collectionRows[1]]);
  });

  it("applies native ProTable fields independently with AND semantics", () => {
    const paymentRows = [
      { plate: "VPK1234", customer: "Ali Tan", invoice: "INV-1001" },
      { plate: "SMK139653", customer: "Smoke Workflow Customer", invoice: "INV-1002" }
    ];

    expect(filterFinanceRowsByFields(paymentRows, { customer: "Ali Tan" }, (row) => row)).toEqual([paymentRows[0]]);
    expect(filterFinanceRowsByFields(paymentRows, { plate: "VPK 1234", customer: "Ali" }, (row) => row)).toEqual([paymentRows[0]]);
    expect(filterFinanceRowsByFields(paymentRows, { plate: "VPK1234", customer: "Smoke" }, (row) => row)).toEqual([]);
  });

  it("uses ten rows per page and clamps an out-of-range current page", () => {
    const pageRows = Array.from({ length: FINANCE_LIST_PAGE_SIZE + 1 }, (_, index) => index + 1);

    expect(financePageFor(pageRows.length, 9)).toBe(2);
    expect(pageFinanceRows(pageRows, 2)).toEqual([11]);
  });

  it("restores all records when search and status filters are cleared", () => {
    expect(filterFinanceRows(rows, "", undefined, (row) => [row.plate], (row) => row.status)).toEqual(rows);
  });

  it("distinguishes an empty register from an empty filtered result", () => {
    expect(financeEmptyText(0, 0, "cash handovers")).toBe("No cash handovers yet.");
    expect(financeEmptyText(2, 0, "cash handovers")).toBe("No cash handovers match the current filters.");
  });

  it("presents workflow status codes as readable labels", () => {
    expect(financeStatusLabel("FollowedUp")).toBe("Followed Up / 已跟进");
    expect(financeStatusLabel("Closed")).toBe("Closed");
  });
});

it("archives fully collected invoices seven Malaysia calendar days after their last effective reconciliation", () => {
  const earlier = { status: "Reconciled", reconciledAt: "2026-12-01T01:00:00Z" } as const;
  const final = { status: "Reconciled", reconciledAt: "2026-12-04T16:30:00Z" } as const;
  const reversed = { status: "Reversed", reconciledAt: "2026-12-20T10:00:00Z" } as const;
  const paid = { receivableStatus: "Paid", balanceAmount: 0, collections: [final, earlier, reversed] } as const;
  expect(settledInvoiceHidden(paid, "2026-12-11")).toBe(false);
  expect(settledInvoiceHidden(paid, "2026-12-12")).toBe(true);
  expect(settledInvoiceHidden({ ...paid, balanceAmount: 100 }, "2026-12-12")).toBe(false);
  expect(settledInvoiceHidden({ ...paid, collections: [{ status: "Reconciled" }] }, "2026-12-12")).toBe(false);
});
