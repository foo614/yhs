import { useState } from "react";
import { Alert, Button, Form, Input, InputNumber, Space, Typography } from "antd";
import { humanizeApiError, saveHrPayrollDayReview } from "../../api";
import type { HrAttendanceRecord, HrBusinessTrip, HrLeaveRequest, HrPayPeriod, HrPublicHoliday } from "../../api";

export function HrWorkerDayReview({ period, staffUserId, attendance, leaves, holidays, trips, onSaved }: {
  period: HrPayPeriod; staffUserId: string; attendance: HrAttendanceRecord[]; leaves: HrLeaveRequest[]; holidays: HrPublicHoliday[]; trips: HrBusinessTrip[]; onSaved: () => Promise<void>;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const sessions = attendance.filter(row => row.staffUserId === staffUserId && row.attendanceDate >= period.startDate && row.attendanceDate <= period.endDate);
  const approved = leaves.filter(row => row.staffUserId === staffUserId && row.status === "Approved" && row.startDate <= period.endDate && row.endDate >= period.startDate);
  return <Space direction="vertical" className="fullWidth" size={8}>
    <Typography.Text>Review attendance, approved leave and paid holidays before entering credited days. Include each paid day once; do not count unpaid leave. Missing check-in is not automatically an absence. / 核对出勤、已批准假期和有薪假日，每个有薪日只计算一次；无打卡不等于缺勤。</Typography.Text>
    <Typography.Text type="secondary">Recorded sessions / 打卡: {sessions.map(row => `${row.attendanceDate} (${row.checkInAt && row.checkOutAt ? "complete" : "review"})`).join(", ") || "None / 无"}</Typography.Text>
    <Typography.Text type="secondary">Approved leave / 已批准假期: {approved.map(row => `${row.startDate}–${row.endDate} ${row.type} ${row.days}`).join(", ") || "None / 无"}</Typography.Text>
    <Typography.Text type="secondary">Johor holidays / 柔佛假日: {holidays.filter(row => row.stateCode === "JHR" && row.date >= period.startDate && row.date <= period.endDate).map(row => `${row.date} ${row.name}`).join(", ") || "None / 无"}</Typography.Text>
    <Typography.Text type="secondary">Approved trips / 已批准外勤: {trips.filter(row => row.staffUserId === staffUserId && row.status === "Approved" && row.startDate <= period.endDate && row.endDate >= period.startDate).map(row => `${row.startDate}–${row.endDate}`).join(", ") || "None / 无"}</Typography.Text>
    {error && <Alert type="error" message={error} />}
    <Form layout="vertical" onFinish={values => { setBusy(true); setError(""); void saveHrPayrollDayReview(period.id, staffUserId, values).then(onSaved).catch(e => setError(humanizeApiError(e))).finally(() => setBusy(false)); }}>
      <Form.Item name="creditedDays" label="Reviewed credited days / 已核对计薪天数" rules={[{ required: true }]}><InputNumber min={0} max={31} step={0.5} precision={1} /></Form.Item>
      <Form.Item name="notes" label="Review note / 核对说明" rules={[{ required: true, whitespace: true }]}><Input.TextArea maxLength={1000} rows={2} /></Form.Item>
      <Button htmlType="submit" loading={busy}>Save reviewed days / 保存已核对天数</Button>
    </Form>
  </Space>;
}
