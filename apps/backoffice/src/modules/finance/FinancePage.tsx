import { BookingDeposits } from "./BookingDeposits";
import { getSalesBankStatuses, type SalesBankStatus } from "../../api";
import { canAddInvoicePayment, settledInvoiceHidden } from "./financeList";
import { BankInvoices } from "./BankInvoices";
import { FieldHelp, fieldTooltip } from "../shared/FieldHelp";
import { BusinessDialog } from "../shared/BusinessDialog";
import { dialogWidths } from "../shared/dialogSizing";
import { DebtReceivableFields } from "./DebtReceivableFields";
import { BankSettlementPanel } from "./BankSettlementPanel";
import { formatDisplayDateTime } from "../../dateDisplay";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { ProCard } from "@ant-design/pro-components";
import { Alert, Badge, Button, Checkbox, Collapse, DatePicker, Descriptions, Dropdown, Empty, Form, Input, InputNumber, Modal, Pagination, Select, Space, Tag, Tooltip, Typography, Upload, message } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import type { ColumnsType } from "antd/es/table";
import type { TablePaginationConfig } from "antd/es/table/interface";
import { ResponsiveSectionTabs } from "../shared/ResponsiveSectionTabs";
import { CashCustodyPage } from "./CashCustodyPage";
import { CollectionAgeingRecordsPanel } from "./CollectionAgeingRecordsPanel";
import { FinanceListNotice } from "./FinanceListNotice";
import { FINANCE_LIST_PAGE_SIZE, filterFinanceRows, filterFinanceRowsByFields, financeEmptyText, financePageFor, financeStatusLabel, pageFinanceRows } from "./financeList";
import { singaporeTodayIsoDate, type DashboardDrilldown } from "../../dashboard";
import { DocumentPreviewButton } from "../shared/DocumentPreviewButton";
import { SecureDocumentEvidence } from "../shared/SecureDocumentEvidence";
import { OperationsProTable } from "../shared/OperationsProTable";
import { newestRecordsFirst } from "../../recordDates";
import { OwnerPurchaseInvoiceDetails } from "../vehicles/OwnerPurchaseInvoiceDetails";
import { brokerCommissionStatus, canApproveCommissionClaim, canPayCommissionClaim, commissionBrokerKey, commissionClaimStatusColor, filterCommissionClaims, isCommissionUnpaid } from "../leads/commissionClaims";
import { formatMoney, formatMoneyInput, parseMoneyInput } from "../../money";
import { settlementTotals } from "../../settlements";
import {
  brokerCommissionCreateBlockReason,
  calculateFinanceNettPrice,
  canAddDebtRecoveryPayment,
  canReconcilePayment,
  canReopenPaidDailySpend,
  collectionCreateBlockReason,
  dailySpendCreateBlockReason,
  debtRecoveryCreateBlockReason,
  financeSaleBlockReason,
  financeSaleNeedsApproval,
  isFinanceV2,
  paymentCreateBlockReason,
  paymentForDebtRecovery,
  paymentReconcileBlockReason,
  paymentVoucherCreateBlockReason,
  receivableStatusColor,
  receivableStatusLabel
} from "../../finance";
import {
  customerSelectLabel,
  confirmDeliveryAccountingCharge,
  confirmPurchaseInvoiceAccounting,
  collectionOfficialReceiptContentUrl,
  financeInvoiceContentUrl,
  getProtectedFileContent,
  getDeliveryAccountingCharges,
  getTradeInCreditOptions,
  getDeliveryInvoiceUpdateRequests,
  getPurchaseInvoicesStrict,
  approveBrokerCommission,
  getBrokerCommissionMonthly,
  getSalesAgents,
  getVehicleDocumentsStrict,
  humanizeApiError,
  payBrokerCommission,
  updateBrokerCommissionMetadata,
  paymentVoucherPdfUrl,
  resolveDeliveryInvoiceUpdate,
  type BrokerCommission,
  type CommissionMonthlySummary,
  type CashHandover,
  type CashHandoverPaymentLookup,
  type FinanceRegisterKey,
  type FinanceRegisterLoadState,
  type CollectionCreateInput,
  type CollectionMethod,
  type CollectionTransaction,
  type CurrentUser,
  type Customer,
  type DailySpend,
  type DebtRecoveryCase,
  type DeliveryAccountingCharge,
  type DeliveryInvoiceUpdateRequestItem,
  type DocumentCategory,
  type DocumentUploadOwner,
  type FinanceSaleInput,
  type FinancingStatus,
  type InspectionCompany,
  type LoanApplication,
  type Owner,
  type PaymentRecord,
  type PaymentVoucher,
  type PurchaseInvoice,
  type SettlementDraft,
  type SettlementCreateInput,
  type SettlementUpdateInput,
  type SettlementStatusInput,
  type SettlementReminder,
  type StaffUser,
  type TradeInCreditOption,
  type VehicleDocument,
  type VehicleLookup
} from "../../api";

export function dailySpendMatchesDashboardAttention(spend: Pick<DailySpend, "isPaid" | "dueDate">, attention: DashboardDrilldown["attention"], today = singaporeTodayIsoDate()) {
  if (attention === "open") return !spend.isPaid;
  if (attention === "due") return !spend.isPaid && spend.dueDate <= today;
  if (attention === "dueSoon") return !spend.isPaid && spend.dueDate > today && spend.dueDate <= addCalendarDays(today, 10);
  return true;
}

export function settlementMatchesDashboardAttention(settlement: Pick<SettlementReminder, "isPaid" | "deadline" | "direction">, attention: DashboardDrilldown["attention"], today = singaporeTodayIsoDate()) {
  if ((attention === "due" || attention === "dueSoon") && settlement.direction === "InternalOffset") return false;
  if (attention === "open") return !settlement.isPaid;
  if (attention === "due") return !settlement.isPaid && settlement.deadline <= today;
  return true;
}

function commissionPriceDifference(row: Pick<BrokerCommission, "bossSellingPrice" | "actualDealPrice">) {
  return row.bossSellingPrice != null && row.actualDealPrice != null
    ? row.actualDealPrice - row.bossSellingPrice
    : null;
}

function formatOptionalCommissionMoney(value: number | null | undefined) {
  return value == null ? "—" : formatMoney(value);
}

export function financeInvoiceVehicleDefaults(vehicle: Pick<VehicleLookup, "sellingPrice" | "additionalCharges">) {
  return {
    salesPrice: vehicle.sellingPrice ?? 0,
    interestAdditionalCharges: vehicle.additionalCharges ?? 0,
    ncdAmount: 0,
    windscreenCharges: 0,
    nettPrice: undefined,
    nettPriceOverrideReason: undefined
  };
}

export function financeSaleInputFromForm(values: FinanceSaleInput, vehicles: VehicleLookup[], adjustInvoicePrice: boolean): FinanceSaleInput {
  const selectedVehicle = vehicles.find((vehicle) => vehicle.id === values.vehicleId);
  const input: FinanceSaleInput = {
    vehicleId: values.vehicleId,
    salesAgentUserId: values.salesAgentUserId,
    loanBankReference: values.loanBankReference?.trim() || undefined,
    salesPrice: Number(selectedVehicle?.sellingPrice ?? Number.NaN),
    interestAdditionalCharges: Number(values.interestAdditionalCharges ?? 0),
    ncdAmount: Number(values.ncdAmount ?? 0),
    windscreenCharges: Number(values.windscreenCharges ?? 0),
    insurancePaidOnBehalfAmount: Number(values.insurancePaidOnBehalfAmount ?? 0),
    roadTaxPaidOnBehalfAmount: Number(values.roadTaxPaidOnBehalfAmount ?? 0),
    advancePaidOnBehalfAmount: Number(values.advancePaidOnBehalfAmount ?? 0),
    ...(adjustInvoicePrice ? { nettPrice: Number(values.nettPrice ?? 0) } : {})
  };

  if (financeSaleNeedsApproval(input)) {
    input.nettPriceOverrideReason = values.nettPriceOverrideReason?.trim() || undefined;
  }
  return input;
}

export function paymentFromEditableDetails(currentPayment: PaymentRecord, values: Partial<PaymentRecord>): PaymentRecord {
  return {
    ...currentPayment,
    vehicleId: currentPayment.vehicleId,
    status: values.status ?? currentPayment.status,
    receiptNumber: values.receiptNumber?.trim() || undefined,
    invoiceNumber: values.invoiceNumber?.trim() || undefined,
    documentsPrepared: values.documentsPrepared ?? currentPayment.documentsPrepared,
    checklistValidated: values.checklistValidated ?? currentPayment.checklistValidated,
    nettPrice: currentPayment.nettPrice,
    salesPrice: currentPayment.salesPrice,
    interestAdditionalCharges: currentPayment.interestAdditionalCharges,
    ncdAmount: currentPayment.ncdAmount,
    windscreenCharges: currentPayment.windscreenCharges,
    bankName: values.bankName?.trim() || undefined,
    bankFollowUpDate: values.bankFollowUpDate?.trim() || undefined
  };
}

export function canPrepareFinanceInvoice(paymentLoadError: string | null, vehiclePriceLoadError: string | null, eligibleVehicleCount: number) {
  return !paymentLoadError && !vehiclePriceLoadError && eligibleVehicleCount > 0;
}

export function financeApprovedBuyerVehicles(vehicles: VehicleLookup[]) {
  return vehicles.filter((vehicle) => Boolean(vehicle.customerId) && Number.isFinite(vehicle.sellingPrice) && Number(vehicle.sellingPrice) > 0);
}

export function settlementDraftForVehicle(drafts: SettlementDraft[], vehicleId: string) {
  const draft = drafts.find((item) => item.vehicleId === vehicleId);
  return {
    ownerId: draft?.ownerId,
    expectedPurchasePrice: Number(draft?.purchasePrice ?? 0),
    bankDebtAmount: 0
  };
}

export function createUnpaidDailySpend(id: string, description: string, amount: number, dueDate: string): DailySpend {
  return { id, description, amount, dueDate, isPaid: false };
}

export function payDailySpend(spend: DailySpend): DailySpend {
  return { ...spend, isPaid: true };
}

export function financeInvoiceSubmitLabel() {
  return "Review invoice";
}

export function financeInvoiceReviewAmounts(input: FinanceSaleInput) {
  const additionalCharges = Number(input.interestAdditionalCharges ?? 0)
    + Number(input.windscreenCharges ?? 0)
    + Number(input.insurancePaidOnBehalfAmount ?? 0)
    + Number(input.roadTaxPaidOnBehalfAmount ?? 0)
    + Number(input.advancePaidOnBehalfAmount ?? 0);
  const calculatedTotal = calculateFinanceNettPrice(input);
  const finalTotal = input.nettPrice ?? calculatedTotal;

  return {
    additionalCharges,
    calculatedTotal,
    finalTotal,
    variance: finalTotal - calculatedTotal
  };
}

export function FinanceInvoiceReviewSummary({ input, vehicle, customerName }: {
  input: FinanceSaleInput;
  vehicle?: Pick<VehicleLookup, "plateNumber">;
  customerName: string;
}) {
  const { additionalCharges, calculatedTotal, finalTotal, variance } = financeInvoiceReviewAmounts(input);
  const hasVariance = Math.round(variance * 100) !== 0;
  const approvalRequired = financeSaleNeedsApproval(input);
  const signedVariance = variance > 0
    ? `+${formatMoney(variance)}`
    : variance < 0 ? `-${formatMoney(Math.abs(variance))}` : formatMoney(0);

  return (
    <div className="financeInvoiceReview">
      <dl className="financeInvoiceReviewIdentity">
        <div className="financeInvoiceReviewIdentityRow">
          <dt>Customer / 客户</dt>
          <dd>{customerName}</dd>
        </div>
        <div className="financeInvoiceReviewIdentityRow">
          <dt>Car plate / 车牌</dt>
          <dd>{vehicle?.plateNumber ?? "Unknown"}</dd>
        </div>
      </dl>
      <dl className="financeInvoiceReviewAmounts">
        <div className="financeInvoiceReviewAmountRow">
          <dt>Selling price / 售价</dt>
          <dd>{formatMoney(input.salesPrice)}</dd>
        </div>
        <div className="financeInvoiceReviewAmountRow">
          <dt>Additional charges / 附加费用</dt>
          <dd>{formatMoney(additionalCharges)}</dd>
        </div>
        <div className="financeInvoiceReviewAmountRow">
          <dt>Deductions / 扣减</dt>
          <dd>{formatMoney(input.ncdAmount)}</dd>
        </div>
        {hasVariance && <div className="financeInvoiceReviewAmountRow">
          <dt>Price adjustment / 价格调整</dt>
          <dd>{signedVariance}</dd>
        </div>}
        {hasVariance && <div className="financeInvoiceReviewAmountRow">
          <dt>Calculated total / 计算总额</dt>
          <dd>{formatMoney(calculatedTotal)}</dd>
        </div>}
        <div className="financeInvoiceReviewAmountRow financeInvoiceReviewFinalRow">
          <dt>Final total / 最终总额</dt>
          <dd><Typography.Text strong>{formatMoney(finalTotal)}</Typography.Text></dd>
        </div>
      </dl>
      {approvalRequired && <Alert
        type="warning"
        showIcon
        message="Approval required before issuing the invoice"
        description="A different Admin user must review and approve this NCD or adjusted total. No invoice is issued until approval is complete."
      />}
    </div>
  );
}

export function financeRequesterLabel(requestedBy?: string, currentUserId?: string) {
  if (!requestedBy) return "-";
  return requestedBy === currentUserId ? "You" : "Finance staff";
}

export function paymentCollectionEvidence(documents: VehicleDocument[], paymentId: string, collectionId: string) {
  return documents.filter((document) => document.paymentRecordId === paymentId && document.collectionTransactionId === collectionId);
}

export function financeHistoryDateTime(value?: string) {
  if (value && !dayjs(value).isValid()) return value;
  return formatDisplayDateTime(value);
}

export function financePaymentNeedsAdjustmentApproval(payment: Pick<PaymentRecord, "ncdAmount" | "nettPriceVariance">) {
  return Number(payment.ncdAmount ?? 0) > 0 || Number(payment.nettPriceVariance ?? 0) !== 0;
}

export function FinancePriceAdjustmentSummary({ payment }: {
  payment: Pick<PaymentRecord, "ncdAmount" | "nettPrice" | "calculatedNettPrice" | "nettPriceVariance" | "nettPriceOverrideReason">;
}) {
  const storedVariance = Number(payment.nettPriceVariance ?? 0);
  const calculatedTotal = Number(payment.calculatedNettPrice ?? (payment.nettPrice - storedVariance));
  const variance = Number(payment.nettPriceVariance ?? (payment.nettPrice - calculatedTotal));
  const signedVariance = variance > 0
    ? `+${formatMoney(variance)}`
    : variance < 0 ? `-${formatMoney(Math.abs(variance))}` : formatMoney(0);

  return (
    <Descriptions size="small" column={1}>
      <Descriptions.Item label="NCD deduction">{formatMoney(Number(payment.ncdAmount ?? 0))}</Descriptions.Item>
      <Descriptions.Item label="Calculated total">{formatMoney(calculatedTotal)}</Descriptions.Item>
      <Descriptions.Item label="Agreed sales invoice total">{formatMoney(payment.nettPrice)}</Descriptions.Item>
      <Descriptions.Item label="Variance">{signedVariance}</Descriptions.Item>
      <Descriptions.Item label="Reason">{payment.nettPriceOverrideReason ?? "-"}</Descriptions.Item>
    </Descriptions>
  );
}

export function canApproveFinanceAdjustment(payment: Pick<PaymentRecord, "nettPriceOverrideRequestedBy">, currentUser: CurrentUser | null) {
  return Boolean(currentUser?.roles.includes("BossAdmin")) && payment.nettPriceOverrideRequestedBy !== currentUser?.id;
}

export function financeSearchCopy(tab: string) {
  switch (tab) {
    case "settlements":
      return { placeholder: "Search plate, owner or deadline", ariaLabel: "Search settlements by plate, owner, or deadline" };
    case "commissions":
      return { placeholder: "Search plate or broker", ariaLabel: "Search broker commissions by plate or broker" };
    case "debt":
      return { placeholder: "Search plate", ariaLabel: "Search debt recovery by plate" };
    case "vouchers":
      return { placeholder: "Search plate, payee, purpose or notes", ariaLabel: "Search payment vouchers by plate, payee, purpose, date, or notes" };
    case "daily":
      return { placeholder: "Search description or due date", ariaLabel: "Search daily spend by description or due date" };
    default:
      return { placeholder: "Search plate", ariaLabel: "Search sales invoices and collections by plate" };
  }
}

type FinanceDataKey = FinanceRegisterKey | "payments" | "settlements" | "purchaseInvoices" | "deliveryAccounting" | "vehiclePrices";

type CollectionFormValues = Omit<CollectionCreateInput, "receivedDate" | "idempotencyKey"> & { receivedDate?: Dayjs };

export function InvoiceUpdateRequestQueue({
  requests,
  loading,
  error,
  resolvingId,
  onRetry,
  onResolve
}: {
  requests: DeliveryInvoiceUpdateRequestItem[];
  loading: boolean;
  error?: string;
  resolvingId?: string;
  onRetry: () => void;
  onResolve: (requestItem: DeliveryInvoiceUpdateRequestItem) => void;
}) {
  return (
    <ProCard
      title="Delivery invoice update requests / 交车发票更新"
      extra={<Tag color={!error && requests.length > 0 ? "orange" : "default"}>{error ? "Unavailable" : loading ? "Loading" : `${requests.length} open`}</Tag>}
      loading={loading}
      className={`financeInvoiceRequestQueue${!loading && !error && requests.length === 0 ? " financeInvoiceRequestQueueEmpty" : ""}`}
    >
      {error ? <Alert type="error" showIcon message={error} action={<Button onClick={onRetry}>Try again</Button>} />
        : requests.length === 0 ? <Typography.Text type="secondary">No open delivery invoice requests.</Typography.Text>
          : <div className="financeInvoiceRequestList">
            {newestRecordsFirst(requests, (requestItem) => requestItem.requestedAt).map((requestItem) => (
              <article key={requestItem.id} className="financeInvoiceRequestItem">
                <div>
                  <Space size={6} wrap>
                    <Typography.Text strong>{requestItem.plateNumber}</Typography.Text>
                    <Typography.Text type="secondary">{requestItem.vehicleLabel}</Typography.Text>
                  </Space>
                  <Typography.Text>{requestItem.customerName}</Typography.Text>
                  <Typography.Text className="financeInvoiceRequestReason">Requested: {requestItem.requestReason}</Typography.Text>
                  <Typography.Text type="secondary">{String(requestItem.requestedAt).replace("T", " ").slice(0, 16)}</Typography.Text>
                </div>
                <Button
                  type="primary"
                  loading={resolvingId === requestItem.id}
                  disabled={Boolean(resolvingId && resolvingId !== requestItem.id)}
                  onClick={() => onResolve(requestItem)}
                >Picked up</Button>
              </article>
            ))}
          </div>}
    </ProCard>
  );
}

export function PurchaseInvoiceConfirmationError({ error, onClose }: { error?: string; onClose: () => void }) {
  if (!error) return null;

  return <Alert role="alert" type="error" showIcon closable message={error} onClose={onClose} />;
}

