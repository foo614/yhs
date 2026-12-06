import { VehicleBookingDepositLink } from "../finance/BookingDeposits";
import { FieldHelp, fieldTooltip } from "../shared/FieldHelp";
import { dialogWidths } from "../shared/dialogSizing";
import { BusinessDialog } from "../shared/BusinessDialog";
import { settlementBanks } from "../../settlementBanks";
import { formatDisplayDate, formatDisplayDateTime } from "../../dateDisplay";
import { cloneElement, isValidElement, useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import dayjs, { type Dayjs } from "dayjs";
import { ArrowDownOutlined, ArrowUpOutlined, CheckCircleFilled, DeleteOutlined, DownloadOutlined, HolderOutlined, InfoCircleOutlined, UploadOutlined } from "@ant-design/icons";
import { ProCard, ProConfigProvider, StepsForm } from "@ant-design/pro-components";
import type { ProColumns } from "@ant-design/pro-components";
import { enUSIntl } from "@ant-design/pro-components";
import MDEditor from "@uiw/react-md-editor";
import "@uiw/react-md-editor/markdown-editor.css";
import { AutoComplete, Alert, Badge, Button, DatePicker, Descriptions, Empty, Form, Input, InputNumber, Modal, Pagination, Select, Space, Switch, Tabs, Tag, Tooltip, Typography, Upload, message } from "antd";
import type { FormInstance } from "antd";
import type { ColumnsType } from "antd/es/table";
import type { TablePaginationConfig } from "antd/es/table/interface";
import type { UploadProps } from "antd";
type UploadRequestOption = Parameters<NonNullable<UploadProps["customRequest"]>>[0];
import { customerCreateBlockReason, normalizeIdentityCardNumber, ownerCreateBlockReason } from "../../contacts";
import { singaporeTodayIsoDate, type DashboardVehicleFocus } from "../../dashboard";
import { isRepairCostFinal, isSupplierUsable } from "../../repairs";
import { isMalaysiaPlateFormat, malaysiaPlateFormatMessage, normalizeMalaysiaPlate, purchaseInvoiceCreateBlockReason, vehicleCreateBlockReason, vehicleCreateIntakeBlockReason } from "../../vehicles";
import { DocumentPreviewButton } from "../shared/DocumentPreviewButton";
import { isOcrImageMimeType } from "../shared/OcrUploadReview";
import { VehicleIntakeVocReview, vehicleIntakeVocClearedFields, type VehicleIntakeVocPatch } from "./VehicleIntakeVocReview";
import { OperationsProTable } from "../shared/OperationsProTable";
import { newestRecordsFirst } from "../../recordDates";
import { MarketingDescription } from "../../../../frontoffice/app/vehicles/MarketingDescription";
import { formatMoney, formatMoneyInput, parseMoneyInput } from "../../money";
import { settlementDirectionLabel, settlementPreview } from "../../settlements";
import { OwnerPurchaseInvoiceDetails } from "./OwnerPurchaseInvoiceDetails";
import { isCommissionFinanciallyEffective } from "../leads/commissionClaims";
import "./VehicleDetails.css";
import {
  exportStockList,
  customerSelectLabel,
  createVehicleCatalogModel,
  getVehicleDocumentContent,
  getVehicleDocumentsStrict,
  getVehicleCatalogModels,
  getVehicleOcrJobsStrict,
  getVehiclePhotosStrict,
  deleteVehiclePhoto,
  getSupplierMaster,
  humanizeApiError,
  previewOwnerIdentityCard,
  reorderVehiclePhotos,
  requestVehiclePublicationApproval,
  vehicleDocumentContentUrl,
  uploadVehicleDocument,
  type DealerChargeDocumentFiles,
  vehicleFromIntakeValues,
  vehiclePhotoContentUrl,
  type BrokerCommission,
  type CreatePurchaseInvoiceRevisionInput,
  type Customer,
  type DashboardAnalyticsPeriod,
  type DocumentCategory,
  type DocumentOwnershipType,
  type DocumentUploadOwner,
  type Lead,
  type LoanApplication,
  type Owner,
  type OwnerIdentityCardPreview,
  type PaymentVoucher,
  type GeneratePurchaseInvoiceInput,
  type PurchaseInvoice,
  type RepairJob,
  type VehicleIntakeSettlementInput,
  type Supplier,
  type Vehicle,
  type VehiclePurchaseSource,
  type VehicleCatalogModel,
  type VehicleIntakeValues,
  type VehicleIntakeCreateResponse,
  type VehicleDocument,
  type VehicleOcrJob,
  type VehiclePhoto
} from "../../api";

const maxWebsitePhotoBytes = 5 * 1024 * 1024;
const vehicleIntakeDocumentCategories: DocumentCategory[] = ["Voc", "IdentityCard", "ApDocument"];
const receiptInvoiceDocumentCategories: DocumentCategory[] = ["PurchaseInvoice", "RepairInvoice", "PaymentReceipt", "PaymentInvoice"];
const earliestVehicleYear = 1990;
const latestVehicleYear = new Date().getFullYear() + 1;

function ModifiedPurchaseLabel() {
  return (
    <span>
      Modified purchase / 修改收车价{" "}
      <Tooltip title="Optional. Internal adjusted cost used for margin and profit. Leave blank to use the real purchase price.">
        <InfoCircleOutlined aria-label="Modified purchase information" />
      </Tooltip>
    </span>
  );
}

function hasDealerFeeFields(source?: VehiclePurchaseSource) {
  return source === "Carsome" || source === "Carro";
}

const emptyDealerFees = { dealerProcessingFee: null, dealerTrailerFee: null, dealerParkingFee: null, dealerLateCharge: null, dealerDiscount: null };

const chargeFields = [
  { amount: "dealerTrailerFee", document: "dealerTrailerFeeDocument", id: "dealerTrailerFeeDocumentId", label: "Trailer fee / 拖车费" },
  { amount: "dealerParkingFee", document: "dealerParkingFeeDocument", id: "dealerParkingFeeDocumentId", label: "Parking fee / 停车费" },
  { amount: "dealerLateCharge", document: "dealerLateChargeDocument", id: "dealerLateChargeDocumentId", label: "Late charge / 逾期费" },
  { amount: "dealerDiscount", document: "dealerDiscountDocument", id: "dealerDiscountDocumentId", label: "Discount / 折扣" }
] as const;
type ChargeDocumentSelection = Partial<Record<(typeof chargeFields)[number]["document"], File | string>>;

function DealerChargeFields({ selections, setSelections, documents = [], vehicleId }: {
  selections: ChargeDocumentSelection;
  setSelections: React.Dispatch<React.SetStateAction<ChargeDocumentSelection>>;
  documents?: VehicleDocument[];
  vehicleId?: string;
}) {
  return <>
    <Form.Item name="dealerProcessingFee" label="Processing fee / 手续费"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
    {chargeFields.map((field) => {
      const selection = selections[field.document];
      const currentDocument = typeof selection === "string" ? documents.find((item) => item.id === selection) : undefined;
      const options = [
        ...documents.filter((item) => item.category === "PurchaseInvoice").map((item) => ({ value: `id:${item.id}`, label: item.fileName })),
        ...chargeFields.filter((other) => other.document !== field.document && selections[other.document] instanceof File).map((other) => ({ value: `field:${other.document}`, label: `${other.label}: ${(selections[other.document] as File).name}` }))
      ];
      return <div className="vehicleDealerChargeRow" key={field.amount}>
        <Form.Item name={field.amount} label={field.label}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
        <Form.Item label={`${field.label} original / 原始文件`}>
          <Space direction="vertical" className="fullWidth">
            {selection && <Typography.Text>{typeof selection === "string" ? currentDocument?.fileName ?? "Linked document" : selection.name}</Typography.Text>}
            <Upload accept=".pdf,.jpg,.jpeg,.png,.webp" showUploadList={false} beforeUpload={(file) => { setSelections((current) => ({ ...current, [field.document]: file })); return false; }}>
              <Button icon={<UploadOutlined />}>Choose original / 选择原件</Button>
            </Upload>
            {options.length > 0 && <Select className="fullWidth" aria-label={`Reuse original for ${field.label}`} placeholder="Reuse an original / 使用已有原件" value={undefined} options={options} onChange={(value: string) => {
              const selected = value.startsWith("id:") ? value.slice(3) : selections[value.slice(6) as keyof ChargeDocumentSelection];
              if (selected) setSelections((current) => ({ ...current, [field.document]: selected }));
            }} />}
            {currentDocument && vehicleId && <DocumentPreviewButton fileName={currentDocument.fileName} mimeType={currentDocument.mimeType} downloadUrl={vehicleDocumentContentUrl(vehicleId, currentDocument.id)} loadContent={() => getVehicleDocumentContent(vehicleId, currentDocument.id)} />}
          </Space>
        </Form.Item>
      </div>;
    })}
  </>;
}
export const neutralVehicleDescriptionTemplate = `## Vehicle highlights

- Year:
- Make & model:
- Variant:
- Mileage (km):
- Engine:
- Transmission:
- Fuel type:
- Exterior colour:
- Seating capacity:

## Features & equipment

- Safety:
- Comfort & convenience:
- Audio & connectivity:
- Other equipment:

## Condition & maintenance

- Exterior condition:
- Interior condition:
- Recent maintenance (date & mileage):
- Known wear or items to note:

## Viewing & enquiries

- Viewing:
- Location:
- Contact:`;
export type VehicleIntakeDraft = Partial<Omit<Vehicle, "id" | "intakeAt" | "intakeDate">> & {
  prepareSettlement?: boolean;
  settlementBankName?: string;
  settlementBankAccountNumber?: string;
  settlementDeadline?: string;
  bankDebtAmount?: number;
};

type SellerIdentityReviewValues = {
  name?: string;
  phone?: string;
  icNumber?: string;
  tinNumber?: string;
  address?: string;
};

export function vehicleDocumentOwnershipDefault(category: DocumentCategory): DocumentOwnershipType {
  switch (category) {
    case "PurchaseInvoice":
    case "Voc":
    case "ApDocument":
      return "Seller";
    case "IdentityCard":
    case "LoanDocument":
    case "DeliveryDocument":
    case "Policy":
      return "Buyer";
    default:
      return "Vehicle";
  }
}

export function vehicleDocumentAllowsPersonSelection(category: DocumentCategory) {
  return ["Voc", "IdentityCard", "ApDocument", "LoanDocument", "DeliveryDocument", "Policy"].includes(category);
}

export function vehicleDocumentAccept(category: DocumentCategory) {
  return category === "IdentityCard" ? ".jpg,.jpeg,.png,.webp" : ".pdf,.jpg,.jpeg,.png,.webp";
}

export function canStartVehicleUploadLoad(requestedVehicleId: string, selectedVehicleId: string) {
  return requestedVehicleId === selectedVehicleId || (!requestedVehicleId && !selectedVehicleId);
}

export function canApplyVehicleUploadLoad(requestId: number, currentRequestId: number, requestedVehicleId: string, selectedVehicleId: string) {
  return requestId === currentRequestId && (requestedVehicleId === selectedVehicleId || (!requestedVehicleId && !selectedVehicleId));
}

export function vehiclePhotoDeleteConfirmationText(fileName: string) {
  return `Photo "${fileName}" will be permanently removed from saved vehicle photos and the public gallery. If it is the cover, the newest remaining photo becomes the cover; if none remain, the existing fallback is used.`;
}

const vehicleDocumentCategoriesByOwnership: Record<DocumentOwnershipType, DocumentCategory[]> = {
  Seller: ["PurchaseInvoice", "Voc", "IdentityCard", "ApDocument"],
  Buyer: ["IdentityCard", "LoanDocument", "DeliveryDocument", "Policy"],
  Vehicle: ["StatusReceipt", "RoadTaxReceipt", "RepairInvoice"]
};

export function vehicleDocumentCategoriesForOwnership(ownershipType: DocumentOwnershipType, documents: VehicleDocument[] = []) {
  const configured = vehicleDocumentCategoriesByOwnership[ownershipType];
  const storedCategories = documents
    .filter((document) => document.ownershipType === ownershipType && !configured.includes(document.category))
    .map((document) => document.category);
  return Array.from(new Set([...configured, ...storedCategories]));
}

export function vehicleDocumentsForOwnership(documents: VehicleDocument[], ownershipType: DocumentOwnershipType, category: DocumentCategory) {
  return documents.filter((document) => document.ownershipType === ownershipType && document.category === category);
}

export type PurchaseInvoiceCreateValues = {
  vehicleId: string;
  supplierId?: string;
  invoiceNumber?: string;
  invoiceDate?: Dayjs;
  purchaseDate?: Dayjs;
  paymentReference?: string;
  lines?: Array<{
    lineType: string;
    description: string;
    amount?: number;
    capitaliseIntoVehicleCost?: boolean;
  }>;
};

export function purchaseInvoiceCreateInitialValues(selectedVehicleId: string | undefined, suppliers: Supplier[]) {
  return {
    vehicleId: selectedVehicleId ?? "",
    supplierId: suppliers.find(isSupplierUsable)?.id,
    invoiceDate: dayjs(),
    lines: [{ lineType: "VehiclePurchase", description: "Vehicle purchase", capitaliseIntoVehicleCost: true }]
  };
}

export function purchaseInvoiceFromCreateValues(values: PurchaseInvoiceCreateValues, id: string, lineIdFactory: () => string = newId): PurchaseInvoice {
  return {
    id,
    vehicleId: values.vehicleId,
    supplierId: values.supplierId,
    invoiceNumber: values.invoiceNumber ?? "",
    invoiceDate: values.invoiceDate?.format("YYYY-MM-DD"),
    purchaseDate: values.purchaseDate?.format("YYYY-MM-DD"),
    paymentReference: values.paymentReference,
    amount: (values.lines ?? []).reduce((total, line) => total + Number(line.amount ?? 0), 0),
    accountingStatus: "Draft",
    lines: (values.lines ?? []).map((line) => ({
      id: lineIdFactory(),
      purchaseInvoiceId: id,
      lineType: line.lineType as NonNullable<PurchaseInvoice["lines"]>[number]["lineType"],
      description: line.description,
      amount: Number(line.amount ?? 0),
      capitaliseIntoVehicleCost: Boolean(line.capitaliseIntoVehicleCost)
    }))
  };
}

export async function savePurchaseInvoiceRecord(invoice: PurchaseInvoice, onCreate: (invoice: PurchaseInvoice) => Promise<void>) {
  try {
    await onCreate(invoice);
    return true;
  } catch {
    return false;
  }
}

export function ownerPurchaseInvoiceGenerationBlockReason(
  vehicle: (Pick<Vehicle, "bossConfirmed" | "ownerId" | "purchasePrice" | "modifiedPurchasePrice" | "intakeDate"> & Partial<Pick<Vehicle, "purchaseSource" | "status">>) | undefined,
  owner: Pick<Owner, "id" | "name" | "phone"> | undefined,
  supplier?: Pick<Supplier, "id" | "companyName" | "phone" | "status">
) {
  if (!vehicle) return "Select a vehicle before generating its purchase invoice.";
  if (!vehicle.bossConfirmed) return "Vehicle intake must be approved before a formal purchase invoice can be generated.";
  if (vehicle.purchaseSource === "KSA" && vehicle.status !== "Sold") return "A KSA vehicle can only receive a purchase invoice after it has been sold.";
  if (vehicle.purchaseSource === "Carsome" || vehicle.purchaseSource === "Carro" || vehicle.purchaseSource === "KSA") {
    if (!supplier || !isSupplierUsable(supplier)) return "Select an active dealer supplier before generating the purchase invoice.";
    if (!supplier.companyName.trim()) return "The dealer supplier company name is required before generating the purchase invoice.";
    if (!supplier.phone.trim()) return "The dealer supplier phone is required before generating the purchase invoice.";
  } else {
    if (!vehicle.ownerId || !owner?.id) return "Link the vehicle to its previous owner before generating the purchase invoice.";
    if (!owner.name.trim()) return "The previous owner name is required before generating the purchase invoice.";
    if (!owner.phone.trim()) return "The previous owner phone is required before generating the purchase invoice.";
  }
  if (Number(vehicle.modifiedPurchasePrice ?? vehicle.purchasePrice) <= 0) return "Vehicle purchase price must be greater than zero before generating the purchase invoice.";
  if (!vehicle.intakeDate) return "Vehicle intake date is required before generating the purchase invoice.";
  return undefined;
}

export function effectivePurchaseInvoiceAmount(vehicle: Pick<Vehicle, "purchasePrice" | "modifiedPurchasePrice">) {
  return vehicle.modifiedPurchasePrice ?? vehicle.purchasePrice;
}

export function purchaseInvoiceDealerCharges(vehicle: Pick<Vehicle, "purchaseSource" | "dealerProcessingFee" | "dealerTrailerFee" | "dealerParkingFee" | "dealerLateCharge" | "dealerDiscount">) {
  const dealerSource = vehicle.purchaseSource === "Carsome" || vehicle.purchaseSource === "Carro" || vehicle.purchaseSource === "KSA";
  return {
    processingFee: dealerSource ? Number(vehicle.dealerProcessingFee ?? 0) : 0,
    trailerFee: dealerSource ? Number(vehicle.dealerTrailerFee ?? 0) : 0,
    parkingFee: dealerSource ? Number(vehicle.dealerParkingFee ?? 0) : 0,
    lateCharge: dealerSource ? Number(vehicle.dealerLateCharge ?? 0) : 0,
    discount: dealerSource ? Number(vehicle.dealerDiscount ?? 0) : 0
  };
}

export function expectedPurchaseInvoiceTotal(vehicle: Pick<Vehicle, "purchasePrice" | "modifiedPurchasePrice" | "purchaseSource" | "dealerProcessingFee" | "dealerTrailerFee" | "dealerParkingFee" | "dealerLateCharge" | "dealerDiscount">) {
  const charges = purchaseInvoiceDealerCharges(vehicle);
  return effectivePurchaseInvoiceAmount(vehicle) + charges.processingFee + charges.trailerFee + charges.parkingFee + charges.lateCharge - charges.discount;
}

export function PurchaseInvoiceHistory({
  invoices,
  columns,
  pagination,
  onGenerate,
  onOpen
}: {
  invoices: PurchaseInvoice[];
  columns: ColumnsType<PurchaseInvoice>;
  pagination: TablePaginationConfig;
  onGenerate: () => void;
  onOpen: (id: string) => void;
}) {
  const [mobilePage, setMobilePage] = useState(1);
  const generatedOwnerInvoice = invoices.find((invoice) => invoice.sourceType === "OwnerAcquisition");
  const [pageSize, setPageSize] = useState(10);
  const currentPage = Math.min(pagination.current ?? mobilePage, Math.max(1, Math.ceil(invoices.length / pageSize)));
  const visibleInvoices = invoices.slice((currentPage - 1) * pageSize, currentPage * pageSize);
  return (
    <section className="purchaseInvoiceHistory">
      <div className="vehicleContactHeader">
        <div>
          <Typography.Text className="moduleEyebrow">Purchase Invoice / 收车发票<FieldHelp label="Purchase invoice history guidance">Generate one formal owner-acquisition invoice from the approved vehicle intake. Existing supplier records remain available for reference.</FieldHelp></Typography.Text>
        </div>
        <Button type="primary" onClick={onGenerate}>{generatedOwnerInvoice ? "Open current purchase invoice" : "Generate Purchase Invoice"}</Button>
      </div>
      <div className="mobileRecordList purchaseInvoiceMobileList">
        {invoices.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No purchase invoice linked to this vehicle yet." />}
        {visibleInvoices.map((invoice) => (
          <article className="mobileRecordCard" key={invoice.id}>
            <div className="mobileRecordHeader">
              <div>
                <Typography.Text className="mobileRecordEyebrow">Purchase invoice / 收车发票</Typography.Text>
                <Typography.Title level={5}>{invoice.invoiceNumber}</Typography.Title>
              </div>
              <Tag color={invoice.accountingStatus === "FinanceConfirmed" ? "green" : "gold"}>
                {invoice.accountingStatus === "FinanceConfirmed" ? "Finance confirmed" : "Pending Finance review"}
              </Tag>
            </div>
            <div className="mobileRecordGrid">
              <div><span>Invoice date / 日期</span><strong>{invoice.invoiceDate || "-"}</strong></div>
              <div><span>Amount / 金额</span><strong>{formatMoney(invoice.amount)}</strong></div>
              <div><span>Source / 来源</span><strong>{invoice.sourceType === "OwnerAcquisition" ? "Previous owner" : "Legacy supplier"}</strong></div>
              <div><span>Version / 版本</span><strong>{invoice.sourceType === "OwnerAcquisition" ? `V${invoice.currentRevisionNumber ?? invoice.currentRevision?.revisionNumber ?? 1}` : "Legacy"}</strong></div>
            </div>
            <div className="mobileRecordFooter">
              <Button size="small" type="primary" onClick={() => onOpen(invoice.id)}>Details</Button>
            </div>
          </article>
        ))}
        {invoices.length > 0 && <Pagination
          className="mobileRecordPagination"
          current={currentPage}
          pageSize={pageSize}
          total={invoices.length}
          showSizeChanger pageSizeOptions={[10, 20, 30]}
          onChange={(page, size) => { setMobilePage(page); setPageSize(size); pagination.onChange?.(page, size); }}
        />}
      </div>
      <OperationsProTable
        className="purchaseInvoiceTable desktopDataTable"
        rowKey="id"
        columns={columns}
        dataSource={invoices}
        pagination={{ ...pagination, current: currentPage, pageSize, showSizeChanger: true, onChange: (page, size) => { setMobilePage(page); setPageSize(size); pagination.onChange?.(page, size); } }}
        search={false}
        size="small"
        scroll={{ x: 980 }}
        locale={{ emptyText: "No purchase invoice linked to this vehicle yet." }}
      />
    </section>
  );
}

function PurchaseInvoiceLineFields() {
  const lineTypeOptions = [
    { value: "VehiclePurchase", label: "Vehicle purchase (6P00-0000)" },
    { value: "PurchaseProcessing", label: "Purchase processing (6P00-1000)" },
    { value: "LatePaymentCharge", label: "Late payment charge (Finance mapping required)" },
    { value: "Parking", label: "Parking (6T00-1000)" },
    { value: "Transport", label: "Transport (Finance mapping required)" },
    { value: "Refurbishment", label: "Refurbishment (6R00-0000)" },
    { value: "Other", label: "Other (Finance mapping required)" }
  ];
  return (
    <Form.List name="lines" rules={[{ validator: async (_, lines) => { if (!lines?.length) throw new Error("Add at least one classified line."); } }]}>
      {(fields, { add, remove }, { errors }) => (
        <Space direction="vertical" className="fullWidth">
          <Typography.Text strong>Classified invoice lines<FieldHelp label="Invoice line total guidance">The total is calculated from these lines. Tax code remains a separate Finance mapping.</FieldHelp></Typography.Text>
          {fields.map((field) => (
            <ProCard key={field.key} size="small" variant="outlined">
              <Form.Item {...field} name={[field.name, "lineType"]} label="Fee classification" rules={[{ required: true }]}><Select options={lineTypeOptions} /></Form.Item>
              <Form.Item {...field} name={[field.name, "description"]} label="Description" rules={[{ required: true }]}><Input /></Form.Item>
              <Form.Item {...field} name={[field.name, "amount"]} label="Amount" rules={[{ required: true }]}><InputNumber className="fullWidth" min={0.01} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
              <Form.Item {...field} name={[field.name, "capitaliseIntoVehicleCost"]} label="Capitalise into vehicle cost" valuePropName="checked"><Switch /></Form.Item>
              {fields.length > 1 && <Button danger onClick={() => remove(field.name)}>Remove line</Button>}
            </ProCard>
          ))}
          <Button onClick={() => add({ lineType: "Other", capitaliseIntoVehicleCost: false })}>Add fee line</Button>
          <Form.ErrorList errors={errors} />
        </Space>
      )}
    </Form.List>
  );
}

export function VehicleMakeModelFields({
  catalogModels,
  onCreateCatalogModel,
  legacySelection
}: {
  catalogModels: VehicleCatalogModel[];
  onCreateCatalogModel: (make: string, model: string) => Promise<boolean>;
  legacySelection?: { make?: string; model?: string };
}) {
  const form = Form.useFormInstance();
  const selectedMake = Form.useWatch("make", form);
  const [makeSearch, setMakeSearch] = useState("");
  const [modelSearch, setModelSearch] = useState("");
  const [creatingModel, setCreatingModel] = useState(false);
  const makeOptions = useMemo(() => {
    const activeMakes = Array.from(new Set(catalogModels.filter((item) => item.isActive).map((item) => item.make)));
    const legacyMake = legacySelection?.make?.trim();
    if (legacyMake && !activeMakes.some((make) => make.toLocaleLowerCase() === legacyMake.toLocaleLowerCase())) activeMakes.push(legacyMake);
    return activeMakes.sort((left, right) => left.localeCompare(right)).map((make) => ({
      value: make,
      label: make === legacyMake ? `${make} (current saved value)` : make
    }));
  }, [catalogModels, legacySelection?.make]);
  const modelOptions = useMemo(
    () => {
      const options = catalogModels
      .filter((item) => item.isActive && item.make.toLocaleLowerCase() === selectedMake?.toLocaleLowerCase())
      .sort((left, right) => left.model.localeCompare(right.model))
      .map((item) => ({ value: item.model, label: item.model }));
      const legacyModel = legacySelection?.model?.trim();
      if (legacyModel
        && selectedMake?.toLocaleLowerCase() === legacySelection?.make?.trim().toLocaleLowerCase()
        && !options.some((option) => option.value.toLocaleLowerCase() === legacyModel.toLocaleLowerCase())) {
        options.push({ value: legacyModel, label: `${legacyModel} (current saved value)` });
      }
      return options;
    },
    [catalogModels, legacySelection?.make, legacySelection?.model, selectedMake]
  );
  const trimmedMakeSearch = makeSearch.trim();
  const trimmedModelSearch = modelSearch.trim();
  const hasMatchingMake = makeOptions.some((option) => option.value.toLocaleLowerCase() === trimmedMakeSearch.toLocaleLowerCase());
  const hasMatchingModel = modelOptions.some((option) => option.value.toLocaleLowerCase() === trimmedModelSearch.toLocaleLowerCase());

  async function addModel() {
    if (!selectedMake || !trimmedModelSearch) return;
    setCreatingModel(true);
    try {
      if (await onCreateCatalogModel(selectedMake, trimmedModelSearch)) {
        form.setFieldsValue({ model: trimmedModelSearch });
        setModelSearch("");
      }
    } finally {
      setCreatingModel(false);
    }
  }

  return (
    <>
      <Form.Item name="make" label="Make" rules={[{ required: true, message: "Select or add a make" }]}>
        <Select
          showSearch
          optionFilterProp="label"
          placeholder="Search make"
          options={makeOptions}
          onSearch={setMakeSearch}
          onChange={() => form.setFieldValue("model", undefined)}
          dropdownRender={(menu) => (
            <>
              {menu}
              {trimmedMakeSearch && !hasMatchingMake && (
                <Button
                  type="text"
                  block
                  onMouseDown={(event) => event.preventDefault()}
                  onClick={() => {
                    form.setFieldsValue({ make: trimmedMakeSearch, model: undefined });
                    setMakeSearch("");
                  }}
                >
                  Use new make “{trimmedMakeSearch}”
                </Button>
              )}
            </>
          )}
        />
      </Form.Item>
      <Form.Item name="model" label="Model" rules={[{ required: true, message: "Select or add a model" }]}>
        <Select
          disabled={!selectedMake}
          showSearch
          optionFilterProp="label"
          placeholder={selectedMake ? "Search model" : "Select a make first"}
          options={modelOptions}
          onSearch={setModelSearch}
          dropdownRender={(menu) => (
            <>
              {menu}
              {selectedMake && trimmedModelSearch && !hasMatchingModel && (
                <Button
                  type="text"
                  block
                  loading={creatingModel}
                  onMouseDown={(event) => event.preventDefault()}
                  onClick={() => void addModel()}
                >
                  Add “{trimmedModelSearch}” to {selectedMake}
                </Button>
              )}
            </>
          )}
        />
      </Form.Item>
    </>
  );
}

export function vehicleFromCreateIntakeValues(values: VehicleIntakeDraft, canApproveVehicles: boolean, id: string): Vehicle {
  const bossConfirmed = canApproveVehicles ? Boolean(values.bossConfirmed) : false;
  return vehicleFromIntakeValues({
    ...values,
    ...(!hasDealerFeeFields(values.purchaseSource) ? emptyDealerFees : {}),
    plateNumber: normalizeMalaysiaPlate(values.plateNumber),
    stockOwner: values.stockOwner || "YSHeng",
    status: "Available",
    bossConfirmed,
    isPublic: false
  } as VehicleIntakeValues, id);
}

export function vehicleSellingPriceChanged(currentPrice: number, nextPrice: number) {
  return Number(currentPrice) !== Number(nextPrice);
}

export function vehicleSellingPriceEditPolicy(vehicle: Pick<Vehicle, "bossConfirmed"> | undefined, canApproveVehicles: boolean) {
  const approved = Boolean(vehicle?.bossConfirmed);
  return {
    locked: approved && !canApproveVehicles,
    warnsBeforeReprice: approved && canApproveVehicles
  };
}

export function vehicleFromEditValues(values: VehicleIntakeValues, currentVehicle: Vehicle, canApproveVehicles: boolean): Vehicle {
  const approvedPriceIsLocked = Boolean(currentVehicle.bossConfirmed) && !canApproveVehicles;
  const sellingPrice = approvedPriceIsLocked ? currentVehicle.sellingPrice : Number(values.sellingPrice ?? 0);
  const repricingApprovedVehicle = Boolean(currentVehicle.bossConfirmed) && vehicleSellingPriceChanged(currentVehicle.sellingPrice, sellingPrice);
  const bossConfirmed = Boolean(currentVehicle.bossConfirmed) && !repricingApprovedVehicle;
  const mergedValues = {
    ...currentVehicle,
    ...values,
    ...(values.purchaseSource && values.purchaseSource !== currentVehicle.purchaseSource && !hasDealerFeeFields(values.purchaseSource) ? emptyDealerFees : {}),
    publicDescriptionMarkdown: !currentVehicle.publicDescriptionMarkdown?.trim()
      && values.publicDescriptionMarkdown?.trim() === neutralVehicleDescriptionTemplate
      ? undefined
      : values.publicDescriptionMarkdown ?? currentVehicle.publicDescriptionMarkdown,
    stockOwner: values.stockOwner || currentVehicle.stockOwner || "YSHeng",
    stockLocation: values.stockLocation ?? currentVehicle.stockLocation,
    status: currentVehicle.status,
    sellingPrice,
    bossConfirmed,
    isPublic: bossConfirmed ? values.isPublic ?? currentVehicle.isPublic : false,
    ucdStatus: values.ucdStatus ?? currentVehicle.ucdStatus,
    customerId: currentVehicle.customerId,
    ownerId: currentVehicle.ownerId
  };

  return vehicleFromIntakeValues(mergedValues as VehicleIntakeValues, currentVehicle.id);
}

export function settlementFromVehicleIntakeValues(values: VehicleIntakeDraft, _vehicleId?: string, _settlementId?: string): VehicleIntakeSettlementInput | undefined {
  return {
    hasDebt: Boolean(values.prepareSettlement),
    bankName: values.settlementBankName,
    bankAccountNumber: values.settlementBankAccountNumber,
    bankDebtAmount: Number(values.bankDebtAmount ?? 0),
    expectedPurchasePrice: Number(values.purchasePrice ?? 0),
    deadline: values.settlementDeadline || undefined
  };
}

export function ownerFromIdentityCardReview(values: SellerIdentityReviewValues, id: string): Owner {
  return {
    id,
    name: values.name?.trim() ?? "",
    phone: values.phone?.trim() ?? "",
    icNumber: identityCardNumberWithoutSeparators(values.icNumber),
    tinNumber: values.tinNumber?.trim() || undefined,
    address: identityCardAddress(values.address)
  };
}

export function identityCardAddress(value?: string) {
  const address = value?.trim();
  if (!address) return undefined;
  const withoutIdentityLabel = address.replace(
    /^(?:(?:MYKAD\s+)?(?:IC|NRIC)\s*(?:NO\.?\s*)?[:#-]?\s*(?=\d{6}[-\s]?\d{2})|MYKAD\s+)/i,
    ""
  );
  if (/^\d{6}[-\s]?\d{2}[-\s]?\d{4}$/.test(withoutIdentityLabel)) return undefined;
  return withoutIdentityLabel.replace(
    /^\d{6}[-\s]?\d{2}[-\s]?\d{4}\s+(?=(?:NO\.?\s*)?\d{1,4}[A-Z]?\b|JALAN\b|LORONG\b|TAMAN\b|KAMPUNG\b|KG\.?\b|BANDAR\b|POS\b)/i,
    ""
  );
}

export function possibleOwnersForIdentityReview(owners: Owner[], name?: string) {
  const normalizedName = name?.trim().replace(/\s+/g, " ").toLocaleLowerCase();
  if (!normalizedName) return [];
  return owners.filter((owner) => owner.name.trim().replace(/\s+/g, " ").toLocaleLowerCase() === normalizedName);
}

export function ownerIdentityCardReadFailed(preview?: OwnerIdentityCardPreview | null) {
  if (!preview) return false;
  const fields = preview.result.fields;
  return ![fields.customerName, fields.name, fields.icNumber, fields.address]
    .some((value) => typeof value === "string" && value.trim().length > 0);
}

function VehiclePartyDetails({ person, showName = false }: { person: Owner | Customer; showName?: boolean }) {
  const email = "email" in person ? person.email : undefined;
  const identityEnding = normalizeIdentityCardNumber(person.icNumber).length > 4 ? identityCardEnding(person.icNumber) : undefined;
  const taxIdentifier = person.tinNumber?.replace(/[^a-z0-9]/gi, "") ?? "";

  return (
    <dl className="vehiclePartyDetails">
      {showName && <div><dt>Name / 姓名</dt><dd>{person.name}</dd></div>}
      <div><dt>Phone / 电话</dt><dd>{person.phone || "Not recorded / 未记录"}</dd></div>
      {identityEnding && <div><dt>IC ending / 身份证尾号</dt><dd>••••{identityEnding}</dd></div>}
      {taxIdentifier.length > 4 && <div><dt>TIN ending / 税号尾号</dt><dd>••••{taxIdentifier.slice(-4)}</dd></div>}
      {email && <div className="vehiclePartyDetailsWide"><dt>Email / 电邮</dt><dd>{email}</dd></div>}
      {person.address && <div className="vehiclePartyDetailsWide"><dt>Address / 地址</dt><dd>{person.address}</dd></div>}
    </dl>
  );
}

export function identityCardEnding(value?: string) {
  const normalized = normalizeIdentityCardNumber(value);
  return normalized.length >= 4 ? normalized.slice(-4) : undefined;
}

function formatIdentityCardNumber(value?: string) {
  const normalized = normalizeIdentityCardNumber(value);
  return normalized.length === 12
    ? `${normalized.slice(0, 6)}-${normalized.slice(6, 8)}-${normalized.slice(8)}`
    : value?.trim() || undefined;
}

function identityCardNumberWithoutSeparators(value?: string) {
  const normalized = normalizeIdentityCardNumber(value);
  return normalized.length === 12
    ? normalized
    : value?.trim() || undefined;
}

function VehicleIntakeReview({ draft, customers, owners, pendingOwner, hasSellerNric, hasVoc, canApproveVehicles }: { draft: VehicleIntakeDraft; customers: Customer[]; owners: Owner[]; pendingOwner?: Owner | null; hasSellerNric: boolean; hasVoc: boolean; canApproveVehicles: boolean }) {
  const displayValue = (value: unknown) => value === undefined || value === "" || value === null ? "Not provided" : String(value);
  const customer = customers.find((item) => item.id === draft.customerId);
  const owner = owners.find((item) => item.id === draft.ownerId) ?? (pendingOwner?.id === draft.ownerId ? pendingOwner : undefined);

  return (
    <Space direction="vertical" size={12} className="fullWidth">
      <Alert
        type="info"
        showIcon
        message="Review the intake before creating the vehicle"
        description="The vehicle will start as Available. Management approval and website visibility remain subject to your role and the workflow rules."
      />
      <Descriptions bordered size="small" column={{ xs: 1, sm: 2 }}>
        <Descriptions.Item label="Plate / 车牌">{displayValue(draft.plateNumber)}</Descriptions.Item>
        <Descriptions.Item label="Vehicle / 车辆">{[draft.make, draft.model, draft.year].filter(Boolean).join(" ") || "Not provided"}</Descriptions.Item>
        {canApproveVehicles ? <>
          <Descriptions.Item label="Real purchase / 真实收车价">{formatMoney(Number(draft.purchasePrice ?? 0))}</Descriptions.Item>
          <Descriptions.Item label="Modified purchase / 修改收车价">{formatMoney(Number(draft.modifiedPurchasePrice ?? draft.purchasePrice ?? 0))}</Descriptions.Item>
        </> : null}
        <Descriptions.Item label="Selling / 售价">{formatMoney(Number(draft.sellingPrice ?? 0))}</Descriptions.Item>
        <Descriptions.Item label="Confirmed buyer / 已确认买家">{customer ? customerSelectLabel(customer) : "Not linked"}</Descriptions.Item>
        <Descriptions.Item label="Previous owner / 原车主">{owner ? `${owner.name} / ${owner.phone}` : "Not selected"}</Descriptions.Item>
        <Descriptions.Item label="Previous owner NRIC / 原车主身份证">{hasSellerNric ? "Reviewed and ready to upload" : "Not uploaded"}</Descriptions.Item>
        <Descriptions.Item label="VOC / 车辆登记证">{hasVoc ? "Reviewed and ready to upload" : "Not uploaded (required)"}</Descriptions.Item>
        {canApproveVehicles ? <>
        <Descriptions.Item label="Bank debt / 银行欠款">{draft.prepareSettlement ? formatMoney(Number(draft.bankDebtAmount ?? 0)) : "No debt"}</Descriptions.Item>
        <Descriptions.Item label="Settlement / 结算">{draft.prepareSettlement ? `Pay to bank: ${formatMoney(Number(draft.bankDebtAmount ?? 0))}` : "No debt — supporting document required"}</Descriptions.Item>
        <Descriptions.Item label="Settlement deadline / 结算期限">{draft.prepareSettlement ? displayValue(draft.settlementDeadline) : "No debt"}</Descriptions.Item>
        </> : null}
      </Descriptions>
    </Space>
  );
}

export type OperationIntakeVehicleFilters = {
  keyword?: string;
  plate?: string;
  make?: string;
  model?: string;
  year?: number;
  status?: Vehicle["status"];
  stockOwner?: Vehicle["stockOwner"];
  publicState?: "visible" | "hidden";
  approval?: "confirmed" | "pending";
  ownerLink?: "linked" | "missing";
  customerLink?: "linked" | "missing";
  outstationPickup?: "scheduled" | "none";
  invoiceLink?: "linked" | "missing";
  leadActivity?: "active" | "none";
};

export type VehicleLoanHandoffStep = "open-existing" | "select-buyer" | "confirm-start";

export type VehicleWorkflowState = {
  color: string;
  status: string;
  next: string;
  nextLabel: string;
  action: "none" | "publish" | "link-buyer" | "start-loan" | "open-loan";
};

export function vehicleLoanHandoffStep(vehicle: Pick<Vehicle, "status" | "customerId">): VehicleLoanHandoffStep {
  if (vehicle.status === "LoanProcessing") return "open-existing";
  return vehicle.customerId ? "confirm-start" : "select-buyer";
}

export function vehicleLoanHandoffBuyerPolicy(vehicle: Pick<Vehicle, "customerId">) {
  return {
    locked: Boolean(vehicle.customerId),
    allowedCustomerIds: vehicle.customerId ? [vehicle.customerId] : []
  };
}

export function vehicleCustomerEditPolicy(vehicle: Pick<Vehicle, "id" | "customerId">, loans: LoanApplication[]) {
  const activeCustomerIds = Array.from(new Set(loans
    .filter((loan) => loan.vehicleId === vehicle.id && ["Pending", "Approved", "Done"].includes(loan.status))
    .map((loan) => loan.customerId)));
  return {
    locked: activeCustomerIds.length > 0 && Boolean(vehicle.customerId),
    allowedCustomerIds: vehicle.customerId ? [vehicle.customerId] : activeCustomerIds
  };
}

export function vehicleCustomerPath(customerId: string | undefined, customers: Customer[]) {
  return customerId && customers.some((customer) => customer.id === customerId)
    ? `/customer-360?customerId=${encodeURIComponent(customerId)}`
    : undefined;
}

export function vehicleDetailsPersonCreateFlags(target: "customer" | "owner") {
  return {
    customer: target === "customer",
    owner: target === "owner"
  };
}

export const vehicleStatusLabel: Record<Vehicle["status"], string> = {
  Available: "Available",
  LoanProcessing: "Loan in progress",
  Sold: "Sold"
};

export function getVehicleWorkflowState(vehicle: Pick<Vehicle, "status" | "bossConfirmed" | "isPublic" | "customerId">): VehicleWorkflowState {
  if (vehicle.status === "Sold") {
    return {
      color: "purple",
      status: "Sale completed",
      next: "No more stock action needed. Keep finance and audit records complete.",
      nextLabel: "Completed",
      action: "none"
    };
  }

  if (vehicle.status === "LoanProcessing") {
    return {
      color: "blue",
      status: "Loan in progress",
      next: "Open the linked loan record to follow up documents, LOU approval, and completion.",
      nextLabel: "Open Loan",
      action: "open-loan"
    };
  }

  if (!vehicle.bossConfirmed) {
    return {
      color: "orange",
      status: "Waiting for management approval",
      next: "Open Details and approve the vehicle price before publishing or loan follow-up.",
      nextLabel: "Review Approval",
      action: "none"
    };
  }

  if (!vehicle.isPublic) {
    return {
      color: "gold",
      status: "Approved but hidden from website",
      next: "Publish when this car is ready to show on the public website.",
      nextLabel: "Publish to Website",
      action: "publish"
    };
  }

  if (!vehicle.customerId) {
    return {
      color: "gold",
      status: "Buyer needed for loan",
      next: "Link the confirmed buyer before moving this vehicle into loan processing.",
      nextLabel: "Link Buyer",
      action: "link-buyer"
    };
  }

  return {
    color: "green",
    status: "Ready stock on website",
    next: "The buyer is linked. Review and confirm the loan handoff when the sale proceeds.",
    nextLabel: "Start Loan",
    action: "start-loan"
  };
}

export function vehicleDocumentOwnershipSelection(requested?: DocumentOwnershipType, current?: DocumentOwnershipType): DocumentOwnershipType {
  return requested ?? current ?? "Seller";
}

export type VehicleIntakeChecklistDestination = "owner" | "purchase-invoice" | "captured-data" | "management-approval" | "ucd" | "outstation-pickup" | "sales-leads";

export function vehicleIntakeChecklistTab(destination: VehicleIntakeChecklistDestination) {
  if (destination === "owner") return "overview";
  if (destination === "sales-leads") return "people";
  if (destination === "purchase-invoice" || destination === "captured-data") return "documents";
  return "vehicle";
}

export function IntakeChecklistCard({ className, actionLabel, onActivate, children }: {
  className: string;
  actionLabel: ReactNode;
  onActivate: () => void;
  children: ReactNode;
}) {
  const activateFromKeyboard = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key !== "Enter" && event.key !== " ") return;
    event.preventDefault();
    onActivate();
  };

  return (
    <section className={`${className} vehicleIntakeChecklistCard`} role="button" tabIndex={0} onClick={onActivate} onKeyDown={activateFromKeyboard}>
      {children}
      <span className="vehicleIntakeChecklistAction">{actionLabel}</span>
    </section>
  );
}

export function filterOperationIntakeVehicles(
  vehicles: Vehicle[],
  purchaseInvoices: PurchaseInvoice[],
  leads: Lead[],
  filters: OperationIntakeVehicleFilters
) {
  const keywordTokens = filters.keyword?.trim().toLowerCase().split(/\s+/).filter(Boolean) ?? [];
  const activeLeadVehicleIds = new Set(leads.filter((lead) => lead.status !== "Closed").map((lead) => lead.vehicleId));
  const invoiceVehicleIds = new Set(purchaseInvoices.map((invoice) => invoice.vehicleId));

  return vehicles.filter((vehicle) => {
    const searchable = [
      vehicle.plateNumber,
      vehicle.make,
      vehicle.model,
      String(vehicle.year),
      vehicle.stockOwner,
      vehicle.ucdStatus
    ].filter(Boolean).join(" ").toLowerCase();
    const compactSearchable = searchable.replace(/[^a-z0-9]/gi, "");
    const hasOutstationPickup = Boolean(vehicle.outstationPickupScheduledAt || vehicle.outstationPickupAllowance || vehicle.outstationPickupBookingSlip);
    const hasInvoice = invoiceVehicleIds.has(vehicle.id);
    const hasActiveLead = activeLeadVehicleIds.has(vehicle.id);
    const normalizedPlate = filters.plate?.trim().toLowerCase();
    const compactPlate = normalizedPlate?.replace(/[^a-z0-9]/gi, "");
    const vehiclePlate = vehicle.plateNumber.toLowerCase();
    const compactVehiclePlate = vehiclePlate.replace(/[^a-z0-9]/gi, "");

    if (keywordTokens.some((token) => {
      const compactToken = token.replace(/[^a-z0-9]/gi, "");
      return !searchable.includes(token) && (!compactToken || !compactSearchable.includes(compactToken));
    })) return false;
    if (normalizedPlate && !vehiclePlate.includes(normalizedPlate) && (!compactPlate || !compactVehiclePlate.includes(compactPlate))) return false;
    if (filters.make && vehicle.make !== filters.make) return false;
    if (filters.model && vehicle.model !== filters.model) return false;
    if (filters.year && vehicle.year !== filters.year) return false;
    if (filters.status && vehicle.status !== filters.status) return false;
    if (filters.stockOwner && vehicle.stockOwner !== filters.stockOwner) return false;
    if (filters.publicState === "visible" && !vehicle.isPublic) return false;
    if (filters.publicState === "hidden" && vehicle.isPublic) return false;
    if (filters.approval === "confirmed" && !vehicle.bossConfirmed) return false;
    if (filters.approval === "pending" && vehicle.bossConfirmed) return false;
    if (filters.ownerLink === "linked" && !vehicle.ownerId) return false;
    if (filters.ownerLink === "missing" && vehicle.ownerId) return false;
    if (filters.customerLink === "linked" && !vehicle.customerId) return false;
    if (filters.customerLink === "missing" && vehicle.customerId) return false;
    if (filters.outstationPickup === "scheduled" && !hasOutstationPickup) return false;
    if (filters.outstationPickup === "none" && hasOutstationPickup) return false;
    if (filters.invoiceLink === "linked" && !hasInvoice) return false;
    if (filters.invoiceLink === "missing" && hasInvoice) return false;
    if (filters.leadActivity === "active" && !hasActiveLead) return false;
    if (filters.leadActivity === "none" && hasActiveLead) return false;

    return true;
  })
  .sort((a, b) => compareVehicleIntakeDates(a.intakeDate, b.intakeDate, a.intakeAt, b.intakeAt));
}

export function VehiclePage({
  initialVehicleId,
  vehicles,
  leads,
  loans,
  customers,
  owners,
  purchaseInvoices,
  repairs,
  brokerCommissions = [],
  paymentVouchers = [],
  canApproveVehicles,
  canPrepareSettlement,
  canLinkBookingDeposit,
  dashboardFocus,
  dashboardAnalyticsPeriod,
  onClearDashboardFocus,
  onCreate,
  onUpdate,
  onRegisterCashSale,
  onStartLoan,
  onOpenCustomer,
  onCreateCustomer,
  onUpdateCustomer,
  onCreateOwner,
  onUpdateOwner,
  onUpdatePurchaseInvoice,
  onGeneratePurchaseInvoice,
  onCreatePurchaseInvoiceRevision,
  onUploadPhoto,
  onUploadDocument
}: {
  initialVehicleId?: string;
  vehicles: Vehicle[];
  leads: Lead[];
  loans: LoanApplication[];
  customers: Customer[];
  owners: Owner[];
  purchaseInvoices: PurchaseInvoice[];
  repairs: RepairJob[];
  brokerCommissions?: BrokerCommission[];
  paymentVouchers?: PaymentVoucher[];
  canApproveVehicles: boolean;
  canPrepareSettlement: boolean;
  canLinkBookingDeposit?: (vehicle: Vehicle) => boolean;
  dashboardFocus?: DashboardVehicleFocus;
  dashboardAnalyticsPeriod?: DashboardAnalyticsPeriod;
  onClearDashboardFocus: () => void;
  onCreate: (vehicle: Vehicle, settlement: VehicleIntakeSettlementInput | undefined, newOwner: Owner | undefined, identityCard?: File, voc?: File, settlementEvidence?: File, chargeDocuments?: DealerChargeDocumentFiles) => Promise<VehicleIntakeCreateResponse>;
  onUpdate: (vehicle: Vehicle) => Promise<void>;
  onRegisterCashSale?: (vehicle: Vehicle) => Promise<void>;
  onStartLoan: (vehicle: Vehicle) => Promise<void>;
  onOpenCustomer: (customerId: string) => void;
  onCreateCustomer: (customer: Customer) => Promise<void>;
  onUpdateCustomer: (customer: Customer) => Promise<void>;
  onCreateOwner: (owner: Owner) => Promise<void>;
  onUpdateOwner: (owner: Owner) => Promise<void>;
  onUpdatePurchaseInvoice: (invoice: PurchaseInvoice) => Promise<void>;
  onGeneratePurchaseInvoice: (vehicleId: string, input: GeneratePurchaseInvoiceInput) => Promise<PurchaseInvoice>;
  onCreatePurchaseInvoiceRevision: (invoiceId: string, input: CreatePurchaseInvoiceRevisionInput) => Promise<PurchaseInvoice>;
  onUploadPhoto: (vehicleId: string, file: File) => Promise<void>;
  onUploadDocument: (vehicleId: string, file: File, category: DocumentCategory, owner?: DocumentUploadOwner) => Promise<void>;
}) {
  const [publicationModal, publicationModalContext] = Modal.useModal();
  const [uploadVehicleId, setUploadVehicleId] = useState(vehicles[0]?.id ?? "");
  const [publicationRequestedIds, setPublicationRequestedIds] = useState<string[]>([]);
  const [documentCategory, setDocumentCategory] = useState<DocumentCategory>("IdentityCard");
  const [documentOwnershipTab, setDocumentOwnershipTab] = useState<DocumentOwnershipType>(() => vehicleDocumentOwnershipSelection());
  const [documentPersonId, setDocumentPersonId] = useState("");
  const [documents, setDocuments] = useState<VehicleDocument[]>([]);
  const [createChargeDocuments, setCreateChargeDocuments] = useState<ChargeDocumentSelection>({});
  const [editChargeDocuments, setEditChargeDocuments] = useState<ChargeDocumentSelection>({});
  const [ocrJobs, setOcrJobs] = useState<VehicleOcrJob[]>([]);
  const [photos, setPhotos] = useState<VehiclePhoto[]>([]);
  const [photosVehicleId, setPhotosVehicleId] = useState("");
  const [deletingPhotoIds, setDeletingPhotoIds] = useState<Set<string>>(new Set());
  const [photoDeleteConfirmation, setPhotoDeleteConfirmation] = useState<{ vehicleId: string; photo: VehiclePhoto } | null>(null);
  const [photoDeleteDialogSubmitting, setPhotoDeleteDialogSubmitting] = useState(false);
  const [photoDeleteError, setPhotoDeleteError] = useState<string | null>(null);
  const [photoGalleryWarning, setPhotoGalleryWarning] = useState<string | null>(null);
  const [photoOrderSaving, setPhotoOrderSaving] = useState(false);
  const draggedPhotoId = useRef<string | null>(null);
  const [uploadsError, setUploadsError] = useState<string | null>(null);
  const [uploadsLoading, setUploadsLoading] = useState(false);
  const [catalogModels, setCatalogModels] = useState<VehicleCatalogModel[]>([]);
  const [editVehicleId, setEditVehicleId] = useState(vehicles[0]?.id ?? "");
  const [editPurchaseInvoiceId, setEditPurchaseInvoiceId] = useState(purchaseInvoices[0]?.id ?? "");
  const [editCustomerId, setEditCustomerId] = useState(customers[0]?.id ?? "");
  const [editOwnerId, setEditOwnerId] = useState(owners[0]?.id ?? "");
  const [purchaseInvoiceEditorOpen, setPurchaseInvoiceEditorOpen] = useState(false);
  const [purchaseInvoiceGenerating, setPurchaseInvoiceGenerating] = useState(false);
  const [customerEditorOpen, setCustomerEditorOpen] = useState(false);
  const [ownerEditorOpen, setOwnerEditorOpen] = useState(false);
  const [vehicleDetailOpen, setVehicleDetailOpen] = useState(false);
  const [vehicleDetailTab, setVehicleDetailTab] = useState("overview");
  const [vehicleLeadKeyword, setVehicleLeadKeyword] = useState("");
  const [vehicleLeadStatus, setVehicleLeadStatus] = useState<Lead["status"] | undefined>();
  const [mobileVehicleLeadPage, setMobileVehicleLeadPage] = useState(1);
  const [vehicleAssetTab, setVehicleAssetTab] = useState("documents");
  const [vehicleCreateOpen, setVehicleCreateOpen] = useState(false);
  const [vehicleIntakeDraft, setVehicleIntakeDraft] = useState<VehicleIntakeDraft>({});
  const [sellerIdentityReviewForm] = Form.useForm<SellerIdentityReviewValues>();
  const [vehicleDetailForm] = Form.useForm<VehicleIntakeValues>();
  const [sellerIdentityPreview, setSellerIdentityPreview] = useState<OwnerIdentityCardPreview | null>(null);
  const [sellerIdentityReviewOpen, setSellerIdentityReviewOpen] = useState(false);
  const [sellerIdentityBusy, setSellerIdentityBusy] = useState(false);
  const [sellerIdentityManualEntry, setSellerIdentityManualEntry] = useState(false);
  const [sellerNricFile, setSellerNricFile] = useState<File | null>(null);
  const [sellerVocFile, setSellerVocFile] = useState<File | null>(null);
  const [settlementEvidenceFile, setSettlementEvidenceFile] = useState<File | null>(null);
  const [pendingOwnerDraft, setPendingOwnerDraft] = useState<Owner | null>(null);
  const [vehicleCreateSaving, setVehicleCreateSaving] = useState(false);
  const [vehicleCreateError, setVehicleCreateError] = useState<string | null>(null);
  const vehicleCreateSavingRef = useRef(false);
  const sellerIdentityRequestId = useRef(0);
  const sellerIdentityName = Form.useWatch("name", sellerIdentityReviewForm);
  const sellerIdentityIcNumber = Form.useWatch("icNumber", sellerIdentityReviewForm);
  const reviewedExistingOwner = sellerIdentityPreview?.existingOwner ?? owners.find((owner) => {
    const normalized = normalizeIdentityCardNumber(sellerIdentityIcNumber);
    return normalized.length > 0 && normalizeIdentityCardNumber(owner.icNumber) === normalized;
  });
  const possibleIdentityOwners = useMemo(
    () => possibleOwnersForIdentityReview(owners, sellerIdentityName).filter((owner) => owner.id !== reviewedExistingOwner?.id),
    [owners, sellerIdentityName, reviewedExistingOwner?.id]
  );
  const sellerIdentityConfirmed = Boolean(
    sellerNricFile && (
      pendingOwnerDraft?.id === vehicleIntakeDraft.ownerId ||
      sellerIdentityPreview?.existingOwner?.id === vehicleIntakeDraft.ownerId
    )
  );
  const selectedIntakeOwner = owners.find((owner) => owner.id === vehicleIntakeDraft.ownerId)
    ?? (pendingOwnerDraft?.id === vehicleIntakeDraft.ownerId ? pendingOwnerDraft : undefined);
  const sellerIdentityReadFailed = ownerIdentityCardReadFailed(sellerIdentityPreview);
  const [stockExportSource, setStockExportSource] = useState<VehiclePurchaseSource | undefined>();
  const [stockExportFormat, setStockExportFormat] = useState<"xlsx" | "pdf">();
  const [stockExporting, setStockExporting] = useState(false);
  const [purchaseInvoiceCreateOpen, setPurchaseInvoiceCreateOpen] = useState(false);
  const [purchaseInvoiceSupplierId, setPurchaseInvoiceSupplierId] = useState<string | undefined>();
  const [supplierMaster, setSupplierMaster] = useState<Supplier[]>([]);
  useEffect(() => {
    void getSupplierMaster()
      .then(setSupplierMaster)
      .catch((error) => message.error(humanizeApiError(error, "Unable to load suppliers.")));
  }, []);
  const [customerCreateOpen, setCustomerCreateOpen] = useState(false);
  const [customerCreateForLoanVehicleId, setCustomerCreateForLoanVehicleId] = useState("");
  const [customerCreateForVehicleDetails, setCustomerCreateForVehicleDetails] = useState(false);
  const [customerCreating, setCustomerCreating] = useState(false);
  const [ownerCreateOpen, setOwnerCreateOpen] = useState(false);
  const [ownerCreateForVehicleDetails, setOwnerCreateForVehicleDetails] = useState(false);
  const [loanHandoffVehicleId, setLoanHandoffVehicleId] = useState("");
  const [loanHandoffCustomerId, setLoanHandoffCustomerId] = useState("");
  const [loanHandoffSubmitting, setLoanHandoffSubmitting] = useState(false);
  const [loanHandoffForm] = Form.useForm<{ customerId: string }>();
  const vehicleCreateFormRef = useRef<FormInstance | undefined>(undefined);
  const vehicleIntakeIdentityFormRef = useRef<FormInstance<VehicleIntakeDraft> | undefined>(undefined);
  const [operationFilters, setOperationFilters] = useState<OperationIntakeVehicleFilters>({});
  const [moreFiltersOpen, setMoreFiltersOpen] = useState(false);
  const [mobileVehiclePage, setMobileVehiclePage] = useState(1);
  const [mobileVehiclePageSize, setMobileVehiclePageSize] = useState(10);
  const selectedVehicleId = uploadVehicleId || vehicles[0]?.id || "";
  const selectedVehicleIdRef = useRef(selectedVehicleId);
  const photoDeleteBusyRef = useRef(new Set<string>());
  const uploadsRequestId = useRef(0);
  selectedVehicleIdRef.current = selectedVehicleId;
  const uploadDisabled = !selectedVehicleId;

  useEffect(() => {
    setPhotoDeleteConfirmation((current) => current && current.vehicleId === selectedVehicleId ? current : null);
    setPhotoDeleteError(null);
    setPhotoGalleryWarning(null);
  }, [selectedVehicleId]);

  const loadCatalogModels = useCallback(async () => {
    try {
      setCatalogModels(await getVehicleCatalogModels());
    } catch (error) {
      message.error(humanizeApiError(error, "Unable to load the vehicle catalogue."));
    }
  }, []);

  const addVehicleCatalogModel = useCallback(async (make: string, model: string) => {
    try {
      const created = await createVehicleCatalogModel({ make, model, isActive: true });
      setCatalogModels((items) => [...items, created]);
      message.success(`${created.make} ${created.model} added to the vehicle catalogue.`);
      return true;
    } catch (error) {
      message.error(humanizeApiError(error, "Unable to add the vehicle catalogue option."));
      return false;
    }
  }, []);

  useEffect(() => {
    void loadCatalogModels();
  }, [loadCatalogModels]);
  const selectedVehicle = vehicles.find((vehicle) => vehicle.id === editVehicleId) ?? vehicles[0];
  useEffect(() => {
    if (!selectedVehicle) return;
    vehicleDetailForm.setFieldsValue(selectedVehicle);
    setEditChargeDocuments(Object.fromEntries(chargeFields.map((field) => [field.document, selectedVehicle[field.id]]).filter(([, id]) => id)));
    if (selectedVehicle.publicDescriptionMarkdown?.trim()) return;
    if (!String(vehicleDetailForm.getFieldValue("publicDescriptionMarkdown") ?? "").trim()) {
      vehicleDetailForm.setFieldValue("publicDescriptionMarkdown", neutralVehicleDescriptionTemplate);
    }
  }, [selectedVehicle?.id, vehicleDetailForm]);
  const selectedVehiclePricePolicy = vehicleSellingPriceEditPolicy(selectedVehicle, canApproveVehicles);
  const selectedVehicleCustomerPolicy = selectedVehicle ? vehicleCustomerEditPolicy(selectedVehicle, loans) : { locked: false, allowedCustomerIds: [] };
  const selectedVehicleCustomerOptions = selectedVehicleCustomerPolicy.allowedCustomerIds.length > 0
    ? customers.filter((customer) => selectedVehicleCustomerPolicy.allowedCustomerIds.includes(customer.id))
    : customers;
  const selectedPurchaseInvoice = purchaseInvoices.find((invoice) => invoice.id === editPurchaseInvoiceId) ?? purchaseInvoices[0];
  const selectedCustomer = customers.find((customer) => customer.id === editCustomerId) ?? customers[0];
  const selectedOwner = owners.find((owner) => owner.id === editOwnerId) ?? owners[0];
  const selectedVehicleInvoices = selectedVehicle ? newestRecordsFirst(purchaseInvoices.filter((invoice) => invoice.vehicleId === selectedVehicle.id), invoice => invoice.invoiceDate) : [];
  const selectedVehicleLeads = selectedVehicle ? newestRecordsFirst(leads.filter((lead) => lead.vehicleId === selectedVehicle.id), lead => lead.createdAt) : [];
  const filteredVehicleLeads = useMemo(() => {
    const query = vehicleLeadKeyword.trim().toLocaleLowerCase();
    const tokens = query.split(/\s+/).filter(Boolean);
    return selectedVehicleLeads.filter((lead) => {
      if (vehicleLeadStatus && lead.status !== vehicleLeadStatus) return false;
      if (tokens.length === 0) return true;
      const text = [lead.customerName, lead.phone, lead.message, lead.createdAt].filter(Boolean).join(" ").toLocaleLowerCase();
      const compactText = text.replace(/[^\p{L}\p{N}]/gu, "");
      return tokens.every((token) => text.includes(token) || compactText.includes(token.replace(/[^\p{L}\p{N}]/gu, "")));
    });
  }, [selectedVehicleLeads, vehicleLeadKeyword, vehicleLeadStatus]);
  const [mobileVehicleLeadPageSize, setMobileVehicleLeadPageSize] = useState(10);
  const mobileVehicleLeadPageCount = Math.max(1, Math.ceil(filteredVehicleLeads.length / mobileVehicleLeadPageSize));
  const clampedMobileVehicleLeadPage = Math.min(mobileVehicleLeadPage, mobileVehicleLeadPageCount);
  const mobileVehicleLeads = filteredVehicleLeads.slice(
    (clampedMobileVehicleLeadPage - 1) * mobileVehicleLeadPageSize,
    clampedMobileVehicleLeadPage * mobileVehicleLeadPageSize
  );
  const selectedVehicleActiveLeads = selectedVehicleLeads.filter((lead) => lead.status !== "Closed");
  const selectedVehicleCustomer = selectedVehicle?.customerId ? customers.find((customer) => customer.id === selectedVehicle.customerId) : undefined;
  const selectedVehicleHasActiveLoan = selectedVehicle != null && loans.some((loan) => loan.vehicleId === selectedVehicle.id && ["Draft", "Pending", "Submitted", "Approved", "Done"].includes(loan.status));
  const selectedVehicleOwner = selectedVehicle?.ownerId ? owners.find((owner) => owner.id === selectedVehicle.ownerId) : undefined;
  const selectedOwnerPurchaseInvoice = selectedVehicleInvoices.find((invoice) => invoice.sourceType === "OwnerAcquisition");
  const selectedPurchaseInvoiceSupplier = supplierMaster.find((supplier) => supplier.id === purchaseInvoiceSupplierId);
  const dealerPurchaseSource = selectedVehicle?.purchaseSource === "Carsome" || selectedVehicle?.purchaseSource === "Carro" || selectedVehicle?.purchaseSource === "KSA";
  const purchaseInvoiceGenerationBlocker = ownerPurchaseInvoiceGenerationBlockReason(selectedVehicle, selectedVehicleOwner, selectedPurchaseInvoiceSupplier);
  const personOwnedDocument = documentOwnershipTab !== "Vehicle" && vehicleDocumentAllowsPersonSelection(documentCategory);
  const linkedDocumentPerson = documentOwnershipTab === "Seller" ? selectedVehicleOwner : documentOwnershipTab === "Buyer" ? selectedVehicleCustomer : undefined;
  const linkedDocumentPersonId = linkedDocumentPerson?.id;
  const selectedDocumentPerson = linkedDocumentPersonId === documentPersonId ? linkedDocumentPerson : undefined;
  const documentOwnershipReady = !personOwnedDocument || Boolean(selectedDocumentPerson);
  const documentUploadOwner: DocumentUploadOwner = personOwnedDocument
    ? documentOwnershipTab === "Seller"
      ? { ownershipType: "Seller", ownerId: documentPersonId }
      : { ownershipType: "Buyer", customerId: documentPersonId }
    : { ownershipType: "Vehicle" };
  useEffect(() => {
    setDocumentPersonId(linkedDocumentPersonId ?? "");
  }, [documentOwnershipTab, linkedDocumentPersonId, selectedVehicle?.id]);

  useEffect(() => {
    setVehicleLeadKeyword("");
    setVehicleLeadStatus(undefined);
    setMobileVehicleLeadPage(1);
  }, [selectedVehicle?.id]);

  useEffect(() => {
    setMobileVehicleLeadPage((page) => Math.min(page, Math.max(1, Math.ceil(filteredVehicleLeads.length / mobileVehicleLeadPageSize))));
  }, [filteredVehicleLeads.length]);

  useEffect(() => {
    if (!purchaseInvoiceCreateOpen || !dealerPurchaseSource) {
      setPurchaseInvoiceSupplierId(undefined);
      return;
    }
    setPurchaseInvoiceSupplierId((current) => {
      const selected = supplierMaster.find((supplier) => supplier.id === current);
      return isSupplierUsable(selected) ? current : supplierMaster.find(isSupplierUsable)?.id;
    });
  }, [dealerPurchaseSource, purchaseInvoiceCreateOpen, selectedVehicle?.id, supplierMaster]);
  const loanHandoffVehicle = vehicles.find((vehicle) => vehicle.id === loanHandoffVehicleId);
  const loanHandoffStep = loanHandoffVehicle ? vehicleLoanHandoffStep(loanHandoffVehicle) : undefined;
  const loanHandoffBuyerPolicy = loanHandoffVehicle ? vehicleLoanHandoffBuyerPolicy(loanHandoffVehicle) : { locked: false, allowedCustomerIds: [] };
  const loanHandoffCustomerOptions = loanHandoffBuyerPolicy.allowedCustomerIds.length > 0
    ? customers.filter((customer) => loanHandoffBuyerPolicy.allowedCustomerIds.includes(customer.id))
    : customers;
  const repairCostFor = (vehicle: Vehicle) => effectiveRepairCost(vehicle, repairs);
  const commissionCostFor = (vehicle: Vehicle) => effectiveCommissionCost(vehicle, brokerCommissions);
  const pickupAllowanceCostFor = (vehicle: Vehicle) => effectivePickupAllowanceCost(vehicle, paymentVouchers);
  const profitFor = (vehicle: Vehicle) => estimatedVehicleProfit(vehicle, repairCostFor(vehicle), commissionCostFor(vehicle), pickupAllowanceCostFor(vehicle));
  const dashboardFocusedVehicles = filterVehiclesForDashboardFocus(vehicles, dashboardFocus, dashboardAnalyticsPeriod);
  const filteredVehicles = filterOperationIntakeVehicles(
    dashboardFocusedVehicles,
    purchaseInvoices,
    leads,
    operationFilters
  );

  if (dashboardFocus === "profit") {
    filteredVehicles.sort(
      (left, right) => profitFor(right) - profitFor(left)
    );
  } else {
    filteredVehicles.sort((left, right) => compareVehicleIntakeDates(left.intakeDate, right.intakeDate, left.intakeAt, right.intakeAt));
  }
  const mobileVehiclePageCount = Math.max(1, Math.ceil(filteredVehicles.length / mobileVehiclePageSize));
  const clampedMobileVehiclePage = Math.min(mobileVehiclePage, mobileVehiclePageCount);
  const mobileVehicles = filteredVehicles.slice((clampedMobileVehiclePage - 1) * mobileVehiclePageSize, clampedMobileVehiclePage * mobileVehiclePageSize);
  const filterActive = Object.values(operationFilters).some((value) => value !== undefined && value !== "");
  const advancedFilterCount = [
    operationFilters.stockOwner,
    operationFilters.publicState,
    operationFilters.ownerLink,
    operationFilters.customerLink,
    operationFilters.invoiceLink,
    operationFilters.outstationPickup,
    operationFilters.leadActivity
  ].filter(Boolean).length;
  const selectedVehicleProfit = selectedVehicle
    ? profitFor(selectedVehicle)
    : 0;
  const selectedWorkflow = selectedVehicle ? getVehicleWorkflowState(selectedVehicle) : undefined;
  const selectedVehicleInvoiceCount = selectedVehicleInvoices.length;
  const selectedVehicleDocumentCount = documents.length;
  const receiptInvoiceOcrJobs = ocrJobs.filter((job) => receiptInvoiceDocumentCategories.includes(job.category));
  const selectedVehicleCaptureCount = receiptInvoiceOcrJobs.length;
  const visiblePhotos = photosVehicleId === selectedVehicleId ? photos : [];
  const selectedVehiclePhotoCount = visiblePhotos.length;
  const hasMissingOptionalVehicleDocuments = vehicleIntakeDocumentCategories.some((category) => !documents.some((document) => document.category === category));
  const vehicleDocumentGuidance = "Choose a document type, then upload the original file. / 请选择文件类型，然后上传原件。"
    + (hasMissingOptionalVehicleDocuments ? " Optional: Add VOC, IC or AP when available. / 如有车辆登记证、身份证或准证，可一并上传。" : "");
  const documentCategories = vehicleDocumentCategoriesForOwnership(documentOwnershipTab, documents);
  const selectedVehicleHasOutstationPickup = selectedVehicle ? hasOutstationPickup(selectedVehicle) : false;
  const vehicleOptions = vehicles.map((vehicle) => ({ value: vehicle.id, label: vehicle.plateNumber }));
  const selectedApprovalGaps = selectedVehicle
    ? [
        selectedVehicle.bossConfirmed ? "" : "Management approval pending",
        selectedVehicle.ownerId ? "" : "Owner not linked",
        selectedVehicleInvoiceCount > 0 ? "" : "Purchase invoice missing",
        selectedVehicle.contraRangePrice ? "" : "Contra range not set",
        selectedVehicle.ucdStatus ? "" : "UCD status not tracked",
        selectedVehicle.status === "Available" && !selectedVehicle.isPublic ? "Website hidden" : ""
      ].filter(Boolean)
    : [];
  const savePhotoOrder = async (nextPhotos: VehiclePhoto[]) => {
    const previousPhotos = photos;
    setPhotos(nextPhotos);
    setPhotoOrderSaving(true);
    try {
      await reorderVehiclePhotos(selectedVehicleId, nextPhotos.map((photo) => photo.id));
      message.success("Website photo order saved.");
    } catch (error) {
      setPhotos(previousPhotos);
      setPhotoGalleryWarning(humanizeApiError(error, "Unable to save the website photo order."));
    } finally {
      setPhotoOrderSaving(false);
    }
  };
  const photoPreviewGrid = (
    <>
      {visiblePhotos.length > 1 && (
        <Typography.Text strong>Photo order / 照片顺序<FieldHelp label="Website photo order guidance">Drag photos into the order shown on the website. Use the arrow buttons for keyboard or touch control.</FieldHelp></Typography.Text>
      )}
      <div className="vehiclePhotoPreviewGrid">
      {visiblePhotos.length > 0 ? visiblePhotos.map((photo) => {
        const busyKey = `${selectedVehicleId}:${photo.id}`;
        const isDeleting = deletingPhotoIds.has(busyKey);
        return (
          <div
            className="vehiclePhotoPreviewCard"
            key={photo.id}
            draggable={!photoOrderSaving}
            onDragStart={(event) => {
              draggedPhotoId.current = photo.id;
              event.dataTransfer.effectAllowed = "move";
              event.dataTransfer.setData("text/plain", photo.id);
            }}
            onDragEnd={() => { draggedPhotoId.current = null; }}
            onDragOver={(event) => {
              event.preventDefault();
              event.dataTransfer.dropEffect = "move";
            }}
            onDrop={(event) => {
              event.preventDefault();
              const sourceId = draggedPhotoId.current || event.dataTransfer.getData("text/plain");
              draggedPhotoId.current = null;
              if (!sourceId || sourceId === photo.id || photoOrderSaving) return;
              const from = visiblePhotos.findIndex((item) => item.id === sourceId);
              const to = visiblePhotos.findIndex((item) => item.id === photo.id);
              if (from < 0 || to < 0) return;
              const nextPhotos = [...visiblePhotos];
              const [moved] = nextPhotos.splice(from, 1);
              nextPhotos.splice(to, 0, moved);
              void savePhotoOrder(nextPhotos);
            }}
          >
            <HolderOutlined className="vehiclePhotoDragHandle" aria-hidden="true" />
            <a
              className="vehiclePhotoPreviewLink"
              href={vehiclePhotoContentUrl(selectedVehicleId, photo.id)}
              target="_blank"
              rel="noreferrer"
            >
              <div className="vehiclePhotoPreviewThumb">
                <UploadOutlined />
                <img
                  src={vehiclePhotoContentUrl(selectedVehicleId, photo.id)}
                  alt={photo.fileName}
                  loading="lazy"
                  onLoad={(event) => {
                    event.currentTarget.dataset.loaded = "true";
                  }}
                  onError={(event) => {
                    event.currentTarget.remove();
                  }}
                />
              </div>
              <span>{photo.fileName}</span>
            </a>
            <Space className="vehiclePhotoOrderActions" size={2}>
              <Typography.Text className="vehiclePhotoOrderNumber">{visiblePhotos.indexOf(photo) + 1}</Typography.Text>
              <Button
                type="text"
                size="small"
                icon={<ArrowUpOutlined />}
                aria-label={`Move ${photo.fileName} up`}
                disabled={photoOrderSaving || visiblePhotos.indexOf(photo) === 0}
                onClick={() => {
                  const index = visiblePhotos.indexOf(photo);
                  if (index <= 0) return;
                  const nextPhotos = [...visiblePhotos];
                  [nextPhotos[index - 1], nextPhotos[index]] = [nextPhotos[index], nextPhotos[index - 1]];
                  void savePhotoOrder(nextPhotos);
                }}
              />
              <Button
                type="text"
                size="small"
                icon={<ArrowDownOutlined />}
                aria-label={`Move ${photo.fileName} down`}
                disabled={photoOrderSaving || visiblePhotos.indexOf(photo) === visiblePhotos.length - 1}
                onClick={() => {
                  const index = visiblePhotos.indexOf(photo);
                  if (index < 0 || index >= visiblePhotos.length - 1) return;
                  const nextPhotos = [...visiblePhotos];
                  [nextPhotos[index], nextPhotos[index + 1]] = [nextPhotos[index + 1], nextPhotos[index]];
                  void savePhotoOrder(nextPhotos);
                }}
              />
            </Space>
            <Button
              className="vehiclePhotoDeleteAction"
              danger
              type="link"
              size="small"
              icon={<DeleteOutlined />}
              loading={isDeleting}
              disabled={isDeleting}
              onClick={() => confirmDeletePhoto(photo)}
            >
              Delete
            </Button>
          </div>
        );
      }) : (
        <div className="vehiclePhotoEmpty">
          <UploadOutlined />
          <span>No website photos uploaded yet.</span>
        </div>
      )}
      </div>
    </>
  );
  const vehicleStatusColor: Record<Vehicle["status"], string> = {
    Available: "green",
    LoanProcessing: "blue",
    Sold: "purple"
  };
  const vehicleName = (vehicle: Vehicle) => `${vehicle.year} ${vehicle.make} ${vehicle.model}`;
  const operationFilterOptions = {
    status: ["Available", "LoanProcessing", "Sold"].map((value) => ({ value, label: value })),
    make: Array.from(new Set(vehicles.map((vehicle) => vehicle.make))).sort().map((value) => ({ value, label: value })),
    model: Array.from(new Set(vehicles.map((vehicle) => vehicle.model))).sort().map((value) => ({ value, label: value })),
    year: Array.from(new Set(vehicles.map((vehicle) => vehicle.year))).sort((left, right) => right - left).map((value) => ({ value, label: String(value) })),
    publicState: [{ value: "visible", label: "Visible" }, { value: "hidden", label: "Hidden" }],
    approval: [{ value: "confirmed", label: "Confirmed" }, { value: "pending", label: "Pending" }],
    ownerLink: [{ value: "linked", label: "Owner linked" }, { value: "missing", label: "Owner missing" }],
    customerLink: [{ value: "linked", label: "Customer linked" }, { value: "missing", label: "Customer missing" }],
    outstationPickup: [{ value: "scheduled", label: "Pickup scheduled" }, { value: "none", label: "No pickup" }],
    invoiceLink: [{ value: "linked", label: "Invoice linked" }, { value: "missing", label: "Invoice missing" }],
    leadActivity: [{ value: "active", label: "Active leads" }, { value: "none", label: "No active leads" }]
  };
  const updateOperationFilter = <K extends keyof OperationIntakeVehicleFilters>(key: K, value: OperationIntakeVehicleFilters[K] | undefined) => {
    setMobileVehiclePage(1);
    setOperationFilters((current) => ({ ...current, [key]: value || undefined }));
  };
  const textFilters = (values: Array<string | undefined | null>) =>
    Array.from(new Set(values.filter((value): value is string => Boolean(value))))
      .sort((a, b) => a.localeCompare(b))
      .map((value) => ({ text: value, value }));

  const selectVehicle = (vehicleId: string) => {
    setEditVehicleId(vehicleId);
    setUploadVehicleId(vehicleId);
  };

  const selectDocumentOwnershipTab = (ownershipType: DocumentOwnershipType) => {
    setDocumentOwnershipTab((current) => vehicleDocumentOwnershipSelection(ownershipType, current));
    const categories = vehicleDocumentCategoriesForOwnership(ownershipType, documents);
    if (!categories.includes(documentCategory)) setDocumentCategory(categories[0]);
  };

  const openVehicleDetails = (vehicleId: string) => {
    selectVehicle(vehicleId);
    setVehicleDetailTab("overview");
    setVehicleAssetTab("documents");
    setVehicleDetailOpen(true);
  };

  const openedRouteVehicle = useRef<string | undefined>(undefined);
  useEffect(() => {
    if (!initialVehicleId || openedRouteVehicle.current === initialVehicleId || !vehicles.some(vehicle => vehicle.id === initialVehicleId)) return;
    openedRouteVehicle.current = initialVehicleId;
    setEditVehicleId(initialVehicleId);
    setUploadVehicleId(initialVehicleId);
    setVehicleDetailTab("overview");
    setVehicleAssetTab("documents");
    setVehicleDetailOpen(true);
  }, [initialVehicleId, vehicles]);

  const openVehicleAssets = (assetTab: "documents" | "photos") => {
    setVehicleDetailTab("documents");
    setVehicleAssetTab(assetTab);
  };

  const openIntakeChecklistDestination = (destination: VehicleIntakeChecklistDestination) => {
    setVehicleDetailTab(vehicleIntakeChecklistTab(destination));
    if (destination === "purchase-invoice" || destination === "captured-data") setVehicleAssetTab("documents");
    if (destination === "purchase-invoice") {
      setDocumentOwnershipTab("Seller");
      setDocumentCategory("PurchaseInvoice");
    }
  };

  const closeLoanHandoff = () => {
    setLoanHandoffVehicleId("");
    setLoanHandoffCustomerId("");
  };

  const handleStartLoan = (vehicle: Vehicle) => {
    if (vehicleLoanHandoffStep(vehicle) === "open-existing") {
      void onStartLoan(vehicle);
      return;
    }

    selectVehicle(vehicle.id);
    setLoanHandoffCustomerId(vehicle.customerId ?? "");
    setLoanHandoffVehicleId(vehicle.id);
  };

  useEffect(() => {
    if (!loanHandoffVehicle) return;
    loanHandoffForm.setFieldsValue({ customerId: loanHandoffCustomerId || loanHandoffVehicle.customerId });
  }, [loanHandoffCustomerId, loanHandoffForm, loanHandoffVehicle]);

  const openCustomerCreateForLoan = (vehicleId: string) => {
    closeLoanHandoff();
    setCustomerCreateForLoanVehicleId(vehicleId);
    setCustomerCreateOpen(true);
  };

  const submitLoanHandoff = async ({ customerId }: { customerId: string }) => {
    if (!loanHandoffVehicle) return;

    const preparedVehicle = { ...loanHandoffVehicle, customerId };
    setLoanHandoffSubmitting(true);
    try {
      await onStartLoan(preparedVehicle);
      closeLoanHandoff();
    } catch {
      // The parent surfaces the API error. Keep this dialog open so staff can correct or retry the handoff.
    } finally {
      setLoanHandoffSubmitting(false);
    }
  };

  const renderVehicleNextAction = (vehicle: Vehicle) => {
    const workflow = getVehicleWorkflowState(vehicle);
    if (workflow.action === "none") return null;

    if (workflow.action === "open-loan") {
      return (
        <Button size="small" onClick={() => handleStartLoan(vehicle)}>
          Open Loan
        </Button>
      );
    }

    if (workflow.action === "publish") {
      return (
        <Button
          size="small"
          onClick={() => onUpdate({ ...vehicle, status: "Available", isPublic: true })}
          disabled={!vehicle.bossConfirmed}
        >
          {workflow.nextLabel}
        </Button>
      );
    }

    return <Button size="small" onClick={() => handleStartLoan(vehicle)}>{workflow.nextLabel}</Button>;
  };

  const approveVehicle = (vehicle: Vehicle) => {
    if (!canApproveVehicles || vehicle.bossConfirmed) return;
    Modal.confirm({ centered: true, width: dialogWidths.compact,
      title: `Approve ${vehicle.plateNumber}?`,
      content: "Confirm the vehicle and selling price have been checked. Approval is recorded for your account; the vehicle remains private until published separately.",
      okText: "Approve vehicle",
      cancelText: "Cancel",
      onOk: async () => {
        await onUpdate({ ...vehicle, bossConfirmed: true, isPublic: false });
        message.success("Vehicle approved.");
      }
    });
  };

  const requestPublicationApproval = (vehicle: Vehicle) => {
    publicationModal.confirm({ centered: true, width: dialogWidths.compact,
      title: `Request website listing approval for ${vehicle.plateNumber}?`,
      content: "Admin will review the vehicle. This request does not approve or publish the listing.",
      okText: "Request approval",
      cancelText: "Cancel",
      onOk: async () => {
        try {
          await requestVehiclePublicationApproval(vehicle.id);
          setPublicationRequestedIds((ids) => [...ids, vehicle.id]);
          message.success("Listing approval requested. The vehicle remains private until Admin approves and publishes it.");
        } catch (error) {
          message.error(humanizeApiError(error));
        }
      }
    });
  };

  const renderVehicleActions = (vehicle: Vehicle) => (
    <Space className="tableActionGroup vehicleActionGroup" wrap size={6}>
      <Button size="small" type="primary" onClick={() => openVehicleDetails(vehicle.id)}>Details</Button>
      {canApproveVehicles && !vehicle.bossConfirmed ? <Button size="small" onClick={() => void approveVehicle(vehicle)}>Approve / 批准</Button> : null}
      {!canApproveVehicles && !vehicle.bossConfirmed && vehicle.status === "Available" && !vehicle.isPublic ? (
        <Button size="small" disabled={publicationRequestedIds.includes(vehicle.id)} onClick={() => requestPublicationApproval(vehicle)}>
          {publicationRequestedIds.includes(vehicle.id) ? "Approval requested" : "Request listing approval"}
        </Button>
      ) : null}
      {renderVehicleNextAction(vehicle)}
    </Space>
  );

  const selectPurchaseInvoice = (invoiceId: string) => {
    setEditPurchaseInvoiceId(invoiceId);
    setPurchaseInvoiceEditorOpen(true);
  };

  const selectCustomer = (customerId: string) => {
    setEditCustomerId(customerId);
    setCustomerEditorOpen(true);
  };

  const selectOwner = (ownerId: string) => {
    setEditOwnerId(ownerId);
    setOwnerEditorOpen(true);
  };

  const openVehicleDetailsPersonCreate = (target: "customer" | "owner") => {
    const flags = vehicleDetailsPersonCreateFlags(target);
    setCustomerCreateForVehicleDetails(flags.customer);
    setOwnerCreateForVehicleDetails(flags.owner);
    if (target === "customer") {
      setCustomerCreateOpen(true);
    } else {
      setOwnerCreateOpen(true);
    }
  };

  const loadUploads = useCallback(async (vehicleId = selectedVehicleId, throwOnFailure = false) => {
    if (!canStartVehicleUploadLoad(vehicleId, selectedVehicleIdRef.current)) return;
    const requestId = ++uploadsRequestId.current;
    if (!vehicleId) {
      if (!canApplyVehicleUploadLoad(requestId, uploadsRequestId.current, vehicleId, selectedVehicleIdRef.current)) return;
      setDocuments([]);
      setOcrJobs([]);
      setPhotos([]);
      setPhotosVehicleId("");
      return;
    }
    setUploadsError(null);
    setUploadsLoading(true);
    try {
      const [photoData, documentData, ocrJobData] = await Promise.all([
        getVehiclePhotosStrict(vehicleId),
        getVehicleDocumentsStrict(vehicleId, "Unable to load vehicle documents"),
        getVehicleOcrJobsStrict(vehicleId)
      ]);
      if (!canApplyVehicleUploadLoad(requestId, uploadsRequestId.current, vehicleId, selectedVehicleIdRef.current)) return;
      setPhotoGalleryWarning(null);
      setPhotos(photoData);
      setPhotosVehicleId(vehicleId);
      setDocuments(newestRecordsFirst(documentData, document => document.uploadedAt));
      setOcrJobs(newestRecordsFirst(ocrJobData, job => job.createdAt));
    } catch (error) {
      if (canApplyVehicleUploadLoad(requestId, uploadsRequestId.current, vehicleId, selectedVehicleIdRef.current)) {
        setUploadsError(humanizeApiError(error, "Documents could not be refreshed. Previously loaded files may be out of date."));
      }
      if (throwOnFailure) throw error;
    } finally {
      if (canApplyVehicleUploadLoad(requestId, uploadsRequestId.current, vehicleId, selectedVehicleIdRef.current)) setUploadsLoading(false);
    }
  }, [selectedVehicleId]);

  const deleteSavedPhoto = async (vehicleId: string, photoId: string): Promise<boolean> => {
    const busyKey = `${vehicleId}:${photoId}`;
    if (photoDeleteBusyRef.current.has(busyKey)) return false;

    photoDeleteBusyRef.current.add(busyKey);
    setDeletingPhotoIds((current) => new Set(current).add(busyKey));
    try {
      await deleteVehiclePhoto(vehicleId, photoId);
      if (selectedVehicleIdRef.current !== vehicleId) return true;

      setPhotos((current) => current.filter((photo) => photo.id !== photoId));
      try {
        await loadUploads(vehicleId, true);
      } catch (error) {
        if (selectedVehicleIdRef.current === vehicleId) {
          setPhotoGalleryWarning(`Photo deleted, but the latest photo list could not be refreshed. ${humanizeApiError(error, "Try refreshing this vehicle before making another change.")}`);
        }
      }
      message.success("Website photo deleted.");
      return true;
    } catch (error) {
      if (selectedVehicleIdRef.current === vehicleId) {
        setPhotoDeleteError(humanizeApiError(error, "Unable to delete the saved vehicle photo."));
      }
      return false;
    } finally {
      photoDeleteBusyRef.current.delete(busyKey);
      setDeletingPhotoIds((current) => {
        const next = new Set(current);
        next.delete(busyKey);
        return next;
      });
    }
  };

  const confirmDeletePhoto = (photo: VehiclePhoto) => {
    const vehicleId = selectedVehicleIdRef.current;
    const photoId = photo.id;
    const busyKey = `${vehicleId}:${photoId}`;
    if (!vehicleId || photoDeleteBusyRef.current.has(busyKey)) return;

    setPhotoDeleteError(null);
    setPhotoDeleteConfirmation({ vehicleId, photo });
  };

  useEffect(() => {
    if (!uploadVehicleId && vehicles[0]?.id) {
      setUploadVehicleId(vehicles[0].id);
    }
  }, [uploadVehicleId, vehicles]);

  useEffect(() => {
    if (!editVehicleId && vehicles[0]?.id) {
      setEditVehicleId(vehicles[0].id);
    }
  }, [editVehicleId, vehicles]);

  useEffect(() => {
    if (!editPurchaseInvoiceId && purchaseInvoices[0]?.id) {
      setEditPurchaseInvoiceId(purchaseInvoices[0].id);
    }
  }, [editPurchaseInvoiceId, purchaseInvoices]);

  useEffect(() => {
    if (!editCustomerId && customers[0]?.id) {
      setEditCustomerId(customers[0].id);
    }
  }, [editCustomerId, customers]);

  useEffect(() => {
    if (!editOwnerId && owners[0]?.id) {
      setEditOwnerId(owners[0].id);
    }
  }, [editOwnerId, owners]);

  useEffect(() => {
    if (mobileVehiclePage !== clampedMobileVehiclePage) {
      setMobileVehiclePage(clampedMobileVehiclePage);
    }
  }, [clampedMobileVehiclePage, mobileVehiclePage]);

  useEffect(() => {
    void loadUploads();
  }, [loadUploads]);

  const customerLinkFor = (customerId?: string) => {
    const customer = customerId ? customers.find((item) => item.id === customerId) : undefined;
    const customerPath = vehicleCustomerPath(customerId, customers);
    if (!customer || !customerPath) return contactFor(customers, customerId);
    return (
      <Typography.Link href={customerPath} onClick={(event) => { event.preventDefault(); onOpenCustomer(customer.id); }}>
        {contactFor(customers, customer.id)}
      </Typography.Link>
    );
  };

  const columns: ColumnsType<Vehicle> = [
    {
      title: "Plate / 车牌",
      dataIndex: "plateNumber",
      sorter: (a, b) => a.plateNumber.localeCompare(b.plateNumber),
      filters: textFilters(vehicles.map((vehicle) => vehicle.plateNumber)),
      filterSearch: true,
      onFilter: (value, row) => row.plateNumber === value
    },
    {
      title: "Vehicle / 车辆",
      render: (_, row) => vehicleName(row),
      sorter: (a, b) => vehicleName(a).localeCompare(vehicleName(b)),
      filters: textFilters(vehicles.map(vehicleName)),
      filterSearch: true,
      onFilter: (value, row) => vehicleName(row) === value
    },
    {
      title: "Customer / 客户",
      dataIndex: "customerId",
      render: (customerId) => customerLinkFor(customerId),
      filters: textFilters(vehicles.map((vehicle) => contactFor(customers, vehicle.customerId))),
      filterSearch: true,
      onFilter: (value, row) => contactFor(customers, row.customerId) === value
    },
    {
      title: "Owner / 原车主",
      dataIndex: "ownerId",
      render: (ownerId) => contactFor(owners, ownerId),
      filters: textFilters(vehicles.map((vehicle) => contactFor(owners, vehicle.ownerId))),
      filterSearch: true,
      onFilter: (value, row) => contactFor(owners, row.ownerId) === value
    },
    {
      title: "Outstation Pickup / 外地收车",
      hidden: !canApproveVehicles,
      render: (_, row) => row.outstationPickupScheduledAt || row.outstationPickupAllowance || row.outstationPickupBookingSlip
        ? (
          <Space direction="vertical" size={0}>
            <span>{row.outstationPickupScheduledAt ? String(row.outstationPickupScheduledAt).replace("T", " ").slice(0, 16) : "No schedule"}</span>
            <span>{formatMoney(row.outstationPickupAllowance ?? 0)} / {row.outstationPickupBookingSlip || "No slip"}</span>
          </Space>
        )
        : "-"
    },
    {
      title: "Status / 状态",
      dataIndex: "status",
      filters: ["Available", "LoanProcessing", "Sold"].map((value) => ({ text: value, value })),
      onFilter: (value, row) => row.status === value,
      render: (status: Vehicle["status"]) => <Tag color={vehicleStatusColor[status]}>{status}</Tag>
    },
    { title: "Contra Range / Contra 价格", dataIndex: "contraRangePrice", render: (value) => formatMoney(Number(value ?? 0)) },
    { title: shortformLabel("UCD Status", "Used car department status tracking"), dataIndex: "ucdStatus", render: (value) => value || "-" },
    {
      title: "Public / 网站",
      dataIndex: "isPublic",
      filters: [{ text: "Visible", value: true }, { text: "Hidden", value: false }],
      onFilter: (value, row) => row.isPublic === value,
      render: (value) => <Badge status={value ? "success" : "default"} text={value ? "Visible" : "Hidden"} />
    },
    { title: "Selling / 售价", dataIndex: "sellingPrice", sorter: (a, b) => a.sellingPrice - b.sellingPrice, render: (value) => formatMoney(value) },
    {
      title: "Action / 操作",
      fixed: "right",
      width: 360,
      render: (_, row) => renderVehicleActions(row)
    }
  ];
  const invoiceCountForVehicle = (vehicleId: string) => purchaseInvoices.filter((invoice) => invoice.vehicleId === vehicleId).length;
  const activeLeadCountForVehicle = (vehicleId: string) => leads.filter((lead) => lead.vehicleId === vehicleId && lead.status !== "Closed").length;

  const operationIntakeColumns: ColumnsType<Vehicle> = [
    {
      title: "Plate / 车牌",
      dataIndex: "plateNumber",
      fixed: "left",
      width: 130,
      sorter: (a, b) => a.plateNumber.localeCompare(b.plateNumber),
      filters: textFilters(vehicles.map((vehicle) => vehicle.plateNumber)),
      filterSearch: true,
      onFilter: (value, row) => row.plateNumber === value
    },
    {
      title: "Vehicle / 车辆",
      width: 180,
      render: (_, row) => vehicleName(row),
      sorter: (a, b) => vehicleName(a).localeCompare(vehicleName(b)),
      filters: textFilters(vehicles.map(vehicleName)),
      filterSearch: true,
      onFilter: (value, row) => vehicleName(row) === value
    },
    {
      title: "Stock Owner / 库存方",
      dataIndex: "stockOwner",
      width: 130,
      filters: textFilters(vehicles.map((vehicle) => vehicle.stockOwner)),
      onFilter: (value, row) => row.stockOwner === value,
      render: (value: Vehicle["stockOwner"]) => <Tag color={value === "YSHeng" ? "green" : "blue"}>{value}</Tag>
    },
    {
      title: "Owner / 原车主",
      dataIndex: "ownerId",
      width: 190,
      render: (ownerId) => contactFor(owners, ownerId),
      filters: textFilters(vehicles.map((vehicle) => contactFor(owners, vehicle.ownerId))),
      filterSearch: true,
      onFilter: (value, row) => contactFor(owners, row.ownerId) === value
    },
    {
      title: "Buyer / 买家",
      dataIndex: "customerId",
      width: 180,
      render: (customerId) => customerLinkFor(customerId),
      filters: textFilters(vehicles.map((vehicle) => contactFor(customers, vehicle.customerId))),
      filterSearch: true,
      onFilter: (value, row) => contactFor(customers, row.customerId) === value
    },
    {
      title: "Real Purchase / 真实收车价",
      hidden: !canApproveVehicles,
      dataIndex: "purchasePrice",
      width: 130,
      sorter: (a, b) => a.purchasePrice - b.purchasePrice,
      render: (value) => formatMoney(Number(value ?? 0))
    },
    {
      title: "Modified Cost / 修改成本",
      hidden: !canApproveVehicles,
      width: 140,
      sorter: (a, b) => effectivePurchaseCost(a) - effectivePurchaseCost(b),
      render: (_, row) => formatMoney(effectivePurchaseCost(row))
    },
    {
      title: "Repair Cost / 整备费用",
      hidden: !canApproveVehicles,
      width: 130,
      sorter: (a, b) => repairCostFor(a) - repairCostFor(b),
      render: (_, row) => formatMoney(repairCostFor(row))
    },
    {
      title: "Selling / 售价",
      dataIndex: "sellingPrice",
      width: 130,
      sorter: (a, b) => a.sellingPrice - b.sellingPrice,
      render: (value) => formatMoney(Number(value ?? 0))
    },
    {
      title: "Est. Profit / 预估利润",
      hidden: !canApproveVehicles,
      width: 140,
      sorter: (a, b) => profitFor(a) - profitFor(b),
      render: (_, row) => formatMoney(profitFor(row))
    },
    {
      title: "Invoice / 发票",
      width: 120,
      filters: [{ text: "Linked", value: "linked" }, { text: "Missing", value: "missing" }],
      onFilter: (value, row) => value === "linked" ? invoiceCountForVehicle(row.id) > 0 : invoiceCountForVehicle(row.id) === 0,
      render: (_, row) => {
        const count = invoiceCountForVehicle(row.id);
        return <Badge status={count > 0 ? "success" : "warning"} text={count > 0 ? `${count} linked` : "Missing"} />;
      }
    },
    {
      title: "Active Enquiries / 活跃询盘",
      width: 120,
      sorter: (a, b) => activeLeadCountForVehicle(a.id) - activeLeadCountForVehicle(b.id),
      render: (_, row) => {
        const count = activeLeadCountForVehicle(row.id);
        return <Tag color={count > 0 ? "green" : "default"}>{count}</Tag>;
      }
    },
    {
      title: "Status / 状态",
      dataIndex: "status",
      width: 150,
      filters: ["Available", "LoanProcessing", "Sold"].map((value) => ({ text: value, value })),
      onFilter: (value, row) => row.status === value,
      render: (_, row) => (
        <Space direction="vertical" size={2}>
          <Tag color={vehicleStatusColor[row.status]}>{vehicleStatusLabel[row.status]}</Tag>
          <Badge status={row.bossConfirmed ? "success" : "warning"} text={row.bossConfirmed ? "Approved" : "Approval pending"} />
          <Badge status={row.isPublic ? "success" : "default"} text={row.isPublic ? "Website visible" : "Website hidden"} />
          <span>{row.ucdStatus ? `UCD: ${row.ucdStatus}` : "UCD not tracked"}</span>
        </Space>
      )
    },
    {
      title: "Outstation / 外地",
      hidden: !canApproveVehicles,
      width: 210,
      filters: [{ text: "Scheduled", value: "scheduled" }, { text: "None", value: "none" }],
      onFilter: (value, row) => value === "scheduled" ? hasOutstationPickup(row) : !hasOutstationPickup(row),
      render: (_, row) => hasOutstationPickup(row)
        ? (
          <Space direction="vertical" size={0}>
            <span>{row.outstationPickupScheduledAt ? String(row.outstationPickupScheduledAt).replace("T", " ").slice(0, 16) : "No schedule"}</span>
            <span>{formatMoney(row.outstationPickupAllowance ?? 0)} / {row.outstationPickupBookingSlip || "No slip"}</span>
          </Space>
        )
        : "-"
    },
    {
      title: "Action / 操作",
      fixed: "right",
      width: 360,
      render: (_, row) => renderVehicleActions(row)
    }
  ];

  const compactOperationIntakeColumns: ProColumns<Vehicle>[] = [
    {
      title: "Plate & intake / 车牌与入库日期", dataIndex: "plateNumber", width: 240,
      sorter: (a, b) => -compareVehicleIntakeDates(a.intakeDate, b.intakeDate, a.intakeAt, b.intakeAt), defaultSortOrder: "descend",
      render: (_, row) => <Space direction="vertical" size={0}>
        <Button type="link" onClick={(event) => { event.stopPropagation(); openVehicleDetails(row.id); }}>{row.plateNumber}</Button>
        <Typography.Text type="secondary">{formatVehicleIntakeTimestamp(row.intakeAt, row.intakeDate)}</Typography.Text>
      </Space>
    },
    {
      title: "Real Purchase / 真实收车价", hideInTable: !canApproveVehicles, dataIndex: "purchasePrice", width: 160,
      sorter: (a, b) => a.purchasePrice - b.purchasePrice,
      render: (_, row) => row.purchasePrice > 0 ? formatMoney(row.purchasePrice) : <Tag color="warning">Not filled / 未填写</Tag>
    },
    {
      title: "Selling / 售价", dataIndex: "sellingPrice", width: 140,
      sorter: (a, b) => a.sellingPrice - b.sellingPrice,
      render: (_, row) => formatMoney(row.sellingPrice)
    },
    {
      title: "Status / 状态", dataIndex: "status", width: 150, valueType: "select",
      valueEnum: { Available: "Available", LoanProcessing: "Loan processing", Sold: "Sold" },
      render: (_, row) => <Tag color={vehicleStatusColor[row.status]}>{vehicleStatusLabel[row.status]}</Tag>
    },
    { title: "Action / 操作", fixed: "right", width: 220, render: (_, row) => renderVehicleActions(row) }
  ];

  const documentColumns: ColumnsType<VehicleDocument> = [
    { title: "Uploaded / 日期时间", dataIndex: "uploadedAt", render: (value) => formatDocumentTimestamp(value) },
    {
      title: "Type / 类型",
      dataIndex: "category",
      filters: textFilters(documents.map((document) => document.category)),
      onFilter: (value, row) => row.category === value
    },
    {
      title: "File / 文件",
      dataIndex: "fileName",
      filters: textFilters(documents.map((document) => document.fileName)),
      filterSearch: true,
      onFilter: (value, row) => row.fileName === value
    },
    {
      title: "Uploaded By / 上传者",
      dataIndex: "uploadedBy",
      filters: textFilters(documents.map((document) => document.uploadedBy || "System")),
      filterSearch: true,
      onFilter: (value, row) => (row.uploadedBy || "System") === value,
      render: (value) => value || "-"
    },
    {
      title: "Ownership / 归属",
      render: (_, row) => documentOwnershipLabel(row, customers, owners)
    },
    { title: "Checksum / 校验", dataIndex: "checksum", render: (value) => value ? `${String(value).slice(0, 12)}...` : "-" },
    {
      title: "Actions / 操作",
      render: (_, row) => (
        <DocumentPreviewButton
          fileName={row.fileName}
          mimeType={row.mimeType}
          downloadUrl={vehicleDocumentContentUrl(selectedVehicleId, row.id)}
          loadContent={() => getVehicleDocumentContent(selectedVehicleId, row.id)}
        />
      )
    }
  ];
  const ocrColumns: ColumnsType<VehicleOcrJob> = [
    { title: "Captured / 日期时间", dataIndex: "createdAt", render: (value) => formatDocumentTimestamp(value) },
    { title: "Type / 类型", dataIndex: "category", render: (value) => <Tag>{value}</Tag> },
    { title: "File / 文件", render: (_, row) => row.document?.fileName ?? "-" },
    { title: "Ownership / 归属", render: (_, row) => documentOwnershipLabel(row.document, customers, owners) },
    { title: "Plate / 车牌", render: (_, row) => ocrField(row, "plateNumber") || "-" },
    { title: "Invoice / Receipt", render: (_, row) => ocrField(row, "invoiceNumber") || ocrField(row, "receiptNumber") || "-" },
    { title: "Amount / 金额", render: (_, row) => ocrAmount(row) },
    { title: "Bank", render: (_, row) => ocrField(row, "bankName") || "-" },
    {
      title: "Confidence",
      width: 120,
      render: (_, row) => (
        <Tag color={(row.result?.confidence ?? 0) >= 0.75 ? "green" : "orange"}>
          {Math.round((row.result?.confidence ?? 0) * 100)}%
        </Tag>
      )
    },
    {
      title: "Status / 状态",
      render: (_, row) => (
        <Space wrap size={4}>
          <Tag color={row.status === "NeedsReview" ? "blue" : row.status === "Failed" ? "red" : "orange"}>{row.status}</Tag>
          {row.warnings?.length ? <Tooltip title={row.warnings.join(" ")}><Tag color="orange">Warning</Tag></Tooltip> : null}
        </Space>
      )
    }
  ];
  const photoColumns: ColumnsType<VehiclePhoto> = [
    { title: "Uploaded / 日期时间", dataIndex: "uploadedAt", render: (value) => formatDocumentTimestamp(value) },
    {
      title: "File / 文件",
      dataIndex: "fileName",
      filters: textFilters(photos.map((photo) => photo.fileName)),
      filterSearch: true,
      onFilter: (value, row) => row.fileName === value
    },
    {
      title: "MIME",
      dataIndex: "mimeType",
      filters: textFilters(photos.map((photo) => photo.mimeType)),
      onFilter: (value, row) => row.mimeType === value
    },
    {
      title: "Uploaded By / 上传者",
      dataIndex: "uploadedBy",
      filters: textFilters(photos.map((photo) => photo.uploadedBy || "System")),
      filterSearch: true,
      onFilter: (value, row) => (row.uploadedBy || "System") === value,
      render: (value) => value || "-"
    },
    { title: "Checksum / 校验", dataIndex: "checksum", render: (value) => value ? `${String(value).slice(0, 12)}...` : "-" },
    {
      title: "Preview / 预览",
      render: (_, row) => (
        <Button
          size="small"
          icon={<DownloadOutlined />}
          href={vehiclePhotoContentUrl(selectedVehicleId, row.id)}
          target="_blank"
        >
          Open
        </Button>
      )
    }
  ];

  const selectedDocumentHistory = vehicleDocumentsForOwnership(documents, documentOwnershipTab, documentCategory);
  const documentMobileCards = (
    <div className="mobileRecordList vehicleDocumentMobileList">
      {selectedDocumentHistory.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No documents of this type uploaded yet" />}
      {selectedDocumentHistory.map((document) => (
        <article className="mobileRecordCard" key={document.id}>
          <div className="mobileRecordHeader">
            <div>
              <Typography.Text className="mobileRecordEyebrow">Document</Typography.Text>
              <Typography.Title level={5}>{document.fileName}</Typography.Title>
            </div>
            <Tag>{document.category}</Tag>
          </div>
          <div className="mobileRecordGrid">
            <div><span>Uploaded / 上传时间</span><strong>{formatDocumentTimestamp(document.uploadedAt)}</strong></div>
            <div><span>Uploaded By</span><strong>{document.uploadedBy || "System"}</strong></div>
            <div><span>Ownership / 归属</span><strong>{documentOwnershipLabel(document, customers, owners)}</strong></div>
          </div>
          <div className="mobileRecordSection">
            <Typography.Text className="mobileRecordLabel">Checksum</Typography.Text>
            <div className="mobileRecordTextBlock"><span>{document.checksum ? `${String(document.checksum).slice(0, 18)}...` : "-"}</span></div>
          </div>
          <div className="mobileRecordFooter">
            <DocumentPreviewButton
              fileName={document.fileName}
              mimeType={document.mimeType}
              downloadUrl={vehicleDocumentContentUrl(selectedVehicleId, document.id)}
              loadContent={() => getVehicleDocumentContent(selectedVehicleId, document.id)}
              previewLabel="Preview document"
            />
          </div>
        </article>
      ))}
    </div>
  );
  const ocrMobileCards = (
    <div className="mobileRecordList vehicleOcrMobileList">
      {receiptInvoiceOcrJobs.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No captured receipt or invoice data yet" />}
      {receiptInvoiceOcrJobs.map((job) => (
        <article className="mobileRecordCard" key={job.id}>
          <div className="mobileRecordHeader">
            <div>
              <Typography.Text className="mobileRecordEyebrow">Captured Data</Typography.Text>
              <Typography.Title level={5}>{job.document?.fileName ?? job.category}</Typography.Title>
            </div>
            <Tag>{job.category}</Tag>
          </div>
          <div className="mobileRecordGrid">
            <div><span>Ownership / 归属</span><strong>{documentOwnershipLabel(job.document, customers, owners)}</strong></div>
            <div><span>Plate</span><strong>{ocrField(job, "plateNumber") || "-"}</strong></div>
            <div><span>Invoice / Receipt</span><strong>{ocrField(job, "invoiceNumber") || ocrField(job, "receiptNumber") || "-"}</strong></div>
            <div><span>Amount</span><strong>{ocrAmount(job)}</strong></div>
            <div><span>Confidence</span><strong>{Math.round((job.result?.confidence ?? 0) * 100)}%</strong></div>
          </div>
          <div className="mobileRecordSection">
            <Typography.Text className="mobileRecordLabel">Raw Text</Typography.Text>
            <div className="mobileRecordTextBlock"><span>{job.result?.rawText || "-"}</span></div>
          </div>
          <div className="mobileRecordFooter">
            <Space wrap size={6}>
              <Tag color={job.status === "NeedsReview" ? "blue" : job.status === "Failed" ? "red" : "orange"}>{job.status}</Tag>
              {job.warnings?.length ? <Tag color="orange">Warning</Tag> : null}
            </Space>
          </div>
        </article>
      ))}
    </div>
  );
  const customerColumns: ColumnsType<Customer> = [
    { title: "Name / 姓名", dataIndex: "name" },
    { title: "Phone / 电话", dataIndex: "phone" },
    { title: shortformLabel("IC", "Identity card number"), dataIndex: "icNumber", render: (value) => value || "-" },
    { title: "TIN", dataIndex: "tinNumber", render: (value) => value || "-" },
    { title: "Email", dataIndex: "email", render: (value) => value || "-" },
    { title: "Address / 地址", dataIndex: "address", render: (value) => value || "-" },
    { title: "Notes / 备注", dataIndex: "notes", render: (value) => value || "-" },
    { title: "Action", fixed: "right", width: 120, render: (_, row) => <Space className="tableActionGroup" wrap size={6}><Button size="small" type="primary" onClick={() => selectCustomer(row.id)}>Details</Button></Space> }
  ];
  const ownerColumns: ColumnsType<Owner> = [
    { title: "Owner / 原车主", dataIndex: "name" },
    { title: "Phone / 电话", dataIndex: "phone" },
    { title: shortformLabel("IC", "Identity card number"), dataIndex: "icNumber", render: (value) => value || "-" },
    { title: "TIN", dataIndex: "tinNumber", render: (value) => value || "-" },
    { title: "Action", fixed: "right", width: 120, render: (_, row) => <Space className="tableActionGroup" wrap size={6}><Button size="small" type="primary" onClick={() => selectOwner(row.id)}>Details</Button></Space> }
  ];
  const purchaseInvoiceColumns: ColumnsType<PurchaseInvoice> = [
    { title: "Car Plate", dataIndex: "vehicleId", width: 110, render: (vehicleId) => plateFor(vehicles, vehicleId) },
    { title: "Invoice", dataIndex: "invoiceNumber", width: 190 },
    { title: "Source", dataIndex: "sourceType", width: 130, render: (value) => value === "OwnerAcquisition" ? <Tag color="blue">Previous owner</Tag> : <Tag>Legacy supplier</Tag> },
    { title: "SBI", width: 180, render: (_, row) => row.currentRevision ? `${row.currentRevision.sellerType === "Company" ? "Company" : "Private"} · ${row.currentRevision.sellerName}` : "Legacy supplier" },
    { title: "Version", width: 80, render: (_, row) => row.sourceType === "OwnerAcquisition" ? `V${row.currentRevisionNumber ?? row.currentRevision?.revisionNumber ?? 1}` : "Legacy" },
    { title: "Invoice Date", dataIndex: "invoiceDate", width: 120, render: (value) => value || "-" },
    { title: "Finance", dataIndex: "accountingStatus", width: 175, render: (value) => <Tag color={value === "FinanceConfirmed" ? "green" : "gold"}>{value === "FinanceConfirmed" ? "Finance confirmed" : "Pending Finance review"}</Tag> },
    { title: "AutoCount", width: 140, render: (_, row) => row.autoCountKeyed ? <Tag color="green">Keyed</Tag> : <Tag>Not keyed</Tag> },
    { title: "Amount", dataIndex: "amount", width: 140, align: "right", render: (value) => <span className="purchaseInvoiceAmount">{formatMoney(value)}</span> },
    { title: "Action", fixed: "right", width: 120, render: (_, row) => <Space className="tableActionGroup" wrap size={6}><Button size="small" type="primary" onClick={() => selectPurchaseInvoice(row.id)}>Details</Button></Space> }
  ];
  const captureVehicleIntakeStep = async (values: VehicleIntakeDraft) => {
    setVehicleCreateError(null);
    setVehicleIntakeDraft((current) => ({ ...current, ...values }));
    return true;
  };
  const closeVehicleCreate = (force = false) => {
    const hasUnsavedIntake = Object.keys(vehicleIntakeDraft).length > 0 || Boolean(sellerNricFile || sellerVocFile || pendingOwnerDraft);
    if (!force && hasUnsavedIntake) {
      Modal.confirm({ centered: true, width: dialogWidths.compact,
        title: "Discard vehicle intake?",
        content: "You have entered vehicle intake details that have not been saved. Close this window and discard them?",
        okText: "Discard",
        okButtonProps: { danger: true },
        cancelText: "Keep editing",
        onOk: () => closeVehicleCreate(true)
      });
      return;
    }
    sellerIdentityRequestId.current += 1;
    vehicleCreateSavingRef.current = false;
    setVehicleCreateOpen(false);
    setVehicleIntakeDraft({});
    setCreateChargeDocuments({});
    setVehicleCreateError(null);
    setSellerIdentityPreview(null);
    setSellerIdentityReviewOpen(false);
    setSellerIdentityBusy(false);
    setSellerIdentityManualEntry(false);
    setSellerNricFile(null);
    setSellerVocFile(null);
    setSettlementEvidenceFile(null);
    setPendingOwnerDraft(null);
    sellerIdentityReviewForm.resetFields();
  };

  const submitVehicleIntake = async (values: VehicleIntakeDraft) => {
    if (vehicleCreateSavingRef.current) return false;

    setVehicleCreateError(null);
    if (!values.ownerId) {
      setVehicleCreateError("Select or confirm the previous owner before creating the vehicle.");
      return false;
    }
    const dealerPurchase = ["Carsome", "Carro", "KSA"].includes(values.purchaseSource ?? "");
    if (pendingOwnerDraft && !dealerPurchase && (!sellerNricFile || !sellerIdentityConfirmed)) {
      setVehicleCreateError("Attach the previous owner NRIC and confirm the owner details before creating a new owner.");
      return false;
    }

    if (hasDealerFeeFields(values.purchaseSource) && chargeFields.some((field) => Number(values[field.amount] ?? 0) > 0 && !createChargeDocuments[field.document])) {
      setVehicleCreateError("Attach an original document for each positive dealer charge or discount.");
      return false;
    }
    const vehicleId = newId();
    const vehicle = vehicleFromCreateIntakeValues(values, canApproveVehicles, vehicleId);
    const blockReason = vehicleCreateIntakeBlockReason(vehicle, vehicles);
    if (blockReason) {
      setVehicleCreateError(blockReason);
      return false;
    }

    vehicleCreateSavingRef.current = true;
    setVehicleCreateSaving(true);
    try {
      const settlement = canPrepareSettlement ? settlementFromVehicleIntakeValues(values, vehicleId, newId()) : undefined;
      if (settlement?.hasDebt === false && !settlementEvidenceFile) throw new Error("Upload the no-debt supporting document before creating this vehicle.");
      const chargeFiles = Object.fromEntries(chargeFields.filter((field) => Number(vehicle[field.amount] ?? 0) > 0 && createChargeDocuments[field.document] instanceof File).map((field) => [field.document, createChargeDocuments[field.document]])) as DealerChargeDocumentFiles;
      await onCreate(vehicle, settlement, pendingOwnerDraft ?? undefined, sellerNricFile ?? undefined, sellerVocFile ?? undefined, settlementEvidenceFile ?? undefined, chargeFiles);
      closeVehicleCreate(true);
      return true;
    } catch (error) {
      setVehicleCreateError(humanizeApiError(error, "Unable to create the vehicle. Please try again."));
      return false;
    } finally {
      vehicleCreateSavingRef.current = false;
      setVehicleCreateSaving(false);
    }
  };

  const clearPreviousOwnerIdentity = () => {
    sellerIdentityRequestId.current += 1;
    vehicleCreateFormRef.current?.setFieldValue("ownerId", undefined);
    setVehicleIntakeDraft((current) => ({ ...current, ownerId: undefined }));
    setPendingOwnerDraft(null);
    setSellerIdentityPreview(null);
    setSellerIdentityReviewOpen(false);
    setSellerIdentityManualEntry(false);
    setSellerNricFile(null);
    sellerIdentityReviewForm.resetFields();
  };

  const openManualSellerIdentityEntry = () => {
    setSellerIdentityManualEntry(true);
    if (!sellerIdentityPreview) {
      setSellerNricFile(null);
      setPendingOwnerDraft(null);
      sellerIdentityReviewForm.resetFields();
    }
    setSellerIdentityReviewOpen(true);
  };

  const selectSellerIdentityOwner = (owner: Owner) => {
    setPendingOwnerDraft(null);
    setSellerIdentityPreview((current) => current ? { ...current, existingOwner: owner } : current);
    vehicleCreateFormRef.current?.setFieldValue("ownerId", owner.id);
    setVehicleIntakeDraft((current) => ({ ...current, ownerId: owner.id }));
    setSellerIdentityReviewOpen(false);
    setSellerIdentityManualEntry(false);
    message.success("Existing previous owner selected.");
  };

  const handleSellerIdentityUpload = async (option: UploadRequestOption) => {
    const file = option.file as File;
    if (!isOcrImageMimeType(file.type)) {
      const error = new Error("Use a JPG, PNG, or WebP image for NRIC checking.");
      option.onError?.(error);
      message.error(error.message);
      return;
    }

    const requestId = ++sellerIdentityRequestId.current;
    setPendingOwnerDraft(null);
    vehicleCreateFormRef.current?.setFieldValue("ownerId", undefined);
    setVehicleIntakeDraft((current) => ({ ...current, ownerId: undefined }));
    setSellerNricFile(null);
    setSellerIdentityPreview(null);
    setSellerIdentityReviewOpen(false);
    setSellerIdentityManualEntry(false);
    sellerIdentityReviewForm.resetFields();
    setSellerIdentityBusy(true);
    try {
      const preview = await previewOwnerIdentityCard(file);
      if (requestId !== sellerIdentityRequestId.current) return;
      const extracted = preview.result.fields;
      setSellerNricFile(file);
      setSellerIdentityPreview(preview);
      sellerIdentityReviewForm.setFieldsValue({
        name: extracted.customerName ?? extracted.name ?? undefined,
        icNumber: identityCardNumberWithoutSeparators(extracted.icNumber ?? undefined),
        address: identityCardAddress(extracted.address ?? undefined),
        phone: preview.existingOwner?.phone
      });
      setSellerIdentityReviewOpen(true);
      option.onSuccess?.({ ok: true });
    } catch (error) {
      if (requestId !== sellerIdentityRequestId.current) return;
      option.onError?.(error instanceof Error ? error : new Error("Unable to check this NRIC."));
      message.error(humanizeApiError(error, "Unable to check this NRIC. Please try a clearer photo."));
    } finally {
      if (requestId === sellerIdentityRequestId.current) setSellerIdentityBusy(false);
    }
  };

  const confirmNewOwnerFromIdentityCard = async (values: SellerIdentityReviewValues) => {
    const owner = ownerFromIdentityCardReview(values, pendingOwnerDraft?.id ?? newId());
    const blockReason = ownerCreateBlockReason(owner, owners);
    if (blockReason) {
      message.warning(blockReason);
      return;
    }

    setPendingOwnerDraft(owner);
    vehicleCreateFormRef.current?.setFieldValue("ownerId", owner.id);
    setVehicleIntakeDraft((current) => ({ ...current, ownerId: owner.id }));
    setSellerIdentityReviewOpen(false);
    setSellerIdentityManualEntry(false);
    message.success("New previous owner confirmed. The record will be created with the vehicle.");
  };
  const openStockExport = (format: "xlsx" | "pdf") => {
    setStockExportSource(undefined);
    setStockExportFormat(format);
  };
  const stockExportLabel = stockExportFormat === "pdf" ? "PDF" : "Excel";
  const downloadStockList = async () => {
    if (!stockExportFormat) return;
    setStockExporting(true);
    try {
      const blob = await exportStockList(stockExportSource, false, stockExportFormat);
      const objectUrl = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = objectUrl;
      link.download = `stock-list-${stockExportSource ?? "all"}.${stockExportFormat}`;
      link.click();
      URL.revokeObjectURL(objectUrl);
      setStockExportFormat(undefined);
      message.success(`Stock list ${stockExportLabel} downloaded.`);
    } catch (error) {
      message.error(humanizeApiError(error, `Stock list ${stockExportLabel} could not be downloaded.`));
    } finally {
      setStockExporting(false);
    }
  };
  return (
    <>
      {publicationModalContext}
      {canApproveVehicles && <Modal width={dialogWidths.form} mask={{ closable: false }} centered
        title={`Export stock ${stockExportLabel} / 导出库存 ${stockExportLabel}`}
        open={Boolean(stockExportFormat)}
        onCancel={() => { if (!stockExporting) setStockExportFormat(undefined); }}
        onOk={() => void downloadStockList()}
        confirmLoading={stockExporting}
        cancelButtonProps={{ disabled: stockExporting }}
        okText={`Export ${stockExportLabel} / 导出 ${stockExportLabel}`}
        cancelText="Cancel / 取消"
      >
        <Space direction="vertical" className="fullWidth">
          <span id="stock-export-source-label">Stock source to export / 选择导出的库存来源</span>
          <Select aria-labelledby="stock-export-source-label" style={{ width: "100%" }} disabled={stockExporting} allowClear placeholder="All sources / 所有来源" value={stockExportSource} onChange={setStockExportSource} options={[{ value: "Carsome", label: "Carsome (CAR)" }, { value: "Carro", label: "Carro (MY)" }, { value: "KSA", label: "KSA (KLG)" }, { value: "YSHeng", label: "YSHeng (YS)" }]} />
        </Space>
      </Modal>}
      <Space direction="vertical" size={16} className="fullWidth vehiclesPage">
      <ProCard
        title="Vehicle Inventory / 车辆库存"
        extra={<Space wrap>
          <Tag color="green">{vehicles.length} vehicles</Tag>
          {canApproveVehicles && <>
            <Button onClick={() => openStockExport("xlsx")}>Export stock Excel / 导出库存 Excel</Button>
            <Button onClick={() => openStockExport("pdf")}>Export stock PDF / 导出库存 PDF</Button>
          </>}
          <Button type="primary" onClick={() => {
            setVehicleIntakeDraft({});
            setVehicleCreateError(null);
            setVehicleCreateOpen(true);
          }}>New Vehicle</Button>
        </Space>}
      >
        {dashboardFocus && <Alert
          className="sectionIntroAlert"
          type="info"
          showIcon
          message={dashboardFocus === "stock" ? "Dashboard focus: current stock" : dashboardFocus === "sold" ? `Dashboard focus: sold vehicles${dashboardAnalyticsPeriod?.from && dashboardAnalyticsPeriod.to ? ` from ${dashboardAnalyticsPeriod.from} to ${dashboardAnalyticsPeriod.to}` : ""}` : dashboardFocus === "fresh" ? "Dashboard focus: stock aged 0-30 days" : dashboardFocus === "watch" ? "Dashboard focus: stock aged 31-60 days" : dashboardFocus === "aging" ? "Dashboard focus: stock aged more than 60 days" : "Dashboard focus: vehicles ordered by estimated profit"}
          action={<Button size="small" onClick={onClearDashboardFocus}>Clear focus</Button>}
        />}
        <div className="vehicleSelectedSummary">
          {selectedVehicle ? (
            <>
              <div className="vehicleSelectedIdentity">
                <Typography.Text className="moduleEyebrow">Selected vehicle</Typography.Text>
                <Typography.Title level={4}>
                  {`${selectedVehicle.plateNumber} - ${selectedVehicle.year} ${selectedVehicle.make} ${selectedVehicle.model}`}
                </Typography.Title>
                <Space wrap>
                  <Tag color={vehicleStatusColor[selectedVehicle.status]}>{selectedWorkflow?.status}</Tag>
                  <Tag color={selectedWorkflow?.action === "none" ? "green" : "gold"}>Next: {selectedWorkflow?.nextLabel}</Tag>
                </Space>
              </div>
              <div className="vehicleSelectedFacts">
                <span>
                  <small>Management</small>
                  <strong>{selectedVehicle.bossConfirmed ? "Confirmed" : "Pending"}</strong>
                </span>
                <span>
                  <small>Website</small>
                  <strong>{selectedVehicle.isPublic ? "Visible" : "Hidden"}</strong>
                </span>
                <span>
                  <small>Active leads</small>
                  <strong>{selectedVehicleActiveLeads.length}</strong>
                </span>
                <span>
                  <small>Owner</small>
                  <strong>{selectedVehicle.ownerId ? "Linked" : "Missing"}</strong>
                </span>
                <span>
                  <small>Invoice</small>
                  <strong>{selectedVehicleInvoiceCount > 0 ? `${selectedVehicleInvoiceCount} linked` : "Missing"}</strong>
                </span>
                <span>
                  <small>Photos / Docs</small>
                  <strong>{selectedVehiclePhotoCount} / {selectedVehicleDocumentCount}</strong>
                </span>
                <span>
                  <small>Captured data</small>
                  <strong>{selectedVehicleCaptureCount}</strong>
                </span>
                <span>
                  <small>Outstation</small>
                  <strong>{selectedVehicleHasOutstationPickup ? "Scheduled" : "None"}</strong>
                </span>
                <span>
                  <small>Profit</small>
                  <strong>{formatMoney(selectedVehicleProfit)}</strong>
                </span>
              </div>
              {selectedApprovalGaps.length > 0 ? (
                <Alert
                  type="warning"
                  showIcon
                  message="Attention"
                  description={selectedApprovalGaps.join(" · ")}
                />
              ) : null}
            </>
          ) : (
            <Alert type="info" showIcon message="Select a vehicle row to view its workflow summary." />
          )}
        </div>
        <div className="vehicleOperationFilters pageFilterMobileOnly">
          <Input
            allowClear
            aria-label="Filter vehicles by plate"
            placeholder="Plate / 车牌"
            value={operationFilters.plate}
            onChange={(event) => updateOperationFilter("plate", event.target.value)}
          />
          <Select
            allowClear
            showSearch
            optionFilterProp="label"
            aria-label="Filter vehicles by make"
            placeholder="Make / 品牌"
            value={operationFilters.make}
            options={operationFilterOptions.make}
            onChange={(value) => updateOperationFilter("make", value)}
          />
          <Select
            allowClear
            showSearch
            optionFilterProp="label"
            aria-label="Filter vehicles by model"
            placeholder="Model / 车型"
            value={operationFilters.model}
            options={operationFilterOptions.model}
            onChange={(value) => updateOperationFilter("model", value)}
          />
          <Select
            allowClear
            showSearch
            optionFilterProp="label"
            aria-label="Filter vehicles by year"
            placeholder="Year / 年份"
            value={operationFilters.year}
            options={operationFilterOptions.year}
            onChange={(value) => updateOperationFilter("year", value)}
          />
          <Select
            allowClear
            aria-label="Filter vehicles by status"
            placeholder="All statuses"
            value={operationFilters.status}
            options={operationFilterOptions.status}
            onChange={(value) => updateOperationFilter("status", value as Vehicle["status"] | undefined)}
          />
          <div className="vehicleFilterMeta">
            <Tag color={filterActive ? "blue" : undefined}>
              {filterActive ? `${filteredVehicles.length} of ${dashboardFocusedVehicles.length} matching` : `${dashboardFocusedVehicles.length} vehicle${dashboardFocusedVehicles.length === 1 ? "" : "s"}`}
            </Tag>
            {filterActive && <Button size="small" onClick={() => { setOperationFilters({}); setMobileVehiclePage(1); }}>Clear filters</Button>}
          </div>
        </div>
        <div className="mobileRecordList">
          {filteredVehicles.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No vehicles match the current filters." />}
          {mobileVehicles.map((vehicle) => (
            <article className="mobileRecordCard vehicleMobileCard" key={vehicle.id}>
              <div className="mobileRecordHeader">
                <div>
                  <Typography.Text className="mobileRecordEyebrow">Plate & intake / 车牌与入库日期</Typography.Text>
                  <Button type="link" onClick={() => openVehicleDetails(vehicle.id)}>{vehicle.plateNumber}</Button>
                  <Typography.Paragraph type="secondary">{formatVehicleIntakeTimestamp(vehicle.intakeAt, vehicle.intakeDate)}</Typography.Paragraph>
                </div>
                <Tag color={vehicleStatusColor[vehicle.status]}>{vehicleStatusLabel[vehicle.status]}</Tag>
              </div>
              <div className="mobileRecordMeta">
                {canApproveVehicles && <span><small>Real Purchase / 真实收车价</small><strong>{vehicle.purchasePrice > 0 ? formatMoney(vehicle.purchasePrice) : "Not filled / 未填写"}</strong></span>}
                <span><small>Selling / 售价</small><strong>{formatMoney(vehicle.sellingPrice)}</strong></span>
              </div>
              <div className="mobileRecordFooter">{renderVehicleActions(vehicle)}</div>
            </article>
          ))}
          {filteredVehicles.length > 0 && (
            <Pagination
              current={clampedMobileVehiclePage}
              pageSize={mobileVehiclePageSize}
              total={filteredVehicles.length}
              showSizeChanger
              pageSizeOptions={[10, 20, 30, 50, 100]}
              onChange={(page, size) => { setMobileVehiclePage(page); setMobileVehiclePageSize(size); }}
            />
          )}
        </div>
        <ProConfigProvider intl={enUSIntl}>
        <OperationsProTable<Vehicle>
          className="desktopDataTable nativeSearchDesktopOnly"
          rowKey="id"
          columns={compactOperationIntakeColumns as ColumnsType<Vehicle>}
          dataSource={filteredVehicles}
          nativeSearch={{
            fields: [
              { name: "plate", label: "Plate", placeholder: "Plate number" },
              { name: "make", label: "Make", options: operationFilterOptions.make },
              { name: "model", label: "Model", options: operationFilterOptions.model },
              { name: "year", label: "Year", options: operationFilterOptions.year },
              { name: "status", label: "Status", options: operationFilterOptions.status },
              { name: "publicState", label: "Website", options: operationFilterOptions.publicState },
              { name: "approval", label: "Approval", options: operationFilterOptions.approval },
              { name: "ownerLink", label: "Owner", options: operationFilterOptions.ownerLink },
              { name: "customerLink", label: "Customer", options: operationFilterOptions.customerLink },
              { name: "invoiceLink", label: "Invoice", options: operationFilterOptions.invoiceLink },
              { name: "outstationPickup", label: "Outstation pickup", options: operationFilterOptions.outstationPickup },
              { name: "leadActivity", label: "Lead activity", options: operationFilterOptions.leadActivity }
            ],
            values: {
              plate: operationFilters.plate,
              make: operationFilters.make,
              model: operationFilters.model,
              year: operationFilters.year,
              status: operationFilters.status,
              publicState: operationFilters.publicState,
              approval: operationFilters.approval,
              ownerLink: operationFilters.ownerLink,
              customerLink: operationFilters.customerLink,
              invoiceLink: operationFilters.invoiceLink,
              outstationPickup: operationFilters.outstationPickup,
              leadActivity: operationFilters.leadActivity
            },
            onSubmit: (values) => {
              setOperationFilters({
                plate: String(values.plate ?? ""),
                make: values.make ? String(values.make) : undefined,
                model: values.model ? String(values.model) : undefined,
                year: values.year ? Number(values.year) : undefined,
                status: values.status as OperationIntakeVehicleFilters["status"],
                publicState: values.publicState as OperationIntakeVehicleFilters["publicState"],
                approval: values.approval as OperationIntakeVehicleFilters["approval"],
                ownerLink: values.ownerLink as OperationIntakeVehicleFilters["ownerLink"],
                customerLink: values.customerLink as OperationIntakeVehicleFilters["customerLink"],
                invoiceLink: values.invoiceLink as OperationIntakeVehicleFilters["invoiceLink"],
                outstationPickup: values.outstationPickup as OperationIntakeVehicleFilters["outstationPickup"],
                leadActivity: values.leadActivity as OperationIntakeVehicleFilters["leadActivity"]
              });
              setMobileVehiclePage(1);
            },
            onReset: () => {
              setOperationFilters({});
              setMobileVehiclePage(1);
            }
          }}
          pagination={{ pageSize: mobileVehiclePageSize, showSizeChanger: true, pageSizeOptions: [10, 20, 30, 50, 100], current: clampedMobileVehiclePage, onChange: (page, size) => { setMobileVehiclePage(page); setMobileVehiclePageSize(size); } }}
          scroll={{ x: 900 }}
          rowClassName={(row) => row.id === selectedVehicle?.id ? "selectedVehicleRow" : ""}
          onRow={(row) => ({
            onClick: (event) => { if (!(event.target as HTMLElement).closest("button, a, input")) openVehicleDetails(row.id); }
          })}
          locale={{ emptyText: "No vehicles match the current filters." }}
        />
        </ProConfigProvider>
      </ProCard>
      <Modal centered
        mask={{ closable: false }}
        title={loanHandoffVehicle ? `Start Loan / 开始贷款 - ${loanHandoffVehicle.plateNumber}` : "Start Loan / 开始贷款"}
        width={dialogWidths.form}
        open={Boolean(loanHandoffVehicle)}
        onCancel={closeLoanHandoff}
        footer={null}
        destroyOnClose
        closable={!loanHandoffSubmitting}
        keyboard={!loanHandoffSubmitting}
        className="loanHandoffModal"
      >
        {loanHandoffVehicle ? (
          <Space direction="vertical" size={16} className="fullWidth">
            <Alert
              type={loanHandoffStep === "select-buyer" ? "warning" : "info"}
              showIcon
              message={loanHandoffStep === "select-buyer" ? "Select the confirmed buyer" : "Confirm the buyer and loan handoff"}
              description={loanHandoffStep === "select-buyer"
                ? "This vehicle does not have a buyer linked yet. Select the correct customer before starting the loan."
                : "Review the linked buyer before moving this vehicle from public stock into loan processing."}
            />
            <Descriptions size="small" bordered column={1}>
              <Descriptions.Item label="Vehicle / 车辆">{`${loanHandoffVehicle.plateNumber} - ${vehicleName(loanHandoffVehicle)}`}</Descriptions.Item>
              <Descriptions.Item label="Current status / 当前状态"><Tag color={vehicleStatusColor[loanHandoffVehicle.status]}>{loanHandoffVehicle.status}</Tag></Descriptions.Item>
              <Descriptions.Item label="Website / 网站"><Badge status={loanHandoffVehicle.isPublic ? "success" : "default"} text={loanHandoffVehicle.isPublic ? "Visible" : "Hidden"} /></Descriptions.Item>
            </Descriptions>
            <Form
              name="loanHandoff"
              form={loanHandoffForm}
              layout="vertical"
              onFinish={(values) => void submitLoanHandoff(values)}
            >
              <Form.Item
                name="customerId"
                label="Confirmed Buyer / 确认买家"
                tooltip={fieldTooltip(loanHandoffBuyerPolicy.locked ? "This is the vehicle's linked buyer. To use a different buyer after a rejected loan, close this dialog and update Customer in Vehicle Record first." : undefined, "Confirmed Buyer / 确认买家 guidance")}
                rules={[{ required: true, message: "Select the confirmed buyer before starting the loan." }]}
              >
                <Select
                  disabled={loanHandoffBuyerPolicy.locked}
                  showSearch
                  optionFilterProp="label"
                  placeholder="Select customer"
                  options={loanHandoffCustomerOptions.map((customer) => ({ value: customer.id, label: customerSelectLabel(customer) }))}
                  notFoundContent="No customers available"
                />
              </Form.Item>
              {customers.length === 0 ? (
                <Alert
                  type="warning"
                  showIcon
                  message="Create a customer first"
                  description="A customer record is required before a vehicle can enter the loan workflow."
                  action={<Button onClick={() => openCustomerCreateForLoan(loanHandoffVehicle.id)}>New Customer</Button>}
                />
              ) : null}
              {customers.length > 0 ? (
                <Button type="link" className="loanHandoffNewBuyer" onClick={() => openCustomerCreateForLoan(loanHandoffVehicle.id)}>
                  Create a new buyer instead
                </Button>
              ) : null}
              <div className="loanHandoffImpact">
                <Typography.Text strong>When confirmed / 确认后</Typography.Text>
                <ul>
                  <li>A pending loan record is created for this buyer if one does not already exist.</li>
                  <li>The vehicle status changes to Loan Processing.</li>
                  <li>The vehicle is hidden from the public website while the loan is active.</li>
                </ul>
              </div>
              <div className="loanHandoffActions">
                <Button onClick={closeLoanHandoff} disabled={loanHandoffSubmitting}>Cancel</Button>
                <Button type="primary" htmlType="submit" loading={loanHandoffSubmitting} disabled={customers.length === 0}>
                  Confirm & Start Loan
                </Button>
              </div>
            </Form>
          </Space>
        ) : null}
      </Modal>
      <BusinessDialog
        mask={{ closable: false }}
        title={selectedVehicle ? `Vehicle Details / 车辆详情 - ${selectedVehicle.plateNumber}` : "Vehicle Details / 车辆详情"}
        width={dialogWidths.data}
        open={vehicleDetailOpen}
        onClose={() => setVehicleDetailOpen(false)}
        destroyOnClose
        className="recordEditDrawer vehicleDetailDrawer"
      >
        <Tabs
          activeKey={vehicleDetailTab}
          onChange={setVehicleDetailTab}
          items={[
            { key: "overview", label: "Overview" },
            { key: "vehicle", label: "Vehicle details" },
            { key: "people", label: "Leads" },
            { key: "documents", label: "Documents & photos" }
          ]}
        />
        <div className="fullWidth vehicleDetailTabContent">
          <div hidden={vehicleDetailTab !== "overview"}>
            <Space direction="vertical" size={16} className="fullWidth">
          {selectedVehicle ? (
            <ProCard title="Vehicle Summary / 车辆摘要">
              <Descriptions size="small" column={{ xs: 1, md: 3 }}>
                <Descriptions.Item label="Car Plate / 车牌">{selectedVehicle.plateNumber}</Descriptions.Item>
                <Descriptions.Item label="Vehicle / 车辆">{vehicleName(selectedVehicle)}</Descriptions.Item>
                <Descriptions.Item label="Status / 状态"><Tag color={vehicleStatusColor[selectedVehicle.status]}>{selectedVehicle.status}</Tag></Descriptions.Item>
                <Descriptions.Item label="Chassis Number">{selectedVehicle.chassisNumber || "-"}</Descriptions.Item>
                <Descriptions.Item label="Engine Number">{selectedVehicle.engineNumber || "-"}</Descriptions.Item>
                <Descriptions.Item label="Customer / 客户">{selectedVehicleCustomer ? customerLinkFor(selectedVehicleCustomer.id) : "-"}</Descriptions.Item>
                <Descriptions.Item label="Sale type / 成交方式">{selectedVehicle.saleKind === "Cash" ? "Cash / 现金" : selectedVehicleHasActiveLoan ? "Loan case / 贷款个案" : "Not registered / 未登记"}</Descriptions.Item>
                <Descriptions.Item label="Owner / 原车主">{selectedVehicleOwner ? `${selectedVehicleOwner.name} / ${selectedVehicleOwner.phone}` : "-"}</Descriptions.Item>
                {canApproveVehicles ? <Descriptions.Item label="Estimated Profit / 预估利润">{formatMoney(selectedVehicleProfit)}</Descriptions.Item> : null}
              </Descriptions>
              {selectedVehicle.saleKind === "Cash" && selectedVehicleCustomer && canLinkBookingDeposit?.(selectedVehicle) && <VehicleBookingDepositLink vehicleId={selectedVehicle.id} />}
              {selectedVehicleCustomer && !selectedVehicleHasActiveLoan && selectedVehicle.saleKind !== "Cash" && selectedVehicle.status !== "Sold" && onRegisterCashSale ? <Button onClick={() => Modal.confirm({ title: "Register cash sale? / 登记现金交易？", content: `Confirm ${selectedVehicleCustomer.name} is buying ${selectedVehicle.plateNumber} without a loan.`, onOk: () => onRegisterCashSale(selectedVehicle) })}>Register cash sale / 登记现金交易</Button> : null}
            </ProCard>
          ) : null}
          {selectedVehicle ? (
            <ProCard title="Owner record / 原车主资料">
              {selectedVehicleOwner ? (
                <VehiclePartyDetails person={selectedVehicleOwner} showName />
              ) : (
                <Typography.Paragraph type="secondary">No owner linked / 尚未关联原车主</Typography.Paragraph>
              )}
              <Space wrap>
                <Button disabled={!selectedVehicleOwner} onClick={() => selectedVehicleOwner && selectOwner(selectedVehicleOwner.id)}>Edit Owner</Button>
                <Button onClick={() => openVehicleDetailsPersonCreate("owner")}>New Owner</Button>
              </Space>
            </ProCard>
          ) : null}
          {selectedVehicle ? (
            <ProCard
              title="Intake Checklist / 收车检查"
              extra={<Tag color={selectedApprovalGaps.length > 0 ? "gold" : "green"}>{selectedApprovalGaps.length > 0 ? `${selectedApprovalGaps.length} attention` : "Ready"}</Tag>}
            >
              <div className="vehicleIntakeChecklist">
                <IntakeChecklistCard className={selectedVehicle.ownerId ? "ready" : "attention"} actionLabel="Open owner / 查看原车主" onActivate={() => openIntakeChecklistDestination("owner")}>
                  <small>Owner handoff</small>
                  <strong>{selectedVehicleOwner ? selectedVehicleOwner.name : "Owner missing"}</strong>
                  <span>{selectedVehicleOwner ? selectedVehicleOwner.phone : "Link previous owner before intake is complete."}</span>
                </IntakeChecklistCard>
                <IntakeChecklistCard className={selectedVehicleInvoiceCount > 0 ? "ready" : "attention"} actionLabel="Open invoice / 查看收车发票" onActivate={() => openIntakeChecklistDestination("purchase-invoice")}>
                  <small>Purchase invoice</small>
                  <strong>{selectedVehicleInvoiceCount > 0 ? `${selectedVehicleInvoiceCount} linked` : "Missing"}</strong>
                  <span>{selectedVehicleInvoiceCount > 0 ? "Invoice is linked to this vehicle." : "Create or link the purchase invoice."}</span>
                </IntakeChecklistCard>
                <IntakeChecklistCard className={selectedVehicleDocumentCount > 0 ? "ready" : "attention"} actionLabel="Open documents" onActivate={() => openVehicleAssets("documents")}>
                  <small>Documents</small>
                  <strong>{selectedVehicleDocumentCount}</strong>
                  <span>{selectedVehicleDocumentCount > 0 ? "Documents uploaded." : "Upload VOC, AP, or intake documents when available."}</span>
                </IntakeChecklistCard>
                <IntakeChecklistCard className={selectedVehiclePhotoCount > 0 ? "ready" : "attention"} actionLabel="Open photos" onActivate={() => openVehicleAssets("photos")}>
                  <small>Website photos</small>
                  <strong>{selectedVehiclePhotoCount}</strong>
                  <span>{selectedVehiclePhotoCount > 0 ? "Photo gallery started." : "Upload photos before publishing the car."}</span>
                </IntakeChecklistCard>
                <IntakeChecklistCard className={selectedVehicleCaptureCount > 0 ? "ready" : "attention"} actionLabel="Open captured data / 查看识别资料" onActivate={() => openIntakeChecklistDestination("captured-data")}>
                  <small>Captured data</small>
                  <strong>{selectedVehicleCaptureCount}</strong>
                  <span>{selectedVehicleCaptureCount > 0 ? "OCR captured fields are ready to review." : "Upload and OCR invoices or receipts to capture fields."}</span>
                </IntakeChecklistCard>
                <IntakeChecklistCard className={selectedVehicle.bossConfirmed ? "ready" : "attention"} actionLabel="Open approval / 查看审批" onActivate={() => openIntakeChecklistDestination("management-approval")}>
                  <small>Management approval</small>
                  <strong>{selectedVehicle.bossConfirmed ? "Confirmed" : "Pending"}</strong>
                  <span>{selectedVehicle.contraRangePrice ? `Contra ${formatMoney(selectedVehicle.contraRangePrice)}` : "Set contra range and confirm approval."}</span>
                </IntakeChecklistCard>
                <IntakeChecklistCard className={selectedVehicle.ucdStatus ? "ready" : "attention"} actionLabel="Open UCD / 查看二手车部状态" onActivate={() => openIntakeChecklistDestination("ucd")}>
                  <small>{shortformLabel("UCD", "Used car department status tracking")}</small>
                  <strong>{selectedVehicle.ucdStatus || "Not tracked"}</strong>
                  <span>{selectedVehicle.ucdStatus ? "Used car department status recorded." : "Add UCD status for intake visibility."}</span>
                </IntakeChecklistCard>
                <IntakeChecklistCard className={selectedVehicleHasOutstationPickup ? "ready" : "neutral"} actionLabel="Open pickup / 查看外地收车" onActivate={() => openIntakeChecklistDestination("outstation-pickup")}>
                  <small>Outstation pickup</small>
                  <strong>{selectedVehicleHasOutstationPickup ? "Scheduled" : "None"}</strong>
                  <span>{selectedVehicle.outstationPickupScheduledAt ? String(selectedVehicle.outstationPickupScheduledAt).replace("T", " ").slice(0, 16) : selectedVehicle.outstationPickupBookingSlip || "No outstation pickup recorded."}</span>
                </IntakeChecklistCard>
                <IntakeChecklistCard className={selectedVehicleActiveLeads.length > 0 ? "ready" : "neutral"} actionLabel="Open leads / 查看销售线索" onActivate={() => openIntakeChecklistDestination("sales-leads")}>
                  <small>Broker leads</small>
                  <strong>{selectedVehicleActiveLeads.length} active</strong>
                  <span>{selectedVehicleCustomer ? `Buyer: ${selectedVehicleCustomer.name}` : "No confirmed buyer linked yet."}</span>
                </IntakeChecklistCard>
              </div>
            </ProCard>
          ) : null}
            </Space>
          </div>
          <div hidden={vehicleDetailTab !== "vehicle"}>
            <Space direction="vertical" size={16} className="fullWidth">
          <ProCard
            title="Vehicle Record / 收车资料"
          >
            <Form
              form={vehicleDetailForm}
              name="vehicleEdit"
              key={selectedVehicle
                ? `${selectedVehicle.id}-${selectedVehicle.sellingPrice}-${Boolean(selectedVehicle.bossConfirmed)}-${selectedVehicle.isPublic}`
                : "vehicle-detail-edit"}
              layout="vertical"
              className="formGrid vehicleDetailForm"
              initialValues={selectedVehicle ? { ...selectedVehicle, modifiedPurchasePrice: selectedVehicle.modifiedPurchasePrice ?? selectedVehicle.purchasePrice } : undefined}
              onFinish={async (values) => {
                if (!selectedVehicle) return;
                const vehicle = vehicleFromEditValues(values as VehicleIntakeValues, selectedVehicle, canApproveVehicles);
                if (hasDealerFeeFields(vehicle.purchaseSource) && chargeFields.some((field) => Number(vehicle[field.amount] ?? 0) > 0 && !editChargeDocuments[field.document] && Number(vehicle[field.amount] ?? 0) !== Number(selectedVehicle[field.amount] ?? 0))) {
                  message.error("Attach an original document for each new or changed positive dealer charge or discount.");
                  return;
                }
                const saveVehicle = async () => {
                  const uploaded = new Map<File, string>();
                  for (const field of chargeFields) {
                    const selection = editChargeDocuments[field.document];
                    if (selection instanceof File && Number(vehicle[field.amount] ?? 0) > 0) {
                      let id = uploaded.get(selection);
                      if (!id) {
                        const document = await uploadVehicleDocument(vehicle.id, selection, "PurchaseInvoice", { ownershipType: "Vehicle" });
                        id = document.id;
                        uploaded.set(selection, id);
                        setDocuments((current) => [document, ...current]);
                        setEditChargeDocuments((current) => Object.fromEntries(Object.entries(current).map(([key, value]) => [key, value === selection ? id : value])));
                      }
                      vehicle[field.id] = id;
                    } else vehicle[field.id] = typeof selection === "string" ? selection : null;
                  }
                  await onUpdate(vehicle);
                };
                const blockReason = vehicleCreateBlockReason(vehicle, vehicles);
                if (blockReason) {
                  message.warning(blockReason);
                  return;
                }

                if (selectedVehicle.bossConfirmed && vehicleSellingPriceChanged(selectedVehicle.sellingPrice, vehicle.sellingPrice)) {
                  Modal.confirm({ centered: true, width: dialogWidths.compact,
                    title: "Reprice this approved vehicle?",
                    content: "Saving the new selling price revokes management confirmation and immediately hides the vehicle from the public website. A Admin must review and approve the new price in a separate step before it can be published or invoiced.",
                    okText: "Save & revoke approval",
                    cancelText: "Keep approved price",
                    okButtonProps: { danger: true },
                    onOk: async () => {
                      try {
                        await saveVehicle();
                        message.success("New selling price saved. Management reapproval is now required.");
                      } catch (error) {
                        message.error(humanizeApiError(error, "The new selling price could not be saved."));
                        throw error;
                      }
                    }
                  });
                  return;
                }

                try {
                  await saveVehicle();
                  message.success("Vehicle record updated.");
                } catch (error) {
                  message.error(humanizeApiError(error, "The vehicle record could not be updated."));
                }
              }}
            >
              {selectedVehiclePricePolicy.locked ? (
                <Alert
                  className="vehicleReapprovalNotice"
                  type="info"
                  showIcon
                  message="Approved selling price is locked"
                  description="Brokers and other non-management users cannot change an approved price. Ask Admin to start a reprice if the agreed selling price changes."
                />
              ) : selectedVehiclePricePolicy.warnsBeforeReprice ? (
                <Alert
                  className="vehicleReapprovalNotice"
                  type="warning"
                  showIcon
                  message="Changing the approved price starts a reapproval"
                  description="Saving a different selling price revokes confirmation and website visibility. Review and approve the new price separately after saving."
                />
              ) : null}
              <Form.Item
                className="vehicleVisibilityToggle"
                name="isPublic"
                label="Website Visible / 网站展示"
                valuePropName="checked"
                tooltip={fieldTooltip(!selectedVehicle?.bossConfirmed && !canApproveVehicles ? "Website visibility stays hidden until Admin approval." : undefined, "Website Visible / 网站展示 guidance")}
              >
                <Switch checkedChildren="Visible" unCheckedChildren="Hidden" disabled={!canApproveVehicles && !selectedVehicle?.bossConfirmed} />
              </Form.Item>
              <Form.Item
                name="plateNumber"
                label="Plate / 车牌"
                normalize={(value: string) => value?.toUpperCase()}
                rules={[
                  { required: true, message: "Enter the car plate." },
                  { pattern: /^[A-Z0-9]+$/, message: "Use letters and numbers only, with no spaces or symbols." }
                ]}
              >
                <Input autoComplete="off" />
              </Form.Item>
              <Form.Item name="chassisNumber" label="Chassis Number"><Input /></Form.Item>
              <Form.Item name="engineNumber" label="Engine Number"><Input /></Form.Item>
              <VehicleMakeModelFields
                catalogModels={catalogModels}
                onCreateCatalogModel={addVehicleCatalogModel}
                legacySelection={{ make: selectedVehicle?.make, model: selectedVehicle?.model }}
              />
              <Form.Item
                name="year"
                label="Year"
                rules={[
                  { required: true, message: "Enter the vehicle year." },
                  { type: "number", min: earliestVehicleYear, max: latestVehicleYear, message: `Enter a year from ${earliestVehicleYear} to ${latestVehicleYear}.` }
                ]}
              >
                <InputNumber className="fullWidth" min={earliestVehicleYear} max={latestVehicleYear} precision={0} step={1} />
              </Form.Item>
              <Form.Item name="purchaseSource" label="Purchase source / 收车来源">
                <Select
                  options={[{ value: "Carsome", label: "Carsome" }, { value: "Carro", label: "Carro" }, { value: "KSA", label: "KSA" }, { value: "YSHeng", label: "YSHeng" }]}
                  onChange={(value: VehiclePurchaseSource) => {
                    if (!hasDealerFeeFields(value)) {
                      vehicleDetailForm.setFieldsValue(emptyDealerFees);
                      setEditChargeDocuments({});
                    }
                  }}
                />
              </Form.Item>
              <Form.Item name="hasSpareKey" label="Spare key / 备用钥匙" rules={[{ required: true, message: "Select whether the car has a spare key." }]}>
                <Select options={[{ value: true, label: "Yes / 有" }, { value: false, label: "No / 没有" }]} />
              </Form.Item>
              <Form.Item
                name="intakeAt"
                label="Intake date & time / 入库日期时间"
                getValueProps={(value?: string | Dayjs) => ({ value: value ? dayjs(value) : null })}
                normalize={(value: Dayjs | null) => value?.toISOString()}
              >
                <DatePicker className="fullWidth" showTime={{ format: "HH:mm", minuteStep: 5 }} format="DD MMM YYYY, HH:mm" placeholder="Select intake date and time" />
              </Form.Item>
              {canApproveVehicles ? <>
                <Form.Item name="purchasePrice" label="Real purchase / 真实收车价"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
                <Form.Item name="modifiedPurchasePrice" label={<ModifiedPurchaseLabel />}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
              </> : null}
              <Form.Item noStyle shouldUpdate={(previous, current) => previous.purchaseSource !== current.purchaseSource}>
                {({ getFieldValue }) => canApproveVehicles && hasDealerFeeFields(getFieldValue("purchaseSource")) ? <DealerChargeFields selections={editChargeDocuments} setSelections={setEditChargeDocuments} documents={documents} vehicleId={selectedVehicle?.id} /> : null}
              </Form.Item>
              <Form.Item
                name="sellingPrice"
                label="Selling / 售价"
                tooltip={fieldTooltip(selectedVehiclePricePolicy.locked
                  ? "Locked at the management-approved amount."
                  : selectedVehiclePricePolicy.warnsBeforeReprice
                    ? "A changed amount will be saved as unapproved and hidden until explicit reapproval."
                    : "This amount becomes locked after management approval.", "Selling / 售价 guidance")}
              >
                <InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} disabled={selectedVehiclePricePolicy.locked} />
              </Form.Item>
              <Form.Item name="contraRangePrice" label="Contra / 抵扣金额" tooltip={fieldTooltip("Fill this only when the customer trades in a car and buys another car from us.", "Contra / 抵扣金额 guidance")}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
              <Form.Item
                className="vehicleMarkdownField"
                name="publicDescriptionMarkdown"
                label="Public Listing Description (Markdown)"
                tooltip={fieldTooltip((
                  <Space direction="vertical" size={2}>
                    <span>Fill in verified details and remove unused lines or sections before saving. This description is visible to customers when the vehicle is published.</span>
                    <span>Supports headings, paragraphs, bullet lists, bold, italics, and safe HTTPS links. Raw HTML is displayed as text.</span>
                  </Space>
                ), "Public Listing Description (Markdown) guidance")}
              >
                <MDEditor preview="edit" height={220} visibleDragbar={false} textareaProps={{ maxLength: 6000, placeholder: neutralVehicleDescriptionTemplate }} />
              </Form.Item>
              <div className="vehicleMarkdownPreviewField">
                <Form.Item noStyle shouldUpdate={(previous, current) => previous.publicDescriptionMarkdown !== current.publicDescriptionMarkdown}>
                  {({ getFieldValue }) => <MarketingDescription markdown={getFieldValue("publicDescriptionMarkdown")} className="backofficeMarketingPreview" />}
                </Form.Item>
              </div>
              <Form.Item className="formActions"><Button type="primary" htmlType="submit" disabled={!selectedVehicle}>Update Vehicle</Button></Form.Item>
           </Form>
          </ProCard>
          </Space>
          </div>
          <div hidden={vehicleDetailTab !== "people"}>
            <Space direction="vertical" size={16} className="fullWidth">
          <ProCard
            id="vehicle-leads-card"
            title={<>Leads For This Vehicle<FieldHelp label="Vehicle enquiries guidance">Multiple customers can enquire about the same car. The confirmed buyer is shown in Overview.
            </FieldHelp></>}
            extra={<Tag color={selectedVehicleActiveLeads.length > 1 ? "red" : selectedVehicleActiveLeads.length === 1 ? "green" : "default"}>{selectedVehicleActiveLeads.length} active</Tag>}
          >

            {selectedVehicleLeads.length > 0 && <Space className="toolbarForm pageFilterMobileOnly vehicleLeadFilters" wrap>
              <Input.Search
                allowClear
                aria-label="Search leads for this vehicle"
                placeholder="Customer, phone or message"
                value={vehicleLeadKeyword}
                onChange={(event) => {
                  setVehicleLeadKeyword(event.target.value);
                  setMobileVehicleLeadPage(1);
                }}
              />
              <Select
                allowClear
                aria-label="Filter leads for this vehicle by status"
                placeholder="Status / 状态"
                value={vehicleLeadStatus}
                options={["New", "Contacted", "Closed"].map((status) => ({ value: status, label: status }))}
                onChange={(value) => {
                  setVehicleLeadStatus(value as Lead["status"] | undefined);
                  setMobileVehicleLeadPage(1);
                }}
              />
              <Tag color={vehicleLeadKeyword.trim() || vehicleLeadStatus ? "blue" : undefined}>
                {vehicleLeadKeyword.trim() || vehicleLeadStatus ? `${filteredVehicleLeads.length} of ${selectedVehicleLeads.length} matching` : `${selectedVehicleLeads.length} lead${selectedVehicleLeads.length === 1 ? "" : "s"}`}
              </Tag>
              {(vehicleLeadKeyword.trim() || vehicleLeadStatus) && <Button size="small" onClick={() => {
                setVehicleLeadKeyword("");
                setVehicleLeadStatus(undefined);
                setMobileVehicleLeadPage(1);
              }}>Clear filters</Button>}
            </Space>}
            <div className="mobileRecordList vehicleLeadMobileList">
              {filteredVehicleLeads.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={vehicleLeadKeyword.trim() || vehicleLeadStatus ? "No leads match these filters." : "No leads yet for this vehicle."} />}
              {mobileVehicleLeads.map((lead) => (
                <article className="mobileRecordCard" key={lead.id}>
                  <div className="mobileRecordHeader">
                    <div>
                      <Typography.Text className="mobileRecordEyebrow">Customer / 客户</Typography.Text>
                      <Typography.Title level={5}>{lead.customerName}</Typography.Title>
                    </div>
                    <Tag color={lead.status === "New" ? "orange" : lead.status === "Contacted" ? "blue" : "green"}>{lead.status}</Tag>
                  </div>
                  <div className="mobileRecordGrid">
                    <div><span>Phone / 电话</span><strong>{lead.phone}</strong></div>
                    <div><span>Received / 收到</span><strong>{String(lead.createdAt).slice(0, 10)}</strong></div>
                  </div>
                  <div className="mobileRecordSection">
                    <Typography.Text className="mobileRecordLabel">Message / 留言</Typography.Text>
                    <div className="mobileRecordTextBlock"><span>{lead.message || "-"}</span></div>
                  </div>
                </article>
              ))}
              {filteredVehicleLeads.length > 0 && <Pagination
                className="mobileRecordPagination"
                current={clampedMobileVehicleLeadPage}
                pageSize={mobileVehicleLeadPageSize}
                total={filteredVehicleLeads.length}
                showSizeChanger pageSizeOptions={[10, 20, 30]}
                onChange={(page, size) => { setMobileVehicleLeadPage(page); setMobileVehicleLeadPageSize(size); }}
              />}
            </div>
            <OperationsProTable
              className="desktopDataTable nativeSearchDesktopOnly"
              rowKey="id"
              size="small"
              nativeSearch={{
                fields: [
                  { name: "leadQuery", label: "Customer, phone or message", placeholder: "Name, phone or message" },
                  { name: "status", label: "Status", options: ["New", "Contacted", "Closed"].map((value) => ({ value, label: value })) }
                ],
                values: { leadQuery: vehicleLeadKeyword, status: vehicleLeadStatus },
                onSubmit: (values) => {
                  setVehicleLeadKeyword(String(values.leadQuery ?? ""));
                  setVehicleLeadStatus(values.status as Lead["status"] | undefined);
                  setMobileVehicleLeadPage(1);
                },
                onReset: () => {
                  setVehicleLeadKeyword("");
                  setVehicleLeadStatus(undefined);
                  setMobileVehicleLeadPage(1);
                }
              }}
              columns={[
                { title: "Customer", dataIndex: "customerName" },
                { title: "Phone", dataIndex: "phone" },
                { title: "Status", dataIndex: "status", render: (status: Lead["status"]) => <Tag color={status === "New" ? "orange" : status === "Contacted" ? "blue" : "green"}>{status}</Tag> },
                { title: "Received", dataIndex: "createdAt", render: (value) => String(value).slice(0, 10) },
                { title: "Message", dataIndex: "message", render: (value) => value || "-" }
              ]}
              dataSource={filteredVehicleLeads}
              pagination={{ ...tablePagination(), current: clampedMobileVehicleLeadPage, pageSize: mobileVehicleLeadPageSize, onChange: (page, size) => { setMobileVehicleLeadPage(page); setMobileVehicleLeadPageSize(size); } }}
              scroll={{ x: 720 }}
              locale={{ emptyText: vehicleLeadKeyword.trim() || vehicleLeadStatus ? "No leads match these filters." : "No leads yet for this vehicle" }}
            />
          </ProCard>
            </Space>
          </div>
          <div hidden={vehicleDetailTab !== "documents"}>
          <ProCard title="Photo & Document Upload / 照片与文件上传">
            {uploadsError && <Alert type="error" showIcon message="Could not load the latest files" description={uploadsError} action={<Button loading={uploadsLoading} onClick={() => void loadUploads()}>Retry files</Button>} />}
            <Tabs
              activeKey={vehicleAssetTab}
              onChange={setVehicleAssetTab}
              items={[
                { key: "documents", label: "Documents" },
                { key: "photos", label: "Website photos" }
              ]}
            />
            <Form name="vehicleUpload" layout="vertical" className="formGrid vehicleUploadForm">
              <div hidden={vehicleAssetTab !== "photos"}>
              <Form.Item className="vehiclePhotoDropField" label="Website Photos" tooltip={fieldTooltip("Supports multiple JPG, PNG, or WebP images for the public website gallery.", "Website photo guidance")}>
                <Upload.Dragger
                  accept="image/jpeg,image/png,image/webp"
                  disabled={uploadDisabled}
                  multiple
                  maxCount={12}
                  showUploadList
                  beforeUpload={(file) => {
                    if (file.size > maxWebsitePhotoBytes) {
                      message.warning("Website photo must be 5MB or smaller.");
                      return Upload.LIST_IGNORE;
                    }

                    return true;
                  }}
                  customRequest={(option) => {
                    const vehicleId = selectedVehicleId;
                    void onUploadPhoto(vehicleId, option.file as File)
                      .then(async () => {
                        await loadUploads(vehicleId);
                        option.onSuccess?.({}, option.file);
                      })
                      .catch((error: Error) => option.onError?.(error));
                  }}
                >
                  <p className="vehiclePhotoDropIcon"><UploadOutlined /></p>
                  <p className="vehiclePhotoDropTitle">Drag photos here or tap to upload</p>
                </Upload.Dragger>
              </Form.Item>
              <div className="vehiclePhotoSection">
                {photoGalleryWarning ? (
                  <Alert
                    type="warning"
                    showIcon
                    closable
                    message="Photo gallery refresh warning"
                    description={photoGalleryWarning}
                    onClose={() => setPhotoGalleryWarning(null)}
                  />
                ) : null}
                {photoPreviewGrid}
              </div>
              </div>
              <div className="vehicleDocumentFlow" hidden={vehicleAssetTab !== "documents"}>
              <div className="vehicleDocumentSection">
                <Typography.Text className="moduleEyebrow">
                  Add a vehicle document
                  <FieldHelp label="Vehicle document guidance / 车辆文件说明">{vehicleDocumentGuidance}</FieldHelp>
                </Typography.Text>
              </div>
              <Tabs
                className="vehicleDocumentOwnershipTabs"
                tabBarGutter={16}
                activeKey={documentOwnershipTab}
                onChange={(key) => selectDocumentOwnershipTab(key as DocumentOwnershipType)}
                items={[
                  { key: "Seller", label: <>Previous owner <span>/ 原车主</span></> },
                  { key: "Buyer", label: <>Buyer <span>/ 买家</span></> },
                  { key: "Vehicle", label: <>Vehicle <span>/ 车辆</span></> }
                ]}
              />
              {documentOwnershipTab !== "Vehicle" && (
                <div className="vehicleDocumentParty">
                  <Form.Item label={documentOwnershipTab === "Seller" ? "Linked previous owner / 已关联原车主" : "Linked buyer / 已关联买家"} htmlFor="vehicle-document-person">
                    <Select
                      id="vehicle-document-person"
                      value={selectedDocumentPerson?.id}
                      placeholder="Select the linked person / 选择已关联人员"
                      onChange={setDocumentPersonId}
                      options={linkedDocumentPerson ? [{ value: linkedDocumentPerson.id, label: linkedDocumentPerson.name }] : []}
                    />
                  </Form.Item>
                  {selectedDocumentPerson && <VehiclePartyDetails person={selectedDocumentPerson} />}
                  {!linkedDocumentPerson && (
                    <Alert
                      type="info"
                      showIcon
                      message={documentOwnershipTab === "Seller" ? "No previous owner linked / 尚未关联原车主" : "No buyer linked / 尚未关联买家"}
                      action={(
                        <Button size="small" onClick={() => openVehicleDetailsPersonCreate(documentOwnershipTab === "Seller" ? "owner" : "customer")}>
                          Add person / 添加人员
                        </Button>
                      )}
                    />
                  )}
                </div>
              )}
              <Form.Item label="Document Type">
                <Space wrap>
                  {documentCategories.map((category) => (
                    <Button key={category} type={documentCategory === category ? "primary" : "default"} onClick={() => setDocumentCategory(category)}>
                      {category === "Voc" ? shortformLabel("VOC", "Vehicle ownership certificate") : category === "IdentityCard" ? shortformLabel("IC", "Identity card") : category === "ApDocument" ? shortformLabel("AP Document", "Approved permit document") : documentCategoryLabel(category)}
                    </Button>
                  ))}
                </Space>
              </Form.Item>
              {documentCategory === "PurchaseInvoice" ? (
                <Typography.Text strong>Previous owner purchase invoice / 原车主收车发票<FieldHelp label="Purchase invoice guidance">This formal invoice is generated from the approved vehicle intake and linked previous owner. Finance reviews every generated version before accounting export.</FieldHelp></Typography.Text>
              ) : !personOwnedDocument ? (
                <Alert
                  className="operationalInfoAlert"
                  type="info"
                  showIcon
                  message="Saved to this vehicle / 保存至此车辆"
                />
              ) : null}
              <div hidden={documentCategory !== "PurchaseInvoice"}>
              <PurchaseInvoiceHistory
                invoices={selectedVehicleInvoices}
                columns={purchaseInvoiceColumns}
                pagination={tablePagination(5)}
                onOpen={selectPurchaseInvoice}
                onGenerate={() => {
                  if (selectedOwnerPurchaseInvoice) {
                    selectPurchaseInvoice(selectedOwnerPurchaseInvoice.id);
                    return;
                  }
                  setPurchaseInvoiceCreateOpen(true);
                }}
              />
              </div>
              <div hidden={documentCategory === "PurchaseInvoice"}>
              <Form.Item label="Document Upload">
                <Upload
                  accept={vehicleDocumentAccept(documentCategory)}
                  disabled={uploadDisabled || !documentOwnershipReady}
                  multiple
                  maxCount={12}
                  showUploadList
                  customRequest={(option) => {
                    void onUploadDocument(selectedVehicleId, option.file as File, documentCategory, documentUploadOwner)
                      .then(async () => {
                        await loadUploads();
                        option.onSuccess?.({}, option.file);
                      })
                      .catch((error: Error) => option.onError?.(error));
                  }}
                >
                  <Button icon={<UploadOutlined />} disabled={uploadDisabled || !documentOwnershipReady}>Upload original document</Button>
                </Upload>
              </Form.Item>
              </div>
              </div>
            </Form>
            {vehicleAssetTab === "documents" && documentCategory !== "PurchaseInvoice" ? (
              <div className="vehicleDocumentHistory">
                <Typography.Text className="moduleEyebrow">Upload history / 上传记录</Typography.Text>
                {documentMobileCards}
                <OperationsProTable search={false} className="vehicleDocumentTable desktopDataTable" rowKey="id" columns={documentColumns} dataSource={selectedDocumentHistory} pagination={tablePagination(5)} scroll={{ x: 760 }} locale={{ emptyText: "No documents of this type uploaded yet." }} />
              </div>
            ) : null}
          </ProCard>
          </div>
        </div>
      </BusinessDialog>
      <Modal centered
        mask={{ closable: false }}
        title="Create Vehicle / 新增车辆"
        width={dialogWidths.formWide}
        open={vehicleCreateOpen}
        onCancel={() => {
          if (!vehicleCreateSaving) closeVehicleCreate();
        }}
        footer={null}
        destroyOnClose
        closable={!vehicleCreateSaving}
        keyboard={!vehicleCreateSaving}
        className="recordCreateModal"
      >
        <StepsForm
          formRef={vehicleCreateFormRef}
          stepsProps={{ responsive: true, size: "small" }}
          submitter={{
            render: ({ step }, dom) => dom.map((button) => {
              if (!isValidElement<{ children?: ReactNode; loading?: boolean; disabled?: boolean }>(button)) return button;
              const isCreateButton = step === 3 && button.key !== "pre";
              const isNavigationButton = button.key === "pre";
              const label = button.key === "next"
                ? "Next / 下一步"
                : button.key === "pre"
                  ? "Back / 上一步"
                  : step === 3
                    ? "Create Vehicle / 新增车辆"
                    : button.props.children;
              return cloneElement(button, {
                children: label,
                loading: isCreateButton ? vehicleCreateSaving : button.props.loading,
                disabled: vehicleCreateSaving && (isCreateButton || isNavigationButton) ? true : button.props.disabled
              });
            })
          }}
          onFinish={(values) => submitVehicleIntake(values as VehicleIntakeDraft)}
        >
          <StepsForm.StepForm
            name="identity"
            title="Vehicle & parties"
            formRef={vehicleIntakeIdentityFormRef}
            onFinish={captureVehicleIntakeStep}
            onValuesChange={(_, values: VehicleIntakeDraft) => setVehicleIntakeDraft((current) => ({ ...current, ...values }))}
            className="formGrid vehicleIntakeStepForm"
          >
            <Form.Item className="vehicleIntakeVocFormItem" label="Vehicle ownership certificate / 车辆登记证">
              <VehicleIntakeVocReview
                draft={vehicleIntakeDraft}
                catalogModels={catalogModels}
                onReviewReady={(patch: VehicleIntakeVocPatch, file, _detectedFields, mode) => {
                  const form = vehicleIntakeIdentityFormRef.current;
                  form?.resetFields(vehicleIntakeVocClearedFields(patch));
                  form?.setFieldsValue(patch);
                  setVehicleIntakeDraft((current) => ({ ...current, ...patch }));
                  setSellerVocFile(file);
                  message.success(mode === "replacement"
                    ? "VOC replaced. Unchanged suggestions were updated; manual edits were kept."
                    : Object.keys(patch).length
                      ? "VOC suggestions filled the empty vehicle fields. Review or edit them before creating the vehicle."
                      : "VOC review is attached. Existing entries were preserved; review the vehicle fields before continuing.");
                }}
                onClear={(patch) => {
                  const form = vehicleIntakeIdentityFormRef.current;
                  form?.resetFields(vehicleIntakeVocClearedFields(patch));
                  form?.setFieldsValue(patch);
                  setVehicleIntakeDraft((current) => ({ ...current, ...patch }));
                  setSellerVocFile(null);
    setSettlementEvidenceFile(null);
                  message.success(Object.keys(patch).length
                    ? "VOC removed. Unchanged suggestions were cleared; manual edits were kept."
                    : "VOC removed. Your vehicle entries were kept.");
                }}
              />
            </Form.Item>
            <Form.Item
              name="plateNumber"
              label="Plate / 车牌"
              normalize={normalizeMalaysiaPlate}
              rules={[
                { required: true, message: "Enter the car plate." },
                {
                  validator: async (_, value?: string) => {
                    if (value && !isMalaysiaPlateFormat(value)) throw new Error(malaysiaPlateFormatMessage);
                  }
                }
              ]}
            >
              <Input autoComplete="off" autoCapitalize="characters" maxLength={16} placeholder="e.g. BKC3003 or MALAYSIA1" />
            </Form.Item>
            <Form.Item
              name="chassisNumber"
              label="Chassis Number"
              rules={[{ required: true, whitespace: true, message: "Enter the chassis number." }]}
            >
              <Input />
            </Form.Item>
            <Form.Item
              name="engineNumber"
              label="Engine Number"
              rules={[{ required: true, whitespace: true, message: "Enter the engine number." }]}
            >
              <Input />
            </Form.Item>
            <VehicleMakeModelFields catalogModels={catalogModels} onCreateCatalogModel={addVehicleCatalogModel} />
            <Form.Item
              name="year"
              label="Year"
              rules={[
                { required: true, message: "Enter the vehicle year." },
                { type: "number", min: earliestVehicleYear, max: latestVehicleYear, message: `Enter a year from ${earliestVehicleYear} to ${latestVehicleYear}.` }
              ]}
            >
              <InputNumber className="fullWidth" min={earliestVehicleYear} max={latestVehicleYear} precision={0} step={1} />
            </Form.Item>
            <Form.Item className="vehicleIntakePreviousOwner" label="Previous owner / 原车主" tooltip={fieldTooltip("Search an existing record, scan NRIC, or enter the previous owner details manually. Scanning searches existing records first and offers creation only when no match is found.", "Previous owner selection guidance")} required>
              <div className="vehicleIntakePreviousOwnerControl">

                <Form.Item
                  name="ownerId"
                  noStyle
                  rules={[{ required: true, message: "Select or confirm the previous owner before continuing." }]}
                >
                  <Select
                    className={selectedIntakeOwner ? "vehicleIntakeOwnerSelectHidden" : undefined}
                    allowClear
                    showSearch
                    optionFilterProp="label"
                    placeholder="Search previous owner"
                    options={owners.map((owner) => ({ value: owner.id, label: `${owner.name} / ${owner.phone}` }))}
                    onChange={(ownerId) => {
                      setPendingOwnerDraft(null);
                      setSellerNricFile(null);
                      setSellerIdentityPreview(null);
                      setSellerIdentityManualEntry(false);
                      setVehicleIntakeDraft((current) => ({ ...current, ownerId }));
                    }}
                  />
                </Form.Item>
                {selectedIntakeOwner ? (
                  <div className="vehicleIntakeOwnerSummary">
                    <CheckCircleFilled aria-hidden className="vehicleIntakeOwnerSummaryIcon" />
                    <div>
                      <strong>{pendingOwnerDraft ? "New previous owner ready" : "Existing previous owner selected"}</strong>
                      <span>
                        {selectedIntakeOwner.name}
                        {identityCardEnding(selectedIntakeOwner.icNumber)
                          ? ` · NRIC ending ${identityCardEnding(selectedIntakeOwner.icNumber)}`
                          : " · NRIC not recorded"}
                      </span>
                    </div>
                    <Space className="vehicleIntakeOwnerActions" size={4} wrap>
                      <Button
                        type="link"
                        size="small"
                        onClick={() => pendingOwnerDraft ? setSellerIdentityReviewOpen(true) : selectOwner(selectedIntakeOwner.id)}
                      >
                        View
                      </Button>
                      <Button type="link" size="small" onClick={clearPreviousOwnerIdentity}>Change</Button>
                    </Space>
                  </div>
                ) : null}
                {sellerNricFile ? (
                  <div className="vehicleIntakeNricAttachment">
                    <CheckCircleFilled aria-hidden className="vehicleIntakeNricAttachmentIcon" />
                    <div>
                      <strong>NRIC image attached</strong>
                      <span>{sellerIdentityConfirmed ? "Uploaded just now" : "Uploaded just now · Review required"}</span>
                    </div>
                    <Space className="vehicleIntakeOwnerActions" size={4} wrap>
                      <Button type="link" size="small" onClick={() => setSellerIdentityReviewOpen(true)}>Review</Button>
                      <Upload
                        accept="image/jpeg,image/png,image/webp"
                        maxCount={1}
                        showUploadList={false}
                        customRequest={(option) => void handleSellerIdentityUpload(option)}
                      >
                        <Button type="link" size="small" loading={sellerIdentityBusy}>Replace</Button>
                      </Upload>
                    </Space>
                  </div>
                ) : (
                  <div className="vehicleIntakeNricScanAction">
                    <Space wrap>
                      <Upload
                        accept="image/jpeg,image/png,image/webp"
                        maxCount={1}
                        showUploadList={false}
                        customRequest={(option) => void handleSellerIdentityUpload(option)}
                      >
                        <Button icon={<UploadOutlined />} loading={sellerIdentityBusy}>Scan NRIC / 扫描身份证</Button>
                      </Upload>
                      <Button onClick={openManualSellerIdentityEntry}>Enter details manually</Button>
                    </Space>
                    <Typography.Text type="secondary" className="vehicleIntakeScanHint vehicleIntakeScanHintDesktop">Upload image or enter the owner details</Typography.Text>
                    <Typography.Text type="secondary" className="vehicleIntakeScanHint vehicleIntakeScanHintMobile">Take a photo, upload, or enter manually</Typography.Text>
                  </div>
                )}
              </div>
            </Form.Item>
          </StepsForm.StepForm>
          <StepsForm.StepForm
            name="stock"
            title="Stock & pricing"
            onFinish={async (values: VehicleIntakeDraft) => {
              if (hasDealerFeeFields(values.purchaseSource) && chargeFields.some((field) => Number(values[field.amount] ?? 0) > 0 && !createChargeDocuments[field.document])) {
                message.error("Attach an original document for each positive dealer charge or discount.");
                return false;
              }
              return captureVehicleIntakeStep(values);
            }}
            className="formGrid vehicleIntakeStepForm"
            initialValues={{ contraRangePrice: 0, additionalCharges: 0, refurbishmentTotal: 0, commissionTotal: 0, outstationPickupAllowance: 0 }}
          >
            <Form.Item name="purchaseSource" label="Purchase source / 收车来源" rules={[{ required: true, message: "Select the purchase source." }]}>
              <Select
                options={[{ value: "Carsome", label: "Carsome" }, { value: "Carro", label: "Carro" }, { value: "KSA", label: "KSA" }, { value: "YSHeng", label: "YSHeng" }]}
                onChange={(value: VehiclePurchaseSource) => {
                  if (!hasDealerFeeFields(value)) {
                    vehicleCreateFormRef.current?.setFieldsValue(emptyDealerFees);
                    setCreateChargeDocuments({});
                  }
                }}
              />
            </Form.Item>
            <Form.Item name="hasSpareKey" label="Spare key / 备用钥匙" rules={[{ required: true, message: "Select whether the car has a spare key." }]}>
              <Select options={[{ value: true, label: "Yes / 有" }, { value: false, label: "No / 没有" }]} />
            </Form.Item>
            {canApproveVehicles ? <>
              <Form.Item name="purchasePrice" label="Real purchase / 真实收车价"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
              <Form.Item name="modifiedPurchasePrice" label={<ModifiedPurchaseLabel />}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
            </> : null}
            <Form.Item noStyle shouldUpdate={(previous, current) => previous.purchaseSource !== current.purchaseSource}>
              {({ getFieldValue }) => canApproveVehicles && hasDealerFeeFields(getFieldValue("purchaseSource")) ? <DealerChargeFields selections={createChargeDocuments} setSelections={setCreateChargeDocuments} /> : null}
            </Form.Item>
            <Form.Item
              name="sellingPrice"
              label="Selling / 售价"
              rules={[
                { required: true, message: "Enter the selling price." },
                { type: "number", min: 0.01, message: "Selling price must be greater than zero." }
              ]}
            >
              <InputNumber className="fullWidth" min={0.01} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} />
            </Form.Item>
            <Form.Item name="contraRangePrice" label="Contra / 抵扣金额" tooltip={fieldTooltip("Fill this only when the customer trades in a car and buys another car from us.", "Contra / 抵扣金额 guidance")}><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
          </StepsForm.StepForm>
          <StepsForm.StepForm
            name="settlement"
            title="Bank settlement"
            onFinish={captureVehicleIntakeStep}
            className="vehicleIntakeStepForm"
            initialValues={{ prepareSettlement: canPrepareSettlement, bankDebtAmount: 0, settlementDeadline: singaporeTodayIsoDate() }}
          >
            {canPrepareSettlement ? <>

              <Form.Item name="prepareSettlement" label="Bank debt / 银行欠款" tooltip={fieldTooltip(<>Record bank debt or upload no-debt evidence<br />Bank settlement uses the outstanding bank debt. Purchase price can be filled later. No debt includes cash purchases and loans already settled.</>, "Bank debt guidance")} valuePropName="checked">
                <Switch checkedChildren="Debt" unCheckedChildren="No debt" />
              </Form.Item>
              <Form.Item noStyle shouldUpdate={(previous, current) => previous.prepareSettlement !== current.prepareSettlement || previous.bankDebtAmount !== current.bankDebtAmount}>
                {({ getFieldValue }) => getFieldValue("prepareSettlement") ? <>
                  <Descriptions bordered size="small" column={1}>
                    <Descriptions.Item label="Previous owner / 原车主">
                      {(owners.find((owner) => owner.id === vehicleIntakeDraft.ownerId) ?? (pendingOwnerDraft?.id === vehicleIntakeDraft.ownerId ? pendingOwnerDraft : undefined))?.name ?? "Not selected"}
                    </Descriptions.Item>
                    <Descriptions.Item label="Real purchase / 真实收车价">
                      {formatMoney(Number(vehicleIntakeDraft.purchasePrice ?? 0))}
                    </Descriptions.Item>
                    <Descriptions.Item label="Settlement / 结算">
                      Pay to bank: {formatMoney(Number(getFieldValue("bankDebtAmount") ?? 0))}
                    </Descriptions.Item>
                  </Descriptions>
                  <Form.Item name="bankDebtAmount" label="Outstanding bank debt / 银行欠款" rules={[{ required: true, message: "Enter the outstanding bank debt." }]}>
                    <InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} />
                  </Form.Item>
                  <Form.Item
                    name="settlementDeadline"
                    label="Settlement deadline / 结算期限"
                    rules={[{ required: true, message: "Choose the settlement deadline." }]}
                    getValueProps={(value?: string) => ({ value: value ? dayjs(value) : null })}
                    normalize={(value: Dayjs | null) => value?.format("YYYY-MM-DD")}
                  >
                    <DatePicker className="fullWidth" format="DD MMM YYYY" />
                  </Form.Item>
                  <Form.Item name="settlementBankName" label="Bank name / 银行名称" rules={[{ required: true, whitespace: true }]}><AutoComplete options={settlementBanks.map(value => ({ value }))} filterOption={(input, option) => String(option?.value).toLowerCase().includes(input.toLowerCase())} /></Form.Item>
                  <Form.Item name="settlementBankAccountNumber" label="Bank account number / 银行户口号码" rules={[{ required: true, whitespace: true }]}><Input /></Form.Item>
                </> : <>
                  <Typography.Text strong>No debt<FieldHelp label="No debt evidence guidance">No debt: upload supporting evidence for the cash purchase or settled loan.</FieldHelp></Typography.Text>
                  <Upload accept=".pdf,.jpg,.jpeg,.png" maxCount={1} beforeUpload={file => { setSettlementEvidenceFile(file); return false; }} onRemove={() => setSettlementEvidenceFile(null)}>
                    <Button>Upload supporting document / 上传证明文件</Button>
                  </Upload>
                </>}
              </Form.Item>
            </> : <Typography.Text strong>Bank settlement<FieldHelp label="Previous owner settlement guidance">Finance will prepare the previous owner settlement<br />Your access can create the vehicle intake, but only Finance or Admin can create the settlement reminder.</FieldHelp></Typography.Text>}
          </StepsForm.StepForm>
          <StepsForm.StepForm name="review" title="Review">
            {vehicleCreateError ? <Alert
              type="error"
              showIcon
              message="Check the vehicle submission"
              description={vehicleCreateError}
            /> : null}
            <VehicleIntakeReview draft={vehicleIntakeDraft} customers={customers} owners={owners} pendingOwner={pendingOwnerDraft} hasSellerNric={Boolean(sellerNricFile)} hasVoc={Boolean(sellerVocFile)} canApproveVehicles={canApproveVehicles} />
          </StepsForm.StepForm>
        </StepsForm>
      </Modal>
      <Modal centered
        mask={{ closable: false }}
        title="Check Previous Owner NRIC / 核对原车主身份证"
        width={dialogWidths.form}
        open={sellerIdentityReviewOpen}
        onCancel={() => setSellerIdentityReviewOpen(false)}
        footer={null}
        destroyOnClose={false}
        className="recordCreateModal"
      >
        <Space direction="vertical" size={16} className="fullWidth">
          {!sellerIdentityReadFailed && !reviewedExistingOwner && !sellerIdentityManualEntry ? (
            <Alert
              className="compactOcrGuidanceAlert"
              type="info"
              showIcon
              message="Nothing has been created yet"
              description="Review the NRIC details below. The owner is created only when the vehicle intake is submitted."
            />
          ) : null}
          {sellerIdentityReadFailed && !sellerIdentityManualEntry ? (
            <Alert
              type="error"
              showIcon
              message="We couldn't read this NRIC"
              description="Make sure the entire card is visible, the image is clear, and there is no glare."
              action={(
                <Space className="identityFailureActions" wrap>
                  <Upload
                    accept="image/jpeg,image/png,image/webp"
                    maxCount={1}
                    showUploadList={false}
                    customRequest={(option) => void handleSellerIdentityUpload(option)}
                  >
                    <Button size="small" loading={sellerIdentityBusy}>Try another photo</Button>
                  </Upload>
                  <Button size="small" onClick={openManualSellerIdentityEntry}>Enter details manually</Button>
                </Space>
              )}
            />
          ) : reviewedExistingOwner ? (
            <>
              <Alert
                type="warning"
                showIcon
                message="A previous-owner record with this NRIC already exists"
                description="A duplicate record cannot be created. Use the existing previous owner for this vehicle intake."
              />
              <Descriptions bordered size="small" column={1}>
                <Descriptions.Item label="Owner name / 原车主姓名">{reviewedExistingOwner.name}</Descriptions.Item>
                <Descriptions.Item label="Phone / 电话">{reviewedExistingOwner.phone}</Descriptions.Item>
                <Descriptions.Item label="IC / 身份证">{reviewedExistingOwner.icNumber || "Not recorded"}</Descriptions.Item>
                <Descriptions.Item label="Address / 地址">{reviewedExistingOwner.address || "Not recorded"}</Descriptions.Item>
              </Descriptions>
              <Space className="formActions" wrap>
                <Button onClick={() => setSellerIdentityReviewOpen(false)}>Back</Button>
                <Button onClick={() => selectOwner(reviewedExistingOwner.id)}>View owner</Button>
                <Button type="primary" onClick={() => selectSellerIdentityOwner(reviewedExistingOwner)}>Use existing owner</Button>
              </Space>
            </>
          ) : sellerIdentityPreview || sellerIdentityManualEntry ? (
            <Form name="sellerIdentityReview" form={sellerIdentityReviewForm} layout="vertical" onFinish={(values) => void confirmNewOwnerFromIdentityCard(values)}>
              <Alert
                className="compactOcrGuidanceAlert vehicleIntakeOwnerReviewAlert"
                type="warning"
                showIcon
                message={sellerIdentityManualEntry ? "Enter previous owner details manually" : "No exact NRIC match was found"}
                description={sellerIdentityManualEntry
                  ? "Confirm every field before continuing. The system will stop a duplicate when the NRIC matches an existing record. A new owner still needs the NRIC image attached before final vehicle intake submission."
                  : "Review each field before confirming. A similar name may still be an existing owner."}
              />
              {possibleIdentityOwners.length ? (
                <Form.Item label="Possible existing owner / 可能已有原车主" tooltip={fieldTooltip("Select only when you have confirmed this is the same person.", "Possible existing owner / 可能已有原车主 guidance")}>
                  <Select
                    showSearch
                    optionFilterProp="label"
                    placeholder="Review similar owner names"
                    options={possibleIdentityOwners.map((owner) => ({ value: owner.id, label: `${owner.name} / ${owner.phone} / ${owner.icNumber || "No IC"}` }))}
                    onChange={(ownerId) => {
                      const owner = owners.find((item) => item.id === ownerId);
                      if (owner) selectSellerIdentityOwner(owner);
                    }}
                  />
                </Form.Item>
              ) : null}
              <Form.Item name="name" label="Owner Name / 原车主姓名" rules={[{ required: true, message: "Confirm the owner name." }]}>
                <Input />
              </Form.Item>
              <Form.Item name="phone" label="Phone / 电话" rules={[{ required: true, message: "Enter the previous owner phone number." }]} tooltip={fieldTooltip("NRIC does not contain a phone number. Enter it before continuing.", "Phone / 电话 guidance")}>
                <Input />
              </Form.Item>
              <Form.Item
                name="icNumber"
                label="IC / 身份证"
                normalize={(value?: string) => normalizeIdentityCardNumber(value)}
                rules={[
                  {
                    validator: async (_, value?: string) => {
                      if (value && normalizeIdentityCardNumber(value).length !== 12) throw new Error("Enter a complete 12-digit Malaysian IC number.");
                    }
                  }
                ]}
              >
                <Input placeholder="900101-01-1234" />
              </Form.Item>
              <Form.Item name="tinNumber" label="TIN / 税务编号" rules={[{ required: true, message: "Enter the seller TIN manually." }]}>
                <Input placeholder="Enter TIN number" />
              </Form.Item>
              <Form.Item name="address" label="Address / 地址"><Input.TextArea rows={3} /></Form.Item>
              <Form.Item className="formActions">
                <Space wrap>
                  <Button onClick={() => setSellerIdentityReviewOpen(false)}>Back</Button>
                  <Button type="primary" htmlType="submit">Confirm new previous owner</Button>
                </Space>
              </Form.Item>
            </Form>
          ) : null}
        </Space>
      </Modal>
      <Modal centered
        mask={{ closable: false }}
        title="Generate Purchase Invoice / 生成收车发票"
        width={dialogWidths.form}
        open={purchaseInvoiceCreateOpen}
        onCancel={() => {
          if (purchaseInvoiceGenerating) return;
          setPurchaseInvoiceCreateOpen(false);
        }}
        destroyOnClose
        className="recordCreateModal"
        footer={[
          <Button key="cancel" onClick={() => setPurchaseInvoiceCreateOpen(false)} disabled={purchaseInvoiceGenerating}>Cancel</Button>,
          <Button
            key="generate"
            type="primary"
            loading={purchaseInvoiceGenerating}
            disabled={Boolean(purchaseInvoiceGenerationBlocker) || Boolean(selectedOwnerPurchaseInvoice)}
            onClick={async () => {
              if (purchaseInvoiceGenerationBlocker) {
                message.warning(purchaseInvoiceGenerationBlocker);
                return;
              }
              if (!selectedVehicle) return;

              setPurchaseInvoiceGenerating(true);
              try {
                const effectivePurchasePrice = effectivePurchaseInvoiceAmount(selectedVehicle);
                const dealerCharges = purchaseInvoiceDealerCharges(selectedVehicle);
                const invoice = await onGeneratePurchaseInvoice(selectedVehicle.id, {
                  expectedOwnerId: selectedVehicleOwner?.id ?? "00000000-0000-0000-0000-000000000000",
                  expectedPurchasePrice: effectivePurchasePrice,
                  expectedIntakeDate: selectedVehicle.intakeDate!,
                  expectedSupplierId: dealerPurchaseSource ? selectedPurchaseInvoiceSupplier?.id : undefined,
                  expectedDealerProcessingFee: dealerCharges.processingFee,
                  expectedDealerTrailerFee: dealerCharges.trailerFee,
                  expectedDealerParkingFee: dealerCharges.parkingFee,
                  expectedDealerLateCharge: dealerCharges.lateCharge,
                  expectedDealerDiscount: dealerCharges.discount,
                  expectedPurchaseInvoiceTotal: expectedPurchaseInvoiceTotal(selectedVehicle)
                });
                setPurchaseInvoiceCreateOpen(false);
                selectPurchaseInvoice(invoice.id);
              } catch {
                // The App mutation wrapper has displayed the structured API failure. Keep the reviewed source visible.
              } finally {
                setPurchaseInvoiceGenerating(false);
              }
            }}
          >
            Generate formal purchase invoice
          </Button>
        ]}
      >
        <Space direction="vertical" size={16} className="fullWidth purchaseInvoiceGenerationSummary">
          <Alert type="warning" showIcon message="Review the confirmed intake source before issuing" description="Generate creates the official invoice number and PDF immediately. It does not create a draft, Supplier, or editable manual invoice number." />
          <Descriptions size="small" column={1} bordered>
            <Descriptions.Item label="Car plate">{selectedVehicle?.plateNumber || "Not selected"}</Descriptions.Item>
            <Descriptions.Item label="Vehicle">{selectedVehicle ? `${selectedVehicle.year} ${selectedVehicle.make} ${selectedVehicle.model}` : "Not selected"}</Descriptions.Item>
            {dealerPurchaseSource ? (
              <Descriptions.Item label="Dealer supplier / 车行供应商">
                <Select
                  className="fullWidth"
                  value={purchaseInvoiceSupplierId}
                  placeholder="Select an active dealer supplier"
                  onChange={setPurchaseInvoiceSupplierId}
                  options={supplierMaster.filter(isSupplierUsable).map((supplier) => ({ value: supplier.id, label: `${supplier.companyName} · ${supplier.phone}` }))}
                />
              </Descriptions.Item>
            ) : (
              <Descriptions.Item label="Previous owner">{selectedVehicleOwner ? `${selectedVehicleOwner.name} · ${selectedVehicleOwner.phone}` : "Missing"}</Descriptions.Item>
            )}
            {canApproveVehicles && selectedVehicle ? (() => {
              const charges = purchaseInvoiceDealerCharges(selectedVehicle);
              return <>
                <Descriptions.Item label="Canonical purchase / 原始收车价">{formatMoney(effectivePurchaseInvoiceAmount(selectedVehicle))}</Descriptions.Item>
                {(hasDealerFeeFields(selectedVehicle.purchaseSource) || Object.values(charges).some(amount => amount > 0)) && <>
                  <Descriptions.Item label="Processing fee">{formatMoney(charges.processingFee)}</Descriptions.Item>
                  <Descriptions.Item label="Trailer / transport fee">{formatMoney(charges.trailerFee)}</Descriptions.Item>
                  <Descriptions.Item label="Parking fee">{formatMoney(charges.parkingFee)}</Descriptions.Item>
                  <Descriptions.Item label="Late charge">{formatMoney(charges.lateCharge)}</Descriptions.Item>
                  <Descriptions.Item label="Discount">-{formatMoney(charges.discount)}</Descriptions.Item>
                </>}
                <Descriptions.Item label="Reviewed invoice total / 已审核发票总额"><Typography.Text strong>{formatMoney(expectedPurchaseInvoiceTotal(selectedVehicle))}</Typography.Text></Descriptions.Item>
              </>;
            })() : null}
            <Descriptions.Item label="Intake date">{selectedVehicle?.intakeDate || "Missing"}</Descriptions.Item>
            <Descriptions.Item label="Optional seller data">IC, TIN and address stay blank when the approved Owner record has no value. They are never guessed.</Descriptions.Item>
          </Descriptions>
          {selectedOwnerPurchaseInvoice && <Alert type="warning" showIcon message="Formal invoice already generated" description="Open the current invoice details and PDF instead of creating a duplicate." />}
          {purchaseInvoiceGenerationBlocker && <Alert type="warning" showIcon message="Generation blocked" description={purchaseInvoiceGenerationBlocker} />}
        </Space>
      </Modal>
      <BusinessDialog
        mask={{ closable: false }}
        title="Purchase Invoice Details / 收车发票详情"
        width={dialogWidths.formWide}
        open={purchaseInvoiceEditorOpen}
        onClose={() => setPurchaseInvoiceEditorOpen(false)}
        destroyOnClose
        className="recordEditDrawer"
      >
        {selectedPurchaseInvoice?.sourceType === "OwnerAcquisition" ? (
          <OwnerPurchaseInvoiceDetails invoice={selectedPurchaseInvoice} onCreateRevision={onCreatePurchaseInvoiceRevision} />
        ) : <Form
          name="purchaseInvoiceEdit"
          key={selectedPurchaseInvoice?.id ?? "purchase-invoice-edit"}
          layout="vertical"
          className="drawerForm"
          initialValues={{ ...selectedPurchaseInvoice, invoiceDate: selectedPurchaseInvoice?.invoiceDate ? dayjs(selectedPurchaseInvoice.invoiceDate) : dayjs(), purchaseDate: selectedPurchaseInvoice?.purchaseDate ? dayjs(selectedPurchaseInvoice.purchaseDate) : undefined, lines: selectedPurchaseInvoice?.lines ?? [] }}
          onFinish={async (values) => {
            if (!selectedPurchaseInvoice) return;
            const invoice: PurchaseInvoice = {
              ...selectedPurchaseInvoice,
              vehicleId: values.vehicleId,
              supplierId: values.supplierId,
              invoiceNumber: values.invoiceNumber,
              invoiceDate: values.invoiceDate.format("YYYY-MM-DD"),
              purchaseDate: values.purchaseDate?.format("YYYY-MM-DD"),
              paymentReference: values.paymentReference,
              amount: (values.lines ?? []).reduce((total: number, line: { amount?: number }) => total + Number(line.amount ?? 0), 0),
              lines: (values.lines ?? []).map((line: { id?: string; lineType: string; description: string; amount: number; capitaliseIntoVehicleCost?: boolean }) => ({ ...line, id: line.id ?? newId(), purchaseInvoiceId: selectedPurchaseInvoice.id, amount: Number(line.amount ?? 0), capitaliseIntoVehicleCost: Boolean(line.capitaliseIntoVehicleCost) })) as PurchaseInvoice["lines"]
            };
            const blockReason = purchaseInvoiceCreateBlockReason(invoice, purchaseInvoices);
            if (blockReason) {
              message.warning(blockReason);
              return;
            }

            await onUpdatePurchaseInvoice(invoice);
            setPurchaseInvoiceEditorOpen(false);
          }}
        >
          <Form.Item name="id" label="Selected Purchase Invoice"><Select options={purchaseInvoices.map((invoice) => ({ value: invoice.id, label: `${plateFor(vehicles, invoice.vehicleId)} / ${invoice.invoiceNumber}` }))} onChange={selectPurchaseInvoice} /></Form.Item>
          <Form.Item name="vehicleId" label="Car Plate" rules={[{ required: true }]}><Select options={vehicles.map((vehicle) => ({ value: vehicle.id, label: vehicle.plateNumber }))} /></Form.Item>
          <Form.Item name="supplierId" label="Supplier" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={supplierMaster.filter((supplier) => isSupplierUsable(supplier) || supplier.id === selectedPurchaseInvoice?.supplierId).map((supplier) => ({ value: supplier.id, label: supplier.status === "Inactive" ? `${supplier.companyName} (Inactive; retained record)` : supplier.companyName, disabled: supplier.status === "Inactive" }))} /></Form.Item>
          <Form.Item name="invoiceNumber" label="Invoice Number" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="invoiceDate" label="Invoice Date" rules={[{ required: true }]}><DatePicker className="fullWidth" /></Form.Item>
          <Form.Item name="purchaseDate" label="Purchase Date"><DatePicker className="fullWidth" /></Form.Item>
          <Form.Item name="paymentReference" label="Payment Reference"><Input /></Form.Item>
          <PurchaseInvoiceLineFields />
          <Form.Item className="formActions"><Button type="primary" htmlType="submit" disabled={!selectedPurchaseInvoice}>Update Purchase Invoice</Button></Form.Item>
        </Form>}
      </BusinessDialog>
      {false && <ProCard id="contacts-card" title="Customer & Owner Details / 客户与原车主">
        <Tabs
          items={[
            {
              key: "customers",
              label: "Customers",
              children: (
                <Space direction="vertical" size={16} className="fullWidth">
                  <div className="tableToolbar">
                    <Typography.Text type="secondary">Customer records used by leads, loans, delivery and finance.</Typography.Text>
                    <Button type="primary" onClick={() => setCustomerCreateOpen(true)}>New Customer</Button>
                  </div>
                  <OperationsProTable rowKey="id" columns={customerColumns} dataSource={customers} pagination={tablePagination(5)} scroll={{ x: 720 }} locale={{ emptyText: "No customer records yet." }} />
                  <Modal mask={{ closable: false }} centered
                    title="New Customer / 新增客户"
                    width={dialogWidths.form}
                    open={customerCreateOpen}
                    onCancel={() => setCustomerCreateOpen(false)}
                    footer={null}
                    destroyOnClose
                    className="recordCreateModal"
                  >
                  <Form name="vehicleCustomerCreate" layout="vertical" className="modalForm" onFinish={(values) => {
                    const customer: Customer = {
                      id: newId(),
                      name: values.name,
                      phone: values.phone,
                      icNumber: values.icNumber,
                      tinNumber: values.tinNumber,
                      email: values.email,
                      address: values.address,
                      notes: values.notes
                    };
                    const blockReason = customerCreateBlockReason(customer, customers);
                    if (blockReason) {
                      message.warning(blockReason);
                      return;
                    }

                    onCreateCustomer(customer);
                    setCustomerCreateOpen(false);
                  }}>
                    <Form.Item name="name" label="Customer Name / 客户姓名" rules={[{ required: true }]}><Input /></Form.Item>
                    <Form.Item name="phone" label="Phone / 电话" rules={[{ required: true }]}><Input /></Form.Item>
                    <Form.Item name="icNumber" label={shortformLabel("IC / 身份证", "Identity card number")}><Input /></Form.Item>
                    <Form.Item name="tinNumber" label="TIN / Tax identification number"><Input /></Form.Item>
                    <Form.Item name="email" label="Email"><Input /></Form.Item>
                    <Form.Item name="address" label="Address / 地址"><Input placeholder="Customer address for invoice/delivery" /></Form.Item>
                    <Form.Item name="notes" label="Notes / 备注"><Input placeholder="Customer detail note" /></Form.Item>
                    <Form.Item className="formActions"><Button type="primary" htmlType="submit">Create Customer</Button></Form.Item>
                  </Form>
                  </Modal>
                  {false && <Form
                    name="vehicleLegacyCustomerEdit"
                    key={selectedCustomer?.id ?? "customer-edit"}
                    layout="vertical"
                    className="formGrid"
                    initialValues={selectedCustomer}
                    onFinish={(values) => {
                      if (!selectedCustomer) return;
                      const customer: Customer = {
                        ...selectedCustomer,
                        name: values.name,
                        phone: values.phone,
                        icNumber: values.icNumber,
                        tinNumber: values.tinNumber,
                        email: values.email,
                        address: values.address,
                        notes: values.notes
                      };
                      const blockReason = customerCreateBlockReason(customer, customers);
                      if (blockReason) {
                        message.warning(blockReason);
                        return;
                      }

                      onUpdateCustomer(customer);
                    }}
                  >
                    <Form.Item name="id" label="Edit Customer"><Select options={customers.map((customer) => ({ value: customer.id, label: customerSelectLabel(customer) }))} onChange={selectCustomer} /></Form.Item>
                    <Form.Item name="name" label="Customer Name / 客户姓名" rules={[{ required: true }]}><Input /></Form.Item>
                    <Form.Item name="phone" label="Phone / 电话" rules={[{ required: true }]}><Input /></Form.Item>
                    <Form.Item name="icNumber" label={shortformLabel("IC / 身份证", "Identity card number")}><Input /></Form.Item>
                    <Form.Item name="tinNumber" label="TIN / Tax identification number"><Input /></Form.Item>
                    <Form.Item name="email" label="Email"><Input /></Form.Item>
                    <Form.Item name="address" label="Address / 地址"><Input placeholder="Customer address for invoice/delivery" /></Form.Item>
                    <Form.Item name="notes" label="Notes / 备注"><Input placeholder="Customer detail note" /></Form.Item>
                    <Form.Item className="formActions"><Button type="primary" htmlType="submit" disabled={!selectedCustomer}>Update Customer</Button></Form.Item>
                  </Form>}
                </Space>
              )
            },
            {
              key: "owners",
              label: "Owners",
              children: (
                <Space direction="vertical" size={16} className="fullWidth">
                  <div className="tableToolbar">
                    <Typography.Text type="secondary">Previous owner records for vehicle intake and settlement.</Typography.Text>
                    <Button type="primary" onClick={() => setOwnerCreateOpen(true)}>New Owner</Button>
                  </div>
                  <OperationsProTable rowKey="id" columns={ownerColumns} dataSource={owners} pagination={tablePagination(5)} scroll={{ x: 520 }} locale={{ emptyText: "No previous owner records yet." }} />
                  <Modal mask={{ closable: false }} centered
                    title="New Owner / 新增原车主"
                    width={dialogWidths.form}
                    open={ownerCreateOpen}
                    onCancel={() => setOwnerCreateOpen(false)}
                    footer={null}
                    destroyOnClose
                    className="recordCreateModal"
                  >
                  <Form name="vehicleOwnerCreate" layout="vertical" className="modalForm" onFinish={(values) => {
                    const owner: Owner = {
                      id: newId(),
                      name: values.name,
                      phone: values.phone,
                      icNumber: formatIdentityCardNumber(values.icNumber)
                    };
                    const blockReason = ownerCreateBlockReason(owner, owners);
                    if (blockReason) {
                      message.warning(blockReason);
                      return;
                    }

                    onCreateOwner(owner);
                    setOwnerCreateOpen(false);
                  }}>
                    <Form.Item name="name" label="Owner Name / 原车主姓名" rules={[{ required: true }]}><Input /></Form.Item>
                    <Form.Item name="phone" label="Phone / 电话" rules={[{ required: true }]}><Input /></Form.Item>
                    <Form.Item name="icNumber" label={shortformLabel("IC / 身份证", "Identity card number")}><Input /></Form.Item>
                    <Form.Item className="formActions"><Button type="primary" htmlType="submit">Create Owner</Button></Form.Item>
                  </Form>
                  </Modal>
                  {false && <Form
                    name="vehicleLegacyOwnerEdit"
                    key={selectedOwner?.id ?? "owner-edit"}
                    layout="vertical"
                    className="formGrid"
                    initialValues={selectedOwner}
                    onFinish={(values) => {
                      if (!selectedOwner) return;
                      const owner: Owner = {
                        ...selectedOwner,
                        name: values.name,
                        phone: values.phone,
                        icNumber: formatIdentityCardNumber(values.icNumber)
                      };
                      const blockReason = ownerCreateBlockReason(owner, owners);
                      if (blockReason) {
                        message.warning(blockReason);
                        return;
                      }

                      onUpdateOwner(owner);
                    }}
                  >
                    <Form.Item name="id" label="Edit Owner"><Select options={owners.map((owner) => ({ value: owner.id, label: `${owner.name} / ${owner.phone}` }))} onChange={selectOwner} /></Form.Item>
                    <Form.Item name="name" label="Owner Name / 原车主姓名" rules={[{ required: true }]}><Input /></Form.Item>
                    <Form.Item name="phone" label="Phone / 电话" rules={[{ required: true }]}><Input /></Form.Item>
                    <Form.Item name="icNumber" label={shortformLabel("IC / 身份证", "Identity card number")}><Input /></Form.Item>
                    <Form.Item className="formActions"><Button type="primary" htmlType="submit" disabled={!selectedOwner}>Update Owner</Button></Form.Item>
                  </Form>}
                </Space>
              )
            }
          ]}
        />
      </ProCard>}
      <Modal centered
        mask={{ closable: false }}
        title="New Customer / 新增客户"
        width={dialogWidths.form}
        open={customerCreateOpen}
        onCancel={() => {
          setCustomerCreateOpen(false);
          setCustomerCreateForLoanVehicleId("");
          setCustomerCreateForVehicleDetails(false);
        }}
        footer={null}
        destroyOnClose
        closable={!customerCreating}
        keyboard={!customerCreating}
        className="recordCreateModal"
      >
        <Form name="vehicleCustomerDetailsCreate" layout="vertical" className="modalForm" onFinish={async (values) => {
          const customer: Customer = {
            id: newId(),
            name: values.name,
            phone: values.phone,
            icNumber: formatIdentityCardNumber(values.icNumber),
            tinNumber: values.tinNumber,
            email: values.email,
            address: values.address,
            notes: values.notes
          };
          const blockReason = customerCreateBlockReason(customer, customers);
          if (blockReason) {
            message.warning(blockReason);
            return;
          }

          setCustomerCreating(true);
          try {
            await onCreateCustomer(customer);
            const loanVehicleId = customerCreateForLoanVehicleId;
            const vehicleDetails = customerCreateForVehicleDetails;
            setCustomerCreateForLoanVehicleId("");
            setCustomerCreateForVehicleDetails(false);
            setCustomerCreateOpen(false);
            if (loanVehicleId) {
              selectVehicle(loanVehicleId);
              setLoanHandoffCustomerId(customer.id);
              setLoanHandoffVehicleId(loanVehicleId);
            }
            if (vehicleDetails && selectedVehicle) {
              await onUpdate({ ...selectedVehicle, customerId: customer.id });
            }
          } catch {
            // The parent surfaces the API error. Keep the customer form open for correction.
          } finally {
            setCustomerCreating(false);
          }
        }}>
          <Form.Item name="name" label="Customer Name / 客户姓名" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="phone" label="Phone / 电话" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="icNumber" label={shortformLabel("IC / 身份证", "Identity card number")}><Input /></Form.Item>
          <Form.Item name="tinNumber" label="TIN / Tax identification number"><Input /></Form.Item>
          <Form.Item name="email" label="Email"><Input /></Form.Item>
          <Form.Item name="address" label="Address / 地址"><Input placeholder="Customer address for invoice/delivery" /></Form.Item>
          <Form.Item name="notes" label="Notes / 备注"><Input placeholder="Customer detail note" /></Form.Item>
          <Form.Item className="formActions"><Button type="primary" htmlType="submit" loading={customerCreating}>{customerCreateForLoanVehicleId ? "Create & Continue" : "Create Customer"}</Button></Form.Item>
        </Form>
      </Modal>
      <Modal centered
        mask={{ closable: false }}
        title="New Owner / 新增原车主"
        width={dialogWidths.form}
        open={ownerCreateOpen}
        onCancel={() => {
          setOwnerCreateOpen(false);
          setOwnerCreateForVehicleDetails(false);
        }}
        footer={null}
        destroyOnClose
        className="recordCreateModal"
      >
        <Form name="vehicleOwnerDetailsCreate" layout="vertical" className="modalForm" onFinish={async (values) => {
          const owner: Owner = {
            id: newId(),
            name: values.name,
            phone: values.phone,
            icNumber: values.icNumber,
            tinNumber: values.tinNumber,
            address: values.address
          };
          const blockReason = ownerCreateBlockReason(owner, owners);
          if (blockReason) {
            message.warning(blockReason);
            return;
          }

          await onCreateOwner(owner);
          const vehicleDetails = ownerCreateForVehicleDetails;
          setOwnerCreateForVehicleDetails(false);
          setOwnerCreateOpen(false);
          if (vehicleDetails && selectedVehicle) {
            await onUpdate({ ...selectedVehicle, ownerId: owner.id });
          }
        }}>
          <Form.Item name="name" label="Owner Name / 原车主姓名" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="phone" label="Phone / 电话" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="icNumber" label={shortformLabel("IC / 身份证", "Identity card number")}><Input /></Form.Item>
          <Form.Item name="tinNumber" label="TIN / Tax identification number"><Input /></Form.Item>
          <Form.Item name="address" label="Address / 地址"><Input placeholder="Previous owner address" /></Form.Item>
          <Form.Item className="formActions"><Button type="primary" htmlType="submit">Create Owner</Button></Form.Item>
        </Form>
      </Modal>
      <BusinessDialog
        mask={{ closable: false }}
        title="Customer Details / 客户详情"
        width={dialogWidths.form}
        open={customerEditorOpen}
        onClose={() => setCustomerEditorOpen(false)}
        destroyOnClose
        className="recordEditDrawer"
      >
        <Form
          name="vehicleCustomerEdit"
          key={selectedCustomer?.id ?? "customer-edit-drawer"}
          layout="vertical"
          className="drawerForm"
          initialValues={selectedCustomer}
          onFinish={(values) => {
            if (!selectedCustomer) return;
            const customer: Customer = {
              ...selectedCustomer,
              name: values.name,
              phone: values.phone,
              icNumber: values.icNumber,
              tinNumber: values.tinNumber,
              email: values.email,
              address: values.address,
              notes: values.notes
            };
            const blockReason = customerCreateBlockReason(customer, customers);
            if (blockReason) {
              message.warning(blockReason);
              return;
            }

            onUpdateCustomer(customer);
            setCustomerEditorOpen(false);
          }}
        >
          <Form.Item name="id" label="Selected Customer"><Select options={customers.map((customer) => ({ value: customer.id, label: customerSelectLabel(customer) }))} onChange={selectCustomer} /></Form.Item>
          <Form.Item name="name" label="Customer Name / 客户姓名" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="phone" label="Phone / 电话" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="icNumber" label={shortformLabel("IC / 身份证", "Identity card number")}><Input /></Form.Item>
          <Form.Item name="tinNumber" label="TIN / Tax identification number"><Input /></Form.Item>
          <Form.Item name="email" label="Email"><Input /></Form.Item>
          <Form.Item name="address" label="Address / 地址"><Input placeholder="Customer address for invoice/delivery" /></Form.Item>
          <Form.Item name="notes" label="Notes / 备注"><Input placeholder="Customer detail note" /></Form.Item>
          <Form.Item className="formActions"><Button type="primary" htmlType="submit" disabled={!selectedCustomer}>Update Customer</Button></Form.Item>
        </Form>
      </BusinessDialog>
      <BusinessDialog
        mask={{ closable: false }}
        title="Owner Details / 原车主详情"
        width={dialogWidths.form}
        open={ownerEditorOpen}
        onClose={() => setOwnerEditorOpen(false)}
        destroyOnClose
        className="recordEditDrawer"
      >
        <Form
          name="vehicleOwnerEdit"
          key={selectedOwner?.id ?? "owner-edit-drawer"}
          layout="vertical"
          className="drawerForm"
          initialValues={selectedOwner}
          onFinish={(values) => {
            if (!selectedOwner) return;
            const owner: Owner = {
              ...selectedOwner,
              name: values.name,
              phone: values.phone,
              icNumber: formatIdentityCardNumber(values.icNumber),
              tinNumber: values.tinNumber,
              address: values.address
            };
            const blockReason = ownerCreateBlockReason(owner, owners);
            if (blockReason) {
              message.warning(blockReason);
              return;
            }

            onUpdateOwner(owner);
            setOwnerEditorOpen(false);
          }}
        >
          <Form.Item name="id" label="Selected Owner"><Select options={owners.map((owner) => ({ value: owner.id, label: `${owner.name} / ${owner.phone}` }))} onChange={selectOwner} /></Form.Item>
          <Form.Item name="name" label="Owner Name / 原车主姓名" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="phone" label="Phone / 电话" rules={[{ required: true }]}><Input /></Form.Item>
          <Form.Item name="icNumber" label={shortformLabel("IC / 身份证", "Identity card number")}><Input /></Form.Item>
          <Form.Item name="tinNumber" label="TIN / Tax identification number"><Input /></Form.Item>
          <Form.Item name="address" label="Address / 地址"><Input placeholder="Previous owner address" /></Form.Item>
          <Form.Item className="formActions"><Button type="primary" htmlType="submit" disabled={!selectedOwner}>Update Owner</Button></Form.Item>
        </Form>
      </BusinessDialog>
      {false && <ProCard title="Photo & Document Upload / 照片与文件上传">
        <Form name="vehicleLegacyUpload" layout="vertical" className="formGrid">
          <Form.Item label="Car Plate">
            <Select
              value={selectedVehicleId || undefined}
              placeholder="Select vehicle"
              options={vehicles.map((vehicle) => ({ value: vehicle.id, label: `${vehicle.plateNumber} - ${vehicle.make} ${vehicle.model}` }))}
              onChange={selectVehicle}
            />
          </Form.Item>
          <Form.Item label="Website Photo">
            <Upload
              accept="image/jpeg,image/png,image/webp"
              disabled={uploadDisabled}
              multiple
              maxCount={12}
              showUploadList
              customRequest={(option) => {
                void onUploadPhoto(selectedVehicleId, option.file as File)
                  .then(async () => {
                    await loadUploads();
                    option.onSuccess?.({}, option.file);
                  })
                  .catch((error: Error) => option.onError?.(error));
              }}
            >
              <Button icon={<UploadOutlined />} disabled={uploadDisabled}>Upload Website Photos</Button>
            </Upload>
          </Form.Item>
          <Form.Item label="Document Type">
            <Select<DocumentCategory>
              value={documentCategory}
              onChange={setDocumentCategory}
              options={[
                    { value: "Voc", label: shortformLabel("VOC", "Vehicle ownership certificate") },
                    { value: "IdentityCard", label: shortformLabel("IC", "Customer identity card") },
                    { value: "ApDocument", label: shortformLabel("AP Document", "Approved permit document") },
                { value: "StatusReceipt", label: "Status Receipt" },
                { value: "LoanDocument", label: "Loan Document" },
                { value: "DeliveryDocument", label: "Delivery Document" },
                { value: "Policy", label: "Policy" },
                { value: "RoadTaxReceipt", label: "Road Tax Receipt" },
                { value: "RepairInvoice", label: "Repair Invoice" }
              ]}
            />
          </Form.Item>
          <Form.Item label="Document Upload">
            <Upload
              accept=".pdf,.jpg,.jpeg,.png,.webp"
              disabled={uploadDisabled}
              multiple
              maxCount={12}
              showUploadList
              customRequest={(option) => {
                void onUploadDocument(selectedVehicleId, option.file as File, documentCategory)
                  .then(async () => {
                    await loadUploads();
                    option.onSuccess?.({}, option.file);
                  })
                  .catch((error: Error) => option.onError?.(error));
              }}
            >
              <Button icon={<UploadOutlined />} disabled={uploadDisabled}>Upload Documents</Button>
            </Upload>
          </Form.Item>
        </Form>
        <OperationsProTable
          rowKey="id"
          columns={photoColumns}
          dataSource={photos}
          pagination={tablePagination(5)}
          scroll={{ x: 820 }}
        />
        <OperationsProTable
          rowKey="id"
          columns={documentColumns}
          dataSource={documents}
          pagination={tablePagination(5)}
          scroll={{ x: 760 }}
        />
      </ProCard>}
      <Modal width={dialogWidths.compact} centered
        title="Delete saved vehicle photo?"
        open={Boolean(photoDeleteConfirmation)}
        onCancel={() => {
          if (photoDeleteDialogSubmitting) return;
          setPhotoDeleteConfirmation(null);
          setPhotoDeleteError(null);
        }}
        onOk={async () => {
          if (!photoDeleteConfirmation) return;
          const pending = photoDeleteConfirmation;
          setPhotoDeleteDialogSubmitting(true);
          try {
            const deleted = await deleteSavedPhoto(pending.vehicleId, pending.photo.id);
            if (deleted) {
              setPhotoDeleteConfirmation(null);
              setPhotoDeleteError(null);
            }
          } finally {
            setPhotoDeleteDialogSubmitting(false);
          }
        }}
        okText="Delete photo"
        okButtonProps={{ danger: true }}
        cancelText="Keep photo"
        confirmLoading={photoDeleteDialogSubmitting}
        maskClosable={!photoDeleteDialogSubmitting}
        closable={!photoDeleteDialogSubmitting}
        keyboard={!photoDeleteDialogSubmitting}
        destroyOnClose
      >
        {photoDeleteConfirmation ? (
          <Space direction="vertical" size={12} className="fullWidth">
            <Typography.Text strong>{photoDeleteConfirmation.photo.fileName}</Typography.Text>
            <Alert
              type="warning"
              showIcon
              message="Permanent removal"
              description={vehiclePhotoDeleteConfirmationText(photoDeleteConfirmation.photo.fileName)}
            />
            {photoDeleteError ? (
              <Alert
                type="error"
                showIcon
                message="Photo was not deleted"
                description={photoDeleteError}
              />
            ) : null}
          </Space>
        ) : null}
      </Modal>
      </Space>
    </>
  );
}

function ocrText(value: string | number | undefined, fallback: string) {
  const normalized = value === undefined || value === null ? "" : String(value).trim();
  return normalized || fallback;
}

function ocrOptionalText(value: string | number | undefined, fallback: string | undefined) {
  const normalized = value === undefined || value === null ? "" : String(value).trim();
  return normalized || fallback;
}

function tablePagination(pageSize = 8): TablePaginationConfig {
  return { defaultPageSize: 10, showSizeChanger: true, pageSizeOptions: [10, 20, 30] };
}

export function formatDocumentTimestamp(value: unknown) {
  return formatDisplayDateTime(typeof value === "string" ? value : undefined);
}

function documentCategoryLabel(category: DocumentCategory) {
  return category
    .replace(/([A-Z])/g, " $1")
    .replace(/^./, (value) => value.toUpperCase())
    .trim();
}

function shortformLabel(label: string, title: string) {
  return (
    <Tooltip title={title}>
      <span>{label}</span>
    </Tooltip>
  );
}

function plateFor(vehicles: Vehicle[], vehicleId: string) {
  return vehicles.find((vehicle) => vehicle.id === vehicleId)?.plateNumber ?? "Unknown";
}

function contactFor<T extends { id: string; name: string; phone: string }>(contacts: T[], contactId?: string) {
  const contact = contacts.find((item) => item.id === contactId);
  return contact ? `${contact.name} / ${contact.phone}` : "-";
}

function documentOwnershipLabel(document: Pick<VehicleDocument, "ownershipType" | "customerId" | "ownerId"> | Pick<VehicleOcrJob["document"], "ownershipType" | "customerId" | "ownerId">, customers: Customer[], owners: Owner[]) {
  if (document.ownershipType === "Seller") return `Previous owner / 原车主: ${contactFor(owners, document.ownerId)}`;
  if (document.ownershipType === "Buyer") return `Buyer / 买家: ${contactFor(customers, document.customerId)}`;
  return "Vehicle / 车辆";
}

function ocrField(job: VehicleOcrJob, fieldName: string) {
  const value = job.result?.fields?.[fieldName];
  return value === undefined || value === null || value === "" ? undefined : String(value);
}

function ocrAmount(job: VehicleOcrJob) {
  const value = ocrField(job, "amount") ?? ocrField(job, "nettPrice") ?? ocrField(job, "salesPrice");
  if (!value) return "-";
  const numeric = Number(value);
  return Number.isFinite(numeric) ? formatMoney(numeric) : value;
}

export function effectiveRepairCost(vehicle: Pick<Vehicle, "id" | "refurbishmentTotal" | "repairCost">, repairs: RepairJob[]) {
  if (vehicle.repairCost !== undefined) return vehicle.repairCost;
  const finalRepairs = repairs.filter((repair) => repair.vehicleId === vehicle.id && isRepairCostFinal(repair));
  return finalRepairs.length > 0
    ? finalRepairs.reduce((total, repair) => total + repair.cost, 0)
    : vehicle.refurbishmentTotal;
}

export function effectiveCommissionCost(vehicle: Pick<Vehicle, "id" | "commissionTotal">, brokerCommissions: BrokerCommission[]) {
  const effectiveCommissions = brokerCommissions.filter((commission) => commission.vehicleId === vehicle.id && isCommissionFinanciallyEffective(commission));
  return effectiveCommissions.length > 0
    ? effectiveCommissions.reduce((total, commission) => total + commission.amount, 0)
    : vehicle.commissionTotal;
}

export function effectivePickupAllowanceCost(vehicle: Pick<Vehicle, "id" | "outstationPickupAllowance">, paymentVouchers: PaymentVoucher[]) {
  const vehicleVouchers = paymentVouchers.filter((voucher) => voucher.vehicleId === vehicle.id);
  return vehicleVouchers.length > 0
    ? vehicleVouchers.reduce((total, voucher) => total + voucher.amount, 0)
    : vehicle.outstationPickupAllowance ?? 0;
}

export function effectivePurchaseCost(vehicle: Pick<Vehicle, "purchasePrice" | "modifiedPurchasePrice">) {
  return vehicle.modifiedPurchasePrice ?? vehicle.purchasePrice;
}

export function estimatedVehicleProfit(
  vehicle: Vehicle,
  repairCost = vehicle.refurbishmentTotal,
  commissionCost = vehicle.commissionTotal,
  pickupAllowanceCost = vehicle.outstationPickupAllowance ?? 0
) {
  return vehicle.sellingPrice + vehicle.additionalCharges - effectivePurchaseCost(vehicle) - repairCost - commissionCost - pickupAllowanceCost;
}

export function vehicleSoldInAnalyticsPeriod(vehicle: Vehicle, period?: DashboardAnalyticsPeriod) {
  if (!period?.from || !period.to) return true;
  if (!vehicle.soldAt) return false;
  const soldDate = singaporeTodayIsoDate(new Date(vehicle.soldAt));
  return soldDate >= period.from && soldDate <= period.to;
}

export function filterVehiclesForDashboardFocus(
  vehicles: Vehicle[],
  dashboardFocus?: DashboardVehicleFocus,
  dashboardAnalyticsPeriod?: DashboardAnalyticsPeriod,
  todayIsoDate = singaporeTodayIsoDate()
) {
  if (dashboardFocus === "stock" || dashboardFocus === "profit") return vehicles.filter((vehicle) => vehicle.status !== "Sold");
  if (dashboardFocus === "sold") return vehicles.filter((vehicle) => vehicle.status === "Sold" && vehicleSoldInAnalyticsPeriod(vehicle, dashboardAnalyticsPeriod));
  if (dashboardFocus === "fresh") return vehicles.filter((vehicle) => vehicle.status !== "Sold" && vehicleAgeInDays(vehicle, todayIsoDate) <= 30);
  if (dashboardFocus === "watch") return vehicles.filter((vehicle) => vehicle.status !== "Sold" && vehicleAgeInDays(vehicle, todayIsoDate) > 30 && vehicleAgeInDays(vehicle, todayIsoDate) <= 60);
  if (dashboardFocus === "aging") return vehicles.filter((vehicle) => vehicle.status !== "Sold" && vehicleAgeInDays(vehicle, todayIsoDate) > 60);
  return vehicles;
}

function vehicleAgeInDays(vehicle: Pick<Vehicle, "intakeDate">, todayIsoDate: string) {
  if (!vehicle.intakeDate) return 0;
  const today = Date.parse(`${todayIsoDate}T00:00:00Z`);
  const intakeDate = Date.parse(`${vehicle.intakeDate}T00:00:00Z`);
  return Math.max(0, Math.floor((today - intakeDate) / (24 * 60 * 60 * 1000)));
}

export function compareVehicleIntakeDates(left?: string, right?: string, leftAt?: string, rightAt?: string) {
  const leftTime = parseVehicleIntakeTimestamp(leftAt, left);
  const rightTime = parseVehicleIntakeTimestamp(rightAt, right);
  if (leftTime === rightTime) return 0;
  return rightTime - leftTime;
}

function parseVehicleIntakeTimestamp(intakeAt?: string, intakeDate?: string) {
  if (intakeAt) {
    const timestamp = Date.parse(intakeAt);
    if (!Number.isNaN(timestamp)) return timestamp;
  }

  if (intakeDate) {
    const date = Date.parse(`${intakeDate}T00:00:00Z`);
    if (!Number.isNaN(date)) return date;
  }

  return Number.NEGATIVE_INFINITY;
}

function formatVehicleIntakeTimestamp(intakeAt?: string, intakeDate?: string) {
  return intakeAt ? formatDocumentTimestamp(intakeAt) : formatDisplayDate(intakeDate);
}

function hasOutstationPickup(vehicle: Vehicle) {
  return Boolean(vehicle.outstationPickupScheduledAt || vehicle.outstationPickupAllowance || vehicle.outstationPickupBookingSlip);
}

function newId() {
  return crypto.randomUUID();
}

function today() {
  return new Date().toISOString().slice(0, 10);
}
