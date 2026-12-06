import { Alert, Button, DatePicker, Form, Radio, Select, Space, Spin, Typography } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import { useEffect, useState } from "react";
import {
  exchangeHrOfficeAdminDuties, generateHrOfficeAdminDuties, getHrOfficeAdminCalendar,
  humanizeApiError, reassignHrOfficeAdminDuty, saveHrOfficeAdminRestDay, setHrOfficeAdminRosterMember,
  type CurrentUser, type HrOfficeAdminCalendar, type HrOfficeAdminDuty, type HrOfficeAdminGeneration,
  type HrOfficeAdminMember
} from "../../api";
import { FieldHelp } from "../shared/FieldHelp";
import { HrEntryDialog } from "./HrEntryDialog";
import { StaffLeaveCalendar, type StaffCalendarMarker } from "./StaffLeaveCalendar";

const dateFormat = "YYYY-MM-DD";
const maxRangeDays = 366;
const markers = {
  work: { kind: "work", label: "Regular work / 正常上班", shortLabel: "工" },
  duty: { kind: "duty", label: "Sunday duty / 周日值班", shortLabel: "值" },
  rest: { kind: "rest", label: "Compensatory rest / 补休", shortLabel: "休" },
  holiday: { kind: "holiday", label: "Public holiday / 公共假期", shortLabel: "假" },
  unassigned: { kind: "unassigned", label: "Sunday unassigned / 周日待排", shortLabel: "待" }
} satisfies Record<string, StaffCalendarMarker>;
const legend = Object.values(markers);

type DutyEntry = { kind: "rest" | "reassign" | "exchange"; duty: HrOfficeAdminDuty };
type Entry = DutyEntry | { kind: "roster" | "generate" };
type OfficeAdminDay = {
  holiday: boolean;
  sunday: boolean;
  duty?: HrOfficeAdminDuty;
  rests: HrOfficeAdminDuty[];
  working: HrOfficeAdminMember[];
  markers: StaffCalendarMarker[];
};

function displayDate(date: string) {
  return dayjs(date).format("ddd, D MMM YYYY");
}

function staffOptions(staff: HrOfficeAdminMember[]) {
  return staff.map(member => ({ value: member.staffUserId, label: member.isActive ? member.staffDisplayName : `${member.staffDisplayName} (Inactive / 停用)` }));
}

function officeAdminDay(date: string, calendar: HrOfficeAdminCalendar): OfficeAdminDay {
  const holiday = calendar.holidayDates.includes(date);
  const sunday = dayjs(date).day() === 0;
  const duty = calendar.duties.find(item => item.sundayDate === date && !item.isHoliday && !holiday);
  const rests = holiday ? [] : calendar.duties.filter(item => item.restDate === date && !item.isHoliday);
  const members = calendar.memberships.filter(member => member.activeFrom <= date && (!member.activeThrough || member.activeThrough >= date)
    && (date < calendar.today || member.isActive));
  const working = holiday || sunday ? [] : members.filter(member => !rests.some(rest => rest.staffUserId === member.staffUserId));
  const dayMarkers: StaffCalendarMarker[] = [];

  if (holiday) dayMarkers.push(markers.holiday);
  if (duty) dayMarkers.push({ ...markers.duty, preview: duty.staffDisplayName });
  if (!holiday && sunday && !duty && members.length) dayMarkers.push(markers.unassigned);
  if (!holiday && rests.length) dayMarkers.push({ ...markers.rest, preview: rests.map(rest => rest.staffDisplayName).join(", ") });
  if (working.length) dayMarkers.push(markers.work);

  return { holiday, sunday, duty, rests, working, markers: dayMarkers };
}