export function FinancePage({
  initialPaymentId, initialBankInvoiceId,
  vehicles,
  customers,
  loans,
  owners,
  payments,
  paymentLoadError,
  paymentRefreshing,
  financeVehicleOptionLoadError,
  financeVehicleOptionRefreshing,
  settlements,
  settlementDrafts,
  settlementLoadError,
  settlementRefreshing = false,
  onRetrySettlements,
  dailySpends,
  brokerCommissions,
  debtRecoveries,
  paymentVouchers,
  registerLoadState,
  onRetryRegister,
  currentUser,
  dashboardFocus,
  onClearDashboardFocus,
  onRetryPayments,
  onRetryFinanceVehicleOptions,
  cashHandovers,
  cashHandoverPaymentLookup,
  cashCustodyLoadError,
  cashCustodyRefreshing = false,
  onRetryCashCustody,
  onCreate,
  onUpdate,
  onApproveManagementReview,
  onCreateFinanceSale,
  onApproveNettPriceOverride,
  onIssueInvoice,
  onCreateCollection,
  onUpdateCollectionFinancingStatus,
  onReconcileCollection,
  onReverseCollection,
  onOpenCustomer,
  onCreateSettlement,
  onUpdateSettlement,
  onUpdateSettlementStatus,
  onCreateDailySpend,
  onUpdateDailySpend,
  onUpdateBrokerCommission,
  onCreateDebtRecovery,
  onUpdateDebtRecovery,
  onCreatePaymentVoucher,
  onUpdatePaymentVoucher,
  onApprovePaymentVoucher,
  onMarkPaymentVoucherPaid,
  onClassifyVoucherSellerPayment,
  onExportPayments,
  onExportAutoCount,
  onUploadDocument,
  onCreateCashHandover,
  onRequestCashHandover,
  onRecordCashHandover,
  onAcceptCashHandover,
  onRejectCashHandover
}: {
  initialPaymentId?: string;
  initialBankInvoiceId?: string;
  vehicles: VehicleLookup[];
  customers: Customer[];
  loans: LoanApplication[];
  owners: Owner[];
  payments: PaymentRecord[];
  paymentLoadError: string | null;
  paymentRefreshing: boolean;
  financeVehicleOptionLoadError: string | null;
  financeVehicleOptionRefreshing: boolean;
  settlements: SettlementReminder[];
  settlementDrafts: SettlementDraft[];
  settlementLoadError?: string | null;
  settlementRefreshing?: boolean;
  onRetrySettlements?: () => Promise<void>;
  dailySpends: DailySpend[];
  brokerCommissions: BrokerCommission[];
  debtRecoveries: DebtRecoveryCase[];
  paymentVouchers: PaymentVoucher[];
  registerLoadState?: Partial<FinanceRegisterLoadState>;
  onRetryRegister?: (register: FinanceRegisterKey) => Promise<void>;
  currentUser: CurrentUser | null;
  dashboardFocus: DashboardDrilldown;
  onClearDashboardFocus: (tab: string, cashCollectionId?: string, cashPaymentId?: string) => void;
  onRetryPayments: () => Promise<void>;
  onRetryFinanceVehicleOptions: () => Promise<void>;
  cashHandovers: CashHandover[];
  cashHandoverPaymentLookup: CashHandoverPaymentLookup[];
  cashCustodyLoadError: string | null;
  cashCustodyRefreshing?: boolean;
  onRetryCashCustody: () => Promise<void>;
  onCreate: (payment: PaymentRecord) => void;
  onUpdate: (payment: PaymentRecord) => void;
  onApproveManagementReview: (paymentId: string) => Promise<void>;
  onCreateFinanceSale: (input: FinanceSaleInput) => Promise<PaymentRecord>;
  onApproveNettPriceOverride: (paymentId: string) => Promise<PaymentRecord>;
  onIssueInvoice: (paymentId: string) => Promise<PaymentRecord>;
  onCreateCollection: (paymentId: string, input: CollectionCreateInput) => Promise<PaymentRecord>;
  onUpdateCollectionFinancingStatus: (collectionId: string, status: FinancingStatus) => Promise<PaymentRecord>;
  onReconcileCollection: (collectionId: string) => Promise<PaymentRecord>;
  onReverseCollection: (collectionId: string, reason: string) => Promise<PaymentRecord>;
  onOpenCustomer: (customerId: string) => void;
  onCreateSettlement: (settlement: SettlementCreateInput) => Promise<void>;
  onUpdateSettlement: (settlement: SettlementUpdateInput) => Promise<void>;
  onUpdateSettlementStatus: (settlement: SettlementStatusInput) => Promise<void>;
  onCreateDailySpend: (spend: DailySpend) => void;
  onUpdateDailySpend: (spend: DailySpend) => void;
  onUpdateBrokerCommission: (commission: BrokerCommission) => void;
  onCreateDebtRecovery: (debt: DebtRecoveryCase) => void;
  onUpdateDebtRecovery: (debt: DebtRecoveryCase, unlinkPaymentRecord?: boolean) => void;
  onCreatePaymentVoucher: (voucher: PaymentVoucher) => void;
  onUpdatePaymentVoucher: (voucher: PaymentVoucher) => void;
  onApprovePaymentVoucher: (voucherId: string) => Promise<void>;
  onClassifyVoucherSellerPayment: (voucherId: string, input: { paysVehicleSeller: boolean; reason: string }) => Promise<void>;
  onMarkPaymentVoucherPaid: (voucherId: string, evidenceReference: string) => Promise<void>;
  onExportPayments: () => Promise<string>;
  onExportAutoCount: (from?: string, to?: string) => Promise<Blob>;
  onUploadDocument: (vehicleId: string, file: File, category: DocumentCategory, owner?: DocumentUploadOwner) => Promise<void>;
  onCreateCashHandover: (paymentRecordId: string, amount: number, notes?: string, idempotencyKey?: string) => Promise<void>;
  onRequestCashHandover: (id: string) => Promise<void>;
  onRecordCashHandover: (id: string) => Promise<void>;
  onAcceptCashHandover: (id: string) => Promise<void>;
  onRejectCashHandover: (id: string, reason: string) => Promise<void>;
}) {
  const canManageFinance = !currentUser?.isAuthenticated || currentUser.roles.some((role) => role === "BossAdmin" || role === "Finance");
  const canApproveManagementReview = Boolean(currentUser?.roles.includes("BossAdmin"));
  const approvedBuyerVehicles = financeApprovedBuyerVehicles(vehicles);
  const eligibleInvoiceVehicles = approvedBuyerVehicles.filter((vehicle) => !payments.some((payment) => payment.vehicleId === vehicle.id));
  const canPrepareInvoice = !paymentRefreshing && !financeVehicleOptionRefreshing && canPrepareFinanceInvoice(paymentLoadError, financeVehicleOptionLoadError, eligibleInvoiceVehicles.length);
  const registerBlocked = (register: FinanceRegisterKey) => Boolean(registerLoadState?.[register]?.loading || registerLoadState?.[register]?.error);
  const paymentsById = useMemo(() => new Map(payments.map((payment) => [payment.id, payment])), [payments]);
  const [uploadPaymentId, setUploadPaymentId] = useState(payments[0]?.id ?? "");
  const [editPaymentId, setEditPaymentId] = useState(payments[0]?.id ?? "");
  const [editDailySpendId, setEditDailySpendId] = useState(dailySpends[0]?.id ?? "");
  const [editBrokerCommissionId, setEditBrokerCommissionId] = useState("");
  const [editDebtRecoveryId, setEditDebtRecoveryId] = useState(debtRecoveries[0]?.id ?? "");
  const [editPaymentVoucherId, setEditPaymentVoucherId] = useState(paymentVouchers[0]?.id ?? "");
  const [financeEditorOpen, setFinanceEditorOpen] = useState<"payment" | "settlement" | "dailySpend" | "brokerCommission" | "brokerCommissionClaim" | "debtRecovery" | "paymentVoucher" | null>(null);
  const [financeCreateOpen, setFinanceCreateOpen] = useState<"payment" | "settlement" | "dailySpend" | "debtRecovery" | "paymentVoucher" | null>(null);
  const [financeTab, setFinanceTab] = useState(() => financeTabFromLocation(canManageFinance));
  useEffect(() => {
    if (financeTab === "payments" && canManageFinance) void onRetryPayments();
  }, [financeTab, canManageFinance, onRetryPayments]);
  const [collectionAgeingSearch, setCollectionAgeingSearch] = useState(() => typeof window === "undefined" ? "" : window.location.search);
  const [cashCustodyFocusCollectionId, setCashCustodyFocusCollectionId] = useState(() => cashCollectionIdFromLocation());
  const [cashCustodyPrefillPaymentId, setCashCustodyPrefillPaymentId] = useState(() => cashPaymentIdFromLocation());
  const [bankRevision, setBankRevision] = useState(0);
  const [bankStatusError, setBankStatusError] = useState("");
  const [bankStatusLoading, setBankStatusLoading] = useState(false);
  const [bankStatuses, setBankStatuses] = useState<Map<string, SalesBankStatus>>(new Map());
  useEffect(() => {
    if (financeTab !== "payments" || !canManageFinance) return;
    let active = true;
    setBankStatusLoading(true);
    getSalesBankStatuses().then(rows => {
      if (active) { setBankStatusError(""); setBankStatuses(new Map(rows.map(row => [row.paymentRecordId, row]))); setBankStatusLoading(false); }
    }).catch(err => {
      if (active) { setBankStatuses(new Map()); setBankStatusError(humanizeApiError(err, "Unable to load bank disbursement statuses.")); setBankStatusLoading(false); }
    });
    return () => { active = false; };
  }, [financeTab, canManageFinance, bankRevision, payments]);
  const [financeKeyword, setFinanceKeyword] = useState("");
  const [financeFieldFilters, setFinanceFieldFilters] = useState<Record<string, unknown>>({});
  const [financeStatus, setFinanceStatus] = useState<string>();
  const [commissionMonth, setCommissionMonth] = useState<string>();
  const [commissionBroker, setCommissionBroker] = useState<string>();
  const [commissionMonthlySummary, setCommissionMonthlySummary] = useState<CommissionMonthlySummary | null>(null);
  const [commissionMonthlyLoading, setCommissionMonthlyLoading] = useState(false);
  const [commissionMonthlyError, setCommissionMonthlyError] = useState<string>();
  const [financePage, setFinancePage] = useState(1);
  const [financePageSize, setFinancePageSize] = useState(FINANCE_LIST_PAGE_SIZE);
  const [purchaseInvoiceFieldFilters, setPurchaseInvoiceFieldFilters] = useState<Record<string, unknown>>({});
  const [purchaseInvoicePage, setPurchaseInvoicePage] = useState(1);
  const [autoCountPeriod, setAutoCountPeriod] = useState<{ from?: string; to?: string }>({});
  const [documentReloadKey, setDocumentReloadKey] = useState(0);
  const [paymentDocuments, setPaymentDocuments] = useState<VehicleDocument[]>([]);
  const [paymentDocumentsLoadError, setPaymentDocumentsLoadError] = useState<string>();
  const [paymentDocumentsLoading, setPaymentDocumentsLoading] = useState(false);
  const [invoiceUpdateRequests, setInvoiceUpdateRequests] = useState<DeliveryInvoiceUpdateRequestItem[]>([]);
  const [invoiceRequestLoading, setInvoiceRequestLoading] = useState(canManageFinance);
  const [invoiceRequestError, setInvoiceRequestError] = useState<string>();
  const [resolvingInvoiceRequestId, setResolvingInvoiceRequestId] = useState<string>();
  const [invoiceRequestToResolve, setInvoiceRequestToResolve] = useState<DeliveryInvoiceUpdateRequestItem>();
  const [invoiceRequestResolveError, setInvoiceRequestResolveError] = useState<string>();
  const [prepareInvoiceOpen, setPrepareInvoiceOpen] = useState(false);
  const [invoiceReviewInput, setInvoiceReviewInput] = useState<FinanceSaleInput>();
  const [invoiceSubmitError, setInvoiceSubmitError] = useState<string>();
  const [salesAgents, setSalesAgents] = useState<StaffUser[]>([]);

  useEffect(() => {
    if (!initialPaymentId) return;
    const payment = payments.find((item) => item.id === initialPaymentId);
    if (!payment) return;
    setFinanceTab("payments");
    setUploadPaymentId(payment.id);
    if (isFinanceV2(payment)) {
      setV2DetailsPaymentId(payment.id);
    } else {
      setEditPaymentId(payment.id);
      setFinanceEditorOpen("payment");
    }
  }, [initialPaymentId, payments]);
  const [deliveryAccountingCharges, setDeliveryAccountingCharges] = useState<DeliveryAccountingCharge[]>([]);
  const [purchaseInvoices, setPurchaseInvoices] = useState<PurchaseInvoice[]>([]);
  const [purchaseInvoiceLoad, setPurchaseInvoiceLoad] = useState<{ loading: boolean; error: string | null }>({ loading: true, error: null });
  const [deliveryAccountingLoad, setDeliveryAccountingLoad] = useState<{ loading: boolean; error: string | null }>({ loading: true, error: null });
  const blockedData = {
    payments: Boolean(paymentLoadError || paymentRefreshing),
    settlements: Boolean(settlementLoadError || settlementRefreshing),
    vehiclePrices: Boolean(financeVehicleOptionLoadError || financeVehicleOptionRefreshing),
    dailySpends: registerBlocked("dailySpends"),
    brokerCommissions: registerBlocked("brokerCommissions"),
    debtRecoveries: registerBlocked("debtRecoveries"),
    paymentVouchers: registerBlocked("paymentVouchers"),
    purchaseInvoices: Boolean(purchaseInvoiceLoad.error || purchaseInvoiceLoad.loading),
    deliveryAccounting: Boolean(deliveryAccountingLoad.error || deliveryAccountingLoad.loading)
  };
  const blockedDataRef = useRef<Record<FinanceDataKey, boolean>>(blockedData);
  blockedDataRef.current = blockedData;
  const requireCurrentData = (register: FinanceDataKey) => {
    if (blockedDataRef.current[register]) {
      const error = new Error("Reload this list before making changes. Your entries have been retained.");
      message.warning(error.message);
      throw error;
    }
  };
  const [purchaseInvoiceDetailsId, setPurchaseInvoiceDetailsId] = useState<string>();
  const [confirmingPurchaseInvoiceId, setConfirmingPurchaseInvoiceId] = useState<string>();
  const [purchaseInvoiceConfirmationError, setPurchaseInvoiceConfirmationError] = useState<{ invoiceId: string; message: string }>();
  const [adjustInvoicePrice, setAdjustInvoicePrice] = useState(false);
  const [collectionPaymentId, setCollectionPaymentId] = useState<string>();
  const [collectionDebtId, setCollectionDebtId] = useState<string>();
  const [collectionIdempotencyKey, setCollectionIdempotencyKey] = useState<string>();
  const [v2DetailsPaymentId, setV2DetailsPaymentId] = useState<string>();
  const [reverseCollectionId, setReverseCollectionId] = useState<string>();
  const [reverseReason, setReverseReason] = useState("");
  const [v2MutationKey, setV2MutationKey] = useState<string>();
  const [prepareInvoiceForm] = Form.useForm<FinanceSaleInput>();
  const [legacyCollectionForm] = Form.useForm();
  const [collectionForm] = Form.useForm<CollectionFormValues>();
  const legacyMutationKeys = useRef(new Set<string>());
  const [legacySaving, setLegacySaving] = useState(false);
  const selectedPayment = payments.find((payment) => payment.id === uploadPaymentId) ?? payments[0];
  const selectedEditPayment = payments.find((payment) => payment.id === editPaymentId) ?? payments[0];
  const selectedCollectionPayment = payments.find((payment) => payment.id === collectionPaymentId);
  const selectedV2DetailsPayment = payments.find((payment) => payment.id === v2DetailsPaymentId);
  const reverseCollectionRecord = reverseCollectionId
    ? payments.flatMap((payment) => payment.collections ?? []).find((collection) => collection.id === reverseCollectionId)
    : undefined;
  const cancelTradeInDraft = reverseCollectionRecord?.method === "TradeInCredit" && reverseCollectionRecord.status === "Pending";
  const selectedEditDailySpend = dailySpends.find((spend) => spend.id === editDailySpendId) ?? dailySpends[0];
  const legacyBrokerCommissions = useMemo(() => brokerCommissions.filter((commission) => !commission.approvalStatus), [brokerCommissions]);
  const selectedEditBrokerCommission = brokerCommissions.find((commission) => commission.id === editBrokerCommissionId);
  const selectedEditDebtRecovery = debtRecoveries.find((debt) => debt.id === editDebtRecoveryId) ?? debtRecoveries[0];
  const selectedDebtPayment = selectedEditDebtRecovery && paymentForDebtRecovery(selectedEditDebtRecovery, paymentsById);
  const collectionDebt = collectionDebtId && debtRecoveries.find((debt) => debt.id === collectionDebtId);
  const collectionDebtBlocked = Boolean(collectionDebtId && (!collectionDebt || !selectedCollectionPayment ||
    paymentForDebtRecovery(collectionDebt, paymentsById)?.id !== selectedCollectionPayment.id ||
    !canAddDebtRecoveryPayment(collectionDebt, selectedCollectionPayment) || registerBlocked("debtRecoveries")));
  const selectedEditPaymentVoucher = paymentVouchers.find((voucher) => voucher.id === editPaymentVoucherId) ?? paymentVouchers[0];
  const [classifyVoucherId, setClassifyVoucherId] = useState<string>();
  const selectedClassifyVoucher = classifyVoucherId ? paymentVouchers.find((voucher) => voucher.id === classifyVoucherId) : undefined;
  const canClassifyVoucher = (voucher: PaymentVoucher) => canApproveManagementReview && Boolean(voucher.vehicleId) &&
    voucher.paysVehicleSeller == null && (voucher.status === "Approved" || voucher.status === "Paid");
  const selectedPurchaseInvoiceDetails = purchaseInvoices.find((invoice) => invoice.id === purchaseInvoiceDetailsId);
  const dashboardToday = singaporeTodayIsoDate();
  const dashboardFocusActive = Boolean(dashboardFocus.vehicleId || dashboardFocus.attention);
  const invoiceSalesPrice = Form.useWatch("salesPrice", prepareInvoiceForm) ?? 0;
  const invoiceAdditionalCharges = Form.useWatch("interestAdditionalCharges", prepareInvoiceForm) ?? 0;
  const invoiceNcdAmount = Form.useWatch("ncdAmount", prepareInvoiceForm) ?? 0;
  const invoiceWindscreenCharges = Form.useWatch("windscreenCharges", prepareInvoiceForm) ?? 0;
  const invoiceInsurancePaidOnBehalf = Form.useWatch("insurancePaidOnBehalfAmount", prepareInvoiceForm) ?? 0;
  const invoiceRoadTaxPaidOnBehalf = Form.useWatch("roadTaxPaidOnBehalfAmount", prepareInvoiceForm) ?? 0;
  const invoiceAdvancePaidOnBehalf = Form.useWatch("advancePaidOnBehalfAmount", prepareInvoiceForm) ?? 0;
  const invoiceAgreedTotal = Form.useWatch("nettPrice", prepareInvoiceForm);
  const selectedCollectionMethod = Form.useWatch("method", collectionForm);
  const tradeInVehicleId = Form.useWatch("tradeInVehicleId", collectionForm);
  const collectionAmount = Form.useWatch("amount", collectionForm);
  const salesAccountingBook = Form.useWatch("salesAccountingBook", collectionForm);
  const purchaseAccountingBook = Form.useWatch("purchaseAccountingBook", collectionForm);
  const tradeInPaymentId = selectedCollectionMethod === "TradeInCredit" ? collectionPaymentId : undefined;
  const [tradeInReloadKey, setTradeInReloadKey] = useState(0);
  const [tradeInLoad, setTradeInLoad] = useState<{
    paymentId: string;
    reloadKey: number;
    options?: TradeInCreditOption[];
    error?: string;
  }>();
  const currentTradeInLoad = tradeInLoad?.paymentId === tradeInPaymentId && tradeInLoad?.reloadKey === tradeInReloadKey ? tradeInLoad : undefined;
  const tradeInOptions = currentTradeInLoad?.options;
  const selectedTradeIn = tradeInOptions?.find((option) => option.tradeInVehicleId === tradeInVehicleId);
  const saleBook = selectedTradeIn?.salesAccountingBook ?? salesAccountingBook;
  const purchaseBook = selectedTradeIn?.purchaseAccountingBook ?? purchaseAccountingBook;
  const availableCollectionAmount = selectedCollectionPayment?.availableToAllocate ?? selectedCollectionPayment?.balanceAmount ?? selectedCollectionPayment?.nettPrice ?? 0;

  useEffect(() => {
    if (!tradeInPaymentId) {
      setTradeInLoad(undefined);
      return;
    }
    const controller = new AbortController();
    void getTradeInCreditOptions(tradeInPaymentId, controller.signal)
      .then((options) => {
        if (!controller.signal.aborted) setTradeInLoad({ paymentId: tradeInPaymentId, reloadKey: tradeInReloadKey, options });
      })
      .catch((error) => {
        if (!controller.signal.aborted) setTradeInLoad({
          paymentId: tradeInPaymentId,
          reloadKey: tradeInReloadKey,
          error: humanizeApiError(error, "Unable to load eligible trade-in vehicles. / 无法加载符合条件的置换车辆。")
        });
      });
    return () => controller.abort();
  }, [tradeInPaymentId, tradeInReloadKey]);
  const invoiceCalculatedTotal = calculateFinanceNettPrice({
    salesPrice: Number(invoiceSalesPrice),
    interestAdditionalCharges: Number(invoiceAdditionalCharges),
    ncdAmount: Number(invoiceNcdAmount),
    windscreenCharges: Number(invoiceWindscreenCharges),
    insurancePaidOnBehalfAmount: Number(invoiceInsurancePaidOnBehalf),
    roadTaxPaidOnBehalfAmount: Number(invoiceRoadTaxPaidOnBehalf),
    advancePaidOnBehalfAmount: Number(invoiceAdvancePaidOnBehalf)
  });
  const invoiceRequiresApproval = Number(invoiceNcdAmount) > 0 || (adjustInvoicePrice && invoiceAgreedTotal !== null && invoiceAgreedTotal !== undefined &&
    Math.round(Number(invoiceAgreedTotal) * 100) !== Math.round(invoiceCalculatedTotal * 100));
  const invoiceSubmitLabel = financeInvoiceSubmitLabel();

  const loadInvoiceUpdateRequests = useCallback(async () => {
    if (!canManageFinance) return;
    setInvoiceRequestLoading(true);
    try {
      setInvoiceUpdateRequests(await getDeliveryInvoiceUpdateRequests());
      setInvoiceRequestError(undefined);
    } catch (error) {
      setInvoiceRequestError(humanizeApiError(error, "Delivery invoice update requests could not be loaded."));
    } finally {
      setInvoiceRequestLoading(false);
    }
  }, [canManageFinance]);

  useEffect(() => {
    void loadInvoiceUpdateRequests();
  }, [loadInvoiceUpdateRequests]);

  useEffect(() => {
    void getSalesAgents()
      .then(setSalesAgents)
      .catch((error) => message.error(humanizeApiError(error, "Unable to load brokers.")));
  }, []);

  const selectedCommissionBrokerUserId = commissionBroker?.startsWith("user:") ? commissionBroker.slice("user:".length) : undefined;
  const commissionSummaryMonth = commissionMonth ?? singaporeTodayIsoDate().slice(0, 7);
  useEffect(() => {
    if (!canManageFinance || !selectedCommissionBrokerUserId) {
      setCommissionMonthlySummary(null);
      setCommissionMonthlyError(undefined);
      setCommissionMonthlyLoading(false);
      return;
    }
    let active = true;
    setCommissionMonthlySummary(null);
    setCommissionMonthlyError(undefined);
    setCommissionMonthlyLoading(true);
    void getBrokerCommissionMonthly(selectedCommissionBrokerUserId, commissionSummaryMonth).then(summary => {
      if (active) { setCommissionMonthlySummary(summary); setCommissionMonthlyError(undefined); }
    }).catch(error => {
      if (active) setCommissionMonthlyError(humanizeApiError(error, "Monthly broker salary could not be loaded. / 无法读取经纪人月度底薪。"));
    }).finally(() => { if (active) setCommissionMonthlyLoading(false); });
    return () => { active = false; };
  }, [canManageFinance, commissionSummaryMonth, selectedCommissionBrokerUserId]);

  const reloadDeliveryAccountingCharges = useCallback(async () => {
    if (!canManageFinance) { setDeliveryAccountingLoad({ loading: false, error: null }); return; }
    setDeliveryAccountingLoad({ loading: true, error: null });
    try {
      setDeliveryAccountingCharges(await getDeliveryAccountingCharges());
      setDeliveryAccountingLoad({ loading: false, error: null });
    } catch (error) {
      setDeliveryAccountingLoad({ loading: false, error: humanizeApiError(error, "Unable to load delivery accounting drafts.") });
    }
  }, [canManageFinance]);
  useEffect(() => { void reloadDeliveryAccountingCharges(); }, [reloadDeliveryAccountingCharges]);

  const reloadPurchaseInvoices = useCallback(async () => {
    if (!canManageFinance) { setPurchaseInvoiceLoad({ loading: false, error: null }); return; }
    setPurchaseInvoiceLoad({ loading: true, error: null });
    try {
      setPurchaseInvoices(await getPurchaseInvoicesStrict());
      setPurchaseInvoiceLoad({ loading: false, error: null });
    } catch (error) {
      setPurchaseInvoiceLoad({ loading: false, error: humanizeApiError(error, "Unable to load purchase invoices for accounting review.") });
    }
  }, [canManageFinance]);
  useEffect(() => { void reloadPurchaseInvoices(); }, [reloadPurchaseInvoices]);

  const confirmPurchaseInvoice = async (invoice: PurchaseInvoice) => {
    const displayedRevision = invoice.currentRevisionNumber ?? invoice.currentRevision?.revisionNumber;
    if (invoice.sourceType === "OwnerAcquisition" && displayedRevision === undefined) {
      message.warning("Reload the issued invoice version before Finance confirmation.");
      return;
    }
    setPurchaseInvoiceConfirmationError(undefined);
    setConfirmingPurchaseInvoiceId(invoice.id);
    try {
      requireCurrentData("purchaseInvoices");
      await confirmPurchaseInvoiceAccounting(invoice.id, invoice.sourceType === "OwnerAcquisition" ? displayedRevision : undefined);
      message.success("Purchase invoice accounting confirmed for the displayed version.");
      await reloadPurchaseInvoices();
    } catch (error) {
      setPurchaseInvoiceConfirmationError({ invoiceId: invoice.id, message: humanizeApiError(error, "Unable to confirm this purchase invoice version.") });
    } finally {
      setConfirmingPurchaseInvoiceId(undefined);
    }
  };

  const confirmInvoiceRequestResolved = (requestItem: DeliveryInvoiceUpdateRequestItem) => {
    setInvoiceRequestResolveError(undefined);
    setInvoiceRequestToResolve(requestItem);
  };

  const resolveInvoiceRequest = async () => {
    if (!invoiceRequestToResolve) return;
    setResolvingInvoiceRequestId(invoiceRequestToResolve.id);
    setInvoiceRequestResolveError(undefined);
    try {
      await resolveDeliveryInvoiceUpdate(invoiceRequestToResolve.id);
      message.success("Delivery invoice request marked resolved");
      setInvoiceRequestToResolve(undefined);
      await loadInvoiceUpdateRequests();
    } catch (error) {
      setInvoiceRequestResolveError(humanizeApiError(error, "Invoice update request could not be resolved."));
    } finally {
      setResolvingInvoiceRequestId(undefined);
    }
  };

  useEffect(() => {
    const syncFinanceTabFromLocation = () => {
      setCollectionAgeingSearch(window.location.search);
      setFinanceTab(financeTabFromLocation(canManageFinance));
      setCashCustodyFocusCollectionId(cashCollectionIdFromLocation());
      setCashCustodyPrefillPaymentId(cashPaymentIdFromLocation());
    };
    syncFinanceTabFromLocation();
    window.addEventListener("popstate", syncFinanceTabFromLocation);
    return () => window.removeEventListener("popstate", syncFinanceTabFromLocation);
  }, [canManageFinance]);

  const changeFinanceTab = (nextTab: string, cashCollectionId?: string, cashPaymentId?: string) => {
    setFinanceTab(nextTab);
    setCashCustodyFocusCollectionId(cashCollectionId);
    setCashCustodyPrefillPaymentId(cashPaymentId);
    setFinanceKeyword("");
    setFinanceFieldFilters({});
    setFinanceStatus(undefined);
    setFinancePage(1);
    onClearDashboardFocus(nextTab, cashCollectionId, cashPaymentId);
  };

  useEffect(() => {
    setFinanceKeyword("");
    setFinanceFieldFilters({});
    setFinanceStatus(undefined);
    setCommissionMonth(undefined);
    setCommissionBroker(undefined);
    setFinancePage(1);
    setPurchaseInvoiceFieldFilters({});
    setPurchaseInvoicePage(1);
  }, [financeTab]);

  useEffect(() => {
    if (!uploadPaymentId && payments[0]?.id) {
      setUploadPaymentId(payments[0].id);
    }
  }, [uploadPaymentId, payments]);

  useEffect(() => {
    if (!editPaymentId && payments[0]?.id) {
      setEditPaymentId(payments[0].id);
    }
  }, [editPaymentId, payments]);



  useEffect(() => {
    if (!editDailySpendId && dailySpends[0]?.id) {
      setEditDailySpendId(dailySpends[0].id);
    }
  }, [editDailySpendId, dailySpends]);

  useEffect(() => {
    if (!editDebtRecoveryId && debtRecoveries[0]?.id) {
      setEditDebtRecoveryId(debtRecoveries[0].id);
    }
  }, [editDebtRecoveryId, debtRecoveries]);

  useEffect(() => {
    if (!editPaymentVoucherId && paymentVouchers[0]?.id) {
      setEditPaymentVoucherId(paymentVouchers[0].id);
    }
  }, [editPaymentVoucherId, paymentVouchers]);

  useEffect(() => {
    let active = true;
    if (!selectedPayment) {
      setPaymentDocuments([]);
      setPaymentDocumentsLoadError(undefined);
      setPaymentDocumentsLoading(false);
      return () => {
        active = false;
      };
    }

    setPaymentDocumentsLoading(true);
    setPaymentDocumentsLoadError(undefined);
    void getVehicleDocumentsStrict(selectedPayment.vehicleId)
      .then((documents) => {
        if (active) setPaymentDocuments(documents.filter((document) => document.paymentRecordId === selectedPayment.id));
      })
      .catch((error) => {
        if (!active) return;
        setPaymentDocuments([]);
        setPaymentDocumentsLoadError(humanizeApiError(error, "Payment evidence could not be loaded."));
      })
      .finally(() => {
        if (active) setPaymentDocumentsLoading(false);
      });

    return () => {
      active = false;
    };
  }, [documentReloadKey, selectedPayment?.id, selectedPayment?.vehicleId]);

  const selectPayment = (paymentId: string) => {
    setEditPaymentId(paymentId);
    setFinanceEditorOpen("payment");
  };



  const selectDailySpend = (spendId: string) => {
    setEditDailySpendId(spendId);
    setFinanceEditorOpen("dailySpend");
  };

  const selectBrokerCommission = (commissionId: string) => {
    const commission = brokerCommissions.find((item) => item.id === commissionId);
    setEditBrokerCommissionId(commissionId);
    setFinanceEditorOpen(commission?.approvalStatus ? "brokerCommissionClaim" : "brokerCommission");
  };

  const selectDebtRecovery = (debtId: string) => {
    setEditDebtRecoveryId(debtId);
    setFinanceEditorOpen("debtRecovery");
    const debt = debtRecoveries.find((item) => item.id === debtId);
    const payment = debt && paymentForDebtRecovery(debt, paymentsById);
    if (payment) setUploadPaymentId(payment.id);
  };

  const selectPaymentVoucher = (voucherId: string) => {
    setEditPaymentVoucherId(voucherId);
    setFinanceEditorOpen("paymentVoucher");
  };

  const confirmMarkVoucherPaid = (voucher: PaymentVoucher) => {
    let evidenceReference = "";
    Modal.confirm({
      centered: true,
      width: dialogWidths.compact,
      rootClassName: "financeOverlay",
      title: "Mark voucher paid?",
      content: <Input autoFocus placeholder="Bank transaction, cheque-clearance or receipt reference" onChange={(event) => { evidenceReference = event.target.value; }} />,
      okText: "Mark paid",
      onOk: async () => {
        if (!evidenceReference.trim()) {
          message.warning("Enter the payment evidence reference before confirming payment.");
          throw new Error("Enter the payment evidence reference.");
        }
        requireCurrentData("paymentVouchers");
        await onMarkPaymentVoucherPaid(voucher.id, evidenceReference.trim());
      }
    });
  };

  const runV2Mutation = async <T,>(key: string, action: () => Promise<T>) => {
    requireCurrentData("payments");
    if (key === "prepare-invoice") requireCurrentData("vehiclePrices");
    setV2MutationKey(key);
    try {
      return await action();
    } finally {
      setV2MutationKey(undefined);
    }
  };

  const runLegacyMutation = async (register: FinanceDataKey, key: string, action: () => void | Promise<void>, afterSave?: () => void) => {
    if (legacyMutationKeys.current.has(key)) return;
    legacyMutationKeys.current.add(key);
    setLegacySaving(true);
    try {
      requireCurrentData(register);
      await action();
      afterSave?.();
    } catch (error) {
      message.error(humanizeApiError(error, "The action could not be completed. Your entries have been retained."));
    } finally {
      legacyMutationKeys.current.delete(key);
      setLegacySaving(legacyMutationKeys.current.size > 0);
    }
  };

  const confirmApproveVoucher = (voucher: PaymentVoucher) => {
    Modal.confirm({
      centered: true,
      width: dialogWidths.compact,
      rootClassName: "financeOverlay",
      title: "Approve payment voucher?",
      content: `${voucher.payeeName}: ${formatMoney(voucher.amount)}. This approves the voucher only; it does not record payment.`,
      okText: "Approve voucher",
      cancelText: "Cancel",
      onOk: async () => { requireCurrentData("paymentVouchers"); await onApprovePaymentVoucher(voucher.id); }
    });
  };

  const openPrepareInvoice = () => {
    if (!canPrepareInvoice) return;
    const vehicle = eligibleInvoiceVehicles[0];
    if (!vehicle) return;
    setAdjustInvoicePrice(false);
    setInvoiceSubmitError(undefined);
    prepareInvoiceForm.setFieldsValue({
      vehicleId: vehicle.id,
      ...financeInvoiceVehicleDefaults(vehicle),
      salesAgentUserId: salesAgents[0]?.id,
      loanBankReference: undefined,
      insurancePaidOnBehalfAmount: 0,
      roadTaxPaidOnBehalfAmount: 0,
      advancePaidOnBehalfAmount: 0
    });
    setPrepareInvoiceOpen(true);
  };

  const updateInvoiceVehicleDefaults = (vehicleId: string) => {
    const vehicle = eligibleInvoiceVehicles.find((item) => item.id === vehicleId);
    if (!vehicle) return;
    prepareInvoiceForm.setFieldsValue(financeInvoiceVehicleDefaults(vehicle));
    setAdjustInvoicePrice(false);
    setInvoiceSubmitError(undefined);
  };

  const prepareFinanceSale = (values: FinanceSaleInput) => {
    const input = financeSaleInputFromForm(values, eligibleInvoiceVehicles, adjustInvoicePrice);
    const blockReason = financeSaleBlockReason(input, eligibleInvoiceVehicles);
    if (blockReason) {
      message.warning(blockReason);
      return;
    }

    setInvoiceReviewInput(input);
  };

  const confirmFinanceSale = async () => {
    if (!invoiceReviewInput) return;
    setInvoiceSubmitError(undefined);
    try {
      await runV2Mutation("prepare-invoice", () => onCreateFinanceSale(invoiceReviewInput));
      setInvoiceReviewInput(undefined);
      setPrepareInvoiceOpen(false);
      prepareInvoiceForm.resetFields();
      setAdjustInvoicePrice(false);
    } catch (error) {
      setInvoiceSubmitError(humanizeApiError(error, "The sale could not be prepared. Refresh the vehicle price and try again."));
      setInvoiceReviewInput(undefined);
    }
  };

  const openAddPayment = (payment: PaymentRecord, debtId?: string) => {
    setUploadPaymentId(payment.id);
    setCollectionPaymentId(payment.id);
    setCollectionDebtId(debtId);
    setCollectionIdempotencyKey(newId());
    collectionForm.setFieldsValue({
      amount: debtId ? undefined : payment.availableToAllocate ?? payment.balanceAmount ?? payment.nettPrice,
      method: "BankTransfer",
      tradeInVehicleId: undefined,
      financingStatus: "NotApplicable",
      receivedDate: debtId ? undefined : dayjs(),
      reference: undefined,
      notes: undefined
    });
  };

  const closeCollection = () => {
    setCollectionPaymentId(undefined);
    setCollectionDebtId(undefined);
    setCollectionIdempotencyKey(undefined);
    collectionForm.resetFields();
  };

  const submitCollection = async (values: CollectionFormValues) => {
    if (!selectedCollectionPayment || !collectionIdempotencyKey || collectionDebtBlocked) return;
    const input: CollectionCreateInput = {
      idempotencyKey: collectionIdempotencyKey,
      amount: Number(values.amount ?? 0),
      method: values.method,
      ...(values.method === "TradeInCredit" ? {
        tradeInVehicleId: values.tradeInVehicleId,
        salesAccountingBook: selectedTradeIn?.salesAccountingBook ?? values.salesAccountingBook,
        purchaseAccountingBook: selectedTradeIn?.purchaseAccountingBook ?? values.purchaseAccountingBook
      } : {}),
      financingStatus: values.method === "BankDisbursement" ? values.financingStatus : "NotApplicable",
      reference: values.reference?.trim() || undefined,
      receivedDate: values.receivedDate?.format("YYYY-MM-DD") ?? "",
      notes: values.notes?.trim() || undefined
    };
    const matchingTradeIn = tradeInOptions?.find((option) => option.tradeInVehicleId === input.tradeInVehicleId);
    const blockReason = collectionCreateBlockReason(selectedCollectionPayment, input, matchingTradeIn);
    if (blockReason) {
      message.warning(blockReason);
      return;
    }

    const save = async () => {
      if (collectionDebtId) requireCurrentData("debtRecoveries");
      const updated = await runV2Mutation(`collection-${selectedCollectionPayment.id}`, () => onCreateCollection(selectedCollectionPayment.id, input));
      closeCollection();
      if (collectionDebtId) {
        selectDebtRecovery(collectionDebtId);
      } else {
        setUploadPaymentId(updated.id);
        setV2DetailsPaymentId(updated.id);
      }
    };
    const balance = selectedCollectionPayment.balanceAmount ?? selectedCollectionPayment.nettPrice;
    if (matchingTradeIn && input.method === "TradeInCredit") {
      Modal.confirm({
        centered: true,
        width: dialogWidths.compact,
        rootClassName: "financeOverlay",
        title: "Add trade-in credit? / 确认添加置换抵扣？",
        content: <Space orientation="vertical">
          <Typography.Text>{matchingTradeIn.plateNumber} · {matchingTradeIn.purchaseInvoiceNumber} · {formatMoney(input.amount)}</Typography.Text>
          <Typography.Text>Sales / 销售 · {tradeInBookLabel(input.salesAccountingBook)}</Typography.Text>
          <Typography.Text>Purchase / 收车 · {tradeInBookLabel(input.purchaseAccountingBook)}</Typography.Text>
          {input.salesAccountingBook !== input.purchaseAccountingBook && <Tag color="blue">Cross-company offset / 跨公司抵扣</Tag>}
          <Typography.Text>Attach the trade-in agreement or signed offset evidence before posting. / 入账前请上传置换协议或已签署的抵扣凭证。</Typography.Text>
        </Space>,
        okText: "Add credit / 添加抵扣",
        cancelText: "Check again / 再检查",
        onOk: save
      });
      return;
    }
    if (input.amount === balance) {
      Modal.confirm({
        centered: true,
        width: dialogWidths.compact,
        rootClassName: "financeOverlay",
        title: "This payment covers the remaining balance",
        content: "Add it now? The sale becomes Paid only after Finance reconciles the payment.",
        okText: "Add payment",
        cancelText: "Check again",
        onOk: save
      });
      return;
    }
    try {
      await save();
    } catch {
      // The app-level mutation handler already surfaces the server validation message.
    }
  };

  const approveAndIssueInvoice = (payment: PaymentRecord) => {
    Modal.confirm({
      centered: true,
      width: dialogWidths.form,
      rootClassName: "financeOverlay",
      title: "Approve the NCD or nett-price adjustment and issue the invoice?",
      content: <Space direction="vertical" size={12} className="fullWidth">
        <Typography.Text strong>{plateFor(vehicles, payment.vehicleId)}</Typography.Text>
        <FinancePriceAdjustmentSummary payment={payment} />
        <Typography.Text type="secondary">Approval must be completed by a different Admin user from the requester.</Typography.Text>
      </Space>,
      okText: "Approve & issue",
      cancelText: "Cancel",
      onOk: async () => {
        await runV2Mutation(`approve-${payment.id}`, () => onApproveNettPriceOverride(payment.id));
      }
    });
  };

  const updateFinancing = async (collection: CollectionTransaction, status: FinancingStatus) => {
    try {
      await runV2Mutation(`financing-${collection.id}`, () => onUpdateCollectionFinancingStatus(collection.id, status));
    } catch {
      // The app-level mutation handler already surfaces the server validation message.
    }
  };

  const reconcileV2Collection = async (collection: CollectionTransaction) => {
    try {
      await runV2Mutation(`reconcile-${collection.id}`, () => onReconcileCollection(collection.id));
      if (collection.method === "TradeInCredit") void reloadPurchaseInvoices();
    } catch {
      // The app-level mutation handler already surfaces the server validation message.
    }
  };

  const handleExportPayments = async () => {
    try {
      const csv = await onExportPayments();
      const blob = new Blob([csv], { type: "text/csv;charset=utf-8" });
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = `bank-collection-${new Date().toISOString().slice(0, 10)}.csv`;
      link.click();
      URL.revokeObjectURL(url);
      message.success("Bank collection spreadsheet exported for manual AutoCount submission");
    } catch (error) {
      message.error(humanizeApiError(error, "Bank collection export failed. Please try again."));
    }
  };

  const handleExportAutoCount = async () => {
    try {
      const workbook = await onExportAutoCount(autoCountPeriod.from, autoCountPeriod.to);
      const url = URL.createObjectURL(workbook);
      const link = document.createElement("a");
      link.href = url;
      const period = autoCountPeriod.from && autoCountPeriod.to ? `${autoCountPeriod.from}-${autoCountPeriod.to}` : "all";
      link.download = `autocount-v2-${period}.xlsx`;
      link.click();
      URL.revokeObjectURL(url);
      message.success("AutoCount Excel downloaded. Open PasteGuide, check codes and amounts, then paste one invoice at a time.");
    } catch (error) {
      message.error(humanizeApiError(error, "AutoCount workbook export failed. Please try again."));
    }
  };

  const v2PrimaryAction = (payment: PaymentRecord) => {
    if (payment.receivableStatus === "WaitingForApproval") {
      return canApproveFinanceAdjustment(payment, currentUser)
        ? <Button size="small" type="primary" loading={v2MutationKey === `approve-${payment.id}`} disabled={Boolean(paymentLoadError || paymentRefreshing)} onClick={() => approveAndIssueInvoice(payment)}>Approve & issue</Button>
        : null;
    }
    if (!payment.invoice) return <Button size="small" type="primary" loading={v2MutationKey === `invoice-${payment.id}`} disabled={Boolean(paymentLoadError || paymentRefreshing)} onClick={() => void runV2Mutation(`invoice-${payment.id}`, () => onIssueInvoice(payment.id)).catch(() => undefined)}>Issue invoice</Button>;
    if (canAddInvoicePayment(payment)) return <Button size="small" type="primary" disabled={Boolean(paymentLoadError || paymentRefreshing)} onClick={() => openAddPayment(payment)}>Add payment</Button>;
    return null;
  };

  const openV2Details = (paymentId: string) => {
    void onRetryPayments();
    setUploadPaymentId(paymentId);
    setV2DetailsPaymentId(paymentId);
  };

  const collectionHistory = (payment: PaymentRecord) => (
    <section className="financeCollectionHistory" aria-label="Collection history">
      <div className="financeCollectionHistoryHeader">
        <Typography.Title level={5}>Payment history / 收款记录</Typography.Title>
        <Tag>{payment.collections?.length ?? 0} record{payment.collections?.length === 1 ? "" : "s"}</Tag>
      </div>
      {selectedPayment?.id === payment.id && paymentDocumentsLoadError && <Alert type="error" showIcon message="Payment evidence is unavailable" description={paymentDocumentsLoadError} action={<Button size="small" onClick={() => setDocumentReloadKey((value) => value + 1)}>Retry</Button>} />}
      {(payment.collections?.length ?? 0) === 0 ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No payments added yet." /> : payment.collections?.map((collection) => {
        const bankDisbursement = collection.method === "BankDisbursement";
        const physicalCash = collection.method === "Cash";
        const tradeIn = collection.method === "TradeInCredit" && Boolean(collection.tradeInVehicleId || collection.tradeInAllocation);
        const tradeInPlate = collection.tradeInAllocation?.tradeInPlateNumber ?? collection.tradeInPlateNumber ??
          vehicles.find((vehicle) => vehicle.id === collection.tradeInVehicleId)?.plateNumber;
        const postedTradeIn = collection.tradeInAllocation;
        const legacyUnlinkedTradeIn = collection.method === "TradeInCredit" && !tradeIn && collection.status === "Pending";
        const saleBook = postedTradeIn?.salesAccountingBook ?? collection.salesAccountingBook;
        const purchaseBook = postedTradeIn?.purchaseAccountingBook ?? collection.purchaseAccountingBook;
        const evidence = paymentCollectionEvidence(paymentDocuments, payment.id, collection.id);
        const hasEvidence = evidence.length > 0;
        const evidenceUnavailable = selectedPayment?.id !== payment.id || paymentDocumentsLoading || Boolean(paymentDocumentsLoadError);
        const canReconcile = !legacyUnlinkedTradeIn && !paymentLoadError && !paymentRefreshing && collection.status === "Pending" && !evidenceUnavailable && hasEvidence && (!bankDisbursement || collection.financingStatus === "Disbursed");
        return <article className="financeCollectionItem" key={collection.id}>
          <div><strong>{formatMoney(collection.amount)}</strong><Tag color={collection.status === "Reconciled" ? "green" : collection.status === "Reversed" ? "red" : "gold"}>{tradeIn ? ({ Pending: "Awaiting posting / 待入账", Reconciled: "Posted / 已入账", Reversed: "Reversed / 已冲销" }[collection.status]) : collectionStatusLabel(collection.status)}</Tag></div>
          <dl>
            <div><dt>Method</dt><dd>{collectionMethodLabel(collection.method)}</dd></div>
            {tradeInPlate && <div><dt>Trade-in vehicle / 置换车辆</dt><dd>{tradeInPlate}</dd></div>}
            {postedTradeIn && <div><dt>Trade-in purchase invoice / 置换收车发票</dt><dd>{postedTradeIn.purchaseInvoiceNumber}</dd></div>}
            {saleBook && <div><dt>Sales invoice book / 销售发票账套</dt><dd>{tradeInBookLabel(saleBook)}</dd></div>}
            {purchaseBook && <div><dt>Purchase invoice book / 收车发票账套</dt><dd>{tradeInBookLabel(purchaseBook)}</dd></div>}
            {saleBook && purchaseBook && saleBook !== purchaseBook && <div><dt>Offset type / 抵扣类型</dt><dd>Cross-company / 跨公司</dd></div>}
            <div><dt>Received date</dt><dd>{collection.receivedDate}</dd></div>
            <div><dt>Recorded at</dt><dd>{financeHistoryDateTime(collection.createdAt)}</dd></div>
            <div><dt>Reference</dt><dd>{collection.reference || "-"}</dd></div>
            <div><dt>Recorded by</dt><dd>{financeRequesterLabel(collection.createdBy, currentUser?.id)}</dd></div>
            {bankDisbursement && <div><dt>Financing</dt><dd>{financingStatusLabel(collection.financingStatus)}</dd></div>}
            {collection.reconciledAt && <div><dt>Reconciled at</dt><dd>{financeHistoryDateTime(collection.reconciledAt)}</dd></div>}
            {collection.reconciledBy && <div><dt>Reconciled by</dt><dd>{financeRequesterLabel(collection.reconciledBy, currentUser?.id)}</dd></div>}
            {collection.reversedAt && <div><dt>Reversed at</dt><dd>{financeHistoryDateTime(collection.reversedAt)}</dd></div>}
            {collection.reversedBy && <div><dt>Reversed by</dt><dd>{financeRequesterLabel(collection.reversedBy, currentUser?.id)}</dd></div>}
          </dl>
          {legacyUnlinkedTradeIn && <Alert type="warning" showIcon title="Legacy trade-in draft without a linked vehicle. Reverse it and enter a new credit. / 此旧置换草稿未关联车辆，请撤销后重新录入。" />}
          {collection.notes && <Typography.Paragraph type="secondary">{collection.notes}</Typography.Paragraph>}
          {collection.reversalReason && <Alert type="warning" showIcon message={`Reversed: ${collection.reversalReason}`} />}
          {physicalCash ? <Alert type="info" showIcon message="Physical cash is controlled in Cash Custody" description="Finance reconciliation and reversal happen only through the linked custody acceptance or rejection." action={<Button size="small" onClick={() => changeFinanceTab("cash-custody", collection.id)}>Open linked custody record</Button>} /> : <Space wrap size={6}>
            <Tag color={evidenceUnavailable ? "red" : hasEvidence ? "green" : "gold"}>{evidenceUnavailable ? paymentDocumentsLoading ? "Loading evidence" : "Evidence unavailable" : hasEvidence ? `${evidence.length} evidence file${evidence.length === 1 ? "" : "s"}` : "Evidence needed"}</Tag>
            {collection.status === "Pending" && !legacyUnlinkedTradeIn && <Upload disabled={Boolean(paymentLoadError || paymentRefreshing)} accept="image/*,.pdf" maxCount={1} showUploadList={false} customRequest={async (option) => {
              try {
                requireCurrentData("payments");
                await onUploadDocument(payment.vehicleId, option.file as File, "PaymentReceipt", { paymentRecordId: payment.id, collectionTransactionId: collection.id });
                setDocumentReloadKey((value) => value + 1);
                option.onSuccess?.({ ok: true });
              } catch (error) {
                option.onError?.(error instanceof Error ? error : new Error("Evidence upload failed."));
              }
            }}><Button size="small">{tradeIn ? "Attach trade-in evidence / 上传置换凭证" : hasEvidence ? "Add evidence" : "Attach evidence"}</Button></Upload>}
          </Space>}
          {evidence.length > 0 && <div className="financeCollectionEvidenceList">{evidence.map((document) => <div key={document.id}><Typography.Text type="secondary">Uploaded {financeHistoryDateTime(document.uploadedAt)} by {financeRequesterLabel(document.uploadedBy, currentUser?.id)}</Typography.Text><SecureDocumentEvidence vehicleId={payment.vehicleId} document={document} /></div>)}</div>}
          {collection.officialReceiptNumber && <Space wrap size={6} className="financeCollectionReceipt">
            <Tag color={collection.officialReceiptVoided ? "red" : "green"}>{collection.officialReceiptVoided ? "Official receipt voided" : "Official receipt issued"}</Tag>
            {collection.officialReceiptVoided ? <Button size="small" disabled>Download {collection.officialReceiptNumber}</Button> : <DocumentPreviewButton
              fileName={`${collection.officialReceiptNumber}.pdf`}
              mimeType="application/pdf"
              downloadUrl={collectionOfficialReceiptContentUrl(collection.id)}
              loadContent={() => getProtectedFileContent(collectionOfficialReceiptContentUrl(collection.id), "Unable to load official receipt preview")}
              previewLabel="Preview receipt"
              downloadLabel="Download receipt"
            />}
          </Space>}
          {!physicalCash && collection.status !== "Reversed" && <Space wrap className="financeCollectionActions">
            {bankDisbursement && collection.status === "Pending" && collection.financingStatus === "Pending" && <Button size="small" loading={v2MutationKey === `financing-${collection.id}`} disabled={Boolean(paymentLoadError || paymentRefreshing)} onClick={() => void updateFinancing(collection, "Approved")}>Record bank approval</Button>}
            {bankDisbursement && collection.status === "Pending" && collection.financingStatus === "Approved" && <Button size="small" loading={v2MutationKey === `financing-${collection.id}`} disabled={Boolean(paymentLoadError || paymentRefreshing)} onClick={() => Modal.confirm({
      centered: true,
      width: dialogWidths.compact,
      rootClassName: "financeOverlay", title: "Record funds disbursed?", content: "Confirm the bank has released the funds. This will make the payment available for Finance reconciliation.", okText: "Record funds disbursed", cancelText: "Cancel", onOk: () => updateFinancing(collection, "Disbursed") })}>Record funds disbursed</Button>}
            {collection.status === "Pending" && !legacyUnlinkedTradeIn && <Tooltip title={canReconcile ? "" : evidenceUnavailable ? "Load the linked evidence before reconciliation." : !hasEvidence ? "Attach payment evidence before reconciliation." : "Bank financing must be disbursed before reconciliation."}><span><Button size="small" disabled={!canReconcile} loading={v2MutationKey === `reconcile-${collection.id}`} onClick={() => Modal.confirm({
      centered: true,
      width: dialogWidths.compact,
      rootClassName: "financeOverlay", title: tradeIn ? "Post trade-in credit? / 确认置换抵扣入账？" : "Reconcile and issue official receipt?",
      content: tradeIn ? `Confirm ${formatMoney(collection.amount)} against the linked trade-in agreement. Posting offsets both balances without moving bank funds and issues a customer receipt. / 请按置换协议确认金额。入账会同时冲减双方余额并开具收据，无需银行转账。` : "Confirm the amount is visible in the company account. Successful reconciliation automatically issues one official Customer Receipt using the linked evidence and records your action in the audit trail.",
      okText: tradeIn ? "Post credit / 抵扣入账" : "Reconcile & issue receipt",
      cancelText: "Cancel", onOk: () => reconcileV2Collection(collection) })}>{tradeIn ? "Post credit / 抵扣入账" : "Reconcile"}</Button></span></Tooltip>}
            {(collection.status === "Reconciled" || (collection.status === "Pending" && collection.method === "TradeInCredit")) && canApproveManagementReview && <Button size="small" danger disabled={Boolean(paymentLoadError || paymentRefreshing)} onClick={() => { setReverseCollectionId(collection.id); setReverseReason(""); }}>{collection.status === "Pending" ? "Cancel draft / 撤销草稿" : tradeIn ? "Reverse credit / 冲销抵扣" : "Reverse"}</Button>}
          </Space>}
        </article>;
      })}
    </section>
  );

  const renderInvoiceActions = (payment: PaymentRecord) => payment.invoice ? (
    <DocumentPreviewButton
      fileName={`${payment.invoice.invoiceNumber}.pdf`}
      mimeType="application/pdf"
      downloadUrl={financeInvoiceContentUrl(payment.invoice.id)}
      loadContent={() => getProtectedFileContent(financeInvoiceContentUrl(payment.invoice!.id), "Unable to load sales invoice preview")}
      previewLabel="Preview invoice"
      downloadLabel="Download invoice"
    />
  ) : null;

  const renderV2Actions = (payment: PaymentRecord) => (
    <Space className="tableActionGroup" wrap size={6}>
      <Button size="small" type="primary" onClick={() => openV2Details(payment.id)}>Details</Button>
      {renderInvoiceActions(payment)}
      {v2PrimaryAction(payment)}
    </Space>
  );

  const approveManagementReview = (payment: PaymentRecord) => {
    if (paymentLoadError || paymentRefreshing || legacySaving) return;
    Modal.confirm({
      centered: true,
      width: dialogWidths.compact,
      rootClassName: "financeOverlay",
      title: "Approve legacy payment management review?",
      content: `${plateFor(vehicles, payment.vehicleId)} · ${formatMoney(payment.nettPrice)} · ${payment.invoiceNumber || "No sales invoice"}. Confirm that the recorded sale and payment evidence have been reviewed. This records management approval; it does not reconcile the payment.`,
      okText: "Approve management review",
      cancelText: "Cancel",
      onOk: () => runLegacyMutation("payments", `collection-${payment.id}`, () => onApproveManagementReview(payment.id))
    });
  };

  const saveLegacyPayment = (payment: PaymentRecord, closeEditor = false) => {
    if (paymentLoadError || paymentRefreshing || legacySaving) return;
    const save = () => runLegacyMutation("payments", `collection-${payment.id}`, () => onUpdate(payment), closeEditor ? () => setFinanceEditorOpen(null) : undefined);
    const current = payments.find(item => item.id === payment.id);
    if (payment.status === "Reconciled" && current?.status !== "Reconciled") {
      const blockReason = paymentReconcileBlockReason({ ...payment, status: current?.status ?? "Pending" }, payments);
      if (blockReason) { message.warning(blockReason); return; }
      Modal.confirm({
      centered: true,
      width: dialogWidths.compact,
        rootClassName: "financeOverlay",
        title: "Reconcile legacy payment?",
        content: `${plateFor(vehicles, payment.vehicleId)} · ${formatMoney(payment.nettPrice)} · ${payment.receiptNumber || "No customer receipt"}. Confirm that the collection, management review, documents and checklist have been checked. This records the payment as Reconciled.`,
        okText: "Reconcile payment",
        cancelText: "Cancel",
        onOk: save
      });
    } else void save();
  };

  const renderLegacyPaymentActions = (payment: PaymentRecord) => (
    <Space className="tableActionGroup" wrap size={6}>
      <Button size="small" type="primary" onClick={() => selectPayment(payment.id)}>Details</Button>
      {canApproveManagementReview && !payment.bossChecked && <Button size="small" disabled={Boolean(paymentLoadError || paymentRefreshing) || legacySaving} loading={legacySaving} onClick={() => approveManagementReview(payment)}>Approve review</Button>}
      <Tooltip title={paymentReconcileBlockReason(payment, payments) ?? ""}>
        <span><Button size="small" onClick={() => saveLegacyPayment({ ...payment, status: "Reconciled" })} disabled={Boolean(paymentLoadError || paymentRefreshing) || !canReconcilePayment(payment, payments) || legacySaving}>Reconcile</Button></span>
      </Tooltip>
    </Space>
  );

  const renderCommissionActions = (commission: BrokerCommission) => (
    <Space className="tableActionGroup" wrap size={6}>
      <Button size="small" type="primary" onClick={() => selectBrokerCommission(commission.id)}>Details</Button>
      {commission.approvalStatus ? <>
        {canApproveCommissionClaim(commission.approvalStatus, canApproveManagementReview) && <Button size="small" onClick={() => Modal.confirm({
          centered: true,
          width: dialogWidths.compact,
          rootClassName: "financeOverlay",
          title: "Approve commission claim? / 批准佣金申报？",
          content: `${plateFor(vehicles, commission.vehicleId)} · ${formatMoney(commission.amount)}`,
          okText: "Approve / 批准",
          cancelText: "Cancel / 取消",
          onOk: () => runLegacyMutation("brokerCommissions", `commission-approve-${commission.id}`, async () => { await approveBrokerCommission(commission.id); }, () => { void onRetryRegister?.("brokerCommissions"); })
        })}>Approve / 批准</Button>}
        {canPayCommissionClaim(commission.approvalStatus, canManageFinance) && <Button size="small" onClick={() => Modal.confirm({
          centered: true,
          width: dialogWidths.compact,
          rootClassName: "financeOverlay",
          title: "Record commission payment? / 记录佣金付款？",
          content: `${plateFor(vehicles, commission.vehicleId)} · ${formatMoney(commission.amount)}. This marks the approved claim as paid.`,
          okText: "Record paid / 记录已付款",
          cancelText: "Cancel / 取消",
          onOk: () => runLegacyMutation("brokerCommissions", `commission-pay-${commission.id}`, async () => { await payBrokerCommission(commission.id); }, () => { void onRetryRegister?.("brokerCommissions"); })
        })}>Record paid / 记录付款</Button>}
      </> : <>
        <Button size="small" onClick={() => void runLegacyMutation("brokerCommissions", `commission-${commission.id}`, () => onUpdateBrokerCommission({ ...commission, isPaid: true }))} disabled={commission.isPaid || legacySaving || registerBlocked("brokerCommissions")}>Mark paid</Button>
        <Tooltip title="Record that the Malaysian commission tax form has been prepared">
          <span><Button size="small" onClick={() => void runLegacyMutation("brokerCommissions", `commission-${commission.id}`, () => onUpdateBrokerCommission({ ...commission, isPaid: commission.isPaid, cp58Required: true, cp58Prepared: true }))} disabled={!commission.cp58Required || commission.cp58Prepared || legacySaving || registerBlocked("brokerCommissions")}>Mark CP58 prepared</Button></span>
        </Tooltip>
        <Button size="small" onClick={() => void runLegacyMutation("brokerCommissions", `commission-${commission.id}`, () => onUpdateBrokerCommission({ ...commission, isPaid: false }))} disabled={!commission.isPaid || legacySaving || registerBlocked("brokerCommissions")}>Reopen</Button>
      </>}
    </Space>
  );

  const renderDailySpendActions = (spend: DailySpend) => (
    <Space className="tableActionGroup" wrap size={6}>
      <Button size="small" type="primary" onClick={() => selectDailySpend(spend.id)}>Details</Button>
      <Button size="small" onClick={() => void runLegacyMutation("dailySpends", `spend-${spend.id}`, () => onUpdateDailySpend(payDailySpend(spend)))} disabled={spend.isPaid || legacySaving || registerBlocked("dailySpends")}>Mark paid</Button>
      <Button size="small" onClick={() => void runLegacyMutation("dailySpends", `spend-${spend.id}`, () => onUpdateDailySpend({ ...spend, isPaid: false }))} disabled={!canReopenPaidDailySpend(spend) || legacySaving || registerBlocked("dailySpends")}>Reopen</Button>
    </Space>
  );

  const renderDebtActions = (debt: DebtRecoveryCase) => {
    const payment = paymentForDebtRecovery(debt, paymentsById);
    return (
      <Space className="tableActionGroup" wrap size={6}>
        <Button size="small" type="primary" onClick={() => selectDebtRecovery(debt.id)}>Details</Button>
        {payment && canAddDebtRecoveryPayment(debt, payment) && <Button size="small" disabled={Boolean(paymentLoadError || paymentRefreshing || registerBlocked("debtRecoveries"))} onClick={() => openAddPayment(payment, debt.id)}>Add payment</Button>}
        <Button size="small" onClick={() => onOpenCustomer(debt.customerId)}>Customer 360</Button>
        {debt.status === "Open" ? (
          <Button size="small" disabled={legacySaving || registerBlocked("debtRecoveries")} onClick={() => void runLegacyMutation("debtRecoveries", `debt-${debt.id}`, () => onUpdateDebtRecovery({ ...debt, status: "FollowedUp" }))}>Mark followed up</Button>
        ) : (
          <Button size="small" onClick={() => void runLegacyMutation("debtRecoveries", `debt-${debt.id}`, () => onUpdateDebtRecovery({ ...debt, status: "Closed" }))} disabled={debt.status === "Closed" || legacySaving || registerBlocked("debtRecoveries")}>Close</Button>
        )}
      </Space>
    );
  };

  const renderVoucherDocument = (voucher: PaymentVoucher) => (
    <DocumentPreviewButton
      fileName={`YSV-${voucher.issuedDate.replaceAll("-", "")}-${voucher.id.replaceAll("-", "").slice(0, 6).toUpperCase()}.pdf`}
      mimeType="application/pdf"
      downloadUrl={paymentVoucherPdfUrl(voucher.id)}
      loadContent={() => getProtectedFileContent(paymentVoucherPdfUrl(voucher.id), "Unable to load payment voucher preview")}
      previewLabel="Preview PDF"
      downloadLabel="Download PDF"
    />
  );

  const renderVoucherActions = (voucher: PaymentVoucher) => (
    <Space className="tableActionGroup financeVoucherActions" wrap size={6}>
      <Button size="small" type="primary" onClick={() => selectPaymentVoucher(voucher.id)}>Details</Button>
      {renderVoucherDocument(voucher)}
      {voucher.status === "Pending" && <Button size="small" disabled={registerBlocked("paymentVouchers")} onClick={() => confirmApproveVoucher(voucher)}>Approve</Button>}
      {voucher.status === "Approved" && <Button size="small" disabled={registerBlocked("paymentVouchers")} onClick={() => confirmMarkVoucherPaid(voucher)}>Mark paid</Button>}
      {canClassifyVoucher(voucher) && <Button size="small" disabled={registerBlocked("paymentVouchers")} onClick={() => setClassifyVoucherId(voucher.id)}>Classify payment / 分类付款</Button>}
    </Space>
  );

  function bankInfo(payment: PaymentRecord) {
    if (payment.saleKind === "Cash") return <Typography.Text>Cash sale / 现金成交</Typography.Text>;
    if (bankStatusLoading) return <Typography.Text type="secondary">Loading / 正在读取</Typography.Text>;
    if (bankStatusError) return <Typography.Text type="secondary">Unavailable / 暂时无法读取</Typography.Text>;
    const bank = bankStatuses.get(payment.id);
    if (bank?.source === "Ambiguous") return <Typography.Text type="warning">Multiple matching loans / 多笔贷款待核对</Typography.Text>;
    if (!bank || bank.source === "Unavailable") return <Typography.Text type="secondary">Loan details unavailable / 暂无可靠贷款资料</Typography.Text>;
    const bankLabel = bank.bankName || "Bank not recorded / 未记录银行";
    const amountLabel = bank.loanAmount != null ? formatMoney(bank.loanAmount) : "Amount not recorded / 未记录金额";
    const status = bank.source === "Loan" ? "Bank invoice not issued / 尚未开银行发票" :
      bank.status === "Pending" ? "Pending / 待处理" : bank.status === "Posted" ? "Posted / 已寄出" :
      bank.status === "Disbursed" ? "Disbursed / 已放款" : "Status unavailable / 状态不可用";
    return <Space direction="vertical" size={0}><span>{bankLabel} · {amountLabel}</span><Tag>{status}</Tag></Space>;
  }
  const columns: ColumnsType<PaymentRecord> = [
    {
      title: "Vehicle / 车辆",
      dataIndex: "vehicleId",
      render: (vehicleId) => (
        <Space direction="vertical" size={0}>
          <Typography.Text type="secondary">{plateFor(vehicles, vehicleId)}</Typography.Text>
          <Typography.Text strong>{financeVehicleDescription(vehicles, vehicleId)}</Typography.Text>
        </Space>
      )
    },
    { title: "Created / 建立时间", dataIndex: "createdAt", render: (value) => formatDisplayDateTime(value) },
    { title: "Bank & loan / 银行与贷款", render: (_, payment) => bankInfo(payment) },
    {
      title: "Collected / 已收",
      render: (_, row) => isFinanceV2(row) ? formatMoney(row.collectedAmount ?? 0) : <Tag color={row.status === "Reconciled" ? "green" : "orange"}>{row.status}</Tag>
    },
    {
      title: "Balance Due / 未收",
      render: (_, row) => isFinanceV2(row) ? <Space direction="vertical" size={0}>{formatMoney(row.balanceAmount ?? row.nettPrice)}<CollectionAvailability payment={row} /></Space> : (
        <Space direction="vertical" size={0}>
          <Typography.Text>{row.receiptNumber || "No customer receipt"}</Typography.Text>
          <Typography.Text type="secondary">{row.invoiceNumber || "No sales invoice"}</Typography.Text>
        </Space>
      )
    },
    {
      title: "Status & Sales Invoice / 状态与销售发票",
      render: (_, row) => isFinanceV2(row) ? (
        <Space direction="vertical" size={2}>
          <Tag color={receivableStatusColor(row.receivableStatus)}>{receivableStatusLabel(row.receivableStatus)}</Tag>
          {!row.invoice && <Typography.Text type="secondary">Sales invoice not issued</Typography.Text>}
        </Space>
      ) : (
        <Space wrap size={4}>
          <Tag>Legacy</Tag>
          <Tag color={row.bossChecked ? "green" : "orange"}>{row.bossChecked ? "Reviewed" : "Review pending"}</Tag>
          {paymentChecklistReady(row) ? <Tag color="green">Checklist done</Tag> : <Tag color="gold">Checklist pending</Tag>}
        </Space>
      )
    },
    {
      title: "Action / 操作",
      fixed: "right",
      width: 300,
      render: (_, row) => isFinanceV2(row) ? renderV2Actions(row) : renderLegacyPaymentActions(row)
    }
  ];

  const dailySpendColumns: ColumnsType<DailySpend> = [
    { title: "Description / 项目", dataIndex: "description" },
    { title: "Amount / 金额", dataIndex: "amount", render: (value) => formatMoney(value) },
    { title: "Due / 到期", dataIndex: "dueDate" },
    { title: "Status / 状态", dataIndex: "isPaid", render: (isPaid) => <Tag color={isPaid ? "green" : "red"}>{isPaid ? "Paid" : "Due"}</Tag> },
    {
      title: "Action / 操作",
      fixed: "right",
      width: 270,
      render: (_, row) => renderDailySpendActions(row)
    }
  ];
  const brokerCommissionColumns: ColumnsType<BrokerCommission> = [
    {
      title: shortformLabel("CP58", "Malaysian commission tax form"),
      render: (_, row) => row.cp58Required
        ? <Tag color={row.cp58Prepared ? "green" : "gold"}>{row.cp58Prepared ? "Prepared" : "Required"}</Tag>
        : <Tag>Not Required</Tag>
    },
    { title: "Car Plate / 车牌", width: 120, dataIndex: "vehicleId", render: (vehicleId) => plateFor(vehicles, vehicleId) },
    { title: "Broker / 经纪人", dataIndex: "brokerName" },
    { title: "Delivery date / 交车日期", width: 150, dataIndex: "deliveryDate", render: (value) => value ? dayjs(value).format("DD MMM YYYY") : "—" },
    { title: "Deal date / 成交日期", width: 150, dataIndex: "dealDate", render: (value) => value ? dayjs(value).format("DD MMM YYYY") : "—" },
    { title: "Boss selling / 老板售价", width: 150, dataIndex: "bossSellingPrice", render: (value) => formatMoney(value) },
    { title: "Actual deal / 实际成交价", width: 150, dataIndex: "actualDealPrice", render: (value) => formatMoney(value) },
    { title: "Actual − boss / 实际减老板", width: 160, render: (_, row) => formatOptionalCommissionMoney(commissionPriceDifference(row)) },
    { title: "Due Date / 到期日", width: 150, dataIndex: "dueDate", render: (_, row) => row.dueDate ? dayjs(row.dueDate).format("DD MMM YYYY") : row.isPaid ? "—" : <Tag color="gold">Date required</Tag> },
    { title: "Commission / 佣金", width: 170, dataIndex: "amount", render: (value) => formatMoney(value) },
    { title: "Status / 状态", render: (_, row) => <Tag color={row.approvalStatus ? commissionClaimStatusColor(row.approvalStatus) : row.isPaid ? "green" : "orange"}>{brokerCommissionStatus(row)}</Tag> },
    {
      title: "Action / 操作",
      fixed: "right",
      width: 270,
      render: (_, row) => renderCommissionActions(row)
    }
  ];
  const debtRecoveryColumns: ColumnsType<DebtRecoveryCase> = [
    { title: "Car Plate / 车牌", dataIndex: "vehicleId", render: (vehicleId) => plateFor(vehicles, vehicleId) },
    { title: "Balance / 欠款", dataIndex: "balanceAmount", render: (value) => formatMoney(value) },
    { title: "Status / 状态", dataIndex: "status", render: (status) => <Tag color={status === "Closed" ? "green" : status === "FollowedUp" ? "blue" : "orange"}>{financeStatusLabel(status)}</Tag> },
    {
      title: "Action / 操作",
      fixed: "right",
      width: 360,
      render: (_, row) => renderDebtActions(row)
    }
  ];
  const paymentVoucherColumns: ColumnsType<PaymentVoucher> = [
    { title: "Car Plate / 车牌", dataIndex: "vehicleId", render: (vehicleId) => plateFor(vehicles, vehicleId) },
    { title: "Payee / 收款人", dataIndex: "payeeName" },
    { title: "Purpose / 用途", dataIndex: "purpose" },
    { title: "Amount / 金额", dataIndex: "amount", render: (value) => formatMoney(value) },
    { title: "Issued / 日期", dataIndex: "issuedDate" },
    { title: "Status / 状态", dataIndex: "status", render: (status) => <Tag color={status === "Paid" ? "green" : status === "Approved" ? "blue" : "orange"}>{status}</Tag> },
    { title: "Notes / 备注", dataIndex: "notes", render: (value) => value || "-" },
    {
      title: "Action / 操作",
      fixed: "right",
      width: 300,
      render: (_, row) => renderVoucherActions(row)
    }
  ];
  const purchaseInvoiceColumns: ColumnsType<PurchaseInvoice> = [
    { title: "Car Plate / 车牌", render: (_, invoice) => plateFor(vehicles, invoice.vehicleId) },
    { title: "Invoice / 发票", dataIndex: "invoiceNumber" },
    { title: "SBI / 卖方身份", render: (_, invoice) => {
      const revision = invoice.currentRevision;
      return revision ? `${revision.sellerType === "Company" ? "Company" : "Private"} · ${revision.sellerName}` : "Legacy supplier";
    } },
    { title: "Version / 版本", render: (_, invoice) => invoice.sourceType === "OwnerAcquisition" ? `V${invoice.currentRevisionNumber ?? invoice.currentRevision?.revisionNumber ?? 1}` : "Legacy" },
    { title: "Invoice Date / 日期", dataIndex: "invoiceDate", render: (value) => value || "-" },
    { title: "Lines / 分类", render: (_, invoice) => (invoice.lines ?? []).map((line) => line.lineType).join(", ") || "-" },
    { title: "Amount / 金额", dataIndex: "amount", render: (value) => formatMoney(Number(value)) },
    { title: "Official / 正式", render: (_, invoice) => invoice.sourceType === "OwnerAcquisition" ? <Tag color="blue">Issued</Tag> : <Tag>Legacy record</Tag> },
    { title: "Finance Review / 财务审核", dataIndex: "accountingStatus", render: (value) => <Tag color={value === "FinanceConfirmed" ? "green" : "gold"}>{value === "FinanceConfirmed" ? "Finance confirmed" : "Pending Finance review"}</Tag> },
    { title: "AutoCount / 入账", render: (_, invoice) => invoice.autoCountKeyed ? <Tag color="green">Keyed · {invoice.autoCountInvoiceNumber}</Tag> : <Tag color="gold">Not keyed</Tag> },
    {
      title: "Action / 操作",
      fixed: "right",
      width: 240,
      render: (_, invoice) => {
        const displayedRevision = invoice.currentRevisionNumber ?? invoice.currentRevision?.revisionNumber;
        const ownerVersionUnavailable = invoice.sourceType === "OwnerAcquisition" && displayedRevision === undefined;
        return <Space direction="vertical" size={6} className="fullWidth">
          {purchaseInvoiceConfirmationError?.invoiceId === invoice.id && <PurchaseInvoiceConfirmationError error={purchaseInvoiceConfirmationError.message} onClose={() => setPurchaseInvoiceConfirmationError(undefined)} />}
          <Space className="tableActionGroup" wrap size={6}>
            {invoice.sourceType === "OwnerAcquisition" && <Button size="small" type="primary" onClick={() => setPurchaseInvoiceDetailsId(invoice.id)}>Details</Button>}
            {invoice.accountingStatus !== "FinanceConfirmed" && <Tooltip title={ownerVersionUnavailable ? "Reload the issued invoice version before Finance confirmation." : undefined}><span><Button size="small" loading={confirmingPurchaseInvoiceId === invoice.id} disabled={ownerVersionUnavailable || purchaseInvoiceLoad.loading || Boolean(purchaseInvoiceLoad.error)} onClick={() => void confirmPurchaseInvoice(invoice)}>Confirm version</Button></span></Tooltip>}
          </Space>
        </Space>;
      }
    }
  ];
  const legacyPayments = newestRecordsFirst(payments.filter(payment => !isFinanceV2(payment)), record => record.createdAt);
  const outstandingLegacyCount = legacyPayments.filter(payment => payment.status !== "Reconciled").length;
  const salesInvoicePayments = newestRecordsFirst(visibleSalesInvoicePayments(payments), record => record.createdAt);
  const recallSettled = Boolean(financeKeyword.trim() || String(financeFieldFilters.plate ?? "").trim() || financeStatus || dashboardFocus.vehicleId);
  const visibleSales = recallSettled ? salesInvoicePayments : salesInvoicePayments.filter(payment => !settledInvoiceHidden(payment, dashboardToday));
  const filteredPayments = filterFinanceRowsByFields(filterFinanceRows(visibleSales, financeKeyword, financeStatus, (payment) => [
    plateFor(vehicles, payment.vehicleId)
  ], (payment) => isFinanceV2(payment)
    ? [
        payment.receivableStatus ?? "Draft", bankStatuses.get(payment.id)?.status ?? "",
        ...(payment.collections ?? []).flatMap((collection) => [collection.status, collection.financingStatus])
      ]
    : payment.status), financeFieldFilters, (payment) => ({
      plate: plateFor(vehicles, payment.vehicleId)
    })).filter((payment) => matchesDashboardFinanceFocus(
    dashboardFocus,
    payment.vehicleId,
    dashboardFocus.attention === "open" ? isFinanceV2(payment) ? payment.receivableStatus !== "Paid" : payment.status !== "Reconciled" : true
  ));
  const filteredSettlements = filterFinanceRowsByFields(filterFinanceRows(newestRecordsFirst(settlements, record => record.deadline), financeKeyword, financeStatus, (settlement) => [
    plateFor(vehicles, settlement.vehicleId), contactFor(owners, settlement.ownerId), settlement.deadline
  ], (settlement) => settlement.isPaid ? "Paid" : "Due"), financeFieldFilters, (settlement) => ({ plate: plateFor(vehicles, settlement.vehicleId), owner: contactFor(owners, settlement.ownerId), deadline: settlement.deadline })).filter((settlement) => matchesDashboardFinanceFocus(dashboardFocus, settlement.vehicleId, settlementMatchesDashboardAttention(settlement, dashboardFocus.attention, dashboardToday)));
  const filteredDailySpends = filterFinanceRowsByFields(filterFinanceRows(newestRecordsFirst(dailySpends, record => record.dueDate), financeKeyword, financeStatus, (spend) => [spend.description, spend.dueDate], (spend) => spend.isPaid ? "Paid" : "Due"), financeFieldFilters, (spend) => ({ description: spend.description, dueDate: spend.dueDate })).filter((spend) => matchesDashboardFinanceFocus(dashboardFocus, undefined, dailySpendMatchesDashboardAttention(spend, dashboardFocus.attention, dashboardToday)));
  const filteredBrokerCommissions = filterCommissionClaims(filterFinanceRowsByFields(filterFinanceRows(newestRecordsFirst(brokerCommissions, record => record.deliveryDate ?? record.dueDate), financeKeyword, financeStatus, (commission) => [
    plateFor(vehicles, commission.vehicleId), commission.brokerName
  ], (commission) => brokerCommissionStatus(commission)), financeFieldFilters, (commission) => ({ plate: plateFor(vehicles, commission.vehicleId), broker: commission.brokerName })).filter((commission) => matchesDashboardFinanceFocus(dashboardFocus, commission.vehicleId)), { month: commissionMonth, broker: commissionBroker });
  const filteredDebtRecoveries = filterFinanceRowsByFields(filterFinanceRows(newestRecordsFirst(debtRecoveries, record => record.followUpDate), financeKeyword, financeStatus, (debt) => [
    plateFor(vehicles, debt.vehicleId)
  ], (debt) => debt.status), financeFieldFilters, (debt) => ({ plate: plateFor(vehicles, debt.vehicleId) })).filter((debt) => matchesDashboardFinanceFocus(dashboardFocus, debt.vehicleId, dashboardFocus.attention === "open" ? debt.status !== "Closed" : true));
  const filteredPaymentVouchers = filterFinanceRowsByFields(filterFinanceRows(newestRecordsFirst(paymentVouchers, record => record.issuedDate), financeKeyword, financeStatus, (voucher) => [
    plateFor(vehicles, voucher.vehicleId), voucher.payeeName, voucher.purpose, voucher.issuedDate, voucher.notes
  ], (voucher) => voucher.status), financeFieldFilters, (voucher) => ({ plate: plateFor(vehicles, voucher.vehicleId), payee: voucher.payeeName, purpose: voucher.purpose, issuedDate: voucher.issuedDate })).filter((voucher) => matchesDashboardFinanceFocus(dashboardFocus, voucher.vehicleId, dashboardFocus.attention === "open" ? voucher.status !== "Paid" : dashboardFocus.attention === "due" ? voucher.status !== "Paid" && voucher.issuedDate <= dashboardToday : true));
  const filteredPurchaseInvoices = filterFinanceRows(
    newestRecordsFirst(purchaseInvoices, record => record.invoiceDate),
    String(purchaseInvoiceFieldFilters.invoiceSearch ?? ""),
    purchaseInvoiceFieldFilters.status ? String(purchaseInvoiceFieldFilters.status) : undefined,
    (invoice) => [
      plateFor(vehicles, invoice.vehicleId), invoice.invoiceNumber, invoice.invoiceDate, invoice.purchaseDate,
      String(invoice.amount), invoice.sourceType, ...(invoice.lines ?? []).flatMap((line) => [line.lineType, line.description, String(line.amount)])
    ],
    (invoice) => invoice.accountingStatus === "FinanceConfirmed" ? "Confirmed" : "Draft"
  );
  const financeStatusOptions = statusOptionsForFinanceTab(financeTab);
  const distinctCommissionBrokers = new Map(brokerCommissions.map(commission => [commissionBrokerKey(commission), commission]));
  const commissionBrokerOptionMap = new Map(Array.from(distinctCommissionBrokers, ([value, commission]) => {
    const agent = salesAgents.find(person => person.id === commission.brokerUserId);
    const detail = commission.brokerUserId ? agent?.email || plateFor(vehicles, commission.vehicleId) : "Legacy / 旧记录";
    return [value, { value, label: `${agent?.displayName || commission.brokerName} · ${detail}` }] as const;
  }));
  for (const agent of salesAgents.filter(person => person.roles.includes("Sales"))) {
    const value = commissionBrokerKey({ brokerUserId: agent.id, brokerName: agent.displayName });
    if (!commissionBrokerOptionMap.has(value)) commissionBrokerOptionMap.set(value, { value, label: `${agent.displayName} · ${agent.email}` });
  }
  const commissionBrokerOptions = Array.from(commissionBrokerOptionMap.values()).sort((left, right) => left.label.localeCompare(right.label));
  const searchCopy = financeSearchCopy(financeTab);
  const financeKeywordFields = financeKeywordSearchFields(financeTab);
  const activeFinanceList = financeTab === "settlements"
    ? { filtered: filteredSettlements.length, total: settlements.length }
    : financeTab === "commissions"
      ? { filtered: filteredBrokerCommissions.length, total: brokerCommissions.length }
      : financeTab === "debt"
        ? { filtered: filteredDebtRecoveries.length, total: debtRecoveries.length }
        : financeTab === "vouchers"
          ? { filtered: filteredPaymentVouchers.length, total: paymentVouchers.length }
          : financeTab === "daily"
            ? { filtered: filteredDailySpends.length, total: dailySpends.length }
            : { filtered: filteredPayments.length, total: salesInvoicePayments.length };
  const financeFiltersActive = Boolean(financeKeyword.trim() || financeStatus || commissionMonth || commissionBroker || Object.values(financeFieldFilters).some((value) => String(value ?? "").trim()) || dashboardFocusActive);
  const financeNativeSearch = {
    fields: [
      ...financeKeywordFields,
      { name: "status", label: "Status", placeholder: "All statuses", options: financeStatusOptions }
    ],
    values: { ...financeFieldFilters, status: financeStatus },
    onSubmit: (values: Record<string, unknown>) => {
      setFinanceFieldFilters(Object.fromEntries(financeKeywordFields
        .map((field) => [field.name, values[field.name]] as const)
        .filter(([, value]) => String(value ?? "").trim())));
      setFinanceStatus(values.status ? String(values.status) : undefined);
      setFinancePage(1);
    },
    onReset: () => {
      setFinanceKeyword("");
      setFinanceFieldFilters({});
      setFinanceStatus(undefined);
      setFinancePage(1);
    }
  };
  const registerForTab: Partial<Record<string, FinanceRegisterKey>> = { commissions: "brokerCommissions", debt: "debtRecoveries", vouchers: "paymentVouchers", daily: "dailySpends" };
  const activeRegister = registerForTab[financeTab];
  const activeLoad = activeRegister ? registerLoadState?.[activeRegister] : financeTab === "settlements"
    ? { loading: settlementRefreshing, error: settlementLoadError }
    : financeTab === "cash-custody" ? { loading: cashCustodyRefreshing, error: cashCustodyLoadError }
      : { loading: paymentRefreshing, error: paymentLoadError };
  const unknownSummary = activeLoad?.error ? "Unavailable" : activeLoad?.loading ? "Loading" : null;
  const activeRegisterLabel = activeRegister ? ({ brokerCommissions: "Broker commissions", debtRecoveries: "Debt recovery", paymentVouchers: "Payment vouchers", dailySpends: "Daily spend" } as const)[activeRegister] : "";
  const financeFilters = (
    <>
    {activeRegister && <FinanceListNotice label={activeRegisterLabel} loading={activeLoad?.loading} error={activeLoad?.error} onRetry={onRetryRegister ? () => onRetryRegister(activeRegister) : undefined} />}
    <Space wrap className="toolbarForm financeToolbarForm pageFilterMobileOnly">
      <Input.Search
        aria-label={searchCopy.ariaLabel}
        className="financeKeywordFilter"
        allowClear
        value={financeKeyword}
        placeholder={searchCopy.placeholder}
        onChange={(event) => {
          setFinanceKeyword(event.target.value);
          setFinancePage(1);
        }}
        onSearch={(value) => {
          setFinanceKeyword(value);
          setFinancePage(1);
        }}
      />
      <Select
        allowClear
        aria-label="Filter finance records by status"
        className="financeStatusFilter"
        options={financeStatusOptions}
        placeholder="All statuses"
        value={financeStatus}
        onChange={(value) => {
          setFinanceStatus(value);
          setFinancePage(1);
        }}
      />
      <Tag color={financeFiltersActive ? "blue" : undefined}>{unknownSummary ?? (financeFiltersActive ? `${activeFinanceList.filtered} of ${activeFinanceList.total} matching` : `${activeFinanceList.total} record${activeFinanceList.total === 1 ? "" : "s"}`)}</Tag>
      {dashboardFocusActive && <Button
        onClick={() => onClearDashboardFocus(financeTab)}
      >
        Clear dashboard focus
      </Button>}
      {(financeKeyword.trim() || financeStatus || commissionMonth || commissionBroker) && <Button
        onClick={() => {
          setFinanceKeyword("");
          setFinanceFieldFilters({});
          setFinanceStatus(undefined);
          setCommissionMonth(undefined);
          setCommissionBroker(undefined);
          setFinancePage(1);
        }}
      >
        Clear filters
      </Button>}
    </Space>
    {financeTab === "commissions" && <Space wrap className="financeCommissionFilters">
      <DatePicker
        allowClear
        picker="month"
        aria-label="Filter broker commissions by deal month"
        className="financeStatusFilter"
        placeholder="Deal month / 成交月份"
        value={commissionMonth ? dayjs(`${commissionMonth}-01`) : null}
        format="MMM YYYY"
        onChange={(value) => { setCommissionMonth(value?.format("YYYY-MM")); setFinancePage(1); }}
      />
      <Select
        allowClear
        showSearch
        optionFilterProp="label"
        aria-label="Filter broker commissions by broker"
        className="financeStatusFilter"
        options={commissionBrokerOptions}
        placeholder="Broker / 经纪人"
        value={commissionBroker}
        onChange={(value) => { setCommissionBroker(value); setFinancePage(1); }}
      />
    </Space>}
    </>
  );
  const purchaseInvoiceFiltersActive = Boolean(String(purchaseInvoiceFieldFilters.invoiceSearch ?? "").trim() || String(purchaseInvoiceFieldFilters.status ?? "").trim());
  const purchaseInvoiceNativeSearch = {
    fields: [
      { name: "invoiceSearch", label: "Invoice, plate or date", placeholder: "Invoice number, plate, date or amount" },
      { name: "status", label: "Finance review", placeholder: "All statuses", options: [
        { value: "Draft", label: "Draft" },
        { value: "Confirmed", label: "Confirmed" }
      ] }
    ],
    values: purchaseInvoiceFieldFilters,
    onSubmit: (values: Record<string, unknown>) => {
      setPurchaseInvoiceFieldFilters({ invoiceSearch: values.invoiceSearch, status: values.status });
      setPurchaseInvoicePage(1);
    },
    onReset: () => {
      setPurchaseInvoiceFieldFilters({});
      setPurchaseInvoicePage(1);
    }
  };
  const purchaseInvoiceFilters = (
    <Space wrap className="toolbarForm financeToolbarForm pageFilterMobileOnly">
      <Input.Search
        allowClear
        aria-label="Search purchase invoices by invoice number, plate, date, amount, or line"
        className="financeKeywordFilter"
        placeholder="Search invoice, plate, date or amount"
        value={String(purchaseInvoiceFieldFilters.invoiceSearch ?? "")}
        onChange={(event) => {
          setPurchaseInvoiceFieldFilters((current) => ({ ...current, invoiceSearch: event.target.value }));
          setPurchaseInvoicePage(1);
        }}
        onSearch={(value) => {
          setPurchaseInvoiceFieldFilters((current) => ({ ...current, invoiceSearch: value }));
          setPurchaseInvoicePage(1);
        }}
      />
      <Select
        allowClear
        aria-label="Filter purchase invoices by finance review"
        className="financeStatusFilter"
        options={[{ value: "Draft", label: "Draft" }, { value: "Confirmed", label: "Confirmed" }]}
        placeholder="All finance reviews"
        value={purchaseInvoiceFieldFilters.status}
        onChange={(value) => {
          setPurchaseInvoiceFieldFilters((current) => ({ ...current, status: value }));
          setPurchaseInvoicePage(1);
        }}
      />
      <Tag color={purchaseInvoiceFiltersActive ? "blue" : undefined}>{purchaseInvoiceLoad.error ? "Unavailable" : purchaseInvoiceLoad.loading ? "Loading" : purchaseInvoiceFiltersActive ? `${filteredPurchaseInvoices.length} of ${purchaseInvoices.length} matching` : `${purchaseInvoices.length} invoice${purchaseInvoices.length === 1 ? "" : "s"}`}</Tag>
      {purchaseInvoiceFiltersActive && <Button onClick={() => {
        setPurchaseInvoiceFieldFilters({});
        setPurchaseInvoicePage(1);
      }}>Clear filters</Button>}
    </Space>
  );
  const paymentPage = financePageFor(filteredPayments.length, financePage, financePageSize);
  const dailySpendPage = financePageFor(filteredDailySpends.length, financePage, financePageSize);
  const brokerCommissionPage = financePageFor(filteredBrokerCommissions.length, financePage, financePageSize);
  const debtRecoveryPage = financePageFor(filteredDebtRecoveries.length, financePage, financePageSize);
  const paymentVoucherPage = financePageFor(filteredPaymentVouchers.length, financePage, financePageSize);
  const purchaseInvoicePageNumber = financePageFor(filteredPurchaseInvoices.length, purchaseInvoicePage, financePageSize);
  const visiblePayments = pageFinanceRows(filteredPayments, paymentPage, financePageSize);
  const visibleDailySpends = pageFinanceRows(filteredDailySpends, dailySpendPage, financePageSize);
  const visibleBrokerCommissions = pageFinanceRows(filteredBrokerCommissions, brokerCommissionPage, financePageSize);
  const visibleDebtRecoveries = pageFinanceRows(filteredDebtRecoveries, debtRecoveryPage, financePageSize);
  const visiblePaymentVouchers = pageFinanceRows(filteredPaymentVouchers, paymentVoucherPage, financePageSize);
  const visiblePurchaseInvoices = pageFinanceRows(filteredPurchaseInvoices, purchaseInvoicePageNumber, financePageSize);
  const paymentEmptyText = paymentLoadError ? "Records unavailable. Retry to load this list." : paymentRefreshing ? "Loading records…" : financeEmptyText(salesInvoicePayments.length, filteredPayments.length, "sales invoice records");
  const dailySpendEmptyText = registerLoadState?.dailySpends?.error ? "Records unavailable. Retry to load this list." : registerLoadState?.dailySpends?.loading ? "Loading records…" : financeEmptyText(dailySpends.length, filteredDailySpends.length, "daily spend records");
  const brokerCommissionEmptyText = registerLoadState?.brokerCommissions?.error ? "Records unavailable. Retry to load this list." : registerLoadState?.brokerCommissions?.loading ? "Loading records…" : financeEmptyText(brokerCommissions.length, filteredBrokerCommissions.length, "broker commissions");
  const debtRecoveryEmptyText = registerLoadState?.debtRecoveries?.error ? "Records unavailable. Retry to load this list." : registerLoadState?.debtRecoveries?.loading ? "Loading records…" : financeEmptyText(debtRecoveries.length, filteredDebtRecoveries.length, "debt recovery cases");
  const paymentVoucherEmptyText = registerLoadState?.paymentVouchers?.error ? "Records unavailable. Retry to load this list." : registerLoadState?.paymentVouchers?.loading ? "Loading records…" : financeEmptyText(paymentVouchers.length, filteredPaymentVouchers.length, "payment vouchers");
  const purchaseInvoiceEmptyText = purchaseInvoiceLoad.error ? "Records unavailable. Retry to load this list." : purchaseInvoiceLoad.loading ? "Loading records…" : financeEmptyText(purchaseInvoices.length, filteredPurchaseInvoices.length, "purchase invoices");
  const outstanding = salesInvoicePayments.reduce((sum, payment) => sum + (payment.balanceAmount ?? payment.nettPrice), 0);
  const settlementSummary = settlementTotals(settlements);
  const settlementOutstanding = settlementSummary.toPay;
  const dailySpendOutstanding = dailySpends.filter((spend) => !spend.isPaid).reduce((sum, spend) => sum + spend.amount, 0);
  const requestedCommissionTotal = filteredBrokerCommissions.filter(commission => commission.approvalStatus).reduce((sum, commission) => sum + commission.amount, 0);
  const commissionBalanceDue = filteredBrokerCommissions.filter(isCommissionUnpaid).reduce((sum, commission) => sum + commission.amount, 0);
  const debtOutstanding = debtRecoveries.filter((debt) => debt.status !== "Closed").reduce((sum, debt) => sum + debt.balanceAmount, 0);
  const voucherOutstanding = paymentVouchers.filter((voucher) => voucher.status !== "Paid").reduce((sum, voucher) => sum + voucher.amount, 0);
  const activeFinanceSummary = (() => {
    switch (financeTab) {
      case "cash-custody":
        return [
          { label: "Open custody", value: cashHandovers.filter((handover) => handover.status !== "Receipted" && handover.status !== "Rejected").length },
          { label: "Receipts", value: cashHandovers.filter((handover) => Boolean(handover.officialReceiptId)).length },
          { label: "Open cash value", value: formatMoney(cashHandovers.filter((handover) => handover.status !== "Receipted" && handover.status !== "Rejected").reduce((total, handover) => total + handover.amount, 0)) }
        ];
      case "settlements":
        return [
          { label: "Bank debt to pay", value: settlementLoadError ? "Unavailable" : formatMoney(settlements.filter(row => row.direction === "PayBank" && !row.isPaid && !row.supersededById).reduce((total, row) => total + row.amount, 0)) },
          { label: "Done", value: settlements.filter(row => row.direction === "PayBank" && row.isPaid).length },
          { label: "Previous records", value: settlements.filter(row => row.direction !== "PayBank").length }
        ];
      case "commissions":
        return [
          { label: "Rows / 条数", value: filteredBrokerCommissions.length },
          { label: "Requested total / 申领总额", value: formatMoney(requestedCommissionTotal) },
          { label: "Balance to pay / 待付金额", value: formatMoney(commissionBalanceDue) }
        ];
      case "debt":
        return [
          { label: "Cases", value: debtRecoveries.length },
          { label: "Open", value: debtRecoveries.filter((debt) => debt.status !== "Closed").length },
          { label: "Balance", value: formatMoney(debtOutstanding) }
        ];
      case "vouchers":
        return [
          { label: "Rows", value: paymentVouchers.length },
          { label: "Open", value: paymentVouchers.filter((voucher) => voucher.status !== "Paid").length },
          { label: "Amount", value: formatMoney(voucherOutstanding) }
        ];
      case "daily":
        return [
          { label: "Rows", value: dailySpends.length },
          { label: "Due", value: dailySpends.filter((spend) => !spend.isPaid).length },
          { label: "Amount", value: formatMoney(dailySpendOutstanding) }
        ];
      default:
        return [
          { label: "Sales", value: salesInvoicePayments.length },
          { label: "Need collection", value: salesInvoicePayments.filter((payment) => payment.receivableStatus !== "Paid").length },
          { label: "Balance due", value: formatMoney(outstanding) }
        ];
    }
  })();

  return (
    <Space direction="vertical" size={16} className="fullWidth financePage">
      <ProCard>
        <ResponsiveSectionTabs
          sectionLabel="Finance section / 财务分区"
          activeKey={financeTab}
          onChange={changeFinanceTab}
          items={[
            ...(canManageFinance ? [
              { key: "payments", label: "Sales Invoices & Collections / 销售发票与收款" },
              ...(financeTab === "collection-ageing" ? [{ key: "collection-ageing", label: "Collection ageing / 收款账龄" }] : []),
              ...(canApproveManagementReview ? [{ key: "settlements", label: "Settlement / 结算" }] : []),
              { key: "commissions", label: "Broker Commission / 经纪佣金" },
              { key: "debt", label: "Debt Recovery / 欠款追讨" },
              { key: "vouchers", label: "Approvals & Vouchers / 审核与付款凭证" },
              { key: "daily", label: "Daily Spend / 日常支出" }
            ] : []),
            { key: "cash-custody", label: "Cash Handover / Official Receipts" }
          ]}
        />
        {financeTab !== "collection-ageing" && <div className="financeSummaryStrip">
          {activeFinanceSummary.map((item) => (
            <span key={item.label}>
              <strong>{unknownSummary ?? item.value}</strong>
              {item.label}
            </span>
          ))}
        </div>}
      </ProCard>
      {dashboardFocusActive && <Alert
        type="info"
        showIcon
        message={dashboardFocus.vehicleId ? "Dashboard focus: records for the selected vehicle" : dashboardFocus.attention === "dueSoon" ? "Dashboard focus: Daily Spend due soon" : dashboardFocus.attention === "due" ? "Dashboard focus: due follow-up items" : "Dashboard focus: open follow-up items"}
        action={<Button size="small" onClick={() => onClearDashboardFocus(financeTab)}>Clear focus</Button>}
      />}
      {canManageFinance && financeTab === "collection-ageing" && <CollectionAgeingRecordsPanel
        search={collectionAgeingSearch}
        plateFor={(vehicleId) => plateFor(vehicles, vehicleId)}
        sourceStatus={(record) => record.sourceType === "PaymentRecord"
          ? { loading: paymentRefreshing, unavailable: Boolean(paymentLoadError) || !payments.some(item => item.id === record.sourceId) }
          : { loading: Boolean(registerLoadState?.debtRecoveries?.loading), unavailable: Boolean(registerLoadState?.debtRecoveries?.error) || !debtRecoveries.some(item => item.id === record.sourceId) }}
        onRetrySource={(record) => record.sourceType === "PaymentRecord" ? onRetryPayments() : onRetryRegister?.("debtRecoveries") ?? Promise.resolve()}
        onOpen={(record) => {
          if (record.sourceType === "PaymentRecord") {
            const payment = payments.find(item => item.id === record.sourceId);
            if (!payment || paymentLoadError || paymentRefreshing) {
              message.error("Reload Finance records before opening this receivable.");
              return;
            }
            changeFinanceTab("payments");
            if (isFinanceV2(payment)) openV2Details(payment.id);
            else selectPayment(payment.id);
          } else {
            if (!debtRecoveries.some(item => item.id === record.sourceId) || registerBlocked("debtRecoveries")) {
              message.error("Reload Finance records before opening this debt case.");
              return;
            }
            changeFinanceTab("debt");
            selectDebtRecovery(record.sourceId);
          }
        }}
      />}
      {canManageFinance && financeTab !== "collection-ageing" && <InvoiceUpdateRequestQueue
        requests={invoiceUpdateRequests}
        loading={invoiceRequestLoading}
        error={invoiceRequestError}
        resolvingId={resolvingInvoiceRequestId}
        onRetry={() => void loadInvoiceUpdateRequests()}
        onResolve={confirmInvoiceRequestResolved}
      />}
      <Modal mask={{ closable: false }} centered
        rootClassName="financeOverlay"
        title={invoiceRequestToResolve ? `Mark ${invoiceRequestToResolve.plateNumber} invoice request resolved?` : "Mark invoice request resolved?"}
        width={dialogWidths.compact}
        open={Boolean(invoiceRequestToResolve)}
        okText="Picked up"
        cancelText="Keep open"
        confirmLoading={Boolean(invoiceRequestToResolve && resolvingInvoiceRequestId === invoiceRequestToResolve.id)}
        onCancel={() => {
          if (resolvingInvoiceRequestId) return;
          setInvoiceRequestResolveError(undefined);
          setInvoiceRequestToResolve(undefined);
        }}
        onOk={() => void resolveInvoiceRequest()}
        destroyOnClose
      >
        <Space direction="vertical" size={12} className="fullWidth">
          <Typography.Paragraph>Confirm only after the requested invoice correction is complete. Delivery will then be able to continue its release checks.</Typography.Paragraph>
          {invoiceRequestResolveError && <Alert
            type="error"
            showIcon
            message="Request remains open"
            description={invoiceRequestResolveError}
          />}
        </Space>
      </Modal>
      {financeTab === "cash-custody" && !canManageFinance && <BookingDeposits vehicles={vehicles} customers={customers} payments={payments} currentUser={currentUser} refresh={canManageFinance ? onRetryPayments : onRetryCashCustody} />}
      {financeTab === "cash-custody" && (
        <CashCustodyPage
          currentUser={currentUser}
          customers={customers}
          handovers={cashHandovers}
          paymentLookup={cashHandoverPaymentLookup}
          focusCollectionId={cashCustodyFocusCollectionId}
          prefillPaymentId={cashCustodyPrefillPaymentId}
          loadError={cashCustodyLoadError}
          loading={cashCustodyRefreshing}
          onRetry={onRetryCashCustody}
          onCreate={onCreateCashHandover}
          onRequestHandover={onRequestCashHandover}
          onRecordHandover={onRecordCashHandover}
          onAccept={onAcceptCashHandover}
          onReject={onRejectCashHandover}
        />
      )}
      {financeTab === "payments" && <ProCard
        title="Sales Invoices & Collections / 销售发票与收款"
        extra={<Space className="financeInvoiceToolbar" wrap>
          <Space.Compact className="financeInvoiceExportGroup">
            <DatePicker.RangePicker
              aria-label="AutoCount export period"
              onChange={(dates) => setAutoCountPeriod(dates?.[0] && dates?.[1] ? { from: dates[0].format("YYYY-MM-DD"), to: dates[1].format("YYYY-MM-DD") } : {})}
            />
            <Dropdown
              disabled={Boolean(paymentLoadError)}
              menu={{
                className: "financeInvoiceExportMenu",
                items: [
                  { key: "autocount", label: "Export for AutoCount (.xlsx)", onClick: () => { void handleExportAutoCount(); } },
                  { key: "legacy", label: "Legacy export (.csv)", onClick: () => { void handleExportPayments(); } }
                ]
              }}
              trigger={["click"]}
            >
              <Button aria-label="Export sales invoice data">Export</Button>
            </Dropdown>
          </Space.Compact>
          <BookingDeposits vehicles={vehicles} customers={customers} payments={payments} currentUser={currentUser} refresh={canManageFinance ? onRetryPayments : onRetryCashCustody} />
          <BankInvoices key={initialBankInvoiceId || "register"} initialId={initialBankInvoiceId} onSaved={() => setBankRevision(value => value + 1)} />
          <Button className="financeInvoiceNewButton" type="primary" disabled={!canPrepareInvoice} onClick={openPrepareInvoice}>New sales invoice</Button>
        </Space>}
      >
        <Space direction="vertical" size={12} className="fullWidth">
          <Alert type="info" showIcon message="Sales invoices bill customers. Receipts record collections. Seller payouts are under Settlement." />
          <Collapse items={[{ key: "autocount-help", label: "AutoCount export instructions / 导出说明", children: <Typography.Paragraph>Open PasteGuide in the AutoCount Excel. Fill the client account codes and check amounts, then paste each PI/RI/SI sheet once into an empty Purchase Invoice or Sales &gt; Invoice draft. Copy purchase supplier reference numbers separately. Resolve blocked rows before entry. Review posted trade-in offsets and reversals in TradeInContra for AutoCount contra entry. / 请在 TradeInContra 中核对已入账及已冲销的置换抵扣，再录入 AutoCount。</Typography.Paragraph> }]} />
          {canManageFinance && !paymentLoadError && legacyPayments.length > 0 && <Collapse items={[{
            key: "legacy-payments",
            label: `Legacy payment records / 旧版收款 (${outstandingLegacyCount} outstanding / 待处理)`,
            children: <Space direction="vertical" className="fullWidth">
              <Typography.Paragraph>Existing legacy records prevent a second sales invoice for the same vehicle. Select a record to review its documents, management approval and reconciliation.</Typography.Paragraph>
              <Select
                className="fullWidth"
                aria-label="Review legacy payment record"
                placeholder="Select legacy payment / 选择旧版收款"
                showSearch
                optionFilterProp="label"
                disabled={paymentRefreshing || legacySaving}
                value={null}
                onChange={selectPayment}
                options={[...legacyPayments.filter(payment => payment.status !== "Reconciled"), ...legacyPayments.filter(payment => payment.status === "Reconciled")].map(payment => ({ value: payment.id, label: `${plateFor(vehicles, payment.vehicleId)} · ${payment.invoiceNumber || payment.receiptNumber || "No reference"} · ${payment.status} · ${formatMoney(payment.nettPrice)}` }))}
              />
            </Space>
          }]} />}
          {paymentLoadError && <Alert type="error" showIcon message="Finance records are unavailable" description={`${paymentLoadError} No demo or cached balances are shown.`} action={<Button loading={paymentRefreshing} onClick={() => void onRetryPayments()}>Retry</Button>} />}
          {financeVehicleOptionLoadError && <Alert type="error" showIcon message="Vehicle prices are unavailable" description={`${financeVehicleOptionLoadError} Invoice preparation is disabled until the current selling price and additional charges load.`} action={<Button loading={financeVehicleOptionRefreshing} onClick={() => void onRetryFinanceVehicleOptions()}>Retry</Button>} />}
          {bankStatusError && <Alert type="warning" showIcon message={bankStatusError} action={<Button onClick={() => setBankRevision(value => value + 1)}>Retry</Button>} />}
          <FinanceListNotice label="Finance records" loading={paymentRefreshing} />
          {financeFilters}
          {!paymentRefreshing && !financeVehicleOptionRefreshing && !paymentLoadError && !financeVehicleOptionLoadError && approvedBuyerVehicles.length === 0 && <Alert type="warning" showIcon message="Only a Admin-approved vehicle with a confirmed buyer can be prepared for invoicing." />}
          {!paymentRefreshing && !financeVehicleOptionRefreshing && !paymentLoadError && !financeVehicleOptionLoadError && approvedBuyerVehicles.length > 0 && eligibleInvoiceVehicles.length === 0 && <Alert type="info" showIcon message="All approved, buyer-linked vehicles already have a finance record. Search the records below to continue collection work." />}
          <div className="mobileRecordList">
          {!paymentLoadError && !paymentRefreshing && filteredPayments.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={paymentEmptyText} />}
          {visiblePayments.map((payment) => {
            if (isFinanceV2(payment)) {
              return (
                <article className="mobileRecordCard financeV2MobileCard" key={payment.id}>
                  <div className="mobileRecordHeader">
                    <div>
                      <Typography.Text className="mobileRecordEyebrow">Car Plate / 车牌</Typography.Text>
                      <Typography.Text type="secondary">{plateFor(vehicles, payment.vehicleId)}</Typography.Text>
                      <Typography.Title level={5}>{financeVehicleDescription(vehicles, payment.vehicleId)}</Typography.Title>
                    </div>
                    <Tag color={receivableStatusColor(payment.receivableStatus)}>{receivableStatusLabel(payment.receivableStatus)}</Tag>
                  </div>
                  <div className="mobileRecordMeta">
                    <div><small>Bank &amp; loan / 银行与贷款</small>{bankInfo(payment)}</div>
                    <span><small>Collected / 已收</small><strong>{formatMoney(payment.collectedAmount ?? 0)}</strong></span>
                    <span><small>Balance Due / 未收</small><strong>{formatMoney(payment.balanceAmount ?? payment.nettPrice)}</strong></span>
                    <CollectionAvailability payment={payment} />
                  </div>
                  <div className="mobileRecordFooter">
                    {renderV2Actions(payment)}
                  </div>
                </article>
              );
            }
            return (
            <article className="mobileRecordCard" key={payment.id}>
              <div className="mobileRecordHeader">
                <div>
                  <Typography.Text className="mobileRecordEyebrow">Car Plate / 车牌</Typography.Text>
                  <Typography.Text type="secondary">{plateFor(vehicles, payment.vehicleId)}</Typography.Text>
                  <Typography.Title level={5}>{financeVehicleDescription(vehicles, payment.vehicleId)}</Typography.Title>
                </div>
                <Space wrap size={4}><Tag>Legacy</Tag><Tag color={payment.status === "Reconciled" ? "green" : "orange"}>{payment.status}</Tag></Space>
              </div>
              <div className="mobileRecordMeta">
                <span><small>Bank Follow Up / 银行跟进</small><strong>{payment.bankFollowUpDate || "-"}</strong></span>
              </div>
              <div className="mobileRecordSection">
                <Typography.Text className="mobileRecordLabel">Finance Checklist / 财务检查</Typography.Text>
                <Space wrap size={4}>{paymentChecklistTags(payment)}</Space>
              </div>
              <div className="mobileRecordFooter">
                <Space wrap size={6}>
                  <Badge status={payment.bossChecked ? "success" : "warning"} text={payment.bossChecked ? "Management reviewed" : "Review pending"} />
                  <Tag>{payment.receiptNumber || "No customer receipt"}</Tag>
                  <Tag>{payment.invoiceNumber || "No sales invoice"}</Tag>
                </Space>
                {renderLegacyPaymentActions(payment)}
              </div>
            </article>
            );
          })}
          <Pagination className="mobileRecordPagination" current={paymentPage} pageSize={financePageSize} total={filteredPayments.length} showSizeChanger pageSizeOptions={[10, 20, 30, 50, 100]} onChange={(page, size) => { setFinancePage(size === financePageSize ? page : 1); setFinancePageSize(size); }} />
          </div>
          <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={columns} dataSource={filteredPayments} nativeSearch={financeNativeSearch} pagination={tablePagination(filteredPayments.length, paymentPage, setFinancePage, financePageSize, setFinancePageSize)} scroll={{ x: 900 }} locale={{ emptyText: paymentEmptyText }} />
        </Space>
      </ProCard>}
      <Modal centered mask={{ closable: false }}
        rootClassName="financeOverlay"
        title={<>Prepare sales invoice / 准备销售发票<FieldHelp label="Sales invoice guidance">{"Check the buyer and amounts below. YS Heng generates the sales invoice only after all required approvals; AutoCount only receives the reviewed Excel export."}</FieldHelp></>}
        width={dialogWidths.formWide}
        open={prepareInvoiceOpen}
        onCancel={() => {
          setInvoiceReviewInput(undefined);
          setInvoiceSubmitError(undefined);
          setPrepareInvoiceOpen(false);
          setAdjustInvoicePrice(false);
          prepareInvoiceForm.resetFields();
        }}
        footer={<div className="financeFormFooter"><Button form="financePrepareInvoice" type="primary" htmlType="submit" disabled={!canPrepareInvoice} loading={v2MutationKey === "prepare-invoice"}>{invoiceSubmitLabel}</Button></div>}
        destroyOnClose
        className="recordCreateModal financeCreateModal financeV2Modal"
      >
        <Form id="financePrepareInvoice" name="financePrepareInvoice" form={prepareInvoiceForm} layout="vertical" className="modalForm" onFinish={prepareFinanceSale} onValuesChange={() => { if (invoiceSubmitError) setInvoiceSubmitError(undefined); }}>

          {invoiceSubmitError && <Alert type="error" showIcon message="Sale not prepared" description={invoiceSubmitError} />}
          <Form.Item name="vehicleId" label="Vehicle & Buyer / 车辆与买家" rules={[{ required: true, message: "Select a vehicle." }]}>
            <Select showSearch optionFilterProp="label" onChange={updateInvoiceVehicleDefaults} options={eligibleInvoiceVehicles.map((vehicle) => ({ value: vehicle.id, label: `${vehicle.plateNumber} · ${vehicle.make} ${vehicle.model} · ${customerLabel(customers, vehicle.customerId)}` }))} />
          </Form.Item>
          <Form.Item name="salesAgentUserId" label="Broker / 经纪人" rules={[{ required: true, message: "Select the responsible broker." }]}>
            <Select showSearch optionFilterProp="label" options={salesAgents.map((agent) => ({ value: agent.id, label: `${agent.displayName} · ${agent.email}` }))} />
          </Form.Item>
          <Form.Item name="loanBankReference" label="Loan bank reference"><Input placeholder="Bank / loan approval reference" /></Form.Item>
          <div className="financeV2AmountGrid">
            <Form.Item
              name="salesPrice"
              label="Approved selling price / 已批准售价"
              rules={[{ required: true, message: "Selling price is required." }]}
              tooltip={fieldTooltip("Authoritative Vehicle record price. Finance cannot edit this amount.", "Approved selling price / 已批准售价 guidance")}
            >
              <InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} readOnly addonAfter="Locked" />
            </Form.Item>
            <Form.Item name="interestAdditionalCharges" label="Additional charges / 附加费用" rules={[{ required: true }]}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            <Form.Item name="ncdAmount" label={shortformLabel("NCD deduction / NCD 扣减", "No claim discount")} rules={[{ required: true }]} tooltip={fieldTooltip("Any amount above RM 0 requires a reason and separate Admin approval.", "NCD deduction / NCD 扣减 guidance")}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            <Form.Item name="windscreenCharges" label="Windscreen charges / 挡风玻璃费用" rules={[{ required: true }]}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
          </div>
          <ProCard size="small" title="Paid on behalf of customer / 代客户支付" variant="outlined">
            <div className="financeV2AmountGrid">
              <Form.Item name="insurancePaidOnBehalfAmount" label="Insurance (4001-I001 · class 006)"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
              <Form.Item name="roadTaxPaidOnBehalfAmount" label="Road tax (4001-R001 · class 006)"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
              <Form.Item name="advancePaidOnBehalfAmount" label="Other advance (Finance mapping required)"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            </div>
          </ProCard>
          <div className="financeV2CalculatedTotal">
            <span>Calculated sales invoice total / 系统计算销售发票总额</span>
            <strong>{formatMoney(invoiceCalculatedTotal)}</strong>
            <small>Selling price + additional charges + windscreen + paid-on-behalf lines − NCD</small>
          </div>
          <Checkbox checked={adjustInvoicePrice} onChange={(event) => {
            const checked = event.target.checked;
            setAdjustInvoicePrice(checked);
            prepareInvoiceForm.setFieldsValue({
              nettPrice: checked ? invoiceCalculatedTotal : undefined,
              ...(Number(invoiceNcdAmount) > 0 ? {} : { nettPriceOverrideReason: undefined })
            });
          }}>Adjust price / 手动调整</Checkbox>
          {adjustInvoicePrice &&
            <Form.Item name="nettPrice" label="Agreed sales invoice total / 协议销售发票总额" rules={[{ required: true, message: "Enter the agreed total." }]}>
              <InputNumber className="fullWidth" min={0.01} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} />
            </Form.Item>
          }
          {invoiceRequiresApproval && <>
            <Form.Item name="nettPriceOverrideReason" label="Approval reason / 批准原因" rules={[{ required: true, whitespace: true, message: "Explain the NCD or nett-price adjustment." }]}>
              <Input.TextArea rows={3} maxLength={500} showCount placeholder="Example: verified NCD entitlement or agreed price adjustment and supporting basis" />
            </Form.Item>
            <Alert type="warning" showIcon message="This adjustment will not issue an invoice now." description="A different Admin user must review and approve the NCD or adjusted total before the sales invoice can be issued." />
          </>}

        </Form>
      </Modal>
      <Modal mask={{ closable: false }} centered
        rootClassName="financeOverlay"
        title={invoiceReviewInput && financeSaleNeedsApproval(invoiceReviewInput)
          ? "Review invoice · approval required"
          : "Review invoice"}
        width={dialogWidths.formWide}
        open={Boolean(invoiceReviewInput)}
        okText={invoiceReviewInput && financeSaleNeedsApproval(invoiceReviewInput)
          ? "Send for approval"
          : "Generate invoice"}
        cancelText="Back to edit"
        confirmLoading={v2MutationKey === "prepare-invoice"}
        onCancel={() => setInvoiceReviewInput(undefined)}
        onOk={confirmFinanceSale}
        destroyOnClose
        className="financeInvoiceReviewModal"
      >
        {invoiceReviewInput && <FinanceInvoiceReviewSummary
          input={invoiceReviewInput}
          vehicle={vehicles.find((item) => item.id === invoiceReviewInput.vehicleId)}
          customerName={customerLabel(customers, vehicles.find((item) => item.id === invoiceReviewInput.vehicleId)?.customerId)}
        />}
      </Modal>
      <BusinessDialog mask={{ closable: false }}
        footer={<div className="financeFormFooter"><Button form="financeCollection" type="primary" htmlType="submit" disabled={!selectedCollectionPayment || Boolean(paymentLoadError || paymentRefreshing || collectionDebtBlocked) || (selectedCollectionMethod === "TradeInCredit" && !selectedTradeIn)} loading={v2MutationKey === `collection-${selectedCollectionPayment?.id}`}>{selectedCollectionMethod === "TradeInCredit" ? "Review credit / 检查抵扣" : "Add payment"}</Button></div>}
        title={collectionDebtId ? "Add debt payment / 新增欠款收款" : "Add payment / 新增收款"}
        width={dialogWidths.data}
        open={Boolean(collectionPaymentId)}
        onClose={() => {
          if (!collectionDebtId || v2MutationKey !== `collection-${collectionPaymentId}`) closeCollection();
        }}
        destroyOnClose
        className="recordEditDrawer financeRecordDrawer financeV2Drawer financeCollectionDialog"
      >
        {selectedCollectionPayment && <div className="financeCollectionLayout">
          <div className="financeCollectionEntry">
            <FinanceV2BalanceSummary payment={selectedCollectionPayment} vehicles={vehicles} customers={customers} />
            {collectionDebtBlocked && <Alert type="warning" showIcon message="Payment entry is unavailable for this debt case." />}
            <Form id="financeCollection" name="financeCollection" form={collectionForm} layout="vertical" className="drawerForm" onFinish={(values) => void submitCollection(values)}>
              <Form.Item name="method" label="Payment method / 收款方式" tooltip={fieldTooltip(<>{"For physical cash, use Cash Custody"}<br />{"Cash Custody records the actual partial amount, physical handover, independent checker, and official receipt."}</>, "Cash collection guidance")} rules={[{ required: true, message: "Choose a payment method." }]}><Select onChange={(method) => {
                collectionForm.setFieldValue("financingStatus", method === "BankDisbursement" ? "Pending" : "NotApplicable");
                collectionForm.setFieldValue("tradeInVehicleId", undefined);
                if (method === "TradeInCredit") {
                  collectionForm.setFieldValue("amount", undefined);
                  setTradeInReloadKey((key) => key + 1);
                } else if (selectedCollectionMethod === "TradeInCredit") {
                  collectionForm.setFieldValue("amount", collectionDebtId ? undefined : availableCollectionAmount);
                }
              }} options={collectionMethodOptions} /></Form.Item>
              {selectedCollectionMethod === "TradeInCredit" && <>
                {currentTradeInLoad?.error && <Alert type="error" showIcon title={currentTradeInLoad.error} action={<Button size="small" onClick={() => setTradeInReloadKey((key) => key + 1)}>Retry / 重试</Button>} />}
                {tradeInOptions?.length === 0 && <Alert type="info" showIcon
                  title="No eligible trade-in with an open seller payable. / 没有尚有应付款余额的合资格置换车辆。"
                  description="The seller must match the sales invoice buyer, and Finance must confirm the purchase invoice. / 卖家身份须与销售发票买家一致，且收车发票须经财务确认。"
                />}
                <Form.Item name="tradeInVehicleId" label="Trade-in vehicle / 置换车辆" preserve={false} rules={[{ required: true, message: "Choose a trade-in vehicle. / 请选择置换车辆。" }]}>
                  <Select
                    showSearch
                    optionFilterProp="label"
                    loading={!currentTradeInLoad}
                    disabled={!tradeInOptions?.length}
                    options={tradeInOptions?.map((option) => ({
                      value: option.tradeInVehicleId,
                      label: `${option.plateNumber} · ${option.purchaseInvoiceNumber} · ${formatMoney(option.availableAmount)}`
                    }))}
                    onChange={(id) => {
                      const option = tradeInOptions?.find((item) => item.tradeInVehicleId === id);
                      if (!option) return;
                      collectionForm.setFieldsValue({
                        salesAccountingBook: option.salesAccountingBook ?? collectionForm.getFieldValue("salesAccountingBook"),
                        purchaseAccountingBook: option.purchaseAccountingBook ?? undefined,
                        amount: collectionDebtId ? undefined : Math.min(availableCollectionAmount, option.availableAmount)
                      });
                    }}
                  />
                </Form.Item>
                {selectedTradeIn && <>
                  <Typography.Paragraph type="secondary">Use the book for each invoice. The client example uses YS Heng Automotive Sdn Bhd for both. / 请按每张发票所属账套选择。客户示例的两张发票均使用 YS Heng Automotive Sdn Bhd。</Typography.Paragraph>
                  <Form.Item name="salesAccountingBook" initialValue={selectedTradeIn.salesAccountingBook} label="Sales invoice book / 销售发票账套" preserve={false} rules={[{ required: true, message: "Confirm the book on the sales invoice. / 请确认销售发票所属账套。" }]}>
                    <Select options={tradeInAccountingBooks} disabled={Boolean(selectedTradeIn.salesAccountingBook)} />
                  </Form.Item>
                  <Form.Item name="purchaseAccountingBook" initialValue={selectedTradeIn.purchaseAccountingBook} label="Old-car purchase invoice book / 旧车收车发票账套" preserve={false} rules={[{ required: true, message: "Confirm the book on the purchase invoice. / 请确认收车发票所属账套。" }]}>
                    <Select options={tradeInAccountingBooks} disabled={Boolean(selectedTradeIn.purchaseAccountingBook)} />
                  </Form.Item>
                  {saleBook && purchaseBook && saleBook !== purchaseBook &&
                    <Alert type="info" showIcon title="Cross-company offset / 跨公司抵扣" />}
                </>}
              </>}
              <Form.Item
                name="amount"
                label={selectedCollectionMethod === "TradeInCredit" ? "Net credit / 实际抵扣金额" : "Amount received / 已收金额"}
                rules={[{ required: true, message: "Enter the payment amount. / 请输入金额。" }]}
              >
                <InputNumber className="fullWidth" min={collectionDebtId ? undefined : 0.01} max={collectionDebtId || selectedCollectionMethod === "TradeInCredit" ? undefined : availableCollectionAmount} disabled={selectedCollectionMethod === "TradeInCredit" && !selectedTradeIn} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} />
              </Form.Item>
              {selectedTradeIn && <Descriptions size="small" column={1}>
                <Descriptions.Item label="Open seller payable / 应付卖家余额">{formatMoney(selectedTradeIn.sellerPayableAmount)}</Descriptions.Item>
                <Descriptions.Item label="Maximum credit / 最高抵扣额">{formatMoney(Math.min(availableCollectionAmount, selectedTradeIn.availableAmount))}</Descriptions.Item>
                <Descriptions.Item label="Sales balance after credit / 抵扣后应收余额">{formatMoney(Math.max(0, (selectedCollectionPayment.balanceAmount ?? selectedCollectionPayment.nettPrice) - Number(collectionAmount ?? 0)))}</Descriptions.Item>
                <Descriptions.Item label="Seller payable after credit / 抵扣后应付余额">{formatMoney(Math.max(0, selectedTradeIn.sellerPayableAmount - Number(collectionAmount ?? 0)))}</Descriptions.Item>
              </Descriptions>}
              {selectedCollectionMethod === "BankDisbursement" && <Form.Item name="financingStatus" label="Bank financing status / 银行放款状态" rules={[{ required: true }]}><Select disabled options={[{ value: "Pending", label: financingStatusLabel("Pending") }]} /></Form.Item>}
              <Form.Item name="receivedDate" label={selectedCollectionMethod === "TradeInCredit" ? "Credit date / 抵扣日期" : "Received date / 收款日期"} rules={[{ required: true, message: "Choose the received date." }]}><DatePicker className="fullWidth" /></Form.Item>
              <Form.Item name="reference" label={selectedCollectionMethod === "TradeInCredit" ? "Trade-in agreement reference / 置换协议编号" : "Payment reference / 收款编号"} rules={[{ required: true, whitespace: true, message: "Enter a traceable reference. / 请输入可追溯的编号。" }]}><Input maxLength={100} /></Form.Item>
              <Form.Item name="notes" label="Notes / 备注"><Input.TextArea rows={2} maxLength={500} /></Form.Item>
              <Button size="small" disabled={collectionDebtBlocked} onClick={() => { closeCollection(); changeFinanceTab("cash-custody", undefined, selectedCollectionPayment.id); }}>Open Cash Custody</Button>
            </Form>
          </div>
          {collectionHistory(selectedCollectionPayment)}
        </div>}
      </BusinessDialog>
      <BusinessDialog
        title="Sales invoice & collection details / 销售发票与收款详情"
        width={dialogWidths.data}
        open={Boolean(v2DetailsPaymentId)}
        onClose={() => setV2DetailsPaymentId(undefined)}
        className="recordEditDrawer financeRecordDrawer financeV2Drawer"
      >
        {paymentRefreshing && <Typography.Text>Refreshing invoice and collections / 正在更新发票与收款</Typography.Text>}
        {!paymentRefreshing && paymentLoadError && <Alert type="error" showIcon message="Invoice details could not be refreshed" description={paymentLoadError} action={<Button onClick={() => void onRetryPayments()}>Retry</Button>} />}
        {!paymentRefreshing && !paymentLoadError && selectedV2DetailsPayment && <Space direction="vertical" size={16} className="fullWidth">
          <FinanceV2BalanceSummary payment={selectedV2DetailsPayment} vehicles={vehicles} customers={customers} />
          <div><Typography.Text strong>Bank &amp; loan / 银行与贷款</Typography.Text>{bankInfo(selectedV2DetailsPayment)}</div>
          {financePaymentNeedsAdjustmentApproval(selectedV2DetailsPayment) && <ProCard size="small" title="Discount & price approval / 折扣与价格审批">
            <FinancePriceAdjustmentSummary payment={selectedV2DetailsPayment} />
            <Descriptions size="small" column={1}>
              <Descriptions.Item label="Requested by">{financeRequesterLabel(selectedV2DetailsPayment.nettPriceOverrideRequestedBy, currentUser?.id)}</Descriptions.Item>
              <Descriptions.Item label="Approval">{selectedV2DetailsPayment.nettPriceOverrideApprovedAt ? "Approved" : "Waiting for a different Admin user"}</Descriptions.Item>
            </Descriptions>
          </ProCard>}
          {selectedV2DetailsPayment.invoice && <Space direction="vertical" size={6}><Typography.Text type="secondary">{selectedV2DetailsPayment.invoice.invoiceNumber}</Typography.Text>{renderInvoiceActions(selectedV2DetailsPayment)}</Space>}
          {canAddInvoicePayment(selectedV2DetailsPayment) && <Button block type="primary" disabled={Boolean(paymentLoadError || paymentRefreshing)} onClick={() => { setV2DetailsPaymentId(undefined); openAddPayment(selectedV2DetailsPayment); }}>Add payment</Button>}
          {collectionHistory(selectedV2DetailsPayment)}
        </Space>}
      </BusinessDialog>
      <Modal centered mask={{ closable: false }} width={dialogWidths.compact} rootClassName="financeOverlay" title={cancelTradeInDraft ? "Cancel trade-in draft / 撤销置换草稿" : "Reverse reconciled payment / 冲销已入账收款"} open={Boolean(reverseCollectionId)} okText={cancelTradeInDraft ? "Cancel draft / 撤销草稿" : "Reverse payment / 冲销收款"} okButtonProps={{ danger: true, disabled: !reverseReason.trim() || Boolean(paymentLoadError || paymentRefreshing), loading: v2MutationKey === `reverse-${reverseCollectionId}` }} onCancel={() => { setReverseCollectionId(undefined); setReverseReason(""); }} onOk={async () => {
        if (!reverseCollectionId || !reverseReason.trim()) return;
        await runV2Mutation(`reverse-${reverseCollectionId}`, () => onReverseCollection(reverseCollectionId, reverseReason.trim()));
        if (reverseCollectionRecord?.method === "TradeInCredit") void reloadPurchaseInvoices();
        setReverseCollectionId(undefined);
        setReverseReason("");
      }}>
        <Alert type="warning" showIcon title={cancelTradeInDraft
          ? "Cancellation releases any reserved amount and stays in the audit history. / 撤销会释放已预留金额，并保留审计记录。"
          : reverseCollectionRecord?.tradeInAllocation
            ? "Reversal restores both balances, voids the receipt, and stays in the audit history. / 冲销会恢复双方余额、作废收据，并保留审计记录。"
            : "Reversal restores the outstanding balance and stays in the audit history."} />
        <Typography.Text strong>Reason / 原因</Typography.Text>
        <Input.TextArea aria-label="Reason for reversal" className="financeV2ReverseReason" rows={3} maxLength={500} showCount value={reverseReason} onChange={(event) => setReverseReason(event.target.value)} placeholder={cancelTradeInDraft ? "Explain why this draft must be cancelled" : "Explain why this payment must be reversed"} />
      </Modal>
      <Modal centered mask={{ closable: false }}
        rootClassName="financeOverlay"
        title={<>{<>New Bank Collection / 新增收款<FieldHelp label="Legacy collection guidance">{"New sales belong in Prepare sales invoice"}<br />{"This legacy collection path accepts only a Admin-approved vehicle price. The amount is loaded from the Vehicle record and cannot be reduced here."}</FieldHelp></>}<FieldHelp label="Collection workflow guidance">{"Collection starts as Pending. Export the spreadsheet and submit it manually to AutoCount; use row actions for disbursement, management review, checklist, and reconciliation."}</FieldHelp></>}
        width={dialogWidths.formWide}
        open={financeCreateOpen === "payment"}
        onCancel={() => { if (!legacySaving) setFinanceCreateOpen(null); }}
        footer={null}
        destroyOnClose
        className="recordCreateModal financeCreateModal"
      >
        <Form name="financeLegacyCollection" form={legacyCollectionForm} layout="vertical" className="modalForm" onFinish={(values) => {
          const vehicle = approvedBuyerVehicles.find((item) => item.id === values.vehicleId);
          if (!vehicle || !Number.isFinite(vehicle.sellingPrice)) {
            message.warning("Select a Admin-approved vehicle with a confirmed buyer.");
            return;
          }
          const payment: PaymentRecord = {
            id: newId(),
            vehicleId: values.vehicleId,
            nettPrice: Number(vehicle.sellingPrice),
            status: "Pending",
            receiptNumber: values.receiptNumber?.trim() || undefined,
            invoiceNumber: values.invoiceNumber?.trim() || undefined,
            bossChecked: false,
            documentsPrepared: false,
            checklistValidated: false,
            salesPrice: Number(vehicle.sellingPrice),
            interestAdditionalCharges: 0,
            ncdAmount: 0,
            windscreenCharges: 0,
            bankName: values.bankName?.trim() || undefined,
            bankFollowUpDate: values.bankFollowUpDate?.format("YYYY-MM-DD"),
            createdAt: new Date().toISOString()
          };
          const blockReason = paymentCreateBlockReason(payment, payments);
          if (blockReason) {
            message.warning(blockReason);
            return;
          }
          void runLegacyMutation("payments", "collection-create", () => onCreate(payment), () => setFinanceCreateOpen(null));
        }} initialValues={{ vehicleId: approvedBuyerVehicles[0]?.id, nettPrice: approvedBuyerVehicles[0]?.sellingPrice }}>

          <Form.Item name="vehicleId" label="Car Plate" rules={[{ required: true }]}>
            <Select
              showSearch
              optionFilterProp="label"
              options={approvedBuyerVehicles.map((vehicle) => ({ value: vehicle.id, label: vehicle.plateNumber }))}
              onChange={(vehicleId) => legacyCollectionForm.setFieldValue("nettPrice", approvedBuyerVehicles.find((vehicle) => vehicle.id === vehicleId)?.sellingPrice)}
            />
          </Form.Item>
          <Form.Item name="nettPrice" label="Approved Vehicle Price / 已批准售价" rules={[{ required: true, message: "Approved vehicle price is required." }]}><InputNumber className="fullWidth" min={0.01} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} readOnly addonAfter="Locked" /></Form.Item>
          <Form.Item name="bankName" label="Bank"><Input placeholder="Maybank" /></Form.Item>
          <Form.Item name="bankFollowUpDate" label="Bank Follow-up"><DatePicker className="fullWidth" /></Form.Item>
          <Form.Item name="receiptNumber" label="Customer Receipt No. / 客户收据号"><Input placeholder="RCPT-1001" /></Form.Item>
          <Form.Item name="invoiceNumber" label="Sales Invoice No. / 销售发票号"><Input placeholder="INV-1001" /></Form.Item>

          <Form.Item className="formActions"><Button type="primary" htmlType="submit" loading={legacySaving}>Create Collection</Button></Form.Item>
        </Form>
      </Modal>
      {false && <ProCard title="Payment Entry / 收款记录">
        <Form name="financePaymentEntryLegacy" layout="vertical" className="formGrid" onFinish={(values) => {
          const payment: PaymentRecord = {
            id: newId(),
            vehicleId: values.vehicleId,
            nettPrice: Number(values.nettPrice ?? 0),
            status: values.status,
            receiptNumber: values.receiptNumber,
            invoiceNumber: values.invoiceNumber,
            bossChecked: false,
            documentsPrepared: values.documentsPrepared,
            checklistValidated: values.checklistValidated,
            salesPrice: Number(values.salesPrice ?? 0),
            interestAdditionalCharges: Number(values.interestAdditionalCharges ?? 0),
            ncdAmount: Number(values.ncdAmount ?? 0),
            windscreenCharges: Number(values.windscreenCharges ?? 0),
            bankName: values.bankName,
            bankFollowUpDate: values.bankFollowUpDate,
            createdAt: new Date().toISOString()
          };
          const blockReason = paymentCreateBlockReason(payment, payments);
          if (blockReason) {
            message.warning(blockReason);
            return;
          }
          onCreate(payment);
        }} initialValues={{ vehicleId: vehicles[0]?.id, status: "Pending", bossChecked: false, documentsPrepared: false, checklistValidated: false }}>
          <Form.Item name="vehicleId" label="Car Plate" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={vehicles.map((vehicle) => ({ value: vehicle.id, label: vehicle.plateNumber }))} /></Form.Item>
          <Form.Item name="nettPrice" label="Nett Price"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
          <Form.Item name="status" label="Status"><Select options={["Pending", "Approved", "Posted", "Disbursed", "Reconciled"].map((value) => ({ value }))} /></Form.Item>
          <Form.Item name="receiptNumber" label="Customer Receipt No. / 客户收据号"><Input placeholder="RCPT-1001" /></Form.Item>
          <Form.Item name="invoiceNumber" label="Sales Invoice No. / 销售发票号"><Input placeholder="INV-1001" /></Form.Item>
          <Form.Item name="documentsPrepared" label="Prepare Document"><Select options={[{ value: false, label: "Pending" }, { value: true, label: "Done" }]} /></Form.Item>
          <Form.Item name="checklistValidated" label="Checklist Validation"><Select options={[{ value: false, label: "Pending" }, { value: true, label: "Done" }]} /></Form.Item>
          <Form.Item name="salesPrice" label="Sales Price / 销售价格"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
          <Form.Item name="interestAdditionalCharges" label="Interest + Additional Charges / 利息与增加项"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
          <Form.Item name="ncdAmount" label={shortformLabel("NCD / 无索偿折扣", "No claim discount")}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
          <Form.Item name="windscreenCharges" label="Windscreen Charges / 挡风玻璃费用"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
          <Form.Item name="bankName" label="Bank"><Input placeholder="Maybank" /></Form.Item>
          <Form.Item name="bankFollowUpDate" label="Bank Follow-up"><Input placeholder="YYYY-MM-DD" /></Form.Item>
          <Form.Item className="formActions"><Button type="primary" htmlType="submit">Save Payment</Button></Form.Item>
        </Form>
      </ProCard>}
      <Modal
        centered
        width={dialogWidths.form}
        mask={{ closable: false }}
        title="Broker commission claim / 经纪人佣金申报"
        open={financeEditorOpen === "brokerCommissionClaim" && Boolean(selectedEditBrokerCommission?.approvalStatus)}
        onCancel={() => setFinanceEditorOpen(null)}
        footer={<div className="financeFormFooter"><Button type="primary" form="brokerCommissionClaimMetadata" htmlType="submit" loading={legacySaving}>Save metadata / 保存资料</Button></div>}
        destroyOnClose
      >
        {selectedEditBrokerCommission?.approvalStatus && <Descriptions column={{ xs: 1, sm: 2 }} bordered size="small">
          <Descriptions.Item label="Broker / 经纪人">{selectedEditBrokerCommission.brokerName || "—"}</Descriptions.Item>
          <Descriptions.Item label="Vehicle / 车辆">{plateFor(vehicles, selectedEditBrokerCommission.vehicleId)}</Descriptions.Item>
          <Descriptions.Item label="Delivery date / 交车日期">{selectedEditBrokerCommission.deliveryDate ? dayjs(selectedEditBrokerCommission.deliveryDate).format("DD MMM YYYY") : "—"}</Descriptions.Item>
          <Descriptions.Item label="Deal date / 成交日期">{selectedEditBrokerCommission.dealDate ? dayjs(selectedEditBrokerCommission.dealDate).format("DD MMM YYYY") : "Not recorded / 未记录"}</Descriptions.Item>
          <Descriptions.Item label="Status / 状态"><Tag color={commissionClaimStatusColor(selectedEditBrokerCommission.approvalStatus)}>{brokerCommissionStatus(selectedEditBrokerCommission)}</Tag></Descriptions.Item>
          <Descriptions.Item label="Boss selling price / 老板售价">{selectedEditBrokerCommission.bossSellingPrice == null ? "—" : formatMoney(selectedEditBrokerCommission.bossSellingPrice)}</Descriptions.Item>
          <Descriptions.Item label="Actual deal price / 实际成交价">{selectedEditBrokerCommission.actualDealPrice == null ? "—" : formatMoney(selectedEditBrokerCommission.actualDealPrice)}</Descriptions.Item>
          <Descriptions.Item label="Actual − boss / 实际减老板">{formatOptionalCommissionMoney(commissionPriceDifference(selectedEditBrokerCommission))}</Descriptions.Item>
          <Descriptions.Item label="Requested commission / 申请佣金">{formatMoney(selectedEditBrokerCommission.amount)}</Descriptions.Item>
          {selectedEditBrokerCommission.commissionEstimate && <Descriptions.Item label="Commission estimate / 佣金估算">
            {selectedEditBrokerCommission.commissionEstimate.grade ?? "Grade not set / 尚未设置等级"} · base {formatOptionalCommissionMoney(selectedEditBrokerCommission.commissionEstimate.baseCommission)} · car markup {formatOptionalCommissionMoney(selectedEditBrokerCommission.commissionEstimate.markupAmount)} · markup commission {formatOptionalCommissionMoney(selectedEditBrokerCommission.commissionEstimate.markupCommission)} · suggested {formatOptionalCommissionMoney(selectedEditBrokerCommission.commissionEstimate.total)}
          </Descriptions.Item>}
          {selectedEditBrokerCommission.approvedBy && <Descriptions.Item label="Approved by / 批准人">{selectedEditBrokerCommission.approvedBy}</Descriptions.Item>}
          {selectedEditBrokerCommission.paidBy && <Descriptions.Item label="Paid by / 付款记录人">{selectedEditBrokerCommission.paidBy}</Descriptions.Item>}
        </Descriptions>}
        {selectedEditBrokerCommission?.approvalStatus && <Form<{ dueDate?: Dayjs | null; cp58Required: boolean; cp58Prepared: boolean }>
          id="brokerCommissionClaimMetadata"
          key={selectedEditBrokerCommission.id}
          layout="vertical"
          className="modalForm"
          initialValues={{
            dueDate: selectedEditBrokerCommission.dueDate ? dayjs(selectedEditBrokerCommission.dueDate) : null,
            cp58Required: selectedEditBrokerCommission.cp58Required,
            cp58Prepared: selectedEditBrokerCommission.cp58Prepared
          }}
          onFinish={(values) => {
            void runLegacyMutation("brokerCommissions", `commission-metadata-${selectedEditBrokerCommission.id}`, async () => {
              await updateBrokerCommissionMetadata(selectedEditBrokerCommission.id, {
                dueDate: values.dueDate?.format("YYYY-MM-DD") ?? null,
                cp58Required: values.cp58Required,
                cp58Prepared: values.cp58Prepared
              });
            }, () => {
              message.success("Commission details saved / 佣金资料已保存");
              setFinanceEditorOpen(null);
              void onRetryRegister?.("brokerCommissions");
            });
          }}
        >
          <Form.Item name="dueDate" label="Due date / 到期日" tooltip={fieldTooltip("Optional reminder date for the approved commission claim. / 已批准佣金申报的可选提醒日期。", "Due date guidance / 到期日说明")}><DatePicker className="fullWidth" format="DD MMM YYYY" /></Form.Item>
          <Space wrap>
            <Form.Item name="cp58Required" label="CP58 required / 需要CP58" tooltip={fieldTooltip("Mark this when the Malaysian commission tax form is required. / 需要马来西亚佣金税表时勾选。", "CP58 required guidance / CP58说明")} valuePropName="checked"><Checkbox /></Form.Item>
            <Form.Item name="cp58Prepared" label="CP58 prepared / CP58已准备" tooltip={fieldTooltip("Only mark prepared after the CP58 form is ready. / CP58表格准备好后才勾选。", "CP58 prepared guidance / CP58已准备说明")} valuePropName="checked"><Checkbox /></Form.Item>
          </Space>
        </Form>}
      </Modal>
      <BusinessDialog mask={{ closable: false }}
        footer={<div className="financeFormFooter"><Button form="financePaymentEdit" type="primary" htmlType="submit" loading={legacySaving} disabled={!selectedEditPayment || Boolean(paymentLoadError || paymentRefreshing)}>Update Payment</Button></div>}
        title={<>Payment Details / 收款详情<FieldHelp label="Recorded payment guidance">{"Recorded sale amounts are read-only"}<br />{"Workflow and document references may be corrected here. The approved selling price and stored invoice terms cannot be rewritten."}</FieldHelp></>}
        width={dialogWidths.form}
        open={financeEditorOpen === "payment"}
        onClose={() => {
          if (!legacySaving) setFinanceEditorOpen(null);
        }}
        destroyOnClose
        className="recordEditDrawer financeRecordDrawer"
      >
        <Form
          id="financePaymentEdit" name="financePaymentEdit"
          key={selectedEditPayment?.id ?? "payment-edit"}
          layout="vertical"
          className="drawerForm"
          initialValues={selectedEditPayment}
          onFinish={(values) => {
            if (!selectedEditPayment) return;
            const payment = paymentFromEditableDetails(selectedEditPayment, values);
            const blockReason = paymentCreateBlockReason(payment, payments);
            if (blockReason) {
              message.warning(blockReason);
              return;
            }
            saveLegacyPayment(payment, true);
          }}
        >
          <Form.Item name="id" label="Selected Payment"><Select showSearch optionFilterProp="label" options={payments.filter(payment => !isFinanceV2(payment)).map((payment) => ({ value: payment.id, label: `${plateFor(vehicles, payment.vehicleId)} / ${payment.receiptNumber || "No customer receipt"} / ${payment.status}` }))} onChange={selectPayment} /></Form.Item>
          <Form.Item name="vehicleId" label="Car Plate" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" disabled options={vehicles.filter((vehicle) => vehicle.customerId || vehicle.id === selectedEditPayment?.vehicleId).map((vehicle) => ({ value: vehicle.id, label: vehicle.plateNumber }))} /></Form.Item>

          <Form.Item name="nettPrice" label="Nett Price"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} readOnly addonAfter="Locked" /></Form.Item>
          <Form.Item name="status" label="Status"><Select options={["Pending", "Approved", "Posted", "Disbursed", "Reconciled"].map((value) => ({ value }))} /></Form.Item>
          <Form.Item name="receiptNumber" label="Customer Receipt No. / 客户收据号"><Input placeholder="RCPT-1001" /></Form.Item>
          <Form.Item name="invoiceNumber" label="Sales Invoice No. / 销售发票号"><Input placeholder="INV-1001" /></Form.Item>
          <Descriptions size="small" column={1} className="fullWidth">
            {selectedEditPayment && <Descriptions.Item label="Customer / 客户">{financePaymentCustomerLabel(selectedEditPayment, vehicles, customers, loans)}</Descriptions.Item>}
            <Descriptions.Item label="Management Review / 管理层审核">{selectedEditPayment?.bossChecked ? "Reviewed" : "Pending"}</Descriptions.Item>
          </Descriptions>
          {canApproveManagementReview && selectedEditPayment && !selectedEditPayment.bossChecked && <Button disabled={Boolean(paymentLoadError || paymentRefreshing) || legacySaving} loading={legacySaving} onClick={() => approveManagementReview(selectedEditPayment)}>Approve Management Review</Button>}
          <Form.Item name="documentsPrepared" label="Prepare Document"><Select options={[{ value: false, label: "Pending" }, { value: true, label: "Done" }]} /></Form.Item>
          <Form.Item name="checklistValidated" label="Checklist Validation"><Select options={[{ value: false, label: "Pending" }, { value: true, label: "Done" }]} /></Form.Item>
          <Form.Item name="salesPrice" label="Sales Price / 销售价格"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} readOnly addonAfter="Locked" /></Form.Item>
          <Form.Item name="interestAdditionalCharges" label="Interest + Additional Charges / 利息与增加项"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} readOnly /></Form.Item>
          <Form.Item name="ncdAmount" label={shortformLabel("NCD / 无索偿折扣", "No claim discount")}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} readOnly /></Form.Item>
          <Form.Item name="windscreenCharges" label="Windscreen Charges / 挡风玻璃费用"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} readOnly /></Form.Item>
          <Descriptions size="small" column={1} className="fullWidth">
            <Descriptions.Item label="Outstation Delivery Date / 外地送车日期">
              {selectedEditPayment?.outstationDeliveryDate || "Set in Delivery Workboard"}
            </Descriptions.Item>
          </Descriptions>
          <Form.Item name="bankName" label="Bank"><Input placeholder="Maybank" /></Form.Item>
          <Form.Item name="bankFollowUpDate" label="Bank Follow-up"><Input placeholder="YYYY-MM-DD" /></Form.Item>

        </Form>
      </BusinessDialog>
      {!canApproveManagementReview && financeTab === "settlements" && dashboardFocus.settlementId &&
        <Alert type="warning" showIcon message="Only Boss Admin can open settlement records / 只有 Boss Admin 可以查看结算记录" />}
      {canApproveManagementReview && financeTab === "settlements" && <ProCard title="Bank settlement / 银行结算">
        {settlementLoadError ? <Alert type="error" message="Settlement records could not be loaded" description={settlementLoadError} action={<Button onClick={() => void onRetrySettlements?.()}>Retry</Button>} /> :
          <BankSettlementPanel records={dashboardFocus.settlementId ? settlements : settlements.filter(row => matchesDashboardFinanceFocus(dashboardFocus, row.vehicleId, settlementMatchesDashboardAttention(row, dashboardFocus.attention, dashboardToday)))} vehicles={vehicles} canManage={canApproveManagementReview && !settlementRefreshing} loading={settlementRefreshing} targetId={dashboardFocus.settlementId} onCloseTarget={() => onClearDashboardFocus("settlements")} refresh={async () => { await onRetrySettlements?.(); }} />}
      </ProCard>}

      {financeTab === "commissions" && <ProCard
        id="broker-commission-list-card"
        title="Broker Commission / 经纪人佣金"
      >
        <Space direction="vertical" size={12} className="fullWidth">
          {financeFilters}
          {commissionBroker?.startsWith("user:") && <Alert
            type={commissionMonthlyError ? "warning" : "info"}
            showIcon
            message={`Monthly salary view / 月度底薪查看 · ${dayjs(`${commissionSummaryMonth}-01`).format("MMM YYYY")} · Deal month / 成交月份`}
            description={commissionMonthlyLoading
              ? "Loading salary summary… / 正在读取底薪摘要…"
              : commissionMonthlyError ?? (commissionMonthlySummary
                ? `Sold cars / 已成交车辆: ${commissionMonthlySummary.soldCount} · Basic salary / 底薪: ${formatMoney(commissionMonthlySummary.basicSalary)} · Target bonus / 目标奖金: ${formatMoney(commissionMonthlySummary.targetBonus)}${commissionMonthlySummary.restDayReviewStatus === "Confirmed" ? ` · Rest-day deduction / 休息日扣减: ${formatMoney(commissionMonthlySummary.restDayDeduction ?? 0)} · Net basic / 底薪净额: ${formatMoney(commissionMonthlySummary.netBasicSalary ?? 0)} · ${commissionMonthlySummary.restDayReviewMessage ?? ""}` : " · Rest-day review pending; no deduction / 休息日审核待完成，暂不扣减"}`
                : "No salary summary for this month. / 本月没有底薪摘要。")}
          />}
          <div className="mobileRecordList">
            {!registerLoadState?.brokerCommissions?.error && !registerLoadState?.brokerCommissions?.loading && filteredBrokerCommissions.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={brokerCommissionEmptyText} />}
            {visibleBrokerCommissions.map((commission) => (
              <article className="mobileRecordCard" key={commission.id}>
                <div className="mobileRecordHeader">
                  <div>
                    <Typography.Text className="mobileRecordEyebrow">Broker / 经纪人</Typography.Text>
                    <Typography.Title level={5}>{commission.brokerName}</Typography.Title>
                  </div>
                  <Tag color={commission.approvalStatus ? commissionClaimStatusColor(commission.approvalStatus) : commission.isPaid ? "green" : "orange"}>{brokerCommissionStatus(commission)}</Tag>
                </div>
                <div className="mobileRecordMeta">
                  <span><small>Car Plate / 车牌</small><strong>{plateFor(vehicles, commission.vehicleId)}</strong></span>
                  <span><small>Commission / 佣金</small><strong>{formatMoney(commission.amount)}</strong></span>
                  {commission.approvalStatus && <span><small>Delivery / 交车</small><strong>{commission.deliveryDate ? dayjs(commission.deliveryDate).format("DD MMM YYYY") : "—"}</strong></span>}
                  {commission.approvalStatus && <span><small>Deal date / 成交日期</small><strong>{commission.dealDate ? dayjs(commission.dealDate).format("DD MMM YYYY") : "Not recorded"}</strong></span>}
                  {commission.approvalStatus && <span><small>Actual deal / 实际成交价</small><strong>{commission.actualDealPrice == null ? "—" : formatMoney(commission.actualDealPrice)}</strong></span>}
                  {commission.approvalStatus && <span><small>Actual − boss / 实际减老板</small><strong>{formatOptionalCommissionMoney(commissionPriceDifference(commission))}</strong></span>}
                  {commission.approvalStatus && commission.commissionEstimate && <span><small>Suggested commission / 建议佣金</small><strong>{formatOptionalCommissionMoney(commission.commissionEstimate.total)}</strong></span>}
                  <span><small>Due Date / 到期日</small><strong>{commission.dueDate ? dayjs(commission.dueDate).format("DD MMM YYYY") : commission.isPaid ? "—" : "Date required"}</strong></span>
                </div>
                <div className="mobileRecordFooter">
                  <Tag color={commission.cp58Required ? commission.cp58Prepared ? "green" : "gold" : "default"}>
                    {commission.cp58Required ? commission.cp58Prepared ? "CP58 prepared" : "CP58 required" : "CP58 not required"}
                  </Tag>
                  {renderCommissionActions(commission)}
                </div>
              </article>
            ))}
            <Pagination className="mobileRecordPagination" current={brokerCommissionPage} pageSize={financePageSize} total={filteredBrokerCommissions.length} showSizeChanger pageSizeOptions={[10, 20, 30, 50, 100]} onChange={(page, size) => { setFinancePage(size === financePageSize ? page : 1); setFinancePageSize(size); }} />
          </div>
          <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={brokerCommissionColumns} dataSource={filteredBrokerCommissions} nativeSearch={financeNativeSearch} pagination={tablePagination(filteredBrokerCommissions.length, brokerCommissionPage, setFinancePage, financePageSize, setFinancePageSize)} scroll={{ x: 1040 }} locale={{ emptyText: brokerCommissionEmptyText }} />
        </Space>
      </ProCard>}
      <BusinessDialog mask={{ closable: false }}
        footer={<div className="financeFormFooter"><Button form="financeCommissionEdit" type="primary" htmlType="submit" loading={legacySaving} disabled={!selectedEditBrokerCommission || registerBlocked("brokerCommissions")}>Update Commission</Button></div>}
        title="Broker Commission Details / 经纪人佣金详情"
        width={dialogWidths.form}
        open={financeEditorOpen === "brokerCommission" && !selectedEditBrokerCommission?.approvalStatus}
        onClose={() => { if (!legacySaving) setFinanceEditorOpen(null); }}
        destroyOnClose
        className="recordEditDrawer financeRecordDrawer"
      >
          <Form
            id="financeCommissionEdit" name="financeCommissionEdit"
            key={selectedEditBrokerCommission?.id ?? "broker-commission-edit"}
            layout="vertical"
            className="drawerForm"
            initialValues={selectedEditBrokerCommission}
            onFinish={(values) => {
              if (!selectedEditBrokerCommission) return;
              const commission: BrokerCommission = {
                ...selectedEditBrokerCommission,
                vehicleId: values.vehicleId,
                brokerName: values.brokerName,
                dueDate: values.dueDate ?? null,
                amount: Number(values.amount ?? 0),
                isPaid: values.isPaid,
                cp58Required: values.cp58Required,
                cp58Prepared: values.cp58Prepared
              };
              const blockReason = brokerCommissionCreateBlockReason(commission, vehicles);
              if (blockReason) {
                message.warning(blockReason);
                return;
              }
              void runLegacyMutation("brokerCommissions", `commission-${commission.id}`, () => onUpdateBrokerCommission(commission), () => setFinanceEditorOpen(null));
            }}
          >
            <Form.Item name="id" label="Selected Broker Commission / 已选佣金"><Select options={legacyBrokerCommissions.map((commission) => ({ value: commission.id, label: `${plateFor(vehicles, commission.vehicleId)} / ${commission.brokerName} / ${formatMoney(commission.amount)}` }))} onChange={selectBrokerCommission} /></Form.Item>
            <Form.Item name="vehicleId" label="Car Plate / 车牌" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={vehicles.map((vehicle) => ({ value: vehicle.id, label: vehicle.plateNumber }))} /></Form.Item>
            <Form.Item name="brokerName" label="Broker / 经纪人" rules={[{ required: true }]}><Input placeholder="Broker name" /></Form.Item>
            <Form.Item name="dueDate" label="Due Date / 到期日" tooltip={fieldTooltip("Optional. Unpaid commissions need a date for reminders; clearing the date stops deadline reminders.", "Due Date / 到期日 guidance")} getValueProps={(value?: string) => ({ value: value ? dayjs(value) : null })} normalize={(value: Dayjs | null) => value?.format("YYYY-MM-DD") ?? null}><DatePicker className="fullWidth" format="DD MMM YYYY" /></Form.Item>
            <Form.Item name="amount" label="Commission / 佣金" rules={[{ required: true }]}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            <Form.Item name="isPaid" label="Status / 状态"><Select options={[{ value: false, label: "Unpaid" }, { value: true, label: "Paid" }]} /></Form.Item>
            <Form.Item name="cp58Required" label={shortformLabel("CP58 Required", "Malaysian commission tax form required")}><Select options={[{ value: false, label: "No" }, { value: true, label: "Yes" }]} /></Form.Item>
            <Form.Item name="cp58Prepared" label={shortformLabel("CP58 Prepared", "Malaysian commission tax form prepared")}><Select options={[{ value: false, label: "No" }, { value: true, label: "Yes" }]} /></Form.Item>

          </Form>
      </BusinessDialog>
      {financeTab === "debt" && <ProCard
        id="debt-recovery-list-card"
        title="Debt Recovery / 欠款追讨"
        extra={<Button type="primary" disabled={registerBlocked("debtRecoveries")} onClick={() => setFinanceCreateOpen("debtRecovery")}>New Debt Case</Button>}
      >
        <Space direction="vertical" size={12} className="fullWidth">
          {financeFilters}
          <FinanceListNotice label="Sales invoices and collections" loading={paymentRefreshing} error={paymentLoadError} onRetry={onRetryPayments} />
          <div className="mobileRecordList">
            {!registerLoadState?.debtRecoveries?.error && !registerLoadState?.debtRecoveries?.loading && filteredDebtRecoveries.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={debtRecoveryEmptyText} />}
            {visibleDebtRecoveries.map((debt) => (
              <article className="mobileRecordCard" key={debt.id}>
                <div className="mobileRecordHeader">
                  <div>
                    <Typography.Text className="mobileRecordEyebrow">Car Plate / 车牌</Typography.Text>
                    <Typography.Title level={5}>{plateFor(vehicles, debt.vehicleId)}</Typography.Title>
                  </div>
                  <Tag color={debt.status === "Closed" ? "green" : debt.status === "FollowedUp" ? "blue" : "orange"}>{financeStatusLabel(debt.status)}</Tag>
                </div>
                <div className="mobileRecordMeta">
                  <span><small>Balance / 欠款</small><strong>{formatMoney(debt.balanceAmount)}</strong></span>
                </div>
                <div className="mobileRecordFooter">
                  {renderDebtActions(debt)}
                </div>
              </article>
            ))}
            <Pagination className="mobileRecordPagination" current={debtRecoveryPage} pageSize={financePageSize} total={filteredDebtRecoveries.length} showSizeChanger pageSizeOptions={[10, 20, 30, 50, 100]} onChange={(page, size) => { setFinancePage(size === financePageSize ? page : 1); setFinancePageSize(size); }} />
          </div>
          <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={debtRecoveryColumns} dataSource={filteredDebtRecoveries} nativeSearch={financeNativeSearch} pagination={tablePagination(filteredDebtRecoveries.length, debtRecoveryPage, setFinancePage, financePageSize, setFinancePageSize)} scroll={{ x: 680 }} locale={{ emptyText: debtRecoveryEmptyText }} />
          <Modal centered mask={{ closable: false }}
        rootClassName="financeOverlay"
            title="New Debt Recovery Case / 新增欠款追讨"
            width={dialogWidths.form}
            open={financeCreateOpen === "debtRecovery"}
            onCancel={() => { if (!legacySaving) setFinanceCreateOpen(null); }}
            footer={<div className="financeFormFooter"><Button form="financeDebtRecoveryCreate" type="primary" htmlType="submit" disabled={registerBlocked("debtRecoveries")} loading={legacySaving}>Save Debt Case</Button></div>}
            destroyOnClose
            className="recordCreateModal financeCreateModal"
          >
          <Form id="financeDebtRecoveryCreate" name="financeDebtRecoveryCreate" layout="vertical" className="modalForm" onFinish={(values) => {
            const debt: DebtRecoveryCase = {
              id: newId(),
              vehicleId: values.vehicleId,
              customerId: values.customerId,
              paymentRecordId: values.paymentRecordId ?? null,
              balanceAmount: Number(values.balanceAmount ?? 0),
              status: values.status,
              followUpDate: values.followUpDate,
              notes: values.notes
            };
            const blockReason = debtRecoveryCreateBlockReason(debt, vehicles, customers);
            if (blockReason) {
              message.warning(blockReason);
              return;
            }
            void runLegacyMutation("debtRecoveries", "debt-create", () => onCreateDebtRecovery(debt), () => setFinanceCreateOpen(null));
          }} initialValues={{ vehicleId: vehicles[0]?.id, customerId: customers[0]?.id, status: "Open", followUpDate: today() }}>
            <DebtReceivableFields vehicles={vehicles} customers={customers} payments={payments} debts={debtRecoveries} />
            <Form.Item name="followUpDate" label="Follow-up Date / 跟进日期" rules={[{ required: true }]}><Input placeholder="YYYY-MM-DD" /></Form.Item>
            <Form.Item name="status" label="Status / 状态"><Select options={["Open", "FollowedUp", "Closed"].map((value) => ({ value }))} /></Form.Item>
            <Form.Item name="notes" label="Notes / 备注"><Input placeholder="Balance reminder note" /></Form.Item>

          </Form>
          </Modal>
        </Space>
      </ProCard>}
      <BusinessDialog mask={{ closable: false }}
        footer={<div className="financeFormFooter"><Button form="financeDebtRecoveryEdit" type="primary" htmlType="submit" loading={legacySaving} disabled={!selectedEditDebtRecovery || registerBlocked("debtRecoveries")}>Update Debt Case</Button></div>}
        title="Debt Case Details / 欠款追讨详情"
        width={dialogWidths.form}
        open={financeEditorOpen === "debtRecovery"}
        onClose={() => { if (!legacySaving) setFinanceEditorOpen(null); }}
        destroyOnClose
        className="recordEditDrawer financeRecordDrawer"
      >
          <Form
            id="financeDebtRecoveryEdit" name="financeDebtRecoveryEdit"
            key={selectedEditDebtRecovery?.id ?? "debt-recovery-edit"}
            layout="vertical"
            className="drawerForm"
            initialValues={selectedEditDebtRecovery}
            onFinish={(values) => {
              if (!selectedEditDebtRecovery) return;
              const debt: DebtRecoveryCase = {
                ...selectedEditDebtRecovery,
                vehicleId: values.vehicleId,
                customerId: values.customerId,
                paymentRecordId: values.paymentRecordId ?? null,
                balanceAmount: Number(values.balanceAmount ?? 0),
                status: values.status,
                followUpDate: values.followUpDate,
                notes: values.notes?.trim() || undefined
              };
              const blockReason = debtRecoveryCreateBlockReason(debt, vehicles, customers);
              if (blockReason) {
                message.warning(blockReason);
                return;
              }
              void runLegacyMutation("debtRecoveries", `debt-${debt.id}`, () => onUpdateDebtRecovery(debt, Boolean(selectedEditDebtRecovery.paymentRecordId && !debt.paymentRecordId)), () => setFinanceEditorOpen(null));
            }}
          >
            <Form.Item name="id" label="Selected Debt Case"><Select options={debtRecoveries.map((debt) => ({ value: debt.id, label: `${plateFor(vehicles, debt.vehicleId)} / ${customerLabel(customers, debt.customerId)} / ${formatMoney(debt.balanceAmount)}` }))} onChange={selectDebtRecovery} /></Form.Item>
            <DebtReceivableFields vehicles={vehicles} customers={customers} payments={payments} debts={debtRecoveries} current={selectedEditDebtRecovery} />
            <Form.Item name="followUpDate" label="Follow-up Date / 跟进日期" rules={[{ required: true }]}><Input placeholder="YYYY-MM-DD" /></Form.Item>
            <Form.Item name="status" label="Status / 状态"><Select options={["Open", "FollowedUp", "Closed"].map((value) => ({ value }))} /></Form.Item>
            <Form.Item name="notes" label="Notes / 备注"><Input placeholder="Balance reminder note" /></Form.Item>

          </Form>
          {selectedDebtPayment && collectionHistory(selectedDebtPayment)}
      </BusinessDialog>
      {financeTab === "vouchers" && <ProCard title={<>Purchase invoice accounting review / 收车发票审核<FieldHelp label="Purchase invoice accounting guidance">{"Confirm the displayed official version, invoice date and classified fee lines before AutoCount export."}<br />{"Owner-acquisition corrections reset Finance confirmation. An issued official invoice and a pending Finance review are different states."}</FieldHelp></>}>

        <Space direction="vertical" size={12} className="fullWidth">
          <FinanceListNotice label="Purchase invoices" {...purchaseInvoiceLoad} onRetry={reloadPurchaseInvoices} />
          {purchaseInvoiceFilters}
          <div className="mobileRecordList">
            {!purchaseInvoiceLoad.error && !purchaseInvoiceLoad.loading && filteredPurchaseInvoices.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={purchaseInvoiceEmptyText} />}
            {visiblePurchaseInvoices.map((invoice) => {
              const displayedRevision = invoice.currentRevisionNumber ?? invoice.currentRevision?.revisionNumber;
              const ownerVersionUnavailable = invoice.sourceType === "OwnerAcquisition" && displayedRevision === undefined;
              return <article className="mobileRecordCard" key={invoice.id}>
                <div className="mobileRecordHeader">
                  <div>
                    <Typography.Text className="mobileRecordEyebrow">Car Plate / 车牌</Typography.Text>
                    <Typography.Title level={5}>{plateFor(vehicles, invoice.vehicleId)}</Typography.Title>
                  </div>
                  <Tag color={invoice.accountingStatus === "FinanceConfirmed" ? "green" : "gold"}>{invoice.accountingStatus === "FinanceConfirmed" ? "Finance confirmed" : "Pending Finance review"}</Tag>
                </div>
                <Typography.Text type="secondary" className="mobileInvoiceNumber">{invoice.invoiceNumber}</Typography.Text>
                <div className="mobileRecordMeta">
                  <span><small>Amount / 金额</small><strong>{formatMoney(Number(invoice.amount))}</strong></span>
                  <span><small>Invoice Date / 日期</small><strong>{invoice.invoiceDate || "-"}</strong></span>
                </div>
                <div className="mobileRecordSection">
                  <Typography.Text className="mobileRecordLabel">Official Version & Lines / 正式版本与分类</Typography.Text>
                  <div className="mobileRecordTextBlock"><span>{invoice.sourceType === "OwnerAcquisition" ? `V${displayedRevision ?? 1} · Issued` : "Legacy record"}</span><span>{(invoice.lines ?? []).map((line) => `${line.lineType}: ${formatMoney(Number(line.amount))}`).join(" · ") || "-"}</span></div>
                </div>
                <div className="mobileRecordFooter">
                  <Tag>{invoice.purchaseDate ? `Purchased: ${invoice.purchaseDate}` : "Purchase date not recorded"}</Tag>
                  <Space wrap size={6}>
                    {invoice.sourceType === "OwnerAcquisition" && <Button size="small" type="primary" onClick={() => setPurchaseInvoiceDetailsId(invoice.id)}>Details</Button>}
                    {invoice.accountingStatus !== "FinanceConfirmed" && <Tooltip title={ownerVersionUnavailable ? "Reload the issued invoice version before Finance confirmation." : undefined}><span><Button size="small" loading={confirmingPurchaseInvoiceId === invoice.id} disabled={ownerVersionUnavailable || purchaseInvoiceLoad.loading || Boolean(purchaseInvoiceLoad.error)} onClick={() => void confirmPurchaseInvoice(invoice)}>Confirm version</Button></span></Tooltip>}
                  </Space>
                </div>
                {purchaseInvoiceConfirmationError?.invoiceId === invoice.id && <PurchaseInvoiceConfirmationError error={purchaseInvoiceConfirmationError.message} onClose={() => setPurchaseInvoiceConfirmationError(undefined)} />}
              </article>;
            })}
            <Pagination className="mobileRecordPagination" current={purchaseInvoicePageNumber} pageSize={financePageSize} total={filteredPurchaseInvoices.length} showSizeChanger pageSizeOptions={[10, 20, 30, 50, 100]} onChange={(page, size) => { setPurchaseInvoicePage(size === financePageSize ? page : 1); setFinancePageSize(size); }} />
          </div>
          <OperationsProTable<PurchaseInvoice>
            className="desktopDataTable nativeSearchDesktopOnly"
            rowKey="id"
            dataSource={filteredPurchaseInvoices}
            pagination={tablePagination(filteredPurchaseInvoices.length, purchaseInvoicePageNumber, setPurchaseInvoicePage, financePageSize, setFinancePageSize)}
            columns={purchaseInvoiceColumns}
            nativeSearch={purchaseInvoiceNativeSearch}
            scroll={{ x: 1240 }}
            locale={{ emptyText: purchaseInvoiceEmptyText }}
          />
        </Space>
      </ProCard>}
      {financeTab === "vouchers" && <ProCard title={<>Delivery accounting review / 出车会计审核<FieldHelp label="Delivery accounting guidance">{"Confirm delivery-entered insurance and road-tax drafts before they are eligible for AutoCount review."}</FieldHelp></>}>

        <FinanceListNotice label="Delivery accounting" {...deliveryAccountingLoad} onRetry={reloadDeliveryAccountingCharges} />
        <OperationsProTable<DeliveryAccountingCharge>
          rowKey="id"
          scroll={{ x: 900 }}
          locale={{ emptyText: deliveryAccountingLoad.error ? "Records unavailable. Retry to load this list." : deliveryAccountingLoad.loading ? "Loading records…" : "No delivery accounting records yet." }}
          dataSource={deliveryAccountingCharges}
          pagination={{ defaultPageSize: 10, showSizeChanger: true }}
          columns={[
            { title: "Car Plate", render: (_, charge) => plateFor(vehicles, charge.vehicleId) },
            { title: "Type", dataIndex: "chargeType" },
            { title: "Provider", dataIndex: "providerName" },
            { title: "Invoice date", dataIndex: "invoiceDate" },
            { title: "Amount", dataIndex: "amount", render: (value) => formatMoney(Number(value)) },
            { title: "Status", dataIndex: "accountingStatus", render: (value) => <Tag color={value === "FinanceConfirmed" ? "green" : "gold"}>{value === "FinanceConfirmed" ? "Confirmed" : "Draft"}</Tag> },
            { title: "Action / 操作", fixed: "right", width: 110, render: (_, charge) => charge.accountingStatus === "Draft" ? <Button size="small" disabled={deliveryAccountingLoad.loading || Boolean(deliveryAccountingLoad.error)} onClick={async () => { try { requireCurrentData("deliveryAccounting"); await confirmDeliveryAccountingCharge(charge.id); message.success("Delivery accounting detail confirmed."); await reloadDeliveryAccountingCharges(); } catch (error) { message.error(humanizeApiError(error, "Unable to confirm delivery accounting detail.")); } }}>Confirm</Button> : null }
          ]}
        />
      </ProCard>}
      {financeTab === "vouchers" && <ProCard
        id="payment-voucher-list-card"
        title="Payment Voucher / 付款凭证"
        extra={<Button type="primary" disabled={registerBlocked("paymentVouchers")} onClick={() => setFinanceCreateOpen("paymentVoucher")}>New Voucher</Button>}
      >
        <Space direction="vertical" size={12} className="fullWidth">
          {financeFilters}
          <div className="mobileRecordList">
            {!registerLoadState?.paymentVouchers?.error && !registerLoadState?.paymentVouchers?.loading && filteredPaymentVouchers.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={paymentVoucherEmptyText} />}
            {visiblePaymentVouchers.map((voucher) => (
              <article className="mobileRecordCard" key={voucher.id}>
                <div className="mobileRecordHeader">
                  <div>
                    <Typography.Text className="mobileRecordEyebrow">Payee / 收款人</Typography.Text>
                    <Typography.Title level={5}>{voucher.payeeName}</Typography.Title>
                  </div>
                  <Tag color={voucher.status === "Paid" ? "green" : voucher.status === "Approved" ? "blue" : "orange"}>{voucher.status}</Tag>
                </div>
                <div className="mobileRecordMeta">
                  <span><small>Car Plate / 车牌</small><strong>{plateFor(vehicles, voucher.vehicleId)}</strong></span>
                  <span><small>Amount / 金额</small><strong>{formatMoney(voucher.amount)}</strong></span>
                </div>
                <div className="mobileRecordSection">
                  <Typography.Text className="mobileRecordLabel">Purpose / 用途</Typography.Text>
                  <div className="mobileRecordTextBlock"><span>{voucher.purpose}</span></div>
                </div>
                <div className="mobileRecordFooter">
                  <Tag>Issued: {voucher.issuedDate}</Tag>
                  {renderVoucherActions(voucher)}
                </div>
              </article>
            ))}
            <Pagination className="mobileRecordPagination" current={paymentVoucherPage} pageSize={financePageSize} total={filteredPaymentVouchers.length} showSizeChanger pageSizeOptions={[10, 20, 30, 50, 100]} onChange={(page, size) => { setFinancePage(size === financePageSize ? page : 1); setFinancePageSize(size); }} />
          </div>
          <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={paymentVoucherColumns} dataSource={filteredPaymentVouchers} nativeSearch={financeNativeSearch} pagination={tablePagination(filteredPaymentVouchers.length, paymentVoucherPage, setFinancePage, financePageSize, setFinancePageSize)} scroll={{ x: 960 }} locale={{ emptyText: paymentVoucherEmptyText }} />
          <Modal centered mask={{ closable: false }}
        rootClassName="financeOverlay"
            title="New Payment Voucher / 新增付款凭证"
            width={dialogWidths.form}
            open={financeCreateOpen === "paymentVoucher"}
            onCancel={() => { if (!legacySaving) setFinanceCreateOpen(null); }}
            footer={<div className="financeFormFooter"><Button form="financePaymentVoucherCreate" type="primary" htmlType="submit" disabled={registerBlocked("paymentVouchers")} loading={legacySaving}>Save Voucher</Button></div>}
            destroyOnClose
            className="recordCreateModal financeCreateModal"
          >
          <Form id="financePaymentVoucherCreate" name="financePaymentVoucherCreate" layout="vertical" className="modalForm" onFinish={(values) => {
            const voucher: PaymentVoucher = {
              id: newId(),
              vehicleId: values.vehicleId,
              payeeName: values.payeeName,
              amount: Number(values.amount ?? 0),
              purpose: values.purpose,
              status: "Pending",
              issuedDate: values.issuedDate,
              paymentMethod: values.paymentMethod,
              sourceAccountCode: values.sourceAccountCode,
              chequeNumber: values.chequeNumber?.trim() || undefined,
              paymentReference: values.paymentReference?.trim() || undefined,
              bankChargeAmount: Number(values.bankChargeAmount ?? 0),
              bankChargeAccountCode: values.bankChargeAccountCode?.trim() || undefined,
              accountingAccountCode: values.accountingAccountCode,
              paysVehicleSeller: values.paysVehicleSeller ?? null,
              notes: values.notes
            };
            const blockReason = paymentVoucherCreateBlockReason(voucher, vehicles);
            if (blockReason) {
              message.warning(blockReason);
              return;
            }
            void runLegacyMutation("paymentVouchers", "voucher-create", () => onCreatePaymentVoucher(voucher), () => setFinanceCreateOpen(null));
          }} initialValues={{ vehicleId: vehicles[0]?.id, purpose: "Outstation Pickup Allowance", status: "Pending", issuedDate: today(), paymentMethod: "BankTransfer", bankChargeAmount: 0 }}>
            <Form.Item name="vehicleId" label="Car Plate / 车牌" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={vehicles.map((vehicle) => ({ value: vehicle.id, label: vehicle.plateNumber }))} /></Form.Item>
            <VoucherSellerField />
            <Form.Item name="payeeName" label="Payee / 收款人" rules={[{ required: true }]}><Input placeholder="Driver / staff name" /></Form.Item>
            <Form.Item name="amount" label="Amount / 金额" rules={[{ required: true }]}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            <Form.Item name="purpose" label="Purpose / 用途" rules={[{ required: true }]}><Input placeholder="Outstation Pickup Allowance" /></Form.Item>
            <Form.Item name="issuedDate" label="Issued Date / 日期" rules={[{ required: true }]}><Input placeholder="YYYY-MM-DD" /></Form.Item>
            <Form.Item name="paymentMethod" label="Payment method" rules={[{ required: true }]}><Select options={["BankTransfer", "Cheque", "Cash", "Other"].map((value) => ({ value }))} /></Form.Item>
            <Form.Item name="sourceAccountCode" label="Bank / cash source account" rules={[{ required: true }]}><Input placeholder="AutoCount bank or cash account" /></Form.Item>
            <Form.Item noStyle shouldUpdate={(previous, current) => previous.paymentMethod !== current.paymentMethod}>{({ getFieldValue }) => getFieldValue("paymentMethod") === "Cheque" ? <Form.Item name="chequeNumber" label="Cheque number" rules={[{ required: true }]}><Input /></Form.Item> : <Form.Item name="paymentReference" label="Transfer / payment reference"><Input /></Form.Item>}</Form.Item>
            <Form.Item name="accountingAccountCode" label="Accounting account" rules={[{ required: true }]} tooltip={fieldTooltip("Loan application fee follows the approved mapping 8000-L002.", "Accounting account guidance")}><Input /></Form.Item>
            <Form.Item name="bankChargeAmount" label="Bank charge"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            <Form.Item noStyle shouldUpdate={(previous, current) => previous.bankChargeAmount !== current.bankChargeAmount}>{({ getFieldValue }) => Number(getFieldValue("bankChargeAmount") ?? 0) > 0 ? <Form.Item name="bankChargeAccountCode" label="Bank charge account" rules={[{ required: true }]}><Input /></Form.Item> : null}</Form.Item>
            <Form.Item name="notes" label="Notes / 备注"><Input placeholder="Booking slip / salary voucher reference" /></Form.Item>

          </Form>
          </Modal>
        </Space>
      </ProCard>}
      <BusinessDialog mask={{ closable: false }}
        footer={<div className="financeFormFooter"><Button form="financePaymentVoucherEdit" type="primary" htmlType="submit" loading={legacySaving} disabled={!selectedEditPaymentVoucher || selectedEditPaymentVoucher.status !== "Pending" || registerBlocked("paymentVouchers")}>Update pending voucher</Button></div>}
        title="Payment Voucher Details / 付款凭证详情"
        width={dialogWidths.form}
        open={financeEditorOpen === "paymentVoucher"}
        onClose={() => { if (!legacySaving) setFinanceEditorOpen(null); }}
        destroyOnClose
        className="recordEditDrawer financeRecordDrawer"
      >
          {selectedEditPaymentVoucher && <section className="financeDetailDocuments" aria-label="Payment voucher PDF">{renderVoucherDocument(selectedEditPaymentVoucher)}</section>}
          <Form
            id="financePaymentVoucherEdit" name="financePaymentVoucherEdit"
            key={`${selectedEditPaymentVoucher?.id ?? "payment-voucher-edit"}:${selectedEditPaymentVoucher?.paysVehicleSeller ?? "unclassified"}`}
            layout="vertical"
            className="drawerForm"
            initialValues={selectedEditPaymentVoucher}
            onFinish={(values) => {
              if (!selectedEditPaymentVoucher) return;
              const voucher: PaymentVoucher = {
                ...selectedEditPaymentVoucher,
                vehicleId: values.vehicleId,
                payeeName: values.payeeName,
                amount: Number(values.amount ?? 0),
                purpose: values.purpose,
                issuedDate: values.issuedDate,
                paymentMethod: values.paymentMethod,
                sourceAccountCode: values.sourceAccountCode,
                chequeNumber: values.chequeNumber?.trim() || undefined,
                paymentReference: values.paymentReference?.trim() || undefined,
                bankChargeAmount: Number(values.bankChargeAmount ?? 0),
                bankChargeAccountCode: values.bankChargeAccountCode?.trim() || undefined,
                accountingAccountCode: values.accountingAccountCode,
                paysVehicleSeller: values.paysVehicleSeller ?? null,
                notes: values.notes?.trim() || undefined
              };
              const blockReason = paymentVoucherCreateBlockReason(voucher, vehicles);
              if (blockReason) {
                message.warning(blockReason);
                return;
              }
              const save = () => runLegacyMutation("paymentVouchers", `voucher-${voucher.id}`, () => onUpdatePaymentVoucher(voucher), () => setFinanceEditorOpen(null));
              if (selectedEditPaymentVoucher?.paysVehicleSeller !== false && voucher.paysVehicleSeller === false) {
                Modal.confirm({
                  centered: true,
                  title: "Classify as a separate expense? / 确认为其他费用？",
                  content: "This voucher will no longer reserve part of the seller’s trade-in balance. / 这张凭证将不再占用卖家的置换余额。",
                  okText: "Save / 保存",
                  onOk: save
                });
              } else {
                void save();
              }
            }}
          >
            <Form.Item name="id" label="Selected Voucher"><Select options={paymentVouchers.map((voucher) => ({ value: voucher.id, label: `${plateFor(vehicles, voucher.vehicleId)} / ${voucher.payeeName} / ${formatMoney(voucher.amount)}` }))} onChange={selectPaymentVoucher} /></Form.Item>
            <Form.Item name="vehicleId" label="Car Plate / 车牌" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={vehicles.map((vehicle) => ({ value: vehicle.id, label: vehicle.plateNumber }))} /></Form.Item>
            <VoucherSellerField
              disabled={selectedEditPaymentVoucher?.status !== "Pending"}
              allowClear={selectedEditPaymentVoucher?.paysVehicleSeller == null}
            />
            {selectedEditPaymentVoucher?.sellerClassificationReason && <Descriptions size="small" column={1}>
              <Descriptions.Item label="Classification reason / 分类原因">{selectedEditPaymentVoucher.sellerClassificationReason}</Descriptions.Item>
              {selectedEditPaymentVoucher.sellerClassifiedAt &&
                <Descriptions.Item label="Classified at / 分类时间">{financeHistoryDateTime(selectedEditPaymentVoucher.sellerClassifiedAt)}</Descriptions.Item>}
            </Descriptions>}
            <Form.Item name="payeeName" label="Payee / 收款人" rules={[{ required: true }]}><Input placeholder="Driver / staff name" /></Form.Item>
            <Form.Item name="amount" label="Amount / 金额" rules={[{ required: true }]}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            <Form.Item name="purpose" label="Purpose / 用途" rules={[{ required: true }]}><Input placeholder="Outstation Pickup Allowance" /></Form.Item>
            <Form.Item name="issuedDate" label="Issued Date / 日期" rules={[{ required: true }]}><Input placeholder="YYYY-MM-DD" /></Form.Item>
            <Form.Item label="Workflow status"><Tag>{selectedEditPaymentVoucher?.status}</Tag></Form.Item>
            <Form.Item name="paymentMethod" label="Payment method" rules={[{ required: true }]}><Select options={["BankTransfer", "Cheque", "Cash", "Other"].map((value) => ({ value }))} /></Form.Item>
            <Form.Item name="sourceAccountCode" label="Bank / cash source account" rules={[{ required: true }]}><Input /></Form.Item>
            <Form.Item name="chequeNumber" label="Cheque number"><Input /></Form.Item>
            <Form.Item name="paymentReference" label="Transfer / payment reference"><Input /></Form.Item>
            <Form.Item name="accountingAccountCode" label="Accounting account" rules={[{ required: true }]}><Input /></Form.Item>
            <Form.Item name="bankChargeAmount" label="Bank charge"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            <Form.Item name="bankChargeAccountCode" label="Bank charge account"><Input /></Form.Item>
            <Form.Item name="notes" label="Notes / 备注"><Input placeholder="Booking slip / salary voucher reference" /></Form.Item>

          </Form>
      </BusinessDialog>
      <BusinessDialog
        title="Classify voucher payment / 分类凭证付款"
        width={dialogWidths.form}
        open={Boolean(selectedClassifyVoucher)}
        onClose={() => { if (!legacySaving) setClassifyVoucherId(undefined); }}
        destroyOnClose
        className="recordEditDrawer financeRecordDrawer"
        footer={<div className="financeFormFooter"><Button
          form="financeVoucherClassification"
          type="primary"
          htmlType="submit"
          loading={legacySaving}
          disabled={!selectedClassifyVoucher || !canClassifyVoucher(selectedClassifyVoucher) || registerBlocked("paymentVouchers")}
        >Save classification / 保存分类</Button></div>}
      >
        {selectedClassifyVoucher && <Form<{ paysVehicleSeller?: boolean; reason: string }>
          id="financeVoucherClassification"
          name="financeVoucherClassification"
          key={selectedClassifyVoucher.id}
          layout="vertical"
          className="drawerForm"
          onFinish={(values) => {
            if (!canClassifyVoucher(selectedClassifyVoucher) || typeof values.paysVehicleSeller !== "boolean") return;
            const input = { paysVehicleSeller: values.paysVehicleSeller, reason: values.reason.trim() };
            void runLegacyMutation(
              "paymentVouchers", `voucher-classification-${selectedClassifyVoucher.id}`,
              async () => {
                await onClassifyVoucherSellerPayment(selectedClassifyVoucher.id, input);
                void reloadPurchaseInvoices();
              },
              () => setClassifyVoucherId(undefined)
            );
          }}
        >
          <Typography.Paragraph>{plateFor(vehicles, selectedClassifyVoucher.vehicleId)} · {selectedClassifyVoucher.payeeName} · {formatMoney(selectedClassifyVoucher.amount)}</Typography.Paragraph>
          <Typography.Paragraph type="secondary">This classification can be recorded once. Other vehicle expenses release the voucher amount for trade-in credit where the seller balance permits. / 该分类只能记录一次。若卖家仍有应付余额，其他车辆费用可释放此凭证占用的置换抵扣额度。</Typography.Paragraph>
          <VoucherSellerField required allowClear={false} />
          <Form.Item name="reason" label="Classification reason / 分类原因" rules={[{ required: true, whitespace: true, max: 500, message: "Enter a reason (1–500 characters). / 请输入分类原因（1–500 字）。" }]}>
            <Input.TextArea rows={3} maxLength={500} />
          </Form.Item>
        </Form>}
      </BusinessDialog>
      {financeTab === "daily" && <ProCard
        id="daily-spend-list-card"
        title="Daily Spend / 日常支出"
        extra={<Button type="primary" disabled={registerBlocked("dailySpends")} onClick={() => setFinanceCreateOpen("dailySpend")}>New Daily Spend</Button>}
      >
        <Space direction="vertical" size={12} className="fullWidth">
          {financeFilters}
          <div className="mobileRecordList">
            {!registerLoadState?.dailySpends?.error && !registerLoadState?.dailySpends?.loading && filteredDailySpends.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={dailySpendEmptyText} />}
            {visibleDailySpends.map((spend) => (
              <article className="mobileRecordCard" key={spend.id}>
                <div className="mobileRecordHeader">
                  <div>
                    <Typography.Text className="mobileRecordEyebrow">Description / 项目</Typography.Text>
                    <Typography.Title level={5}>{spend.description}</Typography.Title>
                  </div>
                  <Tag color={spend.isPaid ? "green" : "red"}>{spend.isPaid ? "Paid" : "Due"}</Tag>
                </div>
                <div className="mobileRecordMeta">
                  <span><small>Amount / 金额</small><strong>{formatMoney(spend.amount)}</strong></span>
                  <span><small>Due / 到期</small><strong>{spend.dueDate}</strong></span>
                </div>
                <div className="mobileRecordFooter">
                  {renderDailySpendActions(spend)}
                </div>
              </article>
            ))}
            <Pagination className="mobileRecordPagination" current={dailySpendPage} pageSize={financePageSize} total={filteredDailySpends.length} showSizeChanger pageSizeOptions={[10, 20, 30, 50, 100]} onChange={(page, size) => { setFinancePage(size === financePageSize ? page : 1); setFinancePageSize(size); }} />
          </div>
          <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={dailySpendColumns} dataSource={filteredDailySpends} nativeSearch={financeNativeSearch} pagination={tablePagination(filteredDailySpends.length, dailySpendPage, setFinancePage, financePageSize, setFinancePageSize)} scroll={{ x: 640 }} locale={{ emptyText: dailySpendEmptyText }} />
          <Modal centered mask={{ closable: false }}
        rootClassName="financeOverlay"
            title="New Daily Spend / 新增日常支出"
            width={dialogWidths.form}
            open={financeCreateOpen === "dailySpend"}
            onCancel={() => { if (!legacySaving) setFinanceCreateOpen(null); }}
            footer={<div className="financeFormFooter"><Button form="financeDailySpendCreate" type="primary" htmlType="submit" disabled={registerBlocked("dailySpends")} loading={legacySaving}>Save Daily Spend</Button></div>}
            destroyOnClose
            className="recordCreateModal financeCreateModal"
          >
          <Form id="financeDailySpendCreate" name="financeDailySpendCreate" layout="vertical" className="modalForm" onFinish={(values) => {
            const spend = createUnpaidDailySpend(
              newId(),
              values.description,
              Number(values.amount ?? 0),
              values.dueDate.format("YYYY-MM-DD")
            );
            const blockReason = dailySpendCreateBlockReason(spend);
            if (blockReason) {
              message.warning(blockReason);
              return;
            }
            void runLegacyMutation("dailySpends", "spend-create", () => onCreateDailySpend(spend), () => setFinanceCreateOpen(null));
          }} initialValues={{ description: "Electric Bill", dueDate: dayjs(monthlyElectricBillDueDate()) }}>
            <Form.Item name="description" label="Description / 项目" rules={[{ required: true }]}><Input placeholder="Electric Bill" /></Form.Item>
            <Form.Item name="amount" label="Amount / 金额" rules={[{ required: true }]}><InputNumber className="fullWidth" min={0.01} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            <Form.Item name="dueDate" label="Due Date / 到期日" rules={[{ required: true }]}><DatePicker className="fullWidth" format="DD MMM YYYY" /></Form.Item>

          </Form>
          </Modal>
        </Space>
      </ProCard>}
      <BusinessDialog mask={{ closable: false }}
        footer={<div className="financeFormFooter"><Button form="financeDailySpendEdit" type="primary" htmlType="submit" loading={legacySaving} disabled={!selectedEditDailySpend || registerBlocked("dailySpends")}>Update Daily Spend</Button></div>}
        title="Daily Spend Details / 日常支出详情"
        width={dialogWidths.form}
        open={financeEditorOpen === "dailySpend"}
        onClose={() => { if (!legacySaving) setFinanceEditorOpen(null); }}
        destroyOnClose
        className="recordEditDrawer financeRecordDrawer"
      >
          <Form
            id="financeDailySpendEdit" name="financeDailySpendEdit"
            key={selectedEditDailySpend?.id ?? "daily-spend-edit"}
            layout="vertical"
            className="drawerForm"
            initialValues={selectedEditDailySpend}
            onFinish={(values) => {
              if (!selectedEditDailySpend) return;
              const spend: DailySpend = {
                ...selectedEditDailySpend,
                description: values.description,
                amount: Number(values.amount ?? 0),
                dueDate: values.dueDate,
                isPaid: values.isPaid
              };
              const blockReason = dailySpendCreateBlockReason(spend);
              if (blockReason) {
                message.warning(blockReason);
                return;
              }
              void runLegacyMutation("dailySpends", `spend-${spend.id}`, () => onUpdateDailySpend(spend), () => setFinanceEditorOpen(null));
            }}
          >
            <Form.Item name="id" label="Selected Daily Spend"><Select options={dailySpends.map((spend) => ({ value: spend.id, label: `${spend.description} / ${formatMoney(spend.amount)} / ${spend.dueDate}` }))} onChange={selectDailySpend} /></Form.Item>
            <Form.Item name="description" label="Description / 项目" rules={[{ required: true }]}><Input placeholder="Electric Bill" /></Form.Item>
            <Form.Item name="amount" label="Amount / 金额" rules={[{ required: true }]}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            <Form.Item name="dueDate" label="Due Date / 到期日" rules={[{ required: true }]}><Input placeholder="YYYY-MM-DD" /></Form.Item>
            <Form.Item name="isPaid" label="Status / 状态"><Select options={[{ value: false, label: "Due" }, { value: true, label: "Paid" }]} /></Form.Item>

          </Form>
      </BusinessDialog>
      <BusinessDialog
        title="Purchase Invoice Version History / 收车发票版本记录"
        width={dialogWidths.data}
        open={Boolean(selectedPurchaseInvoiceDetails)}
        onClose={() => setPurchaseInvoiceDetailsId(undefined)}
        destroyOnClose
        className="recordEditDrawer financeRecordDrawer"
      >
        {selectedPurchaseInvoiceDetails && <>
          {selectedPurchaseInvoiceDetails.remainingSellerPayable != null && <Descriptions size="small" column={1}>
            <Descriptions.Item label="Posted trade-in offsets / 已入账置换抵扣">{formatMoney(selectedPurchaseInvoiceDetails.tradeInOffsetTotal ?? 0)}</Descriptions.Item>
            <Descriptions.Item label="Remaining seller payable / 应付卖家余额">{formatMoney(selectedPurchaseInvoiceDetails.remainingSellerPayable)}</Descriptions.Item>
          </Descriptions>}
          <OwnerPurchaseInvoiceDetails invoice={selectedPurchaseInvoiceDetails} allowCorrections={false} />
        </>}
      </BusinessDialog>
    </Space>
  );
}

