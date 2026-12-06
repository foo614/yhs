import { useRef, useState } from "react";
import { Alert, Button, DatePicker, Input, Popconfirm, Space, Typography } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import { humanizeApiError, recordLoanAgreementSigningDate, type LoanApplication } from "../../api";
import { singaporeTodayIsoDate } from "../../dashboard";
import { BusinessDialog } from "../shared/BusinessDialog";
import { dialogWidths } from "../shared/dialogSizing";

export function AgreementSigningDate({ loan, onSaved }: { loan: LoanApplication; onSaved: (loan: LoanApplication) => void }) {
  const [open, setOpen] = useState(false);
  const [date, setDate] = useState<Dayjs | null>(null);
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const [saving, setSaving] = useState(false);
  const pending = useRef(false);
  const today = singaporeTodayIsoDate();
  const valid = !!date?.isValid() && date.format("YYYY-MM-DD") <= today && !!reason.trim() && reason.trim().length <= 500;

  async function submit() {
    if (!valid || !date || pending.current) return;
    pending.current = true; setSaving(true); setError("");
    try {
      const result = await recordLoanAgreementSigningDate(loan.id, date.format("YYYY-MM-DD"), reason.trim());
      onSaved(result);
      setOpen(false);
    } catch (err) {
      setError(humanizeApiError(err, "Unable to record the agreement signing date."));
    } finally {
      pending.current = false; setSaving(false);
    }
  }

  return <>
    <Button size="small" onClick={() => { setDate(null); setReason(""); setError(""); setOpen(true); }}>Record signing date / 补录签约日期</Button>
    {open && <BusinessDialog title="Record signing date / 补录签约日期" open width={dialogWidths.form} onClose={() => { if (!saving) setOpen(false); }}>
      <Space direction="vertical" size={12} className="fullWidth">
        <Typography.Text>Enter the actual date and why it was missing. / 输入实际签约日期和补录原因。</Typography.Text>
        {error && <Alert type="error" showIcon message={error} />}
        <div><Typography.Text>Signing date / 签约日期 *</Typography.Text><DatePicker aria-label="Signing date / 签约日期" className="fullWidth" value={date} onChange={setDate} disabled={saving} format="DD MMM YYYY" disabledDate={value => value.format("YYYY-MM-DD") > today} /></div>
        <div><Typography.Text>Reason / 原因 *</Typography.Text><Input.TextArea aria-label="Reason / 原因" value={reason} onChange={event => setReason(event.target.value)} maxLength={500} disabled={saving} rows={3} /></div>
        <Space><Button disabled={saving} onClick={() => setOpen(false)}>Cancel / 取消</Button>
          <Popconfirm title="Confirm the actual signing date? / 确认实际签约日期？" onConfirm={() => void submit()} disabled={!valid || saving}>
            <Button type="primary" disabled={!valid} loading={saving}>Record date / 保存日期</Button>
          </Popconfirm>
        </Space>
      </Space>
    </BusinessDialog>}
  </>;
}
