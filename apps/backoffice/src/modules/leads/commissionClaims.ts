import type { BrokerCommission, CommissionClaimStatus, SalesCommissionClaim, SalesCommissionClaimVehicle } from "../../api";

export function commissionClaimStatusLabel(status: CommissionClaimStatus) {
  return {
    Submitted: "Submitted / 已提交",
    Approved: "Approved / 已批准",
    Paid: "Paid / 已付款"
  }[status];
}

export function commissionClaimStatusColor(status: CommissionClaimStatus) {
  return status === "Paid" ? "green" : status === "Approved" ? "blue" : "orange";
}

export function brokerCommissionStatus(commission: Pick<BrokerCommission, "approvalStatus" | "isPaid">) {
  return commission.approvalStatus ?? (commission.isPaid ? "Paid" : "Unpaid");
}

export function isCommissionFinanciallyEffective(commission: Pick<BrokerCommission, "approvalStatus">) {
  return commission.approvalStatus == null || commission.approvalStatus === "Approved" || commission.approvalStatus === "Paid";
}

export function isCommissionUnpaid(commission: Pick<BrokerCommission, "approvalStatus" | "isPaid">) {
  return !commission.isPaid && (commission.approvalStatus == null || commission.approvalStatus === "Approved");
}

type CommissionBroker = { brokerUserId?: string | null; brokerName?: string | null };

export function commissionBrokerKey(commission: CommissionBroker) {
  return commission.brokerUserId ? `user:${commission.brokerUserId}` : `legacy:${commission.brokerName ?? ""}`;
}

export function filterCommissionClaims<T extends CommissionBroker & { dealDate?: string | null }>(
  commissions: readonly T[],
  filters: { month?: string; broker?: string }
) {
  return commissions.filter(commission =>
    (!filters.month || commission.dealDate?.slice(0, 7) === filters.month)
    && (!filters.broker || commissionBrokerKey(commission) === filters.broker)
  );
}

export function commissionClaimBlockReason(
  input: Pick<SalesCommissionClaim, "vehicleId" | "deliveryDate" | "amount">,
  vehicles: readonly SalesCommissionClaimVehicle[]
) {
  if (!vehicles.some(vehicle => vehicle.vehicleId === input.vehicleId)) return "Choose an assigned vehicle / 请选择已分配车辆";
  if (!input.deliveryDate) return "Delivery date is required / 必须填写交车日期";
  if (!Number.isFinite(input.amount) || input.amount <= 0) return "Requested amount must be greater than zero / 申请金额必须大于零";
  if (input.amount > 10_000_000) return "Maximum requested amount is RM10,000,000 / 申请金额上限为 RM10,000,000";
  if (Number(input.amount.toFixed(2)) !== input.amount) return "Requested amount cannot have more than two decimal places / 申请金额最多两位小数";
  return undefined;
}

export function commissionClaimMonthlyTotals(claims: readonly SalesCommissionClaim[]) {
  return Object.entries(claims.reduce<Record<string, number>>((totals, claim) => {
    const month = claim.dealDate?.slice(0, 7);
    if (!month) return totals;
    totals[month] = (totals[month] ?? 0) + Math.round(claim.amount * 100);
    return totals;
  }, {})).sort(([left], [right]) => right.localeCompare(left)).map(([month, cents]) => ({ month, amount: cents / 100 }));
}

export function canApproveCommissionClaim(status: CommissionClaimStatus, isBossAdmin: boolean) {
  return isBossAdmin && status === "Submitted";
}

export function canPayCommissionClaim(status: CommissionClaimStatus, canPay: boolean) {
  return canPay && status === "Approved";
}
