import { FieldHelp, fieldTooltip } from "../shared/FieldHelp";
import { dialogWidths } from "../shared/dialogSizing";
import { useEffect, useState } from "react";
import { Alert, Button, Card, DatePicker, Form, Input, Modal, Select, Space, Tag, Typography } from "antd";
import dayjs from "dayjs";
import { createHrAttendanceCorrection, decideHrAttendanceCorrection, getHrAttendanceCorrections, humanizeApiError } from "../../api";
import type { CurrentUser, HrAttendanceCorrection, HrAttendanceRecord, StaffUser } from "../../api";

export const malaysiaDate = (date: Date) => new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Kuala_Lumpur", year: "numeric", month: "2-digit", day: "2-digit" }).format(date);
export const malaysiaInput = (value?: string) => value ? dayjs(new Date(new Date(value).getTime() + 8 * 3600000).toISOString().slice(0, 19)) : undefined;
export const malaysiaUtc = (value: dayjs.Dayjs) => new Date(`${value.format("YYYY-MM-DDTHH:mm:ss")}+08:00`).toISOString();
export const malaysiaTime = (value?: string) => value ? new Intl.DateTimeFormat("en-MY", { timeZone: "Asia/Kuala_Lumpur", dateStyle: "medium", timeStyle: "short" }).format(new Date(value)) : "Not recorded";

