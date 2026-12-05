import { useState } from "react";
import { Alert, Button, Descriptions, Space, Typography } from "antd";
import { readInsurancePolicy, type InsuranceAttachment, type InsuranceCase } from "../../api";
import { BusinessDialog } from "../shared/BusinessDialog";
import { dialogWidths } from "../shared/dialogSizing";

const policyFields = [
  ["plateNumber", "Vehicle plate / 车牌"], ["insurerName", "Insurer / 保险公司"],
  ["policyNumber", "Policy number / 保单号码"], ["certificateNumber", "Certificate number / 证书号码"],
  ["coverNoteNumber", "Cover note / 临时保单号"], ["coverStartDate", "Start of cover / 生效日"],
  ["coverEndDate", "End of cover / 到期日"], ["sumInsured", "Sum insured / 保额 (RM)"],
  ["vehicleValueEstimate", "Estimated vehicle value / 车辆估值 (RM)"], ["grossPremium", "Gross premium / 毛保费 (RM)"],
  ["basicPremium", "Basic premium / 基本保费 (RM)"], ["taxAmount", "Tax / 税额 (RM)"],
  ["premium", "Total premium / 总保费 (RM)"]
] as const;

export function InsurancePolicyReview({ record, file, onEdit, onPreview }: {
  record: InsuranceCase;
  file: InsuranceAttachment;
  onEdit: (draft: InsuranceCase) => void;
  onPreview: () => void;
}) {
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<Awaited<ReturnType<typeof readInsurancePolicy>>>();
  const [error, setError] = useState("");
  const fields = result?.fields ?? {};
  const normalizePlate = (value: string) => value.replace(/[\s-]/g, "").toUpperCase();
  const samePlate = !!fields.plateNumber && normalizePlate(fields.plateNumber) === normalizePlate(record.plateNumber);
  const canEdit = samePlate && !!(fields.policyNumber || fields.insurerName || fields.coverStartDate || fields.coverEndDate);
  async function read() {
    setOpen(true); setBusy(true); setError(""); setResult(undefined);
    try { setResult(await readInsurancePolicy(record.id, file.id)); }
    catch (cause) { setError(cause instanceof Error ? cause.message : "Unable to read this policy."); }
    finally { setBusy(false); }
  }
  return <>
    <Button size="small" onClick={() => void read()} loading={busy}>Read policy / 读取保单</Button>
    <BusinessDialog title="Review policy / 复核保单" open={open} onClose={() => setOpen(false)} width={dialogWidths.form}
      footer={<Space wrap>
        <Button onClick={onPreview}>View original / 查看原件</Button>
        <Button disabled={!canEdit} type="primary" onClick={() => {
          setOpen(false);
          onEdit({ ...record, insurer: fields.insurerName || record.insurer, policyNumber: fields.policyNumber || record.policyNumber,
            coverStartDate: fields.coverStartDate || record.coverStartDate, expiryDate: fields.coverEndDate || record.expiryDate });
        }}>Review case changes / 检查个案更改</Button>
      </Space>}>
      <Space direction="vertical" className="fullWidth">
        <Typography.Text strong>{file.fileName}</Typography.Text>
        {busy && <Typography.Text role="status">Reading policy / 正在读取保单…</Typography.Text>}
        {error && <Alert type="error" showIcon title={error} action={<Button onClick={() => void read()}>Retry / 重试</Button>} />}
        {result && <>
          {!samePlate && <Alert type="warning" showIcon title={`Check the original against case plate ${record.plateNumber} / 请核对原件与个案车牌`} />}
          <Descriptions bordered size="small" column={{ xs: 1, md: 2 }}>
            {policyFields.map(([key, label]) => <Descriptions.Item label={label} key={key}>{fields[key] || "—"}</Descriptions.Item>)}
          </Descriptions>
          {result.warnings.map((warning, index) => <Typography.Text type="secondary" key={index}>{warning}</Typography.Text>)}
        </>}
      </Space>
    </BusinessDialog>
  </>;
}
