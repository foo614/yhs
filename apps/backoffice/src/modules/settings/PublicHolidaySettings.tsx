import { Alert, Button, Checkbox, DatePicker, Form, Input, List, Space, Tag, Typography } from "antd";
import dayjs from "dayjs";
import { useState } from "react";
import type { HrPublicHoliday, HrPublicHolidayImportStatus, HrPublicHolidayInput } from "../../api";
import { malaysiaHolidayYear } from "../../api";
import { HrEntryDialog } from "../hr/HrEntryDialog";

export const publicHolidaySettingsLabel = "Holiday Calendar / Johor Default / 假期日历";

type Props = {
  publicHolidays: HrPublicHoliday[];
  year: number;
  loadError: string | null;
  onRefresh: () => Promise<void>;
} & ({ canManage: false } | {
  canManage: true;
  publicHolidayImportStatus: HrPublicHolidayImportStatus | null;
  onCreatePublicHoliday: (input: HrPublicHolidayInput) => Promise<void>;
  onUpdatePublicHoliday: (id: string, input: HrPublicHolidayInput) => Promise<void>;
});

export function PublicHolidaySettings(props: Props) {
  const { year, canManage: isBossAdmin } = props;
  const publicHolidays = props.publicHolidays.filter((holiday) => holiday.year === year);
  const publicHolidayImportStatus = props.canManage && props.publicHolidayImportStatus?.year === year ? props.publicHolidayImportStatus : null;
  const staleYear = year !== malaysiaHolidayYear();
  const [holidayEditorOpen, setHolidayEditorOpen] = useState(false);
  const [editingHoliday, setEditingHoliday] = useState<HrPublicHoliday>();

  const openHolidayEditor = (holiday?: HrPublicHoliday) => {
    setEditingHoliday(holiday);
    setHolidayEditorOpen(true);
  };

  const saveHoliday = async (values: { date: dayjs.Dayjs; name: string; isSubstitute?: boolean; sourceTitle: string; sourceUrl: string; notes?: string }) => {
    const input: HrPublicHolidayInput = {
      date: values.date.format("YYYY-MM-DD"),
      name: String(values.name).trim(),
      isSubstitute: Boolean(values.isSubstitute),
      sourceTitle: String(values.sourceTitle).trim(),
      sourceUrl: String(values.sourceUrl).trim(),
      notes: values.notes ? String(values.notes).trim() : undefined
    };
    if (!props.canManage) return;
    if (editingHoliday) await props.onUpdatePublicHoliday(editingHoliday.id, input);
    else await props.onCreatePublicHoliday(input);
  };

  return (
    <>
      <Space orientation="vertical" size={10} className="fullWidth">
        <Space wrap>
          <Tag color="blue">Loaded year / 已载入年份: {year}</Tag>
          <Tag color="green">Automatic official source / 自动官方来源</Tag>
        </Space>
        <Typography.Text type="secondary">Official Johor holidays are excluded from new leave calculations and shown on the shared operations calendar. Existing leave records are not recalculated. / 官方柔佛假期会从新的请假计算中排除，并显示在共享工作日历；现有记录不会重算。</Typography.Text>
        {(props.loadError || staleYear) && <Alert
          type="warning"
          showIcon
          title={props.loadError ?? "The Malaysia calendar year has changed. Refresh to load the current year."}
          action={<Button size="small" onClick={() => void props.onRefresh()}>Refresh / 刷新</Button>}
        />}
        {isBossAdmin && <Alert
          type={publicHolidayImportStatus?.status === "Failed" ? "warning" : "info"}
          showIcon
          title={`Automatic source sync / 自动来源同步: ${publicHolidayImportStatus ? publicHolidayImportStatus.status : "Not reported / 尚无记录"}`}
          description={publicHolidayImportStatus
            ? <Space orientation="vertical" size={2}>
              <Typography.Text type="secondary">Last successful sync / 上次成功同步: {formatImportStatusTime(publicHolidayImportStatus.lastSuccessAt)} · Next check / 下次检查: {formatImportStatusTime(publicHolidayImportStatus.nextAttemptAt)}</Typography.Text>
              <Typography.Text type="secondary">Imported {publicHolidayImportStatus.importedCount} dates · preserved {publicHolidayImportStatus.skippedManualCount} manual dates / 已导入 {publicHolidayImportStatus.importedCount} 天 · 保留 {publicHolidayImportStatus.skippedManualCount} 个手动日期</Typography.Text>
              {publicHolidayImportStatus.lastError && <Typography.Text type="warning">{publicHolidayImportStatus.lastError}</Typography.Text>}
              <Typography.Link href={publicHolidayImportStatus.sourceUrl} target="_blank" rel="noreferrer">{publicHolidayImportStatus.sourceTitle}</Typography.Link>
            </Space>
            : "The worker will report its first attempt after the current-year check. / 工作器将在本年度检查后报告首次尝试。"}
        />}
        <List
          size="small"
          dataSource={publicHolidays}
          locale={{ emptyText: "No Johor holidays loaded / 暂无柔佛假期" }}
          renderItem={(holiday) => <List.Item actions={isBossAdmin ? [<Button key="edit" type="link" size="small" onClick={() => openHolidayEditor(holiday)}>Edit / 编辑</Button>] : undefined}>
            <List.Item.Meta title={<Space wrap><Typography.Text>{holiday.date} · {holiday.name}</Typography.Text>{holiday.isSubstitute && <Tag color="gold">Replacement / 补假</Tag>}</Space>} description={<Typography.Text type="secondary"><a href={holiday.sourceUrl} target="_blank" rel="noreferrer">{holiday.sourceTitle}</a>{holiday.notes ? ` · ${holiday.notes}` : ""}</Typography.Text>} />
          </List.Item>}
        />
        {isBossAdmin && <Button onClick={() => openHolidayEditor()}>Add supplemental holiday / 新增补充假期</Button>}
      </Space>
      {isBossAdmin && holidayEditorOpen && <HrEntryDialog name="hrHoliday" title={editingHoliday ? "Edit Johor holiday / 编辑柔佛假期" : "Add Johor holiday / 新增柔佛假期"}
        submitLabel="Save / 保存" onClose={() => setHolidayEditorOpen(false)} onFinish={saveHoliday}
        initialValues={editingHoliday ? { ...editingHoliday, date: dayjs(editingHoliday.date) } : {
          date: dayjs(`${year}-01-01`), isSubstitute: false,
          sourceTitle: "Johor official public holiday notice", sourceUrl: year === 2027 ? "https://www.johor.gov.my/rakyat/cuti-umum-2-2" : "https://www.johor.gov.my/rakyat/cuti-umum-2"
        }}>
          <Form.Item name="date" label="Date / 日期" rules={[{ required: true, message: "Select a date." }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
          <Form.Item name="name" label="Holiday name / 假期名称" rules={[{ required: true, whitespace: true }]}><Input maxLength={200} /></Form.Item>
          <Form.Item name="isSubstitute" valuePropName="checked"><Checkbox>Replacement day / 补假</Checkbox></Form.Item>
          <Form.Item name="sourceTitle" label="Source title / 来源标题" rules={[{ required: true, whitespace: true }]}><Input maxLength={200} /></Form.Item>
          <Form.Item name="sourceUrl" label="Source URL / 来源链接" rules={[{ required: true, type: "url" }]}><Input /></Form.Item>
          <Form.Item name="notes" label="Notes / 备注"><Input.TextArea maxLength={500} rows={3} /></Form.Item>
      </HrEntryDialog>}
    </>
  );
}

function formatImportStatusTime(value?: string) {
  if (!value) return "-";
  return new Date(value).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" });
}