export function OfficeAdminCalendar({ currentUser, date, onSelectDate }: {
  currentUser: CurrentUser | null;
  date: string;
  onSelectDate: (date: string) => void;
}) {
  const canManage = Boolean(currentUser?.roles.some(role => role === "HrSalary" || role === "BossAdmin"));
  const [revision, setRevision] = useState(0);
  const [entry, setEntry] = useState<Entry>();
  const [generation, setGeneration] = useState<HrOfficeAdminGeneration>();
  const [result, setResult] = useState<{ key: string; calendar?: HrOfficeAdminCalendar; error?: string }>();
  const month = date.slice(0, 7);
  const requestKey = `${currentUser?.id}:${month}:${revision}`;
  const firstOfMonth = dayjs(`${month}-01`);
  const calendar = result?.key === requestKey ? result.calendar : undefined;
  const error = result?.key === requestKey ? result.error : undefined;
  const close = () => setEntry(undefined);
  const refresh = () => setRevision(version => version + 1);

  useEffect(() => {
    let active = true;
    const from = `${month}-01`;
    const to = dayjs(from).endOf("month").format(dateFormat);
    void getHrOfficeAdminCalendar(from, to).then(calendar => {
      if (active) setResult({ key: requestKey, calendar });
    }).catch(problem => {
      if (active) setResult({ key: requestKey, error: humanizeApiError(problem) });
    });
    return () => { active = false; };
  }, [month, requestKey]);

  const day = calendar ? officeAdminDay(date, calendar) : undefined;
  const markerDates = new Map<string, StaffCalendarMarker[]>();
  if (calendar) {
    for (let index = 0; index < firstOfMonth.daysInMonth(); index++) {
      const dateKey = firstOfMonth.add(index, "day").format(dateFormat);
      markerDates.set(dateKey, officeAdminDay(dateKey, calendar).markers);
    }
  }
  const duty = day?.duty;
  const personalDuty = calendar?.nextPersonalDuty?.staffUserId === currentUser?.id ? calendar?.nextPersonalDuty : undefined;
  const showPersonalDuty = calendar && (personalDuty || currentUser?.roles.includes("OfficeAdmin") ||
    calendar.roster.some(member => member.staffUserId === currentUser?.id));
  const today = dayjs(calendar?.today ?? date);
  const generationDate = dayjs(date).isBefore(today, "day") ? today : dayjs(date);

  return <Space orientation="vertical" className="fullWidth officeAdminCalendar" size={12}>
    <header className="officeAdminCalendarHeader">
      <h2>Office Admin / 办公室行政 <FieldHelp label="Office Admin roster guidance">
        Regular work runs Monday to Saturday, excluding public holidays and scheduled compensatory rest. One person covers Sunday duty, except on public holidays. The assigned staff member can choose an eligible Tuesday to Saturday to rest the following week. / 周一至周六正常上班，公共假期和补休除外。周日由一人轮值，公共假期除外。值班员工可选择下周周二至周六的合资格日期补休。
      </FieldHelp></h2>
      {canManage && <div className="hrEntryActions">
        <Button disabled={!calendar} onClick={() => setEntry({ kind: "roster" })}>Manage roster / 管理名单</Button>
        <Button type="primary" disabled={!calendar?.roster.some(member => member.isActive)} onClick={() => setEntry({ kind: "generate" })}>Generate Sunday duty / 生成周日排班</Button>
      </div>}
    </header>
    {showPersonalDuty && <section className="officePersonalDuty" aria-labelledby="personal-sunday-heading">
      <div>
        <h3 id="personal-sunday-heading">My next Sunday duty / 我的下次周日值班</h3>
        {personalDuty ? <>
          <strong>{displayDate(personalDuty.sundayDate)}</strong>
          {personalDuty.assignmentConflicts && <p>Duty conflicts with your availability / 值班与可用时间冲突</p>}
          {personalDuty.restDate && <p role="status">{personalDuty.restDateConflicts
            ? "Rest date needs review / 补休日期需重选"
            : "Confirmed rest day / 补休已定"} · {displayDate(personalDuty.restDate)}</p>}
          {!personalDuty.eligibleRestDates.length && !personalDuty.restDate && <p>No eligible rest date available / 没有可选补休日期</p>}
        </> : <p>No upcoming Sunday duty / 暂无周日值班安排</p>}
      </div>
      {personalDuty && personalDuty.eligibleRestDates.length > 0 &&
        <Button type={personalDuty.restDate ? "default" : "primary"} onClick={() => setEntry({ kind: "rest", duty: personalDuty })}>
          {personalDuty.restDate ? "Change rest day / 更改补休" : "Choose rest day / 选择补休"}
        </Button>}
    </section>}
    {error && <Alert type="error" showIcon title="Office Admin calendar could not be loaded / 无法加载办公室行政日历"
      description={error} action={<Button onClick={refresh}>Retry / 重试</Button>} />}
    {!calendar && !error && <div className="staffShiftLoading" role="status"><Spin size="small" /> Loading Office Admin calendar / 正在加载办公室行政日历</div>}
    {generation && <Alert type={generation.uncoveredDates.length ? "warning" : "success"} showIcon
      title={`Sunday duties created / 已生成周日班次 ${generation.created}`}
      description={(generation.skippedHolidayDates.length > 0 || generation.uncoveredDates.length > 0) && <Space orientation="vertical" size={4}>
        {!!generation.skippedHolidayDates.length && <span>Public holidays skipped / 已跳过公共假期 {generation.skippedHolidayDates.map(displayDate).join(", ")}</span>}
        {!!generation.uncoveredDates.length && <span>Sundays without eligible staff / 无合资格员工的周日 {generation.uncoveredDates.map(displayDate).join(", ")}</span>}
      </Space>}
    />}
    <StaffLeaveCalendar date={date} onSelectDate={onSelectDate} markers={markerDates} legend={legend}
      selectedDayShifts={<section className="staffLeaveAgenda officeAdminAgenda" aria-labelledby="office-admin-date-title">
        <div className="staffLeaveAgendaHeader">
          <div>
            <h3 id="office-admin-date-title">Office Admin coverage / 行政排班</h3>
            <p>{displayDate(date)}</p>
          </div>
        </div>
        {day?.holiday && <p className="staffLeaveAgendaEmpty">{markers.holiday.label}</p>}
        {day?.sunday && !day.holiday && !duty && <p className="staffLeaveAgendaEmpty">{markers.unassigned.label}</p>}
        {duty && <div className="officeAdminDuty">
          <div>
            <strong>{markers.duty.label}</strong>
            <div>{duty.staffDisplayName}</div>
          </div>
          <div>
            <strong>{markers.rest.label}</strong>
            <div>{duty.restDate ? displayDate(duty.restDate) : "To be selected / 待选择"}</div>
          </div>
          {duty.assignmentConflicts && <Alert type="warning" showIcon title="Assigned staff is unavailable / 值班员工无法值班" />}
          {duty.restDateConflicts && <Alert type="warning" showIcon title="Selected rest day is no longer eligible / 所选补休日期已不符合条件" />}
          {!duty.restDate && !duty.eligibleRestDates.length && (canManage || duty.staffUserId === currentUser?.id) &&
            <Typography.Text type="secondary">No eligible rest date available / 没有可选补休日期</Typography.Text>}
          <div className="hrEntryActions">
            {!!duty.eligibleRestDates.length && (canManage || duty.staffUserId === currentUser?.id) &&
              <Button type="primary" onClick={() => setEntry({ kind: "rest", duty })}>
                {duty.restDate ? "Change rest day / 更改补休" : "Choose rest day / 选择补休"}
              </Button>}
            {canManage && duty.canReassign && <>
              <Button onClick={() => setEntry({ kind: "reassign", duty })}>Reassign / 更换人员</Button>
              <Button onClick={() => setEntry({ kind: "exchange", duty })}>Exchange Sundays / 交换周日班次</Button>
            </>}
          </div>
        </div>}
        {!!day?.rests.length && <div className="officeAdminDuty">
          <strong>{markers.rest.label}</strong>
          <ul className="staffLeaveAgendaNames">
            {day.rests.map(rest => <li key={rest.id}>
              <span>{rest.staffDisplayName}{rest.restDateConflicts || rest.assignmentConflicts ? " · Needs review / 待检查" : ""}</span>
              <Button type="link" size="small" onClick={() => onSelectDate(rest.sundayDate)} aria-label={`View Sunday duty for ${rest.staffDisplayName} on ${displayDate(rest.sundayDate)}`}>
                {dayjs(rest.sundayDate).format("D MMM")} ↗
              </Button>
            </li>)}
          </ul>
        </div>}
        {!!day?.working.length && <div className="officeAdminDuty">
          <strong>{markers.work.label}</strong>
          <ul className="staffLeaveAgendaNames">{day.working.map(member => <li key={member.staffUserId}>{member.staffDisplayName}</li>)}</ul>
        </div>}
        {day && !day.holiday && !day.sunday && !day.rests.length && !day.working.length &&
          <p className="staffLeaveAgendaEmpty">No Office Admin staff on this date / 当日没有办公室行政人员</p>}
      </section>}
    />
    {canManage && calendar && entry?.kind === "roster" && <RosterDialog calendar={calendar} onClose={close} onSaved={refresh} />}
    {canManage && calendar && entry?.kind === "generate" &&
      <HrEntryDialog name="generate-office-admin-duty" title="Generate Sunday duty / 生成周日排班" submitLabel="Generate / 生成" onClose={close}
        initialValues={{ startDate: generationDate, endDate: generationDate.add(28, "day") }} onFinish={async values => {
          const start = values.startDate as Dayjs;
          setGeneration(await generateHrOfficeAdminDuties(start.format(dateFormat), values.endDate.format(dateFormat)));
          const nextSunday = start.add(7 - (start.day() || 7), "day");
          onSelectDate((nextSunday.isAfter(values.endDate, "day") ? start : nextSunday).format(dateFormat));
          refresh();
        }}>
        <Form.Item name="startDate" label="From / 开始" rules={[{ required: true }]}>
          <DatePicker format={dateFormat} className="fullWidth" minDate={today} />
        </Form.Item>
        <Form.Item name="endDate" label="To / 结束" dependencies={["startDate"]} rules={[{ required: true }, ({ getFieldValue }) => ({
          validator: (_, endDate: Dayjs | undefined) => {
            const start: Dayjs | undefined = getFieldValue("startDate");
            const days = start && endDate ? endDate.diff(start, "day") : 0;
            return days >= 0 && days < maxRangeDays ? Promise.resolve()
              : Promise.reject(new Error("Choose an end date within 366 days of the start, inclusive. / 起止日期不得超过 366 天。"));
          }
        })]}>
          <DatePicker format={dateFormat} className="fullWidth" minDate={today} />
        </Form.Item>
      </HrEntryDialog>}
    {entry?.kind === "rest" && <HrEntryDialog name="office-admin-rest" title="Compensatory rest / 补休" submitLabel="Save rest day / 保存补休" onClose={close}
      initialValues={{ restDate: entry.duty.eligibleRestDates.includes(entry.duty.restDate ?? "") ? entry.duty.restDate : undefined }}
      onFinish={async values => { await saveHrOfficeAdminRestDay(entry.duty.id, values.restDate); refresh(); }}>
      <Typography.Paragraph>{entry.duty.staffDisplayName} · {displayDate(entry.duty.sundayDate)}</Typography.Paragraph>
      <Form.Item name="restDate" label="Rest date / 补休日期" rules={[{ required: true }]}>
        <Radio.Group className="officeRestDates" options={entry.duty.eligibleRestDates.map(value => ({ value, label: displayDate(value) }))} />
      </Form.Item>
    </HrEntryDialog>}
    {canManage && calendar && entry?.kind === "reassign" && <HrEntryDialog name="office-admin-reassign" title="Reassign Sunday duty / 更换周日值班人员"
      submitLabel="Save assignment / 保存值班安排" onClose={close}
      onFinish={async values => { await reassignHrOfficeAdminDuty(entry.duty.id, values.staffUserId); refresh(); }}>
      <Typography.Paragraph>{displayDate(entry.duty.sundayDate)} · {entry.duty.staffDisplayName}</Typography.Paragraph>
      {entry.duty.restDate && <Alert type="warning" showIcon title="The new assignee will choose a new rest day. / 新值班人员将重新选择补休日期。" />}
      <Form.Item name="staffUserId" label="New assignee / 新值班人员" rules={[{ required: true }]}>
        <Select showSearch optionFilterProp="label" options={staffOptions(calendar.roster.filter(member => member.isActive && member.staffUserId !== entry.duty.staffUserId))} />
      </Form.Item>
    </HrEntryDialog>}
    {canManage && calendar && entry?.kind === "exchange" &&
      <ExchangeDialog duty={entry.duty} today={calendar.today} onClose={close} onSaved={refresh} />}
  </Space>;
}

