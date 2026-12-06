import { useEffect, useState } from "react";
import { Alert, Button, DatePicker, Form, Input, InputNumber, Popconfirm, Select, Space, Tag, Typography } from "antd";
import dayjs from "dayjs";
import { acceptCashHandover, bookingDepositFile, bookingDepositList, createBookingDeposit, getProtectedFileContent, humanizeApiError, recordCashHandover, requestCashHandover, updateBookingDeposit } from "../../api";
import type { BookingBook, BookingDeposit, CurrentUser, Customer, PaymentRecord, VehicleLookup } from "../../api";
import { singaporeTodayIsoDate } from "../../dashboard";
import { formatMoney } from "../../money";
import { dialogWidths } from "../shared/dialogSizing";
import { BusinessDialog } from "../shared/BusinessDialog";
import { DocumentPreviewButton } from "../shared/DocumentPreviewButton";

const books = [{ value: "YSHengAuto", label: "YS Heng Auto" }, { value: "YSHengAutomotive", label: "YS Heng Automotive" }];
type Props = { vehicles: VehicleLookup[]; customers: Customer[]; payments: PaymentRecord[]; currentUser: CurrentUser | null; refresh: () => Promise<void> };
type DepositForm = { vehicleId: string; accountingBook: BookingBook; amount: number; method: "Cash" | "BankTransfer"; receivedDate: dayjs.Dayjs; reference?: string };

export function BookingDeposits(props: Props) {
  const [open, setOpen] = useState(false);
  return <><Button onClick={() => setOpen(true)}>Booking deposits / 订金</Button>
    {open && <DepositRegister {...props} onClose={() => setOpen(false)} />}</>;
}