function VoucherSellerField({ disabled = false, allowClear = true, required = false }: { disabled?: boolean; allowClear?: boolean; required?: boolean }) {
  return (
    <Form.Item name="paysVehicleSeller" label="Payment for / 付款用途分类"
      rules={required ? [{ required: true, message: "Choose who this payment was for. / 请选择付款用途。" }] : undefined}
      tooltip="An unclassified voucher reserves its amount when calculating available trade-in credit. / 未分类的凭证会占用可置换额度。"
      getValueProps={(value?: boolean | null) => ({ value: value == null ? undefined : value ? "seller" : "expense" })}
      normalize={(value?: string) => value == null ? null : value === "seller"}
    >
      <Select allowClear={allowClear && !disabled} disabled={disabled} placeholder="Unclassified / 未分类" options={[
        { value: "seller", label: "Vehicle seller or nominee / 原车主或受托人" },
        { value: "expense", label: "Other vehicle expense / 其他车辆费用" }
      ]} />
    </Form.Item>
  );
}

function CollectionAvailability({ payment }: { payment: PaymentRecord }) {
  const pending = (payment.collections ?? []).reduce((total, row) => row.status === "Pending" ? total + row.amount : total, 0);
  if (!pending && !payment.unlinkedDepositAmount) return null;
  return <Space direction="vertical" size={0}>
    {pending > 0 && <Typography.Text type="secondary">Pending reconciliation / 待核销 {formatMoney(pending)}</Typography.Text>}
    {!!payment.unlinkedDepositAmount && <Typography.Text type="secondary">Reserved deposit / 未关联订金 {formatMoney(payment.unlinkedDepositAmount)}</Typography.Text>}
    <Typography.Text>Available to collect / 可再收 {formatMoney(payment.availableToAllocate ?? 0)}</Typography.Text>
  </Space>;
}

