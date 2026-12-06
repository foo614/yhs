import { useEffect, useState } from "react";
import { DeleteOutlined, EyeOutlined, PlusOutlined, UploadOutlined } from "@ant-design/icons";
import { Alert, AutoComplete, Button, Checkbox, DatePicker, Form, Input, InputNumber, Progress, Select, Space, Typography, Upload } from "antd";
import dayjs from "dayjs";
import { extractRepairReceipt, humanizeApiError, isRepairReceiptReferenceAvailable, type OcrLineItem, type RepairReceiptBatchInput, type Supplier, type VehicleLookup } from "../../api";
import { formatMoney, formatMoneyInputWithTwoDecimals, parseMoneyInput } from "../../money";
import { isSupplierUsable, normalizePlate, normalizeReference, receiptTotalFromInput, receiptVehicleMatchFromOcr, repairReceiptCents, repairReceiptPlateError, supplierInvoiceDateBlockReason, supplierMasterMatchFromOcr, type SupplierOcrMatchInput } from "../../repairs";
import { BusinessDialog } from "../shared/BusinessDialog";
import { DocumentPreviewDrawer } from "../shared/DocumentPreviewDrawer";
import { isOcrImageMimeType } from "../shared/OcrUploadReview";
import { dialogWidths } from "../shared/dialogSizing";

type AllocationDraft = {
  id: string;
  vehicleId?: string;
  plateNumberOnInvoice: string;
  amount: number | null;
};

type ReceiptItemDraft = OcrLineItem & { id: string; allocationId?: string };

type ReceiptDraft = {
  id: string;
  file?: File;
  invoiceNumber: string;
  invoiceDate: string;
  dueDate?: string;
  totalAmount: number | null;
  allocations: AllocationDraft[];
  items: ReceiptItemDraft[];
  includeItems: boolean;
  scan?: number;
  scanNotice?: string;
  ocrPreviewToken?: string;
  fileError?: string;
  scannedSupplier?: SupplierOcrMatchInput;
  confirmedSupplierId?: string;
};

function blankAllocation(): AllocationDraft {
  return { id: crypto.randomUUID(), plateNumberOnInvoice: "", amount: null };
}

function blankReceipt(): ReceiptDraft {
  return {
    id: crypto.randomUUID(),
    invoiceNumber: "",
    invoiceDate: "",
    totalAmount: null,
    allocations: [blankAllocation()],
    items: [],
    includeItems: false
  };
}

function amountFromOcr(value?: string | null) {
  const amount = receiptTotalFromInput(value?.replace(/^RM\s*/i, "").replace(/,/g, "").trim() ?? "");
  return amount ?? null;
}

function dateFromOcr(value?: string | null) {
  const raw = value?.trim() ?? "";
  const local = /^(\d{1,2})[./-](\d{1,2})[./-](\d{4})$/.exec(raw);
  const date = local ? `${local[3]}-${local[2].padStart(2, "0")}-${local[1].padStart(2, "0")}` : raw;
  return /^\d{4}-\d{2}-\d{2}$/.test(date) && dayjs(date).format("YYYY-MM-DD") === date ? date : "";
}

function allocatedCents(receipt: ReceiptDraft) {
  return receipt.allocations.reduce((sum, allocation) => sum + repairReceiptCents(allocation.amount), 0);
}

function supplierNeedsConfirmation(receipt: ReceiptDraft, suppliers: Supplier[], supplierId: string) {
  return Boolean(receipt.scannedSupplier && supplierMasterMatchFromOcr(suppliers, receipt.scannedSupplier)?.id !== supplierId);
}