function RosterDialog({ calendar, onClose, onSaved }: { calendar: HrOfficeAdminCalendar; onClose: () => void; onSaved: () => void }) {
  const [form] = Form.useForm();
  const [operation, setOperation] = useState<"add" | "remove">("add");
  const rosterIds = new Set(calendar.roster.map(member => member.staffUserId));
  const options = staffOptions(operation === "remove" ? calendar.roster : calendar.rosterCandidates.filter(member => !rosterIds.has(member.staffUserId)));
  return <HrEntryDialog name="office-admin-roster" form={form} title="Office Admin roster / 办公室行政名单" submitLabel="Save roster / 保存名单"
    submitDisabled={!options.length} onClose={onClose} onFinish={async ({ staffUserId }) => {
      await setHrOfficeAdminRosterMember(staffUserId, operation === "add");
      onSaved();
    }}>
    <Typography.Paragraph>
      <strong>Current members / 当前成员</strong><br />
      {staffOptions(calendar.roster).map(member => member.label).join(", ") || "No members / 暂无成员"}
    </Typography.Paragraph>
    <Form.Item label="Roster change / 名单操作" htmlFor="office-admin-roster-operation">
      <Select id="office-admin-roster-operation" value={operation} onChange={value => { setOperation(value); form.resetFields(["staffUserId"]); }}
        options={[{ value: "add", label: "Add member / 添加成员" }, { value: "remove", label: "Remove member / 移除成员" }]} />
    </Form.Item>
    <Form.Item name="staffUserId" label="Staff member / 员工" rules={[{ required: true }]}>
      <Select showSearch optionFilterProp="label" options={options} />
    </Form.Item>
  </HrEntryDialog>;
}