export function FinanceV2BalanceSummary({ payment, vehicles, customers }: { payment: PaymentRecord; vehicles: VehicleLookup[]; customers: Customer[] }) {
  return (
    <section className="financeV2BalanceSummary">
      <div className="financeV2BalanceHeader">
        <div>
          <Typography.Text type="secondary">{plateFor(vehicles, payment.vehicleId)}</Typography.Text>
          <Typography.Title level={4}>{financePaymentCustomerLabel(payment, vehicles, customers)}</Typography.Title>
        </div>
        <Tag color={receivableStatusColor(payment.receivableStatus)}>{receivableStatusLabel(payment.receivableStatus)}</Tag>
      </div>
      <div className="financeV2BalanceGrid">
        <span><small>Sales invoice total</small><strong>{formatMoney(payment.invoice?.amount ?? payment.nettPrice)}</strong></span>
        <span><small>Collected</small><strong>{formatMoney(payment.collectedAmount ?? 0)}</strong></span>
        <span><small>Balance due</small><strong>{formatMoney(payment.balanceAmount ?? payment.nettPrice)}</strong></span>
      </div>
      <CollectionAvailability payment={payment} />
    </section>
  );
}

const tradeInAccountingBooks: { value: InspectionCompany; label: string }[] = [
  { value: "YSHengAuto", label: "YS Heng Auto" },
  { value: "YSHengAutomotive", label: "YS Heng Automotive Sdn Bhd" }
];

