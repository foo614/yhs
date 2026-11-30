import { describe, expect, it } from "vitest";
import type { SalesCommissionClaim, SalesCommissionClaimVehicle } from "../../api";
import {
  canApproveCommissionClaim,
  canPayCommissionClaim,
  commissionClaimBlockReason,
  commissionClaimMonthlyTotals,
  commissionClaimStatusLabel,
  filterCommissionClaims,
  isCommissionFinanciallyEffective,
  isCommissionUnpaid
} from "./commissionClaims";

const vehicles: SalesCommissionClaimVehicle[] = [
  {
    vehicleId: "vehicle-1",
    plateNumber: "ABC1234",
    vehicleLabel: "2022 Honda Civic",
    bossSellingPrice: 88000,
    actualDealPrice: 86000,
    deliveryDate: "2026-11-18"
  }
];

const claim = (overrides: Partial<SalesCommissionClaim> = {}): SalesCommissionClaim => ({
  id: "claim-1",
  vehicleId: "vehicle-1",
  deliveryDate: "2026-11-18",
  amount: 1200,
  status: "Submitted",
  ...overrides
});

describe("broker commission claims", () => {
  it("requires an assigned vehicle, delivery date, and positive two-decimal amount", () => {
    expect(commissionClaimBlockReason({ vehicleId: "other", deliveryDate: "2026-11-18", amount: 1200 }, vehicles)).toContain("assigned vehicle");
    expect(commissionClaimBlockReason({ vehicleId: "vehicle-1", deliveryDate: "", amount: 1200 }, vehicles)).toContain("Delivery date");
    expect(commissionClaimBlockReason({ vehicleId: "vehicle-1", deliveryDate: "2026-11-18", amount: 0 }, vehicles)).toContain("greater than zero");
    expect(commissionClaimBlockReason({ vehicleId: "vehicle-1", deliveryDate: "2026-11-18", amount: 1.234 }, vehicles)).toContain("two decimal");
    expect(commissionClaimBlockReason({ vehicleId: "vehicle-1", deliveryDate: "2026-11-18", amount: 1.15 }, vehicles)).toBeUndefined();
  });

  it("groups monthly totals newest first without changing claim amounts", () => {
    expect(commissionClaimMonthlyTotals([
      claim({ id: "claim-nov", deliveryDate: "2026-11-18", dealDate: "2026-11-18", amount: 1200 }),
      claim({ id: "claim-oct", deliveryDate: "2026-10-30", dealDate: "2026-10-30", amount: 500 }),
      claim({ id: "claim-nov-2", deliveryDate: "2026-11-20", dealDate: "2026-11-20", amount: 300 })
    ])).toEqual([
      { month: "2026-11", amount: 1500 },
      { month: "2026-10", amount: 500 }
    ]);
  });

  it("limits approvals and payments to the correct status and roles", () => {
    expect(canApproveCommissionClaim("Submitted", true)).toBe(true);
    expect(canApproveCommissionClaim("Submitted", false)).toBe(false);
    expect(canApproveCommissionClaim("Approved", true)).toBe(false);
    expect(canPayCommissionClaim("Submitted", true)).toBe(false);
    expect(canPayCommissionClaim("Approved", true)).toBe(true);
    expect(canPayCommissionClaim("Approved", false)).toBe(false);
    expect(commissionClaimStatusLabel("Paid")).toBe("Paid / 已付款");
    expect(isCommissionFinanciallyEffective({ approvalStatus: "Submitted" })).toBe(false);
    expect(isCommissionFinanciallyEffective({ approvalStatus: "Approved" })).toBe(true);
    expect(isCommissionUnpaid({ approvalStatus: "Submitted", isPaid: false })).toBe(false);
    expect(isCommissionUnpaid({ approvalStatus: "Approved", isPaid: false })).toBe(true);
  });

  it("filters monthly reviews by deal month and the selected broker", () => {
    const claims = [
      claim({ id: "same-broker-nov", brokerName: "Broker A", deliveryDate: "2026-11-18", dealDate: "2026-11-18" }),
      claim({ id: "other-broker-nov", brokerName: "Broker B", deliveryDate: "2026-11-20", dealDate: "2026-11-20" }),
      claim({ id: "same-broker-oct", brokerName: "Broker A", deliveryDate: "2026-10-30", dealDate: "2026-10-30" })
    ];
    expect(filterCommissionClaims(claims, { month: "2026-11", broker: "legacy:Broker A" }).map(row => row.id)).toEqual(["same-broker-nov"]);
    expect(filterCommissionClaims(claims, { month: "2026-11" }).map(row => row.id)).toEqual(["same-broker-nov", "other-broker-nov"]);
    expect(filterCommissionClaims(claims, { broker: "legacy:Broker B" }).map(row => row.id)).toEqual(["other-broker-nov"]);
    expect(filterCommissionClaims([...claims, claim({ id: "missing-deal-date", brokerName: "Broker A", deliveryDate: "2026-11-22", dealDate: null })], { month: "2026-11" }).map(row => row.id)).toEqual(["same-broker-nov", "other-broker-nov"]);
    expect(filterCommissionClaims([...claims, claim({ id: "missing-deal-date", brokerName: "Broker A", deliveryDate: "2026-11-22", dealDate: null })], {}).map(row => row.id)).toContain("missing-deal-date");
    const namesakes = [
      claim({ id: "mine", brokerName: "Sam", brokerUserId: "broker-a" }),
      claim({ id: "other", brokerName: "Sam", brokerUserId: "broker-b" }),
      claim({ id: "historic", brokerName: "Sam" })
    ];
    expect(filterCommissionClaims(namesakes, { broker: "user:broker-a" }).map(row => row.id)).toEqual(["mine"]);
  });
});
