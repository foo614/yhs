import { describe, expect, it } from "vitest";
import { brokerCommissionCreateBlockReason, calculateFinanceNettPrice, canAddDebtRecoveryPayment, canCorrectReconciledPayment, canReconcilePayment, canReopenPaidDailySpend, canReopenPaidSettlement, collectionCreateBlockReason, dailySpendCreateBlockReason, debtRecoveryCreateBlockReason, financeDocumentCategories, financeSaleBlockReason, financeSaleNeedsApproval, isFinanceV2, paymentCreateBlockReason, paymentForDebtRecovery, paymentReconcileBlockReason, paymentVoucherCreateBlockReason, receivableStatusLabel, settlementCreateBlockReason } from "./finance";
import type { BrokerCommission, Customer, DailySpend, DebtRecoveryCase, Owner, PaymentRecord, PaymentVoucher, SettlementReminder, VehicleLookup } from "./api";

const basePayment: PaymentRecord = {
  id: "payment-1",
  vehicleId: "vehicle-1",
  nettPrice: 58000,
  status: "Disbursed",
  bossChecked: true,
  documentsPrepared: true,
  checklistValidated: true,
  createdAt: "2026-05-30T00:00:00Z"
};

const baseSettlement: SettlementReminder = {
  id: "settlement-1",
  vehicleId: "vehicle-1",
  amount: 25000,
  deadline: "2026-06-01",
  isPaid: false
};

const baseDailySpend: DailySpend = {
  id: "spend-1",
  description: "Electric Bill",
  amount: 480,
  dueDate: "2026-06-15",
  isPaid: false
};

const vehicleLookup: VehicleLookup[] = [
  { id: "vehicle-1", plateNumber: "VPK1234", make: "Toyota", model: "Vios", stockOwner: "YSHeng", status: "Available" }
];

const customers: Customer[] = [
  { id: "customer-1", name: "Ali Tan", phone: "0123456789" }
];

const owners: Owner[] = [
  { id: "owner-1", name: "Previous Owner", phone: "0198887777" }
];

const baseBrokerCommission: BrokerCommission = {
  id: "commission-1",
  vehicleId: "vehicle-1",
  brokerName: "Ah Chong",
  amount: 1200,
  isPaid: false,
  cp58Required: false,
  cp58Prepared: false
};

const baseDebtRecovery: DebtRecoveryCase = {
  id: "debt-1",
  vehicleId: "vehicle-1",
  customerId: "customer-1",
  balanceAmount: 3200,
  status: "Open",
  followUpDate: "2026-06-01"
};

const basePaymentVoucher: PaymentVoucher = {
  id: "voucher-1",
  vehicleId: "vehicle-1",
  payeeName: "Ah Ming",
  amount: 180,
  purpose: "Outstation Pickup Allowance",
  status: "Pending",
  issuedDate: "2026-06-03",
  paymentMethod: "BankTransfer",
  sourceAccountCode: "1100-0000",
  bankChargeAmount: 0,
  accountingAccountCode: "8000-L002"
};