function tradeInBookLabel(book?: InspectionCompany) {
  return tradeInAccountingBooks.find(({ value }) => value === book)?.label;
}

const collectionMethodOptions: Array<{ value: Exclude<CollectionMethod, "Cash">; label: string }> = [
  { value: "BookingDeposit", label: "Booking deposit" },
  { value: "DownPayment", label: "Down payment" },
  { value: "BankTransfer", label: "Bank transfer" },
  { value: "BankDisbursement", label: "Bank financing disbursement" },
  { value: "Cheque", label: "Cheque" },
  { value: "Card", label: "Card" },
  { value: "TradeInCredit", label: "Trade-in credit" },
  { value: "Other", label: "Other non-cash payment" }
];

function collectionMethodLabel(method: CollectionMethod) {
  return ({ BookingDeposit: "Booking deposit", DownPayment: "Down payment", BankTransfer: "Bank transfer", BankDisbursement: "Bank financing disbursement", Cheque: "Cheque", Card: "Card", TradeInCredit: "Trade-in credit", Other: "Other", Cash: "Cash custody" } satisfies Record<CollectionMethod, string>)[method];
}

function collectionStatusLabel(status: CollectionTransaction["status"]) {
  return ({ Pending: "Pending reconciliation", Reconciled: "Reconciled", Reversed: "Reversed" })[status];
}