function DepositRegister({ vehicles, customers, payments, currentUser, refresh, onClose }: Props & { onClose: () => void }) {
  const [rows, setRows] = useState<BookingDeposit[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [mode, setMode] = useState<"list" | "new" | "link" | "reverse">("list");
  const [selected, setSelected] = useState<BookingDeposit>();
  const [evidence, setEvidence] = useState<File>();
  const [requestKey, setRequestKey] = useState("");
  const [invoiceId, setInvoiceId] = useState<string>();
  const [invoiceBook, setInvoiceBook] = useState<BookingBook>();
  const [reason, setReason] = useState("");
  const [form] = Form.useForm<DepositForm>();
  const vehicleId = Form.useWatch("vehicleId", form);
  const method = Form.useWatch("method", form);
  const vehicle = vehicles.find(item => item.id === vehicleId);
  const buyer = customers.find(item => item.id === vehicle?.customerId);
  const boss = currentUser?.roles.includes("BossAdmin");
  const finance = boss || currentUser?.roles.includes("Finance");
  const sales = boss || currentUser?.roles.includes("Sales");
  const matchingInvoices = payments.filter(item => item.invoice?.invoiceNumber && item.vehicleId === selected?.vehicleId && item.invoice.customerId === selected?.customerId);
  async function reload() {
    setError("");
    try { setRows(await bookingDepositList()); setLoaded(true); }
    catch (err) { setError(humanizeApiError(err, "Could not load booking deposits.")); }
  }
  useEffect(() => { void reload(); }, []);
  async function perform(operation: () => Promise<unknown>, success: string) {
    if (busy) return;
    setBusy(true); setError(""); setNotice("");
    try {
      await operation(); setMode("list"); setNotice(success);
      await reload(); await refresh();
    } catch (err) { setError(humanizeApiError(err, "Unable to complete this action.")); }
    finally { setBusy(false); }
  }
  function begin() {
    form.resetFields(); setRequestKey(crypto.randomUUID()); setEvidence(undefined);
    setMode("new"); setError(""); setNotice("");
  }
  function record(values: DepositForm) {
    if (!vehicle?.customerId || (values.method === "BankTransfer" && !evidence)) { setError("Select a linked buyer and attach bank proof for a transfer."); return; }
    const data = new FormData();
    for (const [key, value] of Object.entries({ ...values, receivedDate: values.receivedDate.format("YYYY-MM-DD"), customerId: vehicle.customerId, idempotencyKey: requestKey })) {
      if (value != null) data.set(key, String(value));
    }
    if (evidence) data.set("evidence", evidence);
    void perform(() => createBookingDeposit(data), "Deposit recorded / 订金已登记");
  }
  return <BusinessDialog title="Booking deposits / 订金" open width={dialogWidths.formWide} onClose={() => { if (!busy) onClose(); }}>
    <div className="financeDocumentFlow">
      {error && <Alert type="error" showIcon message={error} />}
      {notice && <Alert type="success" showIcon message={notice} />}
      {mode === "list" && <>
        <Space wrap><Button type="primary" onClick={begin}>Record deposit / 登记订金</Button><Button onClick={() => void reload()}>Refresh / 刷新</Button></Space>
        {loaded && !rows.length && <Typography.Text type="secondary">No deposits recorded / 暂无订金记录</Typography.Text>}
        {rows.map(row => {
          const receiptUrl = bookingDepositFile(row.id, "receipt");
          const proofUrl = bookingDepositFile(row.id, "evidence");
          const cash = row.cashHandoverId;
          const own = row.createdBy === currentUser?.id;
          return <section className="financeDocRow" key={row.id}>
            <div><strong>{row.plateNumber} · {row.customerName}</strong> <Tag>{row.status}</Tag></div>
            <div>{formatMoney(row.amount)} · {row.receivedDate} · {books.find(b => b.value === row.accountingBook)?.label} · {row.method === "Cash" ? "Cash / 现金" : "Bank transfer / 转账"}</div>
            {cash && <div>Cash custody / 现金交接 · {row.cashHandoverStatus}</div>}
            {row.officialReceiptNumber && <div>{row.officialReceiptNumber}</div>}
            <Space wrap>
              {(finance || own) && row.hasEvidence && <DocumentPreviewButton fileName="Bank proof" previewLabel="View proof" downloadUrl={proofUrl} loadContent={() => getProtectedFileContent(proofUrl)} />}
              {boss && !own && row.status === "Pending" && row.method === "BankTransfer" && <Popconfirm title="Confirm the deposit is in the company bank account?" onConfirm={() => perform(() => updateBookingDeposit(row.id, "confirm"), "Deposit confirmed and receipt issued.")}><Button disabled={busy}>Confirm bank receipt / 确认到账</Button></Popconfirm>}
              {cash && row.status === "Pending" && own && row.cashHandoverStatus === "ReceivedBySales" && <Button disabled={busy} onClick={() => void perform(() => requestCashHandover(cash), "Cash handover requested.")}>Request handover / 申请交接</Button>}
              {cash && row.status === "Pending" && finance && !own && row.cashHandoverStatus === "PendingHandover" && <Popconfirm title="Confirm physical cash received?" onConfirm={() => perform(() => recordCashHandover(cash), "Cash handover recorded.")}><Button disabled={busy}>Receive cash / 接收现金</Button></Popconfirm>}
              {cash && row.status === "Pending" && boss && !own && row.cashReceivedBy !== currentUser?.id && row.cashHandoverStatus === "HandedOver" && <Popconfirm title="Accept the cash and issue a receipt?" onConfirm={() => perform(() => acceptCashHandover(cash), "Cash accepted and receipt issued.")}><Button disabled={busy}>Accept cash / 核实现金</Button></Popconfirm>}
              {row.officialReceiptId && row.status !== "Reversed" && <DocumentPreviewButton fileName={row.officialReceiptNumber + ".pdf"} mimeType="application/pdf" previewLabel="View receipt / 查看收据" downloadUrl={receiptUrl} loadContent={() => getProtectedFileContent(receiptUrl)} />}
              {finance && row.status === "Confirmed" && <Button onClick={() => { setSelected(row); setInvoiceId(undefined); setInvoiceBook(undefined); setMode("link"); setError(""); setNotice(""); }}>Link to sales invoice / 关联销售发票</Button>}
              {boss && ["Confirmed","Linked"].includes(row.status) && <Button onClick={() => { setSelected(row); setReason(""); setMode("reverse"); setNotice(""); setError(""); }}>Reverse / 冲销</Button>}
            </Space>
          </section>;
        })}
      </>}
      {mode === "new" && <Form form={form} layout="vertical" onFinish={record} initialValues={{ receivedDate: dayjs(singaporeTodayIsoDate()), method: sales ? "Cash" : "BankTransfer" }}>
        <div className="financeDocGrid">
          <Form.Item name="vehicleId" label="Vehicle / 车辆" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={vehicles.filter(v => v.customerId).map(v => ({ value: v.id, label: v.plateNumber + " · " + v.make + " " + v.model }))} /></Form.Item>
          <Form.Item label="Buyer / 买家"><Input readOnly value={buyer?.name || (vehicle ? "Linked buyer / 已关联买家" : "")} /></Form.Item>
          <Form.Item name="accountingBook" label="Receiving company / 收款公司" rules={[{ required: true }]}><Select options={books} /></Form.Item>
          <Form.Item name="method" label="Method / 收款方式" rules={[{ required: true }]}><Select onChange={() => setEvidence(undefined)} options={[{ value: "BankTransfer", label: "Bank transfer / 转账" }, ...(sales ? [{ value: "Cash", label: "Cash / 现金" }] : [])]} /></Form.Item>
          <Form.Item name="amount" label="Deposit (RM) / 订金" rules={[{ required: true }]}><InputNumber min={0.01} precision={2} /></Form.Item>
          <Form.Item name="receivedDate" label="Received date / 收款日期" rules={[{ required: true }]}><DatePicker maxDate={dayjs(singaporeTodayIsoDate())} /></Form.Item>
          <Form.Item name="reference" label="Payment reference / 收款编号" rules={[{ required: method === "BankTransfer", whitespace: true }]}><Input maxLength={120} /></Form.Item>
          <Form.Item label={method === "BankTransfer" ? "Bank proof / 银行凭证" : "Cash photo (optional) / 现金照片（选填）"} required={method === "BankTransfer"}><input key={method} aria-label="Deposit evidence" type="file" accept={method === "BankTransfer" ? "application/pdf,image/jpeg,image/png" : "image/jpeg,image/png"} onChange={e => setEvidence(e.target.files?.[0])} /></Form.Item>
        </div>
        <Space><Button disabled={busy} onClick={() => setMode("list")}>Back / 返回</Button><Button htmlType="submit" type="primary" loading={busy}>Save deposit / 保存订金</Button></Space>
      </Form>}
      {mode === "link" && selected && <Form layout="vertical" onFinish={() => perform(() => updateBookingDeposit(selected.id, "link", { paymentRecordId: invoiceId, accountingBook: invoiceBook }), "Deposit applied to the sales invoice.")}>
        <p>{selected.plateNumber} · {selected.customerName} · {formatMoney(selected.amount)}</p>
        <Form.Item label="Issued sales invoice / 已开销售发票"><Select value={invoiceId} onChange={setInvoiceId} placeholder="Choose the buyer’s invoice" options={matchingInvoices.map(p => ({ value: p.id, label: p.invoice!.invoiceNumber + " · " + formatMoney(p.balanceAmount ?? p.nettPrice) }))} /></Form.Item>
        <Form.Item label="Invoice issuing company / 销售发票开票公司"><Select value={invoiceBook} onChange={setInvoiceBook} options={books} /></Form.Item>
        <Space><Button disabled={busy} onClick={() => setMode("list")}>Back / 返回</Button><Button htmlType="submit" type="primary" disabled={!invoiceId || !invoiceBook} loading={busy}>Apply deposit / 抵扣订金</Button></Space>
      </Form>}
      {mode === "reverse" && selected && <Form layout="vertical" onFinish={() => perform(() => updateBookingDeposit(selected.id, "reverse", { reason: reason.trim() }), "Deposit reversed.")}>
        <Form.Item label={"Reason for reversing " + formatMoney(selected.amount)} required><Input.TextArea value={reason} onChange={e => setReason(e.target.value)} maxLength={500} /></Form.Item>
        <Space><Button disabled={busy} onClick={() => setMode("list")}>Back / 返回</Button><Button htmlType="submit" danger disabled={!reason.trim()} loading={busy}>Reverse deposit / 冲销订金</Button></Space>
      </Form>}
    </div>
  </BusinessDialog>;
}
