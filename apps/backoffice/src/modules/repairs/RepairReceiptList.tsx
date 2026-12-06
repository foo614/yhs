import { Button, Collapse, Space, Typography } from "antd";
import dayjs from "dayjs";
import type { ReactNode } from "react";
import { getProtectedFileContent, vehicleDocumentContentUrl, type RepairReceiptListItem } from "../../api";
import { formatMoney } from "../../money";
import { DocumentPreviewButton } from "../shared/DocumentPreviewButton";
import "./RepairReceiptList.css";

const money = (value?: number | null) => value == null ? "—" : formatMoney(value);
const date = (value?: string | null) => value ? dayjs(value).format("D MMM YYYY") : "—";

function ReceiptDetails({ receipt, onReviewOcr }: { receipt: RepairReceiptListItem; onReviewOcr?: (jobId: string) => void }) {
  const document = receipt.document;
  const documentUrl = document && vehicleDocumentContentUrl(document.vehicleId, document.id);
  return <div className="repairReceiptDetails">
    {receipt.warnings.map((warning, index) => <Typography.Text type="warning" key={index}>{warning}</Typography.Text>)}
    <section>
      <h4>Original receipt / 原始收据</h4>
      {document && documentUrl ? <Space size={8} wrap>
        <span>{document.fileName}</span>
        <DocumentPreviewButton fileName={document.fileName} mimeType={document.mimeType} downloadUrl={documentUrl}
          loadContent={() => getProtectedFileContent(documentUrl)} />
      </Space> : <Typography.Text type="secondary">Original file unavailable / 原始文件不可用</Typography.Text>}
    </section>
    <section>
      <h4>Vehicle allocations / 车辆分配</h4>
      {receipt.allocations.length ? receipt.allocations.map(allocation => <div className="repairReceiptAllocation" key={allocation.receiptId}>
        <div className="repairReceiptAllocationHeading"><strong>{allocation.plateNumber || "Plate unavailable / 车牌不可用"}</strong><strong>{money(allocation.amount)}</strong></div>
        {allocation.invoiceNumber && <Typography.Text type="secondary">Invoice / 发票: {allocation.invoiceNumber}</Typography.Text>}
        {allocation.items.length ? <ul className="repairReceiptLines">{allocation.items.map(item => <li key={item.id}>
          <span>{item.description || item.repairPart || "—"}{(item.quantity || item.unit || item.unitPrice != null) && <small className="repairReceiptLineMeta">
            {[item.quantity, item.unit, item.unitPrice == null ? undefined : `${money(item.unitPrice)} / unit`].filter(Boolean).join(" · ")}
          </small>}</span><span>{money(item.amount)}</span>
        </li>)}</ul> : <Typography.Text type="secondary">No confirmed lines / 没有已确认项目</Typography.Text>}
      </div>) : <Typography.Text type="secondary">No vehicle allocations / 没有车辆分配</Typography.Text>}
    </section>
    <section>
      <h4>OCR attempts / OCR 识别记录</h4>
      {receipt.ocrJobs.length ? <Collapse size="small" items={receipt.ocrJobs.map(job => ({
        key: job.id,
        label: `${date(job.createdAt)} · ${job.status}`,
        children: <Space direction="vertical" className="fullWidth" size={4}>
          {onReviewOcr && job.status === "NeedsReview" && job.reviewDecision === "Pending" && job.result &&
            <Button onClick={() => onReviewOcr(job.id)}>Review OCR / 审核识别结果</Button>}
          {job.result && Object.entries(job.result.fields).filter(([, value]) => value != null && value !== "").map(([name, value]) => <div key={name}>{name}: {value}</div>)}
          {!!job.result?.lineItems?.length && <ul className="repairReceiptLines">{job.result.lineItems.map((item, index) => <li key={index}>
            <span>{item.description || "—"}</span><span>{item.amount || "—"}</span>
          </li>)}</ul>}
          {job.warnings.map((warning, index) => <Typography.Text type="warning" key={index}>{warning}</Typography.Text>)}
          {job.result?.rawText && <details><summary>Recognised text / 识别文字</summary><pre className="repairReceiptRawText">{job.result.rawText}</pre></details>}
          {!job.result && !job.warnings.length && <Typography.Text type="secondary">No OCR result / 没有识别结果</Typography.Text>}
        </Space>
      }))} /> : <Typography.Text type="secondary">No OCR attempts recorded / 没有识别记录</Typography.Text>}
    </section>
  </div>;
}

export function RepairReceiptList({ items, repairId, uploadAction, onReviewOcr }: {
  items: RepairReceiptListItem[];
  repairId: string;
  uploadAction?: ReactNode;
  onReviewOcr?: (jobId: string) => void;
}) {
  return <Space direction="vertical" className="fullWidth" size={12}>
    {uploadAction}
    {items.length > 0 && <Collapse className="repairReceiptList" items={items.map(receipt => {
      const myAllocation = receipt.allocations.find(allocation => allocation.repairId === repairId);
      const latestJob = [...receipt.ocrJobs].sort((a, b) => b.createdAt.localeCompare(a.createdAt))[0];
      const status = receipt.allocations.length ? "Confirmed / 已确认" :
        latestJob?.status === "NeedsReview" && latestJob.reviewDecision === "Pending" ? "Awaiting OCR review / 待审核识别结果" :
        latestJob?.status === "Failed" ? "OCR failed / 识别失败" : "Uploaded / 已上传";
      return {
        key: receipt.id,
        label: <div className="repairReceiptSummary">
          <div><strong>{receipt.invoiceNumber || receipt.document?.fileName || "No invoice number / 未填单号"}</strong><div>{receipt.supplierName || "—"}</div><small>{status}</small></div>
          <div><span>Receipt date / 收据日期</span><strong>{date(receipt.invoiceDate)}</strong></div>
          <div><span>Receipt total / 收据总额</span><strong>{money(receipt.totalAmount)}</strong></div>
          {receipt.allocations.length > 1 && myAllocation && <div><span>This vehicle / 此车金额</span><strong>{money(myAllocation.amount)}</strong></div>}
        </div>,
        children: <ReceiptDetails receipt={receipt} onReviewOcr={onReviewOcr} />
      };
    })} />}
  </Space>;
}
