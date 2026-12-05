import { List, Space, Typography } from "antd";
import type { DebtReminderMonth } from "../../api";
import { formatMoney } from "../../money";

export function DebtReminderAgenda({ data }: { data: DebtReminderMonth }) {
  if (data.availability !== "Available") {
    return <Typography.Text type="secondary">{data.availability === "NotYetAvailable"
      ? "Debt reminders are available on the 25th / 欠款提醒于25日提供"
      : "No saved debt reminder for this date / 当天没有已保存的欠款提醒"}</Typography.Text>;
  }
  return <section aria-label="Debt follow-up">
    <Typography.Text strong>Debt follow-up / 欠款跟进</Typography.Text>
    <List dataSource={data.reminders} rowKey="debtRecoveryId"
      locale={{ emptyText: "No outstanding cases / 没有未清欠款" }}
      renderItem={item => <List.Item>
        <Space orientation="vertical" size={2}>
          <Typography.Link href={`/finance?tab=debt&vehicleId=${encodeURIComponent(item.vehicleId)}`}>{item.vehiclePlate}</Typography.Link>
          <span>Paid this month / 本月已还 · {item.monthlyRepaidAmount === null ? "待核对 / Unverified" : formatMoney(item.monthlyRepaidAmount)}</span>
          <span>Outstanding / 尚欠 · {formatMoney(item.outstandingAmount)}</span>
        </Space>
      </List.Item>} />
  </section>;
}