type Props = { currentUser: CurrentUser | null; staff: StaffUser[]; attendance: HrAttendanceRecord[]; onChanged?: () => Promise<void>; openRequestKey?: number };
export function HrAttendanceWorkflow({ currentUser, staff, attendance, onChanged, openRequestKey }: Props) {
  const isHr = Boolean(currentUser?.roles.some(role => role === "HrSalary" || role === "BossAdmin"));
  const [corrections, setCorrections] = useState<HrAttendanceCorrection[]>([]);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [editing, setEditing] = useState(false);
  const [decision, setDecision] = useState<{ item: HrAttendanceCorrection; approve: boolean }>();
  const [form] = Form.useForm();
  const [decisionForm] = Form.useForm();
  const selectedStaff = Form.useWatch("staffUserId", form) as string | undefined;
  const staffOptions = (isHr ? staff : [{ id: currentUser?.id ?? "", displayName: currentUser?.name ?? "Me" }]).map(item => ({ value: item.id, label: item.displayName }));
  const name = (id: string) => staffOptions.find(item => item.value === id)?.label ?? (id === currentUser?.id ? currentUser.name : "Staff");
  useEffect(() => {
    let active = true;
    void getHrAttendanceCorrections().then(items => {
      if (active) setCorrections(items);
    }).catch(problem => {
      if (active) setError(humanizeApiError(problem));
    });
    return () => { active = false; };
  }, [currentUser?.id]);
  useEffect(() => { if (openRequestKey) { form.resetFields(); form.setFieldsValue({ staffUserId: currentUser?.id }); setEditing(true); } }, [currentUser?.id, form, openRequestKey]);
  const refresh = async () => {
    setCorrections(await getHrAttendanceCorrections());
    await onChanged?.();
  };
  const run = async (action: () => Promise<unknown>) => { setBusy(true); setError(""); try { await action(); await refresh(); } catch (e) { setError(humanizeApiError(e)); } finally { setBusy(false); } };
  return <Space direction="vertical" className="fullWidth hrAttendanceWorkflow" size={16}>
    {error && <Alert type="error" showIcon message={error} />}
    <Card className="hrCorrectionCard" title={<>Attendance corrections / 打卡更正<FieldHelp label="Attendance correction guidance">Forgot to clock out? Enter the actual times and a reason. HR must approve before hours change. All times are Malaysia time.</FieldHelp></>} extra={<Button onClick={() => { form.resetFields(); form.setFieldsValue({ staffUserId: currentUser?.id }); setEditing(true); }}>Request correction / 申请更正</Button>}>

      <Space direction="vertical" className="fullWidth">
        {corrections.length === 0 && <Typography.Text type="secondary">No correction requests / 暂无更正申请</Typography.Text>}
        {corrections.map(item => <Card key={item.id} size="small">
          <Space wrap><strong>{name(item.staffUserId)} · {item.attendanceDate}</strong><Tag>{item.status}</Tag></Space>
          <p>Original: {malaysiaTime(item.originalCheckInAt)} → {malaysiaTime(item.originalCheckOutAt)}</p>
          <p>Requested: {malaysiaTime(item.checkInAt)} → {malaysiaTime(item.checkOutAt)}</p>
          <p>{item.reason}</p>{item.decisionNotes && <p>HR: {item.decisionNotes}</p>}
          {isHr && item.status === "Pending" && currentUser?.id !== item.staffUserId && currentUser?.id !== item.requestedBy && <Space wrap>
            <Button type="primary" disabled={busy} onClick={() => { decisionForm.resetFields(); setDecision({ item, approve: true }); }}>Review & Approve / 核对并批准</Button>
            <Button danger disabled={busy} onClick={() => { decisionForm.resetFields(); setDecision({ item, approve: false }); }}>Reject / 拒绝</Button>
          </Space>}
        </Card>)}
      </Space>
    </Card>
    <Modal width={dialogWidths.form} centered mask={{ closable: false }} title="Request attendance correction / 申请打卡更正" zIndex={2100} open={editing} confirmLoading={busy} onCancel={() => setEditing(false)} onOk={() => form.submit()} okText="Submit for HR approval / 提交审批">
      {error && <Alert type="error" message={error} />}
      <Form form={form} layout="vertical" onFinish={values => void run(async () => {
        await createHrAttendanceCorrection({ staffUserId: values.staffUserId, attendanceRecordId: values.attendanceRecordId || undefined, attendanceDate: values.checkInAt.format("YYYY-MM-DD"), checkInAt: malaysiaUtc(values.checkInAt), checkOutAt: values.checkOutAt ? malaysiaUtc(values.checkOutAt) : undefined, reason: values.reason }); setEditing(false);
      })}>
        <Form.Item name="staffUserId" label="Staff / 员工" rules={[{ required: true }]}><Select disabled={!isHr} options={staffOptions} onChange={() => form.resetFields(["attendanceRecordId", "checkInAt", "checkOutAt"])} /></Form.Item>
        <Form.Item name="attendanceRecordId" label="Existing session (leave empty for a missing session) / 原打卡"><Select allowClear showSearch optionFilterProp="label" options={attendance.filter(item => item.staffUserId === selectedStaff).map(item => ({ value: item.id, label: `${item.attendanceDate} · ${malaysiaTime(item.checkInAt)}` }))} onChange={id => { const item = attendance.find(record => record.id === id); form.setFieldsValue({ checkInAt: malaysiaInput(item?.checkInAt), checkOutAt: malaysiaInput(item?.checkOutAt) }); }} /></Form.Item>

        <Form.Item name="checkInAt" label="Actual check-in (Malaysia) / 实际上班" tooltip={fieldTooltip(<>Keep the original check-in date. Enter the actual missing or corrected times.</>, "Correction date guidance")} rules={[{ required: true }]}><DatePicker showTime format="DD/MM/YYYY HH:mm" className="fullWidth" /></Form.Item>
        <Form.Item name="checkOutAt" label="Actual check-out (Malaysia) / 实际放工 (optional / 可留空)"><DatePicker showTime format="DD/MM/YYYY HH:mm" className="fullWidth" /></Form.Item>
        <Form.Item name="reason" label="Reason / 原因" rules={[{ required: true, whitespace: true }]}><Input.TextArea maxLength={1000} /></Form.Item>
      </Form>
    </Modal>
    <Modal width={dialogWidths.form} centered mask={{ closable: false }} title={decision?.approve ? "Approve corrected times? / 批准更正时间？" : "Reject correction / 拒绝更正"} zIndex={2100} open={Boolean(decision)} confirmLoading={busy} onCancel={() => setDecision(undefined)} onOk={() => decisionForm.submit()}>
      {error && <Alert type="error" message={error} />}
      <Typography.Paragraph>{decision && `${malaysiaTime(decision.item.checkInAt)} → ${malaysiaTime(decision.item.checkOutAt)}`}</Typography.Paragraph>
      <Form form={decisionForm} onFinish={values => { if (decision) void run(async () => { await decideHrAttendanceCorrection(decision.item.id, decision.approve, values.notes); setDecision(undefined); }); }}><Form.Item name="notes" label="Review note / 审批说明" rules={[{ required: decision?.approve === false, whitespace: true }]}><Input.TextArea maxLength={1000} /></Form.Item></Form>
    </Modal>
  </Space>;
}