function financingStatusLabel(status: FinancingStatus) {
  return ({ NotApplicable: "Not applicable", Pending: "Pending bank approval", Approved: "Approved", Disbursed: "Disbursed" })[status];
}


function shortformLabel(label: string, title: string) {
  return (
    <Tooltip title={title}>
      <span>{label}</span>
    </Tooltip>
  );
}

function financeTabFromLocation(canManageFinance: boolean) {
  if (typeof window === "undefined") return canManageFinance ? "payments" : "cash-custody";
  return financeTabForUrl(window.location.pathname, window.location.search, canManageFinance);
}

function cashPaymentIdFromLocation() {
  if (typeof window === "undefined") return undefined;
  return new URLSearchParams(window.location.search).get("cashPaymentId") ?? undefined;
}

function cashCollectionIdFromLocation() {
  if (typeof window === "undefined") return undefined;
  return new URLSearchParams(window.location.search).get("cashCollectionId") ?? undefined;
}

export function financeTabForUrl(pathname: string, search: string, canManageFinance: boolean) {
  if (pathname === "/cash-custody") return "cash-custody";
  const tab = new URLSearchParams(search).get("tab");
  if (tab === "cash-custody") return "cash-custody";
  if (!canManageFinance) return "cash-custody";
  return ["payments", "settlements", "commissions", "debt", "vouchers", "daily", "collection-ageing"].includes(tab ?? "") ? tab ?? "payments" : "payments";
}