function validateReceipt(receipt: ReceiptDraft, receipts: ReceiptDraft[], vehicles: VehicleLookup[], suppliers: Supplier[], supplierId: string) {
  const errors: string[] = [];
  if (!receipt.file) errors.push("Attach the original PDF or photo. / 请附上 PDF 或照片原件。");
  if (!receipt.invoiceNumber.trim()) errors.push("Enter the receipt or invoice number. / 请输入收据或发票编号。");
  else if (receipts.some((other) => other.id !== receipt.id && normalizeReference(other.invoiceNumber) === normalizeReference(receipt.invoiceNumber))) {
    errors.push("This receipt number is duplicated in the batch. / 此批次内有重复的收据编号。");
  }
  if (!receipt.invoiceDate) errors.push("Enter the date printed on the receipt. / 请输入收据日期。");
  const dateError = supplierInvoiceDateBlockReason(receipt);
  if (dateError) errors.push(`${dateError} / 付款到期日不能早于收据日期。`);
  if (supplierNeedsConfirmation(receipt, suppliers, supplierId) && receipt.confirmedSupplierId !== supplierId) {
    errors.push("Confirm the supplier mismatch. / 请确认供应商不符。");
  }
  const total = repairReceiptCents(receipt.totalAmount);
  if (!total) errors.push("Enter a positive receipt total. / 请输入大于零的收据总额。");
  if (receipt.allocations.some((allocation) => !allocation.vehicleId || !vehicles.some((vehicle) => vehicle.id === allocation.vehicleId) || !repairReceiptCents(allocation.amount))) {
    errors.push("Choose a vehicle and enter a positive amount for each allocation. / 请为每笔分配选择车辆并输入大于零的金额。");
  }
  if (new Set(receipt.allocations.map((allocation) => allocation.vehicleId)).size < receipt.allocations.length) {
    errors.push("Combine amounts for the same vehicle into one allocation. / 请合并同一车辆的金额。");
  }
  if (receipt.allocations.some((allocation) => repairReceiptPlateError(allocation.plateNumberOnInvoice, allocation.vehicleId, vehicles))) {
    errors.push("Resolve the printed plate errors below. / 请修正下方车牌。");
  }
  if (total && allocatedCents(receipt) !== total) errors.push("Vehicle amounts must add up to the receipt total. / 车辆分配金额之和必须等于收据总额。");
  if (receipt.includeItems && receipt.items.length) {
    if (receipt.items.some((item) => !receipt.allocations.some((allocation) => allocation.id === item.allocationId) || !item.description.trim() || !repairReceiptCents(amountFromOcr(item.amount)))) {
      errors.push("Give each included item a description, amount, and vehicle. / 请为每个项目填写说明、金额及车辆。");
    }
    if (receipt.allocations.some((allocation) => {
      const items = receipt.items.filter((item) => item.allocationId === allocation.id);
      return items.length > 0 && items.reduce((sum, item) => sum + repairReceiptCents(amountFromOcr(item.amount)), 0) !== repairReceiptCents(allocation.amount);
    })) {
      errors.push("Included items for a vehicle must add up to its allocated amount. / 同一车辆的项目金额之和必须等于其分配金额。");
    }
  }
  return errors;
}

function ReceiptAmount({ id, value, onChange }: { id: string; value: number | null; onChange: (value: number | null) => void }) {
  return <InputNumber<string> id={id} className="fullWidth" stringMode min="0" precision={2} inputMode="decimal"
    formatter={formatMoneyInputWithTwoDecimals} parser={parseMoneyInput} value={value === null ? null : String(value)}
    onChange={(amount) => onChange(amount === null ? null : Number(amount))} />;
}

