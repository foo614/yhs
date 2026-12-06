import { BellOutlined } from "@ant-design/icons";
import { Alert, Button, Modal, Space, Spin, Typography } from "antd";
import { useEffect, useState } from "react";
import { getHrAttendanceNotifications, humanizeApiError, markHrAttendanceNotificationRead, type HrAttendanceNotificationItem } from "../../api";
import { dialogWidths } from "../shared/dialogSizing";

export function HrAttendanceNotifications({ active }: { active: boolean }) {
  const [items, setItems] = useState<HrAttendanceNotificationItem[]>([]);
  const [open, setOpen] = useState(false);
  const [loading, setLoading] = useState(true);
  const [marking, setMarking] = useState<string>();
  const [error, setError] = useState("");
  const unread = items.filter(item => !item.readAt).length;

  useEffect(() => {
    if (!active) return;
    let current = true;
    setLoading(true);
    setError("");
    void getHrAttendanceNotifications().then(result => {
      if (current) setItems(result);
    }).catch(problem => {
      if (current) setError(humanizeApiError(problem));
    }).finally(() => {
      if (current) setLoading(false);
    });
    return () => { current = false; };
  }, [active, open]);

  async function markRead(id: string) {
    setMarking(id);
    setError("");
    try {
      const updated = await markHrAttendanceNotificationRead(id);
      setItems(current => current.map(item => item.id === id ? updated : item));
    } catch (problem) {
      setError(humanizeApiError(problem));
    } finally {
      setMarking(undefined);
    }
  }

  return <div className="hrEntryActions">
    <Button icon={<BellOutlined aria-hidden="true" />} onClick={() => setOpen(true)}>
      Notifications / 通知{unread > 0 ? ` · ${unread} unread / 未读` : ""}
    </Button>
    <Modal width={dialogWidths.form} centered title="Attendance notifications / 考勤通知" open={open} footer={null}
      onCancel={() => { if (!marking) setOpen(false); }}>
      <Space orientation="vertical" className="fullWidth" size={12}>
        {error && <Alert type="error" showIcon title={error} />}
        {loading && <div role="status"><Spin size="small" /> Loading notifications / 正在加载通知</div>}
        {!loading && !error && items.length === 0 && <Typography.Text type="secondary">No notifications / 没有通知</Typography.Text>}
        {items.map(item => <Space key={item.id} wrap className="fullWidth" style={{ justifyContent: "space-between" }}>
          <Typography.Text type={item.readAt ? "secondary" : undefined}>{item.message}</Typography.Text>
          {!item.readAt && <Button size="small" loading={marking === item.id} disabled={loading || Boolean(marking)}
            onClick={() => void markRead(item.id)}>Mark read / 标记已读</Button>}
        </Space>)}
      </Space>
    </Modal>
  </div>;
}
