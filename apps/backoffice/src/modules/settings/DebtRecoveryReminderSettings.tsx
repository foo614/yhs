import { useEffect, useState } from "react";
import { Alert, Button, Card, Form, Modal, Select, Space, TimePicker, Typography, message } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import {
  getDebtRecoveryReminderSchedule,
  humanizeApiError,
  updateDebtRecoveryReminderSchedule
} from "../../api";
import { dialogWidths } from "../shared/dialogSizing";

type ScheduleForm = { dayOfMonth: number; time: Dayjs };
const days = Array.from({ length: 31 }, (_, index) => ({ label: index + 1, value: index + 1 }));

export function DebtRecoveryReminderSettings() {
  const [modal, contextHolder] = Modal.useModal();
  const [initialValues, setInitialValues] = useState<ScheduleForm>();
  const [effectiveMonth, setEffectiveMonth] = useState<string | null>(null);
  const [loadError, setLoadError] = useState("");
  const [loadAttempt, setLoadAttempt] = useState(0);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    let active = true;
    getDebtRecoveryReminderSchedule().then(result => {
      if (!active) return;
      setEffectiveMonth(result.effectiveMonth);
      setInitialValues({
        dayOfMonth: result.dayOfMonth,
        time: dayjs("2000-01-01").hour(Math.floor(result.localMinuteOfDay / 60)).minute(result.localMinuteOfDay % 60)
      });
    }, error => {
      if (active) setLoadError(humanizeApiError(error, "Could not load the monthly debt reminder schedule."));
    });
    return () => { active = false; };
  }, [loadAttempt]);

  function confirmSave({ dayOfMonth, time }: ScheduleForm) {
    modal.confirm({
      centered: true,
      width: dialogWidths.compact,
      title: "Save monthly debt reminder schedule?",
      content: `Set the monthly reminder to day ${dayOfMonth} at ${time.format("HH:mm")} Malaysia time. It starts next month if this month's reminder has already been queued or the new time has passed.`,
      okText: "Confirm and save",
      onOk: async () => {
        setSaving(true);
        try {
          const result = await updateDebtRecoveryReminderSchedule({ dayOfMonth, localMinuteOfDay: time.hour() * 60 + time.minute() });
          setEffectiveMonth(result.effectiveMonth);
          message.success("Monthly debt reminder schedule saved.");
        } catch (error) {
          message.error(humanizeApiError(error, "Could not save the monthly debt reminder schedule."));
          throw error;
        } finally {
          setSaving(false);
        }
      }
    });
  }

  return <Card title="Monthly debt reminder / 每月欠款提醒" loading={!initialValues && !loadError}>
    {contextHolder}
    {loadError && <Alert type="error" showIcon title={loadError}
      action={<Button onClick={() => { setLoadError(""); setLoadAttempt(attempt => attempt + 1); }}>Retry</Button>} />}
    {initialValues && <Space orientation="vertical" className="fullWidth">
      <Typography.Text type="secondary">
        Eligible Loan and Boss/Admin staff receive reminders on their individual My WhatsApp connections. The Dashboard uses the same follow-up date. Shorter months use the last day.
      </Typography.Text>
      {effectiveMonth && <Typography.Text>Saved schedule effective from {dayjs(`${effectiveMonth}-01`).format("MMMM YYYY")}.</Typography.Text>}
      <Form name="debtRecoveryReminderSchedule" layout="vertical" initialValues={initialValues} onFinish={confirmSave} disabled={saving}>
        <div className="formGrid">
          <Form.Item name="dayOfMonth" label="Day of month / 每月日期" rules={[{ required: true, message: "Select a day." }]}>
            <Select options={days} />
          </Form.Item>
          <Form.Item name="time" label="Send time (Malaysia, UTC+8) / 发送时间" rules={[{ required: true, message: "Select a time." }]}>
            <TimePicker format="HH:mm" className="fullWidth" />
          </Form.Item>
        </div>
        <Button type="primary" htmlType="submit" loading={saving}>Review and save</Button>
      </Form>
    </Space>}
  </Card>;
}
