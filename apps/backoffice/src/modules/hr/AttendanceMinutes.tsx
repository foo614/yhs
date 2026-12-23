import { useEffect, useState } from "react";
import { Alert, Button, Collapse, DatePicker, Form, Input, InputNumber, Modal, Space, Tag, Typography } from "antd";
import dayjs from "dayjs";
import { request } from "../../api";
import { malaysiaTime } from "./HrAttendanceWorkflow";

type Row = { attendanceId: string; staffName: string; date: string; category: string; checkInAt: string; checkOutAt?: string; scheduledEndAt: string; lateMinutes: number; breakStart?: string; breakEnd?: string; breakMinutes?: number; breakReason?: string; breakStatus?: string; otMinutes?: number; otReason?: string; otStatus?: string; version: number; canClaimOt: boolean };
type Data = { category: string; lateMinutes: number; approvedOtMinutes: number; pendingOtMinutes?: number; rows: Row[]; pending: Row[] };
const api = request;

export function AttendanceMinutes({ isBoss, revision }: { isBoss: boolean; revision: string }) {
  const [month, setMonth] = useState(dayjs());
  const [data, setData] = useState<Data>();
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [edit, setEdit] = useState<{ row: Row; action: string }>();
  const [form] = Form.useForm();
  const [refresh, setRefresh] = useState(0);
  useEffect(() => { let active = true; setData(undefined); void api<Data>(`/api/hr/attendance-minutes?month=${month.format("YYYY-MM")}`).then(value => { if (active && Array.isArray(value?.rows) && Array.isArray(value.pending)) setData(value); else if (active) setError("Attendance summary unavailable."); }).catch(err => { if (active) setError(err.message); }); return () => { active = false; }; }, [month, revision, refresh]);
  async function submit(row: Row, action: string, values: Record<string, unknown> = {}) {
    setBusy(true); setError("");
    try {
      await api(`/api/hr/attendance-minutes/${row.attendanceId}`, { method: "POST", body: JSON.stringify({ action, version: row.version, ...values }) });
      setEdit(undefined); setRefresh(n => n + 1);
    } catch (err) { setError(err instanceof Error ? err.message : "Unable to save"); }
    finally { setBusy(false); }
  }
  const today = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Kuala_Lumpur", year: "numeric", month: "2-digit", day: "2-digit" }).format(new Date());
  function open(row: Row, action: string) { setError(""); form.resetFields(); setEdit({ row, action }); }
  return <section aria-label="Attendance minutes / 考勤分钟" style={{ margin: "16px 0" }}>
    <Space orientation="vertical" size={12} style={{ width: "100%" }}>
      <Space wrap><Typography.Title level={4} style={{ margin: 0 }}>Attendance & OT / 考勤与加班</Typography.Title><DatePicker picker="month" allowClear={false} value={month} onChange={value => { setError(""); if (value) setMonth(value); }} aria-label="Attendance month" /></Space>
      {error && <Alert type="error" showIcon title={error} />}
      {data && <><Typography.Text>Late / 迟到 <strong>{data.lateMinutes} min</strong> · Approved OT / 已批准加班 <strong>{data.approvedOtMinutes} min</strong> · Pending OT / 待审批加班 <strong>{data.pendingOtMinutes ?? data.rows.filter(row => row.otStatus === "Pending").reduce((sum, row) => sum + (row.otMinutes ?? 0), 0)} min</strong></Typography.Text>
        <Typography.Text type="secondary">Minutes are tracked from the new attendance records. / 分钟统计从新考勤记录开始。</Typography.Text>
        {data.category === "Broker" && <Typography.Text type="secondary">Broker attendance is recorded without late or OT calculation. / 经纪人不计算迟到和加班。</Typography.Text>}
        {data.rows.length === 0 && <Typography.Text type="secondary">No attendance for this month / 本月暂无打卡</Typography.Text>}
        {[...data.rows].sort((a, b) => b.date.localeCompare(a.date)).map(row => <Collapse key={row.attendanceId} defaultActiveKey={row.date === today ? ["details"] : []} items={[{ key: "details", label: `${row.date}${row.breakStatus !== "NoBreak" && (!row.breakEnd || row.breakStatus === "Rejected") ? " · Missing break" : ""} · Late / 迟到 ${row.lateMinutes} min · OT / 加班 ${row.otMinutes ?? 0} min ${row.otStatus ?? ""}`, children: <div style={{ border: "1px solid #d9e5df", borderRadius: 8, padding: 12 }}>
          <Space orientation="vertical" size={6} style={{ width: "100%" }}><Typography.Text strong>{row.date}</Typography.Text>
            <Typography.Text>In / 上班 {malaysiaTime(row.checkInAt)} · Out / 放工 {row.checkOutAt ? malaysiaTime(row.checkOutAt) : "—"}</Typography.Text>
            <Typography.Text>Break / 午休 {row.breakStart ? malaysiaTime(row.breakStart) : "—"} – {row.breakEnd ? malaysiaTime(row.breakEnd) : "—"}{row.breakMinutes !== undefined && row.breakMinutes !== null ? ` · ${row.breakMinutes} min` : ""} {row.breakStatus && <Tag>{row.breakStatus}</Tag>}</Typography.Text>
            {row.breakStatus !== "NoBreak" && (!row.breakEnd || row.breakStatus === "Rejected") && <Alert type="warning" showIcon title="Break record incomplete / 午休打卡不完整" />}
            <Typography.Text>Late / 迟到 {row.lateMinutes} min · OT / 加班 {row.otMinutes ?? 0} min {row.otStatus && <Tag>{row.otStatus}</Tag>}</Typography.Text>
            <Space wrap>
              {!row.checkOutAt && !row.breakStart && <Button loading={busy} onClick={() => void submit(row, "StartBreak")}>Start break / 开始午休</Button>}
              {!row.checkOutAt && row.breakStart && !row.breakEnd && <Button loading={busy} onClick={() => open(row, "EndBreak")}>End break / 结束午休</Button>}
              {row.breakStatus !== "NoBreak" && (!row.breakStart || !row.breakEnd || row.breakStatus === "Rejected") && row.breakStatus !== "Pending" && <Button onClick={() => open(row, "ManualBreak")}>Correct break / 补录午休</Button>}
              {!row.breakStart && row.breakStatus !== "NoBreak" && <Button onClick={() => open(row, "NoBreak")}>No break / 没有午休</Button>}
              {row.breakStatus === "NoBreak" && <Typography.Text>{row.breakReason}</Typography.Text>}
              {row.canClaimOt && (!row.otStatus || row.otStatus === "Rejected") && <Button onClick={() => open(row, "ClaimOt")}>Request OT / 申请加班</Button>}
            </Space>
          </Space>
        </div> }]} />)}
        {isBoss && data.pending.length > 0 && <><Typography.Title level={5}>Pending review / 待审批</Typography.Title>{data.pending.map(row => <div key={row.attendanceId} style={{ border: "1px solid #d9e5df", borderRadius: 8, padding: 12 }}><Space orientation="vertical" style={{ width: "100%" }}><Typography.Text strong>{row.staffName} · {row.date}</Typography.Text>
          {row.breakStatus === "Pending" && <><Typography.Text>Break / 午休 {row.breakMinutes ?? "—"} min · {row.breakReason}</Typography.Text><Space wrap>{row.category !== "Broker" && (row.breakMinutes ?? 0) > 75 && <Button loading={busy} onClick={() => void submit(row, "ApproveBreak")}>Count excess / 计入迟到</Button>}<Button loading={busy} onClick={() => void submit(row, "WaiveBreak")}>Accept / 不计迟到</Button><Button danger loading={busy} onClick={() => void submit(row, "RejectBreak")}>Reject / 拒绝</Button></Space></>}
          {row.otStatus === "Pending" && <><Typography.Text>OT / 加班 {row.otMinutes} min · {malaysiaTime(row.scheduledEndAt)} – {row.checkOutAt ? malaysiaTime(row.checkOutAt) : "—"} · {row.otReason}</Typography.Text><Space wrap><Button loading={busy} onClick={() => void submit(row, "ApproveOt")}>Approve OT / 批准</Button><Button danger loading={busy} onClick={() => void submit(row, "RejectOt")}>Reject OT / 拒绝</Button></Space></>}
        </Space></div>)}</>}
      </>}
    </Space>
    <Modal open={Boolean(edit)} title={edit?.action === "NoBreak" ? "No break / 没有午休" : edit?.action === "ClaimOt" ? "Request overtime / 申请加班" : edit?.action === "ManualBreak" ? "Correct break / 补录午休" : "End break / 结束午休"} confirmLoading={busy} onCancel={() => { setError(""); setEdit(undefined); setRefresh(n => n + 1); }} onOk={() => form.submit()} destroyOnHidden>
      {error && <Alert type="error" showIcon title={error} />}
      <Form form={form} layout="vertical" onFinish={values => { if (!edit) return; const payload: Record<string, unknown> = { reason: values.reason?.trim() }; if (edit.action === "ManualBreak") { if (!edit.row.breakStart || edit.row.breakEnd) payload.breakStart = new Date(`${values.breakStart.format("YYYY-MM-DDTHH:mm:ss")}+08:00`).toISOString(); payload.breakEnd = new Date(`${values.breakEnd.format("YYYY-MM-DDTHH:mm:ss")}+08:00`).toISOString(); } if (edit.action === "ClaimOt") payload.minutes = values.minutes; void submit(edit.row, edit.action, payload); }}>
        {edit?.action === "ManualBreak" && <>{edit.row.breakStart && !edit.row.breakEnd ? <p>Break started {malaysiaTime(edit.row.breakStart)}</p> : <Form.Item name="breakStart" label="Break start / 午休开始" rules={[{ required: true }]}><DatePicker showTime style={{ width: "100%" }} /></Form.Item>}<Form.Item name="breakEnd" label="Break end / 午休结束" rules={[{ required: true }]}><DatePicker showTime style={{ width: "100%" }} /></Form.Item></>}
        {edit?.action === "ClaimOt" && <Typography.Paragraph>OT starts at {malaysiaTime(edit.row.scheduledEndAt)} and ends no later than {edit.row.checkOutAt ? malaysiaTime(edit.row.checkOutAt) : "—"}. Break time is excluded. / 加班从放工时间起算，不可超过实际打卡时间。</Typography.Paragraph>}
        {edit?.action === "ClaimOt" && <Form.Item name="minutes" label="OT minutes / 加班分钟" rules={[{ required: true }]}><InputNumber min={1} precision={0} style={{ width: "100%" }} /></Form.Item>}
        <Form.Item name="reason" label={edit?.action === "EndBreak" ? "Reason if over 75 minutes / 超过75分钟请填原因" : "Reason / 原因"} rules={edit?.action === "EndBreak" ? [] : [{ required: true, whitespace: true }]}><Input.TextArea maxLength={1000} /></Form.Item>
      </Form>
    </Modal>
  </section>;
}