export function visibleSalesInvoicePayments(payments: PaymentRecord[]) {
  return payments.filter(isFinanceV2);
}

function matchesDashboardFinanceFocus(focus: DashboardDrilldown, vehicleId: string | undefined, matchesAttention = true) {
  return (!focus.vehicleId || focus.vehicleId === vehicleId) && matchesAttention;
}

function plateFor(vehicles: VehicleLookup[], vehicleId: string) {
  return vehicles.find((vehicle) => vehicle.id === vehicleId)?.plateNumber ?? "Unknown";
}

export function financeVehicleDescription(vehicles: VehicleLookup[], vehicleId: string) {
  const vehicle = vehicles.find((item) => item.id === vehicleId);
  if (!vehicle) return "Unknown vehicle";
  return [vehicle.year, vehicle.make, vehicle.model].filter(Boolean).join(" ");
}

function customerLabel(customers: Customer[], customerId?: string) {
  if (!customerId) return "Unknown";
  return customers.find((customer) => customer.id === customerId)?.name ?? "Unknown";
}

export function financePaymentCustomerId(payment: PaymentRecord, vehicles: VehicleLookup[], loans: LoanApplication[] = []) {
  const directCustomerId = payment.customerId ?? vehicles.find((vehicle) => vehicle.id === payment.vehicleId)?.customerId;
  if (directCustomerId) return directCustomerId;

  const loanCustomerIds = Array.from(new Set(loans
    .filter((loan) => loan.vehicleId === payment.vehicleId && loan.status !== "Rejected")
    .map((loan) => loan.customerId)));
  return loanCustomerIds.length === 1 ? loanCustomerIds[0] : undefined;
}