describe("finance workflow helpers", () => {
  it("calculates the server-aligned nett price and labels V2 receivable status plainly", () => {
    expect(calculateFinanceNettPrice({ salesPrice: 60000, interestAdditionalCharges: 500, ncdAmount: 100, windscreenCharges: 200 })).toBe(60600);
    expect(receivableStatusLabel("WaitingForApproval")).toBe("Price approval needed");
    expect(isFinanceV2({ ...basePayment, financeWorkflowVersion: 2 })).toBe(true);
    expect(isFinanceV2(basePayment)).toBe(false);
  });

  it("requires a confirmed buyer and a reason for either NCD or an adjusted total", () => {
    const input = { vehicleId: "vehicle-1", salesPrice: 60000, interestAdditionalCharges: 500, ncdAmount: 0, windscreenCharges: 200, salesAgentUserId: "sales-1" };
    expect(financeSaleBlockReason(input, vehicleLookup)).toBe("Select a vehicle with a confirmed buyer.");
    const confirmedVehicles = [{ ...vehicleLookup[0], customerId: "customer-1" }];
    expect(financeSaleBlockReason(input, confirmedVehicles)).toBeUndefined();
    expect(financeSaleBlockReason({ ...input, salesPrice: Number.NaN }, confirmedVehicles)).toBe("Complete the required sales invoice amounts.");
    expect(financeSaleBlockReason({ ...input, nettPrice: 60000 }, confirmedVehicles)).toBe("Explain the NCD or price reduction before sending it for Admin approval.");
    expect(financeSaleBlockReason({ ...input, nettPrice: 60000, nettPriceOverrideReason: "Agreed discount" }, confirmedVehicles)).toBeUndefined();
    expect(financeSaleBlockReason({ ...input, ncdAmount: 500 }, confirmedVehicles)).toBe("Explain the NCD or price reduction before sending it for Admin approval.");
    expect(financeSaleBlockReason({ ...input, ncdAmount: 500, nettPriceOverrideReason: "NCD entitlement verified" }, confirmedVehicles)).toBeUndefined();
    expect(financeSaleNeedsApproval({ ...input, ncdAmount: 500 })).toBe(true);
  });

  it("allows partial collections but blocks non-positive and over-allocated amounts", () => {
    const payment = { ...basePayment, financeWorkflowVersion: 2, balanceAmount: 50000, availableToAllocate: 40000 };
    const input = { idempotencyKey: "00000000-0000-0000-0000-000000000123", amount: 10000, method: "DownPayment" as const, financingStatus: "NotApplicable" as const, reference: "MB-1001", receivedDate: "2026-08-27" };
    expect(collectionCreateBlockReason(payment, input)).toBeUndefined();
    expect(collectionCreateBlockReason(payment, { ...input, amount: 0 })).toBe("Payment amount must be greater than zero.");
    expect(collectionCreateBlockReason(payment, { ...input, amount: 40000.01 })).toContain("cannot exceed the available balance");
    expect(collectionCreateBlockReason(payment, { ...input, reference: " " })).toBe("Enter a traceable payment reference.");
    expect(collectionCreateBlockReason(payment, { ...input, method: "BankDisbursement", financingStatus: "Disbursed" })).toBe("New bank financing must start as Pending.");
  });

  it("validates a trade-in credit against the sale and the linked seller payable", () => {
    const payment = { ...basePayment, balanceAmount: 12000, availableToAllocate: 8000 };
    const input = { idempotencyKey: "trade-credit", amount: 6500, method: "TradeInCredit" as const, tradeInVehicleId: "old-car", salesAccountingBook: "YSHengAuto" as const, purchaseAccountingBook: "YSHengAuto" as const, financingStatus: "NotApplicable" as const, reference: "AG-120", receivedDate: "2026-12-06" };
    const option = { tradeInVehicleId: "old-car", plateNumber: "ABC123", purchaseInvoiceId: "pi", purchaseInvoiceNumber: "PI-1", sellerPayableAmount: 9000, availableAmount: 6500 };

    expect(collectionCreateBlockReason(payment, input, option)).toBeUndefined();
    expect(collectionCreateBlockReason(payment, { ...input, amount: 6500.01 }, option)).toBeDefined();
    expect(collectionCreateBlockReason(payment, { ...input, amount: 8000.01 }, { ...option, availableAmount: 9000 })).toBeDefined();
    expect(collectionCreateBlockReason(payment, { ...input, tradeInVehicleId: "other-car" }, option)).toBeDefined();
    expect(collectionCreateBlockReason(payment, { ...input, purchaseAccountingBook: "YSHengAutomotive" }, option)).toBeUndefined();
    expect(collectionCreateBlockReason(payment, { ...input, purchaseAccountingBook: undefined }, option)).toBeDefined();
    expect(collectionCreateBlockReason(payment, input)).toBeDefined();
  });

  it("only uses the explicitly linked eligible invoice for debt payment entry", () => {
    const debt = { ...baseDebtRecovery, paymentRecordId: basePayment.id };
    const invoice = {
      id: "invoice-1", invoiceNumber: "INV-1", invoiceDate: "2026-05-30",
      paymentRecordId: basePayment.id, vehicleId: debt.vehicleId, customerId: debt.customerId,
      amount: basePayment.nettPrice, salesPrice: basePayment.nettPrice, interestAdditionalCharges: 0,
      ncdAmount: 0, windscreenCharges: 0, contentMimeType: "application/pdf", createdBy: "finance-1", createdAt: basePayment.createdAt
    };
    const payment: PaymentRecord = {
      ...basePayment, invoice, customerId: debt.customerId, financeWorkflowVersion: 2,
      availableToAllocate: 700, receivableStatus: "PartiallyPaid"
    };
    const payments = new Map([[payment.id, payment]]);
    expect(paymentForDebtRecovery(debt, payments)).toBe(payment);
    expect(paymentForDebtRecovery(baseDebtRecovery, payments)).toBeUndefined();
    expect(paymentForDebtRecovery({ ...debt, customerId: "different-buyer" }, payments)).toBeUndefined();
    expect(paymentForDebtRecovery(debt, new Map([[payment.id, { ...payment, financeWorkflowVersion: 3 }]]))).toBeUndefined();
    for (const badInvoice of [{ ...invoice, amount: invoice.amount - 1 }, { ...invoice, createdAt: "2999-01-01T00:00:00Z" }]) {
      expect(paymentForDebtRecovery(debt, new Map([[payment.id, { ...payment, invoice: badInvoice }]]))).toBeUndefined();
    }
    expect(canAddDebtRecoveryPayment(debt, payment)).toBe(true);
    expect(canAddDebtRecoveryPayment({ ...debt, status: "Closed" }, payment)).toBe(false);
    expect(canAddDebtRecoveryPayment({ ...debt, balanceAmount: 0 }, payment)).toBe(false);
    expect(canAddDebtRecoveryPayment(debt, { ...payment, availableToAllocate: 0 })).toBe(false);
  });

  it("allows reconciliation only when receipt and invoice references are present", () => {
    expect(canReconcilePayment({
      ...basePayment,
      receiptNumber: "RCPT-1001",
      invoiceNumber: "INV-1001"
    }, [])).toBe(true);

    expect(canReconcilePayment({ ...basePayment, receiptNumber: " ", invoiceNumber: "INV-1001" })).toBe(false);
    expect(canReconcilePayment({ ...basePayment, receiptNumber: "RCPT-1001", invoiceNumber: "" })).toBe(false);
  });

  it("explains why a payment cannot be reconciled", () => {
    expect(paymentReconcileBlockReason({ ...basePayment, receiptNumber: "", invoiceNumber: "" })).toBe("Receipt and invoice are required before reconciliation.");
    expect(paymentReconcileBlockReason({ ...basePayment, receiptNumber: "RCPT-1001", invoiceNumber: "INV-1001" }, [])).toBeUndefined();
    expect(paymentReconcileBlockReason({ ...basePayment, status: "Reconciled" })).toBe("Payment is already reconciled.");
  });

  it("requires boss check before reconciliation", () => {
    const payment = { ...basePayment, receiptNumber: "RCPT-1001", invoiceNumber: "INV-1001", bossChecked: false };

    expect(canReconcilePayment(payment)).toBe(false);
    expect(paymentReconcileBlockReason(payment)).toBe("Management review is required before reconciliation.");
  });

  it("requires finance checklist steps before reconciliation", () => {
    const base = { ...basePayment, receiptNumber: "RCPT-1001", invoiceNumber: "INV-1001" };

    expect(paymentReconcileBlockReason({ ...base, documentsPrepared: false })).toBe("Finance documents must be prepared before reconciliation.");
    expect(paymentReconcileBlockReason({ ...base, checklistValidated: false })).toBe("Finance checklist must be validated before reconciliation.");
  });

  it("blocks reconciliation when receipt or invoice references already exist", () => {
    const existing: PaymentRecord[] = [
      {
        ...basePayment,
        id: "payment-2",
        status: "Reconciled",
        receiptNumber: "RCPT-1001",
        invoiceNumber: "INV-1001"
      }
    ];

    const duplicate = {
      ...basePayment,
      receiptNumber: " rcpt-1001 ",
      invoiceNumber: " inv-1001 "
    };

    expect(canReconcilePayment(duplicate, existing)).toBe(false);
    expect(paymentReconcileBlockReason(duplicate, existing)).toBe("Receipt or invoice is already used by another payment.");
  });

  it("blocks creating a payment with duplicate receipt or invoice references", () => {
    const existing: PaymentRecord[] = [
      {
        ...basePayment,
        id: "payment-2",
        status: "Reconciled",
        receiptNumber: "RCPT-1001",
        invoiceNumber: "INV-1001"
      }
    ];

    expect(paymentCreateBlockReason({
      ...basePayment,
      id: "payment-new",
      status: "Reconciled",
      receiptNumber: " rcpt-1001 ",
      invoiceNumber: " inv-1001 "
    }, existing)).toBe("Receipt or invoice is already used by another payment.");

    expect(paymentCreateBlockReason({
      ...basePayment,
      id: "payment-new",
      status: "Disbursed",
      receiptNumber: " rcpt-1001 ",
      invoiceNumber: " inv-1001 "
    }, existing)).toBe("Receipt or invoice is already used by another payment.");
  });

  it("does not treat missing receipt and invoice references as duplicates", () => {
    const existing: PaymentRecord[] = [
      {
        ...basePayment,
        id: "payment-2",
        receiptNumber: undefined,
        invoiceNumber: undefined
      }
    ];

    expect(paymentCreateBlockReason({
      ...basePayment,
      id: "payment-new",
      receiptNumber: undefined,
      invoiceNumber: undefined
    }, existing)).toBeUndefined();
  });

  it("blocks creating a payment with non-positive nett price", () => {
    expect(paymentCreateBlockReason({ ...basePayment, nettPrice: 0 })).toBe("Payment nett price must be greater than zero.");
    expect(paymentCreateBlockReason({ ...basePayment, nettPrice: -1 })).toBe("Payment nett price must be greater than zero.");
    expect(paymentCreateBlockReason(basePayment)).toBeUndefined();
  });

  it("blocks negative invoice detail amounts", () => {
    expect(paymentCreateBlockReason({ ...basePayment, salesPrice: -1 })).toBe("Payment sales price cannot be negative.");
    expect(paymentCreateBlockReason({ ...basePayment, interestAdditionalCharges: -1 })).toBe("Interest and additional charges cannot be negative.");
    expect(paymentCreateBlockReason({ ...basePayment, ncdAmount: -1 })).toBe("NCD amount cannot be negative.");
    expect(paymentCreateBlockReason({ ...basePayment, windscreenCharges: -1 })).toBe("Windscreen charges cannot be negative.");
  });

  it("allows correction only after payment has been reconciled", () => {
    expect(canCorrectReconciledPayment({ ...basePayment, status: "Reconciled" })).toBe(true);
    expect(canCorrectReconciledPayment({ ...basePayment, status: "Disbursed" })).toBe(false);
    expect(canCorrectReconciledPayment({ ...basePayment, status: "Pending" })).toBe(false);
  });

  it("blocks settlement reminder creation with missing deadline or non-positive amount", () => {
    expect(settlementCreateBlockReason({ ...baseSettlement, amount: 0 })).toBe("Settlement amount must be greater than zero.");
    expect(settlementCreateBlockReason({ ...baseSettlement, deadline: " " })).toBe("Settlement deadline is required.");
    expect(settlementCreateBlockReason(baseSettlement)).toBeUndefined();
  });

  it("blocks settlement reminder creation with an unknown owner link", () => {
    expect(settlementCreateBlockReason({ ...baseSettlement, ownerId: "missing-owner" }, owners)).toBe("Settlement owner must reference an existing previous owner.");
    expect(settlementCreateBlockReason({ ...baseSettlement, ownerId: "owner-1" }, owners)).toBeUndefined();
  });

  it("allows reopening only after a settlement has been marked paid", () => {
    expect(canReopenPaidSettlement({ ...baseSettlement, isPaid: true })).toBe(true);
    expect(canReopenPaidSettlement({ ...baseSettlement, isPaid: false })).toBe(false);
  });

  it("blocks daily spend creation with missing description, amount, or due date", () => {
    expect(dailySpendCreateBlockReason({ ...baseDailySpend, description: " " })).toBe("Daily spend description is required.");
    expect(dailySpendCreateBlockReason({ ...baseDailySpend, amount: 0 })).toBe("Daily spend amount must be greater than zero.");
    expect(dailySpendCreateBlockReason({ ...baseDailySpend, dueDate: " " })).toBe("Daily spend due date is required.");
    expect(dailySpendCreateBlockReason(baseDailySpend)).toBeUndefined();
  });

  it("allows reopening only after a daily spend has been marked paid", () => {
    expect(canReopenPaidDailySpend({ ...baseDailySpend, isPaid: true })).toBe(true);
    expect(canReopenPaidDailySpend({ ...baseDailySpend, isPaid: false })).toBe(false);
  });

  it("blocks broker commission creation with missing vehicle, broker, or amount", () => {
    expect(brokerCommissionCreateBlockReason({ ...baseBrokerCommission, vehicleId: "missing" }, vehicleLookup)).toBe("Broker commission must be linked to an existing car plate.");
    expect(brokerCommissionCreateBlockReason({ ...baseBrokerCommission, brokerName: " " }, vehicleLookup)).toBe("Broker name is required.");
    expect(brokerCommissionCreateBlockReason({ ...baseBrokerCommission, amount: 0 }, vehicleLookup)).toBe("Broker commission amount must be greater than zero.");
    expect(brokerCommissionCreateBlockReason({ ...baseBrokerCommission, cp58Prepared: true }, vehicleLookup)).toBe("CP58 cannot be marked prepared unless CP58 is required.");
    expect(brokerCommissionCreateBlockReason(baseBrokerCommission, vehicleLookup)).toBeUndefined();
    expect(brokerCommissionCreateBlockReason({ ...baseBrokerCommission, cp58Required: true, cp58Prepared: true }, vehicleLookup)).toBeUndefined();
  });

  it("blocks debt recovery creation with missing vehicle, customer, balance, or follow-up date", () => {
    expect(debtRecoveryCreateBlockReason({ ...baseDebtRecovery, vehicleId: "missing" }, vehicleLookup, customers)).toBe("Debt recovery case must be linked to an existing car plate.");
    expect(debtRecoveryCreateBlockReason({ ...baseDebtRecovery, customerId: "missing" }, vehicleLookup, customers)).toBe("Debt recovery case must be linked to an existing customer.");
    expect(debtRecoveryCreateBlockReason({ ...baseDebtRecovery, balanceAmount: 0 }, vehicleLookup, customers)).toBe("Debt recovery balance amount must be greater than zero.");
    expect(debtRecoveryCreateBlockReason({ ...baseDebtRecovery, followUpDate: " " }, vehicleLookup, customers)).toBe("Debt recovery follow-up date is required.");
    expect(debtRecoveryCreateBlockReason(baseDebtRecovery, vehicleLookup, customers)).toBeUndefined();
  });

  it("blocks payment voucher creation with missing vehicle, payee, amount, purpose, or issued date", () => {
    expect(paymentVoucherCreateBlockReason({ ...basePaymentVoucher, vehicleId: "missing" }, vehicleLookup)).toBe("Payment voucher must be linked to an existing car plate.");
    expect(paymentVoucherCreateBlockReason({ ...basePaymentVoucher, payeeName: " " }, vehicleLookup)).toBe("Payment voucher payee is required.");
    expect(paymentVoucherCreateBlockReason({ ...basePaymentVoucher, amount: 0 }, vehicleLookup)).toBe("Payment voucher amount must be greater than zero.");
    expect(paymentVoucherCreateBlockReason({ ...basePaymentVoucher, purpose: " " }, vehicleLookup)).toBe("Payment voucher purpose is required.");
    expect(paymentVoucherCreateBlockReason({ ...basePaymentVoucher, issuedDate: " " }, vehicleLookup)).toBe("Payment voucher issued date is required.");
    expect(paymentVoucherCreateBlockReason(basePaymentVoucher, vehicleLookup)).toBeUndefined();
  });

  it("limits finance uploads to receipt and invoice documents", () => {
    expect(financeDocumentCategories).toEqual(["PaymentReceipt", "PaymentInvoice"]);
  });
});
