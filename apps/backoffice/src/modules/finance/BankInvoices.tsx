import { useCallback, useEffect, useRef, useState } from "react";
import { Alert, Button, Checkbox, DatePicker, Form, Input, InputNumber, Popconfirm, Select, Space, Tag, Typography } from "antd";
import dayjs from "dayjs";
import { eligibleBankInvoiceLoans, bankInvoiceDefaults, bankInvoiceFile, bankInvoiceList, getProtectedFileContent, humanizeApiError, saveBankInvoice, updateBankInvoice } from "../../api";
import type { BankInvoice, BankInvoiceLoan } from "../../api";
import { formatMoney } from "../../money";
import { singaporeTodayIsoDate } from "../../dashboard";
import { BusinessDialog } from "../shared/BusinessDialog";
import { DocumentPreviewButton } from "../shared/DocumentPreviewButton";
import { dialogWidths } from "../shared/dialogSizing";
import "./financeDocuments.css";

type Props = { initialId?: string; onSaved: () => void };
const textFields = [
  ["issuerName", "Issuing company / 开票公司"], ["issuerAddress", "Company address / 公司地址"],
  ["bankName", "Bank / 银行"], ["bankReference", "Bank reference / 银行编号"], ["bankAddress", "Bank address / 银行地址"],
  ["buyerName", "Hirer / 买家"], ["buyerPhone", "Phone / 电话"], ["buyerAddress", "Hirer address / 买家地址"],
  ["vehicleDescription", "Make & model / 品牌与车型"], ["chassisNumber", "Chassis no. / 车架号码"], ["engineNumber", "Engine no. / 引擎号码"]
] as const;
const amounts = [
  ["salesPrice", "Cash price / 车价"], ["loanAmount", "Hire purchase / 贷款金额"], ["depositAmount", "Booking deposit / 订金"], ["downPaymentAmount", "Down payment / 首付"],
  ["registrationFee", "Registration / 注册费"], ["roadTaxAmount", "Road tax / 路税"], ["insuranceAmount", "Insurance / 保险"],
  ["discountAmount", "Discount / 折扣"], ["otherCharges", "Other charges / 其他费用"]
] as const;

export function BankInvoices(props: Props) {
  const [open, setOpen] = useState(Boolean(props.initialId));
  const [deepLink, setDeepLink] = useState(props.initialId);
  return <><Button onClick={() => setOpen(true)}>Bank invoices / 银行发票</Button>{open && <BankInvoiceRegister {...props} initialId={deepLink} onClose={() => { setOpen(false); setDeepLink(undefined); }} />}</>;
}

