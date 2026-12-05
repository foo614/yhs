import { BrokerShiftSwaps } from "./BrokerShiftSwaps";
import { HrEntryDialog } from "./HrEntryDialog";
import { FieldHelp, fieldTooltip } from "../shared/FieldHelp";
import { dialogWidths } from "../shared/dialogSizing";
import { useEffect, useState } from "react";
import { Alert, Button, Card, DatePicker, Form, Input, Modal, Select, Space, Tag, Typography } from "antd";
import dayjs from "dayjs";
import { createHrAttendanceCorrection, decideHrAttendanceCorrection, generateHrWorkSchedules, getHrAttendanceCorrections, getHrAttendanceNotifications, getHrWorkSchedules, humanizeApiError, markHrAttendanceNotificationRead, saveHrWorkSchedule, swapHrWorkSchedules } from "../../api";
import type { CurrentUser, HrAttendanceCorrection, HrAttendanceNotificationItem, HrAttendanceRecord, HrWorkSchedule, StaffUser } from "../../api";

export const malaysiaDate = (date: Date) => new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Kuala_Lumpur", year: "numeric", month: "2-digit", day: "2-digit" }).format(date);
export const malaysiaInput = (value?: string) => value ? dayjs(new Date(new Date(value).getTime() + 8 * 3600000).toISOString().slice(0, 19)) : undefined;
export const malaysiaUtc = (value: dayjs.Dayjs) => new Date(`${value.format("YYYY-MM-DDTHH:mm:ss")}+08:00`).toISOString();
export const malaysiaTime = (value?: string) => value ? new Intl.DateTimeFormat("en-MY", { timeZone: "Asia/Kuala_Lumpur", dateStyle: "medium", timeStyle: "short" }).format(new Date(value)) : "Not recorded";

