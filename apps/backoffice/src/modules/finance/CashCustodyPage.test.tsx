import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { CashCustodyPage } from "./CashCustodyPage";

const emptyProps = {
  currentUser: null,
  customers: [],
  handovers: [],
  paymentLookup: [],
  onCreate: async () => {},
  onRequestHandover: async () => {},
  onRecordHandover: async () => {},
  onAccept: async () => {},
  onReject: async () => {}
};

describe("Cash custody register", () => {
  it("shows the register search, status filter, matching-count area, and empty state", () => {
    const markup = renderToStaticMarkup(createElement(CashCustodyPage, emptyProps));

    expect(markup).toContain("Search plate, customer, invoice, or reference");
    expect(markup).toContain("All statuses");
    expect(markup).toContain("0 records");
    expect(markup).toContain("No cash handovers yet.");
    expect(markup).toContain("Custody Register / ");
  });
});


it("shows the booking cash acceptance only to Boss Admin and hides actions for a voided receipt", () => {
  const handover = {
    id: "custody", bookingDepositId: "deposit", vehicleId: "car", customerId: "buyer",
    amount: 200, status: "HandedOver" as const, version: 3, plateNumber: "TEST12",
    customerName: "Test buyer", collectedByUserId: "sales", collectedByName: "Sales",
    collectedAt: "2026-12-01", transactionMatches: true, canRejectTransaction: false
  };
  const view = (role: string, voided = false) => renderToStaticMarkup(createElement(CashCustodyPage, {
    ...emptyProps, currentUser: { isAuthenticated: true, id: "reviewer", roles: [role] },
    handovers: [{ ...handover, ...(voided ? { status: "Receipted" as const, officialReceiptNumber: "OR-test", officialReceiptVoided: true } : {}) }]
  }));
  expect(view("Finance")).not.toContain("Review &amp; Accept");
  expect(view("BossAdmin")).toContain("Review &amp; Accept");
  expect(view("Finance", true)).toContain("Voided receipt");
  expect(view("Finance", true)).not.toContain("Preview receipt");
});