export function financePaymentCustomerLabel(payment: PaymentRecord, vehicles: VehicleLookup[], customers: Customer[], loans: LoanApplication[] = []) {
  return customerLabel(customers, financePaymentCustomerId(payment, vehicles, loans));
}

function paymentChecklistTags(payment: PaymentRecord) {
  return [
    ["Docs", payment.documentsPrepared, "Documents prepared"],
    ["Checklist", payment.checklistValidated]
  ].map(([label, done, tooltip]) => {
    const tag = <Tag key={String(label)} color={done ? "green" : "orange"}>{String(label)}</Tag>;
    return tooltip ? <Tooltip key={String(label)} title={String(tooltip)}>{tag}</Tooltip> : tag;
  });
}

function paymentChecklistReady(payment: PaymentRecord) {
  return payment.documentsPrepared && payment.checklistValidated;
}

function contactFor<T extends { id: string; name: string; phone: string }>(contacts: T[], contactId?: string) {
  if (!contactId) return "-";
  const contact = contacts.find((item) => item.id === contactId);
  return contact ? `${contact.name} / ${contact.phone}` : "Unknown";
}

function tablePagination(total: number, current: number, onChange: (page: number) => void, pageSize: number, onPageSizeChange: (size: number) => void): TablePaginationConfig {
  return {
    current,
    pageSize,
    total,
    showSizeChanger: true,
    pageSizeOptions: [10, 20, 30, 50, 100],
    onChange: (page, size) => { onChange(size === pageSize ? page : 1); onPageSizeChange(size); },
    showTotal: (total, range) => `${range[0]}-${range[1]} of ${total}`
  };
}

function statusOptionsForFinanceTab(tab: string) {
  const labels = tab === "payments"
    ? ["WaitingForApproval", "ReadyToCollect", "PartiallyPaid", "Paid", "AttentionNeeded", "Pending", "Approved", "Posted", "Disbursed", "Reconciled"]
    : tab === "settlements" || tab === "daily"
      ? ["Due", "Paid"]
      : tab === "commissions"
        ? ["Submitted", "Approved", "Unpaid", "Paid"]
        : tab === "debt"
          ? ["Open", "FollowedUp", "Closed"]
          : tab === "vouchers"
            ? ["Pending", "Approved", "Paid"]
            : [];

  return labels.map((value) => ({
    label: ["WaitingForApproval", "ReadyToCollect", "PartiallyPaid", "Paid", "AttentionNeeded"].includes(value)
      ? receivableStatusLabel(value as PaymentRecord["receivableStatus"])
      : financeStatusLabel(value),
    value
  }));
}

function financeKeywordSearchFields(tab: string) {
  if (tab === "settlements") return [
    { name: "plate", label: "Plate" },
    { name: "owner", label: "Previous owner" },
    { name: "deadline", label: "Deadline" }
  ];
  if (tab === "commissions") return [
    { name: "plate", label: "Plate" },
    { name: "broker", label: "Broker" }
  ];
  if (tab === "debt") return [
    { name: "plate", label: "Plate" }
  ];
  if (tab === "vouchers") return [
    { name: "plate", label: "Plate" },
    { name: "payee", label: "Payee" },
    { name: "purpose", label: "Purpose" },
    { name: "issuedDate", label: "Issued date" }
  ];
  if (tab === "daily") return [
    { name: "description", label: "Description" },
    { name: "dueDate", label: "Due date" }
  ];
  return [{ name: "plate", label: "Plate" }];
}

function addCalendarDays(isoDate: string, days: number) {
  const [year, month, day] = isoDate.split("-").map(Number);
  const date = new Date(year, month - 1, day + days);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-${String(date.getDate()).padStart(2, "0")}`;
}

function newId() {
  return crypto.randomUUID();
}

function today() {
  return new Date().toISOString().slice(0, 10);
}

function monthlyElectricBillDueDate() {
  const date = new Date();
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}-15`;
}