export function RepairReceiptBatchForm({
  suppliers,
  vehicles,
  onOpenSupplier,
  onSave,
  onSavingChange
}: {
  suppliers: Supplier[];
  vehicles: VehicleLookup[];
  onOpenSupplier: () => void;
  onSave: (batch: RepairReceiptBatchInput, files: File[]) => Promise<void>;
  onSavingChange: (saving: boolean) => void;
}) {
  const [supplierId, setSupplierId] = useState<string>();
  const [receipts, setReceipts] = useState<ReceiptDraft[]>(() => [blankReceipt()]);
  const [showErrors, setShowErrors] = useState(false);
  const [duplicates, setDuplicates] = useState<string[]>([]);
  const [requestError, setRequestError] = useState("");
  const [checking, setChecking] = useState(false);
  const [reviewOpen, setReviewOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [preview, setPreview] = useState<{ file: File; url: string }>();
  const selectedSupplier = suppliers.find((supplier) => supplier.id === supplierId && isSupplierUsable(supplier));
  const receiptIds = receipts.map((receipt) => receipt.id);
  const totalCents = receipts.reduce((sum, receipt) => sum + repairReceiptCents(receipt.totalAmount), 0);
  const fileBytes = receipts.reduce((sum, receipt) => sum + (receipt.file?.size ?? 0), 0);
  const batchTooLarge = fileBytes > 25 * 1024 * 1024;
  const hasScan = receipts.some((receipt) => receipt.scan !== undefined);
  const locked = checking || reviewOpen || saving;
  const plateOptions = vehicles.map((vehicle) => ({
    value: vehicle.plateNumber,
    label: [vehicle.plateNumber, [vehicle.year, vehicle.make, vehicle.model].filter(Boolean).join(" ")].filter(Boolean).join(" · ")
  }));
  const vehicleForPlate = (plate: string) => {
    const match = receiptVehicleMatchFromOcr(vehicles, undefined, plate);
    return match && match.kind !== "notFound" ? match.vehicle.id : undefined;
  };

  useEffect(() => () => {
    if (preview) URL.revokeObjectURL(preview.url);
  }, [preview]);

  function updateReceipt(id: string, change: (receipt: ReceiptDraft) => ReceiptDraft) {
    setReceipts((current) => current.map((receipt) => receipt.id === id ? change(receipt) : receipt));
  }

  function updateAllocation(receiptId: string, id: string, changes: Partial<AllocationDraft>) {
    updateReceipt(receiptId, (receipt) => ({
      ...receipt,
      allocations: receipt.allocations.map((allocation) => allocation.id === id ? { ...allocation, ...changes } : allocation)
    }));
  }

  function clearDuplicate(id: string) {
    setDuplicates((current) => current.filter((duplicate) => duplicate !== id));
  }

  function plateField(receipt: ReceiptDraft, allocation: AllocationDraft) {
    const error = repairReceiptPlateError(allocation.plateNumberOnInvoice, allocation.vehicleId, vehicles);
    return (
      <Form.Item required label="Car plate / 车牌" htmlFor={`${allocation.id}-plate`}
        validateStatus={error ? "error" : undefined} help={error}>
        <AutoComplete id={`${allocation.id}-plate`} value={allocation.plateNumberOnInvoice}
          options={plateOptions} filterOption={(value, option) => Boolean(option && normalizePlate(option.value).includes(normalizePlate(value)))}
          onChange={(plateNumberOnInvoice) => updateAllocation(receipt.id, allocation.id, {
            plateNumberOnInvoice, vehicleId: vehicleForPlate(plateNumberOnInvoice)
          })} />
      </Form.Item>
    );
  }

  async function scanReceipt(id: string, file: File) {
    if ((!isOcrImageMimeType(file.type) && file.type !== "application/pdf") || !file.size || file.size > 10 * 1024 * 1024) {
      updateReceipt(id, (receipt) => ({ ...receipt, fileError: "Use a PDF, JPG, PNG, or WebP file up to 10 MB. / 请使用不超过 10 MB 的 PDF 或图片。" }));
      return;
    }
    clearDuplicate(id);
    updateReceipt(id, (receipt) => ({
      ...blankReceipt(), id: receipt.id, file, scan: 0
    }));
    try {
      const result = await extractRepairReceipt(file, (value) => updateReceipt(id, (receipt) => ({ ...receipt, scan: value })));
      const fields = result.fields;
      const scannedSupplier = {
        companyName: fields.supplierName?.trim() ?? "",
        registrationNumber: fields.supplierRegistrationNumber?.trim(),
        tinNumber: fields.supplierTinNumber?.trim(),
        phone: fields.supplierPhone?.trim()
      };
      const amount = amountFromOcr(fields.amount);
      const plates = (fields.plates || fields.plateNumberOnInvoice || "").split(/[,;\n]+/).map((plate) => plate.trim()).filter(Boolean);
      const uniquePlates = [...new Map(plates.map((plate) => [normalizePlate(plate), plate])).values()];
      const allocations = (uniquePlates.length ? uniquePlates : [""]).map((plate) => ({
        ...blankAllocation(), plateNumberOnInvoice: plate, vehicleId: vehicleForPlate(plate)
      }));
      if (allocations.length === 1) allocations[0].amount = amount;
      const items = (result.lineItems ?? []).map((item) => ({
        ...item,
        id: crypto.randomUUID(),
        allocationId: allocations.length === 1 ? allocations[0].id : undefined
      }));
      const hasFields = Object.values(fields).some((value) => value?.trim()) || items.length;
      const includeItems = allocations.length === 1 && items.length > 0 && Boolean(amount) &&
        items.every((item) => item.description.trim() && repairReceiptCents(amountFromOcr(item.amount))) &&
        items.reduce((sum, item) => sum + repairReceiptCents(amountFromOcr(item.amount)), 0) === repairReceiptCents(amount);
      updateReceipt(id, (receipt) => ({
        ...receipt,
        invoiceNumber: fields.invoiceNumber?.trim() || fields.receiptNumber?.trim() || "",
        invoiceDate: dateFromOcr(fields.invoiceDate ?? fields.documentDate ?? fields.receiptDate),
        totalAmount: amount,
        allocations,
        items,
        includeItems,
        scannedSupplier: Object.values(scannedSupplier).some(Boolean) ? scannedSupplier : undefined,
        ocrPreviewToken: result.ocrPreviewToken,
        scanNotice: [
          !hasFields ? "No details were read. Enter them below. / 扫描未读取资料，请手动填写。" : undefined,
          ...(result.warnings ?? [])
        ].filter(Boolean).join(" ") || undefined,
        scan: undefined
      }));
    } catch (error) {
      updateReceipt(id, (receipt) => ({
        ...receipt,
        scan: undefined,
        scanNotice: `${humanizeApiError(error, "Receipt scan unavailable.")} Enter the details manually. / 请手动填写收据资料。`
      }));
    }
  }

  async function review() {
    setShowErrors(true);
    setRequestError("");
    if (!selectedSupplier || batchTooLarge || receipts.some((receipt) => validateReceipt(receipt, receipts, vehicles, suppliers, selectedSupplier.id).length)) return;
    setChecking(true);
    try {
      const available = await Promise.all(receipts.map((receipt) => isRepairReceiptReferenceAvailable(selectedSupplier.id, receipt.invoiceNumber.trim(), receipt.allocations.length)));
      const duplicateIds = receiptIds.filter((_, index) => !available[index]);
      setDuplicates(duplicateIds);
      if (duplicateIds.length) {
        setRequestError("Correct the duplicate receipt references before reviewing. / 请修正重复的收据编号。");
        return;
      }
      setReviewOpen(true);
    } catch (error) {
      setRequestError(humanizeApiError(error, "Unable to check receipt references."));
    } finally {
      setChecking(false);
    }
  }

  async function save() {
    if (!selectedSupplier || saving) return;
    setSaving(true);
    onSavingChange(true);
    setRequestError("");
    try {
      await onSave({
        supplierId: selectedSupplier.id,
        receipts: receipts.map((receipt) => ({
          invoiceNumber: receipt.invoiceNumber.trim(),
          invoiceDate: receipt.invoiceDate,
          dueDate: receipt.dueDate,
          ocrPreviewToken: receipt.ocrPreviewToken,
          totalAmount: repairReceiptCents(receipt.totalAmount) / 100,
          allocations: receipt.allocations.map((allocation) => {
            const items = receipt.includeItems
              ? receipt.items.filter((item) => item.allocationId === allocation.id).map((item, index) => ({
                  description: item.description.trim(),
                  quantity: item.quantity?.trim() || undefined,
                  unit: item.unit?.trim() || undefined,
                  unitPrice: amountFromOcr(item.unitPrice) ?? undefined,
                  amount: repairReceiptCents(amountFromOcr(item.amount)) / 100,
                  sortOrder: index + 1
                }))
              : [];
            return {
              vehicleId: allocation.vehicleId!,
              plateNumberOnInvoice: allocation.plateNumberOnInvoice.trim() || undefined,
              amount: repairReceiptCents(allocation.amount) / 100,
              whatToDo: items[0]?.description,
              items
            };
          })
        }))
      }, receipts.map((receipt) => receipt.file!));
      setReviewOpen(false);
    } catch (error) {
      setRequestError(humanizeApiError(error, "Unable to save repair receipts."));
    } finally {
      setSaving(false);
      onSavingChange(false);
    }
  }

  return (
    <>
    <Form component={false} layout="vertical" disabled={locked}>
      <div className="repairBatch">
        <div className="repairBatchSupplier">
          <Form.Item label="Supplier / 供应商" htmlFor="repair-batch-supplier" required>
            <Select id="repair-batch-supplier" disabled={hasScan || locked} showSearch optionFilterProp="label" value={supplierId}
              placeholder="Select a supplier / 选择供应商"
              options={suppliers.filter(isSupplierUsable).map((supplier) => ({ value: supplier.id, label: supplier.companyName }))}
              onChange={(value) => { setSupplierId(value); setDuplicates([]); setRequestError(""); }} />
          </Form.Item>
          <Button onClick={onOpenSupplier}>New supplier / 新增供应商</Button>
        </div>
        {selectedSupplier && receipts.map((receipt, index) => {
          const errors = showErrors ? validateReceipt(receipt, receipts, vehicles, suppliers, selectedSupplier.id) : [];
          const scannedSupplier = receipt.scannedSupplier;
          const difference = repairReceiptCents(receipt.totalAmount) - allocatedCents(receipt);
          const uploadBusy = receipt.scan !== undefined;
          const duplicate = duplicates.includes(receipt.id) || (receipt.invoiceNumber.trim() && receipts.some((other) => other.id !== receipt.id && normalizeReference(other.invoiceNumber) === normalizeReference(receipt.invoiceNumber)));
          return (
            <section className="repairBatchReceipt" key={receipt.id} aria-labelledby={`${receipt.id}-heading`}>
              <div className="repairBatchBetween">
                <Typography.Title id={`${receipt.id}-heading`} level={5}>Receipt {index + 1} / 收据 {index + 1}</Typography.Title>
                {receipts.length > 1 && <Button disabled={uploadBusy || locked} danger type="text" icon={<DeleteOutlined />} onClick={() => setReceipts((current) => current.filter((item) => item.id !== receipt.id))}>Remove receipt / 移除收据</Button>}
              </div>
              <Space wrap>
                <Upload accept="application/pdf,image/jpeg,image/png,image/webp" showUploadList={false} disabled={uploadBusy || locked}
                  beforeUpload={(file) => { void scanReceipt(receipt.id, file); return Upload.LIST_IGNORE; }}>
                  <Button disabled={uploadBusy || locked} icon={<UploadOutlined />}>{receipt.file ? "Replace file / 更换文件" : "Upload PDF or photo / 上传 PDF 或照片"}</Button>
                </Upload>
                {receipt.file && <Button disabled={locked} icon={<EyeOutlined />} onClick={() => {
                  const file = receipt.file;
                  if (file) setPreview({ file, url: URL.createObjectURL(file) });
                }}>Preview original / 预览原件</Button>}
              </Space>
              {receipt.file && <Typography.Text className="repairBatchFile">{receipt.file.name}</Typography.Text>}
              {uploadBusy && <div role="status">{receipt.scan === 100 ? "Scanning receipt… / 正在扫描收据…" : "Uploading for OCR… / 正在上传扫描…"}<Progress percent={receipt.scan} showInfo={receipt.scan !== 100} /></div>}
              {receipt.fileError && <Alert type="error" showIcon message={receipt.fileError} />}
              {receipt.scanNotice && <Alert type="info" showIcon message={receipt.scanNotice} />}
              {scannedSupplier && supplierNeedsConfirmation(receipt, suppliers, selectedSupplier.id) && <Alert type="warning" showIcon
                title="Check the supplier on the receipt / 请核对收据供应商"
                description={<Space orientation="vertical" size={8}>
                  <Typography.Text>{[
                    scannedSupplier.companyName && `Scanned supplier / 扫描供应商 ${scannedSupplier.companyName}`,
                    scannedSupplier.registrationNumber && `Registration / 注册号 ${scannedSupplier.registrationNumber}`,
                    scannedSupplier.tinNumber && `TIN / 税号 ${scannedSupplier.tinNumber}`,
                    scannedSupplier.phone && `Phone / 电话 ${scannedSupplier.phone}`
                  ].filter(Boolean).join(" · ")}</Typography.Text>
                  <Checkbox checked={receipt.confirmedSupplierId === selectedSupplier.id} onChange={(event) => {
                    updateReceipt(receipt.id, (current) => ({ ...current, confirmedSupplierId: event.target.checked ? selectedSupplier.id : undefined }));
                  }}>Use {selectedSupplier.companyName} for this receipt / 确认使用所选供应商</Checkbox>
                </Space>} />}
              {errors.length > 0 && <Alert type="error" showIcon message={<ul>{errors.map((error) => <li key={error}>{error}</li>)}</ul>} />}
              {receipt.file && !uploadBusy && <>
                <div className="repairBatchGrid">
                  <Form.Item label="Receipt or invoice number / 收据或发票编号" required htmlFor={`${receipt.id}-number`}
                    validateStatus={duplicate ? "error" : undefined} help={duplicate ? "This reference is already in use for this supplier or batch. / 此供应商或批次已使用该编号。" : undefined}>
                    <Input id={`${receipt.id}-number`} maxLength={160} value={receipt.invoiceNumber} onChange={(event) => {
                      clearDuplicate(receipt.id);
                      updateReceipt(receipt.id, (current) => ({ ...current, invoiceNumber: event.target.value }));
                    }} />
                  </Form.Item>
                  <Form.Item label="Receipt date / 收据日期" required htmlFor={`${receipt.id}-date`}>
                    <DatePicker id={`${receipt.id}-date`} className="fullWidth" format="YYYY-MM-DD"
                      value={receipt.invoiceDate ? dayjs(receipt.invoiceDate) : null}
                      onChange={(date) => updateReceipt(receipt.id, (current) => ({ ...current, invoiceDate: date?.format("YYYY-MM-DD") ?? "" }))} />
                  </Form.Item>
                  {receipt.allocations.length === 1 && plateField(receipt, receipt.allocations[0])}
                  <Form.Item label="Receipt total (RM) / 收据总额" required htmlFor={`${receipt.id}-total`}>
                    <ReceiptAmount id={`${receipt.id}-total`} value={receipt.totalAmount}
                      onChange={(amount) => updateReceipt(receipt.id, (current) => ({
                        ...current,
                        totalAmount: amount,
                        allocations: current.allocations.length === 1
                          ? [{ ...current.allocations[0], amount }]
                          : current.allocations
                      }))} />
                  </Form.Item>
                </div>
                {receipt.allocations.length > 1 && <Typography.Text strong>Vehicle allocations / 车辆费用分配</Typography.Text>}
                {receipt.allocations.length > 1 && receipt.allocations.map((allocation, allocationIndex) => (
                  <div className="repairBatchAllocation" key={allocation.id}>
                    <div className="repairBatchBetween">
                      <Typography.Text strong>Vehicle {allocationIndex + 1} / 车辆 {allocationIndex + 1}</Typography.Text>
                      <Button danger type="text" icon={<DeleteOutlined />} onClick={() => {
                        clearDuplicate(receipt.id);
                        updateReceipt(receipt.id, (current) => {
                          const remaining = current.allocations.filter((item) => item.id !== allocation.id);
                          return {
                            ...current,
                            allocations: remaining.length === 1 ? [{ ...remaining[0], amount: current.totalAmount }] : remaining,
                            items: current.items.map((item) => item.allocationId === allocation.id ? { ...item, allocationId: undefined } : item)
                          };
                        });
                      }}>Remove vehicle / 移除车辆</Button>
                    </div>
                    <div className="repairBatchGrid">
                      {plateField(receipt, allocation)}
                      <Form.Item label="Allocated amount (RM) / 分配金额" htmlFor={`${allocation.id}-amount`} required>
                        <ReceiptAmount id={`${allocation.id}-amount`} value={allocation.amount} onChange={(value) => updateAllocation(receipt.id, allocation.id, { amount: value })} />
                      </Form.Item>
                    </div>
                  </div>
                ))}
                <div className="repairBatchBetween">
                  <Button icon={<PlusOutlined />} disabled={locked || receipt.allocations.length >= 40} onClick={() => {
                    clearDuplicate(receipt.id);
                    updateReceipt(receipt.id, (current) => ({
                      ...current,
                      allocations: [...current.allocations, blankAllocation()],
                      includeItems: false,
                      items: current.allocations.length === 1 ? current.items.map((item) => ({ ...item, allocationId: undefined })) : current.items
                    }));
                  }}>Add vehicle / 添加车辆</Button>
                  {receipt.allocations.length > 1 && <Typography.Text aria-live="polite" type={difference < 0 ? "danger" : undefined}>
                    {difference < 0 ? "Overallocated / 超额分配" : "Unallocated / 未分配"} {formatMoney(Math.abs(difference) / 100)}
                  </Typography.Text>}
                </div>
                <details className="repairBatchDetails">
                  <summary>Payment terms / 付款条款</summary>
                  <div className="repairBatchGrid">
                    <Form.Item label="Payment due date / 付款到期日" htmlFor={`${receipt.id}-due-date`}>
                      <DatePicker id={`${receipt.id}-due-date`} className="fullWidth" format="YYYY-MM-DD"
                        value={receipt.dueDate ? dayjs(receipt.dueDate) : null}
                        onChange={(date) => updateReceipt(receipt.id, (current) => ({ ...current, dueDate: date?.format("YYYY-MM-DD") }))} />
                    </Form.Item>
                  </div>
                </details>
                {receipt.items.length > 0 && <details className="repairBatchDetails">
                  <summary>Scanned items / 扫描项目 ({receipt.items.length})</summary>
                  <Checkbox checked={receipt.includeItems} onChange={(event) => {
                  updateReceipt(receipt.id, (current) => ({ ...current, includeItems: event.target.checked }));
                }}>Include scanned line items / 包含扫描项目</Checkbox>
                {receipt.includeItems && receipt.items.map((item, itemIndex) => {
                  const updateItem = (changes: Partial<ReceiptItemDraft>) => updateReceipt(receipt.id, (current) => ({
                    ...current,
                    items: current.items.map((entry) => entry.id === item.id ? { ...entry, ...changes } : entry)
                  }));
                  return <div className="repairBatchAllocation" key={item.id}>
                    <div className="repairBatchBetween">
                      <Typography.Text strong>Item {itemIndex + 1} / 项目 {itemIndex + 1}</Typography.Text>
                      <Button danger type="text" icon={<DeleteOutlined />} onClick={() => updateReceipt(receipt.id, (current) => ({
                        ...current, items: current.items.filter((entry) => entry.id !== item.id)
                      }))}>Remove item / 移除项目</Button>
                    </div>
                    <div className="repairBatchGrid">
                      <Form.Item label="Item description / 项目说明" htmlFor={`${item.id}-description`} required>
                        <Input id={`${item.id}-description`} value={item.description} onChange={(event) => updateItem({ description: event.target.value })} />
                      </Form.Item>
                      <Form.Item label="Vehicle allocation / 车辆分配" htmlFor={`${item.id}-allocation`} required>
                        <Select id={`${item.id}-allocation`} value={item.allocationId} onChange={(value) => updateItem({ allocationId: value })}
                          options={receipt.allocations.filter((entry) => entry.vehicleId).map((entry) => ({
                            value: entry.id, label: vehicles.find((vehicle) => vehicle.id === entry.vehicleId)?.plateNumber ?? entry.plateNumberOnInvoice
                          }))} />
                      </Form.Item>
                      <Form.Item label="Item amount (RM) / 项目金额" htmlFor={`${item.id}-amount`} required>
                        <ReceiptAmount id={`${item.id}-amount`} value={amountFromOcr(item.amount)} onChange={(amount) => updateItem({ amount: amount?.toString() })} />
                      </Form.Item>
                    </div>
                  </div>;
                })}
                </details>}
              </>}
            </section>
          );
        })}
        {selectedSupplier && <>
          <Button icon={<PlusOutlined />} disabled={locked || receipts.length >= 20} onClick={() => setReceipts((current) => [...current, blankReceipt()])}>Add another receipt / 添加收据</Button>
          {batchTooLarge && <Alert type="error" showIcon message="Total file size exceeds 25 MB. Review and save a smaller batch. / 文件总大小超过 25 MB，请缩小批次。" />}
          {requestError && !reviewOpen && <Alert type="error" showIcon message={requestError} />}
          <div className="repairBatchBetween repairBatchSummary">
            <Typography.Text strong aria-live="polite">Batch total / 批次总额 {formatMoney(totalCents / 100)}</Typography.Text>
            <Button type="primary" loading={checking} disabled={locked || hasScan || batchTooLarge} onClick={() => void review()}>Review & save / 审核并保存</Button>
          </div>
        </>}
      </div>
    </Form>
      <BusinessDialog title="Confirm repair receipts / 确认整备收据" open={reviewOpen} onClose={() => { if (!saving) setReviewOpen(false); }}
        width={dialogWidths.form} mask={{ closable: false }}
        footer={<Space wrap><Button disabled={saving} onClick={() => setReviewOpen(false)}>Back to edit / 返回编辑</Button><Button type="primary" loading={saving} onClick={() => void save()}>Save receipts / 保存收据</Button></Space>}>
        <div className="repairBatch">
          <Typography.Text strong>{selectedSupplier?.companyName}</Typography.Text>
          {receipts.map((receipt) => <div key={receipt.id}>
            <div className="repairBatchBetween">
              <Typography.Text strong>{receipt.invoiceNumber}</Typography.Text>
              <Typography.Text>{formatMoney(repairReceiptCents(receipt.totalAmount) / 100)}</Typography.Text>
            </div>
            <Typography.Text type="secondary">
              {receipt.invoiceDate} · {receipt.allocations.map((allocation) => {
                const plate = vehicles.find((vehicle) => vehicle.id === allocation.vehicleId)?.plateNumber;
                return receipt.allocations.length === 1 ? plate : `${plate} ${formatMoney(repairReceiptCents(allocation.amount) / 100)}`;
              }).join(" · ")}
            </Typography.Text>
            {receipt.dueDate && <div><Typography.Text type="secondary">Payment due date / 付款到期日 {receipt.dueDate}</Typography.Text></div>}
          </div>)}
          <Typography.Text strong>Batch total / 批次总额 {formatMoney(totalCents / 100)}</Typography.Text>
          {requestError && <Alert type="error" showIcon message={requestError} />}
        </div>
      </BusinessDialog>
      {preview && <DocumentPreviewDrawer open title="Receipt original / 收据原件"
        source={{ fileName: preview.file.name, mimeType: preview.file.type, url: preview.url }}
        loading={false} error="" onClose={() => setPreview(undefined)} />}
    </>
  );
}