function BankInvoiceRegister({ initialId, onSaved, onClose }: Props & { onClose: () => void }) {
  const [rows, setRows] = useState<BankInvoice[]>([]);
  const [loans, setLoans] = useState<BankInvoiceLoan[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [selected, setSelected] = useState<BankInvoice>();
  const [dirty, setDirty] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [postedDate, setPostedDate] = useState<dayjs.Dayjs | null>(null);
  const [form] = Form.useForm();
  const today = dayjs(singaporeTodayIsoDate());
  const options = loans.filter(loan => !rows.some(row => row.loanId === loan.loanId)).map(loan => ({
    value: loan.loanId,
    label: [loan.plateNumber, loan.bankName, loan.loanAmount != null ? formatMoney(loan.loanAmount) : ""].filter(Boolean).join(" · ")
  }));
  const initialRecord = useRef(initialId);
  const edit = useCallback((row: BankInvoice) => {
    setSelected(row); setPostedDate(null); setDirty(false); form.resetFields();
    form.setFieldsValue({ ...row, invoiceDate: dayjs(row.invoiceDate) });
  }, [form]);
  async function reload() {
    setError("");
    try {
      const [invoices, eligible] = await Promise.all([bankInvoiceList(), eligibleBankInvoiceLoans()]);
      setRows(invoices); setLoans(eligible); setLoaded(true);
    }
    catch (err) { setError(humanizeApiError(err, "Could not load bank invoices.")); }
  }
  useEffect(() => { void reload(); }, []);
  useEffect(() => {
    if (!loaded || !initialRecord.current) return;
    const row = rows.find(item => item.id === initialRecord.current);
    initialRecord.current = undefined;
    if (row) edit(row);
    else setError("The requested bank invoice is unavailable.");
  }, [loaded, rows, edit]);
  async function run(operation: () => Promise<BankInvoice>, saved: boolean) {
    if (busy) return;
    setBusy(true); setError("");
    try {
      const row = await operation(); edit(row);
      if (saved) { setRows(previous => [row, ...previous.filter(item => item.loanId !== row.loanId)]); onSaved(); }
    } catch (err) { setError(humanizeApiError(err, "Could not update this bank invoice.")); }
    finally { setBusy(false); }
  }
  const issued = selected && selected.status !== "Draft";
  const file = selected?.id && selected.version > 0 ? bankInvoiceFile(selected.id) : "";
  return <BusinessDialog open title="Bank invoices / 银行发票" width={dialogWidths.formWide} onClose={() => { if (!busy) onClose(); }}>
    <div className="financeDocumentFlow">
      {error && <Alert type="error" showIcon message={error} />}
      {!selected && <>
        <Space wrap><Select<string> className="financeDocLoan" aria-label="Prepare invoice for approved loan" placeholder="Choose an approved loan / 选择已批准贷款" value={undefined} showSearch optionFilterProp="label" disabled={busy || !loaded} options={options} onChange={id => void run(() => bankInvoiceDefaults(id), false)} /><Button onClick={() => void reload()}>Refresh / 刷新</Button></Space>
        {loaded && !rows.length && <Typography.Text type="secondary">No bank invoices / 暂无银行发票</Typography.Text>}
        {rows.map(row => <section className="financeDocRow" key={row.loanId}>
          <div><strong>{row.plateNumber} · {row.bankName}</strong> <Tag>{row.status}</Tag></div>
          <div>{row.invoiceNumber || "Draft / 草稿"} · {formatMoney(row.loanAmount)}</div>
          {row.postedDate && <div>Sent / 已寄 {row.postedDate} · Boss follow-up / 老板跟进 {row.followUpDate} {row.isFollowUpDue && <Tag color="orange">Due / 到期</Tag>}</div>}
          <Button onClick={() => { setError(""); edit(row); }}>Open / 查看</Button>
        </section>)}
      </>}
      {selected && <>
        <Space wrap><Button disabled={busy} onClick={() => { setSelected(undefined); setError(""); }}>Back to list / 返回列表</Button><strong>{selected.plateNumber}</strong><Tag>{selected.status}</Tag><span>{selected.invoiceNumber}</span></Space>
        {!issued && <Form layout="vertical" form={form} onValuesChange={() => setDirty(true)} onFinish={values => void run(() => saveBankInvoice({ ...selected, ...values, invoiceDate: values.invoiceDate.format("YYYY-MM-DD") }), true)}>
          <div className="financeDocGrid">
            <Form.Item name="invoiceDate" label="Invoice date / 开票日期" rules={[{ required: true }]}><DatePicker maxDate={today} /></Form.Item>
            {textFields.map(([name, label]) => <Form.Item key={name} name={name} label={label}><Input /></Form.Item>)}
            <Form.Item name="vehicleYear" label="Year / 年份"><InputNumber min={1900} max={2200} precision={0} /></Form.Item>
            {amounts.map(([name, label]) => <Form.Item key={name} name={name} label={label} rules={[{ required: true }]}><InputNumber min={0} precision={2} /></Form.Item>)}
            <Form.Item name="insuranceIncludedInPrice" valuePropName="checked"><Checkbox>Insurance included in cash price / 车价含保险</Checkbox></Form.Item>
            <Form.Item name="roadTaxIncludedInPrice" valuePropName="checked"><Checkbox>Road tax included in cash price / 车价含路税</Checkbox></Form.Item>
            <Form.Item name="remarks" label="Remarks / 备注"><Input maxLength={260} /></Form.Item>
          </div>
          <Button htmlType="submit" type="primary" loading={busy}>Save draft / 保存草稿</Button>
        </Form>}
        {issued && <div>{selected.bankName} · {selected.buyerName} · {formatMoney(selected.loanAmount)}</div>}
        {file && <Space wrap>
          <DocumentPreviewButton fileName={(selected.invoiceNumber || "bank-invoice-draft") + ".pdf"} mimeType="application/pdf" previewLabel={issued ? "View invoice / 查阅发票" : "Preview saved draft / 预览已存草稿"} downloadUrl={file} loadContent={() => getProtectedFileContent(file)} />
          {!issued && <Popconfirm title="Issue and lock this bank invoice? / 确认开票并锁定内容？" onConfirm={() => run(() => updateBankInvoice(selected.id!, "issue", { version: selected.version }), true)}><Button disabled={dirty || busy}>Issue invoice / 确认开票</Button></Popconfirm>}
        </Space>}
        {selected.status === "Issued" && <Space wrap><DatePicker aria-label="Bank documents sent date" placeholder="Date sent / 寄件日期" minDate={dayjs(selected.invoiceDate)} maxDate={today} value={postedDate} onChange={setPostedDate} />
          <Popconfirm title="Record the date the bank documents were sent?" onConfirm={() => run(() => updateBankInvoice(selected.id!, "post", { version: selected.version, postedDate: postedDate!.format("YYYY-MM-DD") }), true)}><Button type="primary" disabled={!postedDate || busy}>Mark sent / 登记寄件</Button></Popconfirm></Space>}
        {selected.postedDate && <div>Sent / 已寄 {selected.postedDate} · Boss follow-up / 老板跟进 {selected.followUpDate}</div>}
      </>}
    </div>
  </BusinessDialog>;
}