function ExchangeDialog({ duty, today, onClose, onSaved }: { duty: HrOfficeAdminDuty; today: string; onClose: () => void; onSaved: () => void }) {
  const [duties, setDuties] = useState<HrOfficeAdminDuty[]>();
  const [error, setError] = useState("");
  useEffect(() => {
    let active = true;
    const start = dayjs(today);
    const end = start.add(maxRangeDays - 1, "day").format(dateFormat);
    void getHrOfficeAdminCalendar(start.format(dateFormat), end).then(calendar => {
      if (active) setDuties(calendar.duties.filter(other => other.canReassign && other.staffUserId !== duty.staffUserId));
    }).catch(problem => { if (active) setError(humanizeApiError(problem)); });
    return () => { active = false; };
  }, [today, duty.staffUserId]);

  return <HrEntryDialog name="office-admin-exchange" title="Exchange Sunday duties / 交换周日值班" submitLabel="Confirm exchange / 确认交换"
    submitDisabled={!duties?.length} onClose={onClose} onFinish={async values => {
      const other = duties?.find(item => item.id === values.otherDutyId);
      if (!other) return;
      await exchangeHrOfficeAdminDuties(duty.id, {
        otherDutyId: other.id, expectedStaffUserId: duty.staffUserId, expectedOtherStaffUserId: other.staffUserId
      });
      onSaved();
    }}>
    <Typography.Paragraph>{displayDate(duty.sundayDate)} · {duty.staffDisplayName}</Typography.Paragraph>
    <Alert type="warning" showIcon title="Any selected rest dates for both duties will be cleared. / 两个班次已选的补休日期将被清除。" />
    {error && <Alert type="error" showIcon title={error} />}
    {!!duties && !duties.length && <Typography.Paragraph>No other Sunday duties to exchange / 没有可交换的周日班次</Typography.Paragraph>}
    <Form.Item name="otherDutyId" label="Exchange with / 交换班次" rules={[{ required: true }]}>
      <Select showSearch optionFilterProp="label" loading={!duties && !error} options={duties?.map(other => ({
        value: other.id, label: `${displayDate(other.sundayDate)} · ${other.staffDisplayName}`
      }))} />
    </Form.Item>
  </HrEntryDialog>;
}