type Props = { currentUser: CurrentUser | null; staff: StaffUser[]; attendance: HrAttendanceRecord[]; onChanged?: () => Promise<void>; openRequestKey?: number };
export function HrAttendanceWorkflow({ currentUser, staff, attendance, onChanged, openRequestKey }: Props) {
  const isHr = Boolean(currentUser?.roles.some(role => role === "HrSalary" || role === "BossAdmin"));
  const [corrections, setCorrections] = useState<HrAttendanceCorrection[]>([]);
  const [attendanceNotifications, setAttendanceNotifications] = useState<HrAttendanceNotificationItem[]>([]);
  const [schedules, setSchedules] = useState<HrWorkSchedule[]>([]);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [coverageGaps, setCoverageGaps] = useState<string[]>([]);
  const [generatedCount, setGeneratedCount] = useState<number>();
  const [editing, setEditing] = useState(false);
  const [scheduleEntry, setScheduleEntry] = useState<{ type: "roster" | "swap" } | { type: "shift"; shift?: HrWorkSchedule }>();
  const [decision, setDecision] = useState<{ item: HrAttendanceCorrection; approve: boolean }>();
  const [form] = Form.useForm();
  const [decisionForm] = Form.useForm();
  const selectedStaff = Form.useWatch("staffUserId", form) as string | undefined;
  const selectedRecord = Form.useWatch("attendanceRecordId", form) as string | undefined;
  const staffOptions = (isHr ? staff : [{ id: currentUser?.id ?? "", displayName: currentUser?.name ?? "Me" }]).map(item => ({ value: item.id, label: item.displayName }));
  const name = (id: string) => staffOptions.find(item => item.value === id)?.label ?? (id === currentUser?.id ? currentUser.name : "Staff");
  const reload = async () => { const [nextCorrections, nextSchedules, nextNotifications] = await Promise.all([getHrAttendanceCorrections(), getHrWorkSchedules(), getHrAttendanceNotifications()]); setCorrections(nextCorrections); setSchedules(nextSchedules); setAttendanceNotifications(nextNotifications); };
  useEffect(() => { let active = true; void Promise.all([getHrAttendanceCorrections(), getHrWorkSchedules(), getHrAttendanceNotifications()]).then(([items, shifts, notifications]) => { if (active) { setCorrections(items); setSchedules(shifts); setAttendanceNotifications(notifications); } }).catch(e => { if (active) setError(humanizeApiError(e)); }); return () => { active = false; }; }, [currentUser?.id]);
  useEffect(() => { if (openRequestKey) { form.resetFields(); form.setFieldsValue({ staffUserId: currentUser?.id }); setEditing(true); } }, [currentUser?.id, form, openRequestKey]);
  const refresh = async () => { await reload(); await onChanged?.(); };
  const run = async (action: () => Promise<unknown>) => { setBusy(true); setError(""); try { await action(); await refresh(); } catch (e) { setError(humanizeApiError(e)); } finally { setBusy(false); } };
  const refreshAfterScheduleSave = async () => {
    setError("");
    await refresh().catch(problem => setError(humanizeApiError(problem, "The schedule was saved, but the list could not be refreshed.")));
  };
  const closeScheduleEntry = () => setScheduleEntry(undefined);
  return <Space direction="vertical" className="fullWidth hrAttendanceWorkflow" size={16}>
    {error && <Alert type="error" showIcon message={error} />}
    <Card size="small" title={<>Notifications / 通知 <Tag>{attendanceNotifications.filter(item => !item.readAt).length} unread</Tag></>}>
      {attendanceNotifications.length === 0 && <Typography.Text type="secondary">No notifications / 没有通知</Typography.Text>}
      {attendanceNotifications.map(item => <Space key={item.id} wrap className="fullWidth" style={{ justifyContent: "space-between" }}>
        <Typography.Text type={item.readAt ? "secondary" : undefined}>{item.message}</Typography.Text>
        {!item.readAt && <Button size="small" onClick={() => void run(async () => { await markHrAttendanceNotificationRead(item.id); })}>Mark read / 标记已读</Button>}
      </Space>)}
    </Card>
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
    <Card title={<>Work schedule / 工作时间表<FieldHelp label="Shift schedule guidance">HR sets each shift before it starts. An early check-out asks for confirmation and a reason; no automatic salary penalty is applied.</FieldHelp></>}>

      {isHr && <Space direction="vertical" className="fullWidth" size={12}>
        <div className="hrEntryActions">
          <Button type="primary" onClick={() => setScheduleEntry({ type: "shift" })}>Add shift / 新增班次</Button>
          <Button onClick={() => setScheduleEntry({ type: "roster" })}>Auto-generate Broker roster / 自动排经纪人班</Button>
          <Button onClick={() => setScheduleEntry({ type: "swap" })}>Swap shifts / 交换班次</Button>
        </div>
        {generatedCount !== undefined && <Alert type="success" showIcon message={`Generated ${generatedCount} Broker shifts / 已生成 ${generatedCount} 个经纪人班次`} />}
        {coverageGaps.length > 0 && <Alert type="warning" showIcon message="Fewer than three Brokers scheduled / 经纪人排班不足三人"
          description={coverageGaps.join(", ")} />}
      </Space>}
      {currentUser?.roles.includes("Sales") && <BrokerShiftSwaps key={currentUser.id} formatTime={malaysiaTime}
        schedules={schedules.filter(item => item.staffUserId === currentUser.id)}
        onChanged={async () => { await reload(); await onChanged?.(); }} />}
      <Space direction="vertical" className="fullWidth">{schedules.length === 0 && <Typography.Text type="secondary">No schedules configured / 尚未设置时间表</Typography.Text>}{schedules.map(item => <div key={item.id}><strong>{name(item.staffUserId)}</strong> · {malaysiaTime(item.startAt)} → {malaysiaTime(item.endAt)} {isHr && new Date(item.startAt) > new Date() && <Button size="small" onClick={() => setScheduleEntry({ type: "shift", shift: item })}>Edit / 编辑</Button>}</div>)}</Space>
    </Card>
    {isHr && scheduleEntry?.type === "roster" && <HrEntryDialog name="hr-generate-roster" title="Auto-generate Broker roster / 自动排经纪人班" submitLabel="Generate roster / 生成排班" onClose={closeScheduleEntry} onFinish={async values => {
      const result = await generateHrWorkSchedules({ startDate: values.startDate.format("YYYY-MM-DD"), endDate: values.endDate.format("YYYY-MM-DD") });
      setCoverageGaps(result.uncoveredDates);
      setGeneratedCount(result.created);
      await refreshAfterScheduleSave();
    }}>
      <Form.Item name="startDate" label="Roster from / 开始" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
      <Form.Item name="endDate" label="Roster to / 结束" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
    </HrEntryDialog>}
    {isHr && scheduleEntry?.type === "swap" && <HrEntryDialog name="hr-swap-shifts" title="Swap shifts / 交换班次" submitLabel="Apply swap / 执行换班" onClose={closeScheduleEntry} onFinish={async values => {
      await swapHrWorkSchedules({ firstStaffUserId: values.firstStaffUserId, firstAttendanceDate: values.firstAttendanceDate.format("YYYY-MM-DD"), secondStaffUserId: values.secondStaffUserId, secondAttendanceDate: values.secondAttendanceDate.format("YYYY-MM-DD") });
      await refreshAfterScheduleSave();
    }}>
      <Form.Item name="firstStaffUserId" label="From / 原班员工" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={staffOptions} /></Form.Item>
      <Form.Item name="firstAttendanceDate" label="Original shift date / 原班日期" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
      <Form.Item name="secondStaffUserId" label="With / 交换员工" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={staffOptions} /></Form.Item>
      <Form.Item name="secondAttendanceDate" label="Swap shift date / 交换班次日期" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
    </HrEntryDialog>}
    {isHr && scheduleEntry?.type === "shift" && <HrEntryDialog name="hr-shift" title={scheduleEntry.shift ? "Edit shift / 编辑班次" : "Add shift / 新增班次"} submitLabel="Save schedule / 保存时间表" onClose={closeScheduleEntry}
      initialValues={scheduleEntry.shift && { staffUserId: scheduleEntry.shift.staffUserId, startAt: malaysiaInput(scheduleEntry.shift.startAt), endAt: malaysiaInput(scheduleEntry.shift.endAt) }}
      onFinish={async values => {
        await saveHrWorkSchedule({ staffUserId: values.staffUserId, attendanceDate: values.startAt.format("YYYY-MM-DD"), startAt: malaysiaUtc(values.startAt), endAt: malaysiaUtc(values.endAt) });
        await refreshAfterScheduleSave();
      }}>
      <Form.Item name="staffUserId" label="Staff / 员工" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={staffOptions} /></Form.Item>
      <Form.Item name="startAt" label="Shift starts (Malaysia) / 上班时间" rules={[{ required: true }]}><DatePicker showTime format="DD/MM/YYYY HH:mm" className="fullWidth" /></Form.Item>
      <Form.Item name="endAt" label="Shift ends (Malaysia) / 放工时间" rules={[{ required: true }]}><DatePicker showTime format="DD/MM/YYYY HH:mm" className="fullWidth" /></Form.Item>
    </HrEntryDialog>}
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
