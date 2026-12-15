import { LeftOutlined, RightOutlined } from "@ant-design/icons";
import { Alert, Button, Card, DatePicker, Form, Segmented, Select, Space, Spin, Typography } from "antd";
import dayjs from "dayjs";
import { useEffect, useState } from "react";
import {
  generateHrWorkSchedules,
  getHrWorkSchedules,
  getWorkSchedules,
  updateWeeklySchedule,
  humanizeApiError,
  saveHrWorkSchedule,
  swapHrWorkSchedules,
  type CurrentUser,
  type HrCalendarAvailability,
  type HrWorkSchedule,
  type StaffUser
} from "../../api";
import { FieldHelp } from "../shared/FieldHelp";
import { BrokerShiftSwaps } from "./BrokerShiftSwaps";
import { malaysiaDate, malaysiaInput, malaysiaTime, malaysiaUtc } from "./HrAttendanceWorkflow";
import { HrEntryDialog } from "./HrEntryDialog";
import { StaffLeaveCalendar } from "./StaffLeaveCalendar";
import { staffOnFixedRestDay, type WorkSchedule } from "./fixedWorkSchedule";

const dateFormat = "YYYY-MM-DD";

type ScheduleEntry = { type: "roster" | "swap" } | { type: "shift"; shift?: HrWorkSchedule };

function mondayOf(date: dayjs.Dayjs) {
  return date.subtract((date.day() + 6) % 7, "day");
}

function rosterEndExclusive(startDate: dayjs.Dayjs) {
  const anniversary = startDate.add(1, "year");
  // A Feb 29 start includes the following Feb 28.
  return anniversary.date() === startDate.date() ? anniversary : anniversary.add(1, "day");
}

function shiftHours(shift: HrWorkSchedule) {
  const start = malaysiaInput(shift.startAt);
  const end = malaysiaInput(shift.endAt);
  return `${start?.format("HH:mm")}–${end?.format(start?.isSame(end, "day") ? "HH:mm" : "ddd D MMM, HH:mm")}`;
}

type Props = {
  currentUser: CurrentUser | null;
  staff: StaffUser[];
  loadLeaveMonth?: (from: string, to: string) => Promise<HrCalendarAvailability[] | void>;
  onChanged?: () => Promise<void>;
};

export function StaffShiftCalendar(props: Props) {
  const [date, setDate] = useState(() => malaysiaDate(new Date()));
  const [workSchedules, setWorkSchedules] = useState<WorkSchedule[]>();
  const [error, setError] = useState("");
  const [attempt, setAttempt] = useState(0);
  const isHr = Boolean(props.currentUser?.roles.some(role => role === "HrSalary" || role === "BossAdmin"));
  const mySchedule = workSchedules?.find(item => item.staffUserId === props.currentUser?.id);
  const [view, setView] = useState<"shift" | "fixed">("fixed");

  useEffect(() => {
    let active = true;
    void getWorkSchedules().then(items => { if (active) setWorkSchedules(items); })
      .catch(problem => { if (active) setError(humanizeApiError(problem)); });
    return () => { active = false; };
  }, [attempt]);

  if (error) return <Alert type="error" showIcon title="Work schedules could not be loaded / 无法加载工作安排"
    description={error} action={<Button onClick={() => { setError(""); setAttempt(attempt + 1); }}>Retry / 重试</Button>} />;
  if (!workSchedules) return <Spin aria-label="Loading work schedules" />;
  const showShifts = isHr ? view === "shift" : mySchedule?.workSchedule === "BrokerRotation";
  return <Space orientation="vertical" className="fullWidth staffShiftCalendar" size={16}>
    {isHr && <Segmented aria-label="Staff Calendar views / 员工日历视图" block value={view} onChange={setView} options={[
      { value: "fixed", label: "Fixed schedule / 固定工作日" },
      { value: "shift", label: "Broker shifts / 经纪人班次" }
    ]} />}
    {showShifts
      ? <StaffShifts {...props} date={date} onSelectDate={setDate} workSchedules={workSchedules} />
      : <FixedScheduleCalendar date={date} onSelectDate={setDate} workSchedules={workSchedules} loadMonth={props.loadLeaveMonth}
        canManage={isHr} onChanged={() => setAttempt(value => value + 1)} />}
  </Space>;
}

function FixedScheduleCalendar({ date, onSelectDate, workSchedules, loadMonth, canManage, onChanged }: {
  date: string;
  onSelectDate: (date: string) => void;
  workSchedules: WorkSchedule[];
  loadMonth?: Props["loadLeaveMonth"];
  canManage: boolean;
  onChanged: () => void;
}) {
  const [editing, setEditing] = useState(false);
  const today = malaysiaDate(new Date());
  const restOn = (day: dayjs.Dayjs) => {
    const fixed = staffOnFixedRestDay(workSchedules, day.day());
    return workSchedules.filter(item => fixed.includes(item) || item.earnedRestDates?.includes(day.format(dateFormat)));
  };
  const month = dayjs(`${date.slice(0, 7)}-01`);
  const restMarker = { kind: "rest" as const, label: "Weekly rest day / 每周休息日", shortLabel: "休" };
  const markers = new Map<string, typeof restMarker[]>();
  for (let index = 0; index < month.daysInMonth(); index++) {
    const day = month.add(index, "day");
    const dateKey = day.format(dateFormat);
    if (dateKey >= today && restOn(day).length) markers.set(dateKey, [restMarker]);
  }
  const dayRest = date >= today ? restOn(dayjs(date)) : [];
  return <Space orientation="vertical" className="fullWidth" size={12}>
    {canManage && <div className="hrEntryActions"><Button onClick={() => setEditing(true)}>Change weekly rest / 更改每周休息日</Button></div>}
    <Typography.Text type="secondary">09:30–18:00 · Includes previously earned rest days. / 包含已获补休。</Typography.Text>
    <StaffLeaveCalendar date={date} onSelectDate={onSelectDate} loadMonth={loadMonth} markers={markers} legend={[restMarker]}
      selectedDayShifts={<section className="staffLeaveAgenda" aria-labelledby="fixed-rest-agenda-title">
        <div className="staffLeaveAgendaHeader"><div><h3 id="fixed-rest-agenda-title">Weekly rest / 每周休息日</h3><p>{dayjs(date).format("ddd, D MMM YYYY")}</p></div></div>
        {date < today ? <p>Past fixed schedules are not shown. / 不显示过去的固定安排。</p>
          : dayRest.length ? <ul className="staffLeaveAgendaNames">{dayRest.map(item => <li key={item.staffUserId}>{item.staffDisplayName}</li>)}</ul>
          : <p className="staffLeaveAgendaEmpty">No fixed rest on this date / 当日没有固定休息</p>}
      </section>} />
    {canManage && editing && <HrEntryDialog name="fixed-weekly-rest" title="Change weekly rest / 更改每周休息日"
      submitLabel="Save / 保存" onClose={() => setEditing(false)} onFinish={async values => {
        await updateWeeklySchedule(values.staffUserId, values.workSchedule);
        setEditing(false);
        onChanged();
      }}>
      <Form.Item name="staffUserId" label="Staff / 员工" rules={[{ required: true }]}>
        <Select showSearch optionFilterProp="label" options={workSchedules.filter(item => item.workSchedule !== "BrokerRotation")
          .map(item => ({ value: item.staffUserId, label: item.staffDisplayName }))} />
      </Form.Item>
      <Form.Item name="workSchedule" label="Weekly rest / 每周休息日" rules={[{ required: true }]}>
        <Select options={[{ value: "SaturdayOff", label: "Saturday / 星期六" }, { value: "SundayOff", label: "Sunday / 星期日" }]} />
      </Form.Item>
    </HrEntryDialog>}
  </Space>;
}

function StaffShifts({ currentUser, staff, loadLeaveMonth, onChanged, date, onSelectDate: setDate, workSchedules }: Props & {
  workSchedules: WorkSchedule[];
  date: string;
  onSelectDate: (date: string) => void;
}) {
  const isHr = Boolean(currentUser?.roles.some(role => role === "HrSalary" || role === "BossAdmin"));
  const today = malaysiaDate(new Date());
  const [schedules, setSchedules] = useState<HrWorkSchedule[]>();
  const [error, setError] = useState("");
  const [attempt, setAttempt] = useState(0);
  const [scheduleEntry, setScheduleEntry] = useState<ScheduleEntry>();
  const [generation, setGeneration] = useState<{ created: number; uncoveredDates: string[] }>();
  const selectedDay = dayjs(date);
  const weekStart = mondayOf(selectedDay);
  const weekEnd = weekStart.add(6, "day");
  const rosterStart = dayjs(date < today ? today : date);
  const rosterEnd = mondayOf(rosterStart).add(6, "day");
  const brokerIds = new Set(workSchedules.filter(item => item.workSchedule === "BrokerRotation").map(item => item.staffUserId));
  const staffOptions = staff.filter(item => item.isActive && brokerIds.has(item.id)).map(item => ({ value: item.id, label: item.displayName }));
  const staffNames = new Map(isHr ? staff.map(item => [item.id, item.displayName]) : []);
  if (currentUser?.id) staffNames.set(currentUser.id, staffNames.get(currentUser.id) ?? currentUser.name ?? "Me");
  const name = (id: string) => staffNames.get(id) ?? "Staff / 员工";
  const visibleSchedules = (schedules ?? []).filter(shift => brokerIds.has(shift.staffUserId) && (isHr || shift.staffUserId === currentUser?.id));
  const shiftCounts = new Map<string, number>();
  const shiftsByEmployee = new Map<string, HrWorkSchedule[]>();
  const dayShifts: HrWorkSchedule[] = [];
  const firstDate = weekStart.format(dateFormat);
  const lastDate = weekEnd.format(dateFormat);
  for (const shift of visibleSchedules) {
    const { staffUserId, attendanceDate } = shift;
    shiftCounts.set(attendanceDate, (shiftCounts.get(attendanceDate) ?? 0) + 1);
    if (attendanceDate === date) dayShifts.push(shift);
    if (attendanceDate >= firstDate && attendanceDate <= lastDate) {
      const week = shiftsByEmployee.get(staffUserId) ?? [];
      week.push(shift);
      shiftsByEmployee.set(staffUserId, week);
    }
  }
  const employeeIds = [...new Set([
    ...(isHr ? staffOptions.map(item => item.value) : currentUser?.id ? [currentUser.id] : []),
    ...shiftsByEmployee.keys()
  ])].sort((left, right) => name(left).localeCompare(name(right)));
  const addShiftOptions = staffOptions.filter(item => !dayShifts.some(shift => shift.staffUserId === item.value));
  const chronological = (a: HrWorkSchedule, b: HrWorkSchedule) => a.startAt.localeCompare(b.startAt);

  useEffect(() => {
    let active = true;
    void getHrWorkSchedules().then(items => {
      if (active) setSchedules(items);
    }).catch(problem => {
      if (active) setError(humanizeApiError(problem));
    });
    return () => { active = false; };
  }, [attempt]);

  const refresh = async () => {
    setError("");
    setSchedules(await getHrWorkSchedules());
    await onChanged?.();
  };
  const refreshAfterScheduleSave = async () => {
    await refresh().catch(problem => setError(humanizeApiError(problem, "The schedule was saved, but the list could not be refreshed.")));
  };
  const closeScheduleEntry = () => setScheduleEntry(undefined);

  return <Space orientation="vertical" className="fullWidth staffShiftCalendar" size={16}>
    {error && <Alert type="error" showIcon title={error}
      action={<Button size="small" onClick={() => { setError(""); setAttempt(attempt + 1); }}>Retry / 重试</Button>} />}
    <StaffLeaveCalendar date={date} onSelectDate={setDate} shiftCounts={shiftCounts} loadMonth={loadLeaveMonth}
      selectedDayShifts={<section className="staffLeaveAgenda" aria-labelledby="staff-shift-agenda-title">
        <div className="staffLeaveAgendaHeader">
          <div>
            <h3 id="staff-shift-agenda-title">Selected day shifts / 当日班次</h3>
            <p>{selectedDay.format("ddd, D MMM YYYY")}</p>
          </div>
        </div>
        {isHr && date >= today && <div className="hrEntryActions staffShiftAssign">
          <Button type="primary" disabled={!schedules || !addShiftOptions.length} onClick={() => setScheduleEntry({ type: "shift" })}>
            Add shift / 新增班次
          </Button>
        </div>}
        {!schedules && !error && <div className="staffLeaveAgendaEmpty staffShiftLoading" role="status"><Spin size="small" /> Loading shifts / 正在加载班次</div>}
        {schedules && (dayShifts.length
          ? <ul className="staffLeaveAgendaNames staffShiftAgendaNames">{dayShifts.sort(chronological).map(shift =>
            <li key={shift.id}>
              <div><strong>{name(shift.staffUserId)}</strong><div>{shiftHours(shift)}</div></div>
              {isHr && new Date(shift.startAt) > new Date() && <Button size="small" onClick={() => setScheduleEntry({ type: "shift", shift })}>Edit / 编辑</Button>}
            </li>)}</ul>
          : <p className="staffLeaveAgendaEmpty">No shifts on this date / 当日没有班次</p>)}
      </section>}
    />
    <Card title={<>Weekly shifts / 每周班次<FieldHelp label="Shift schedule guidance">Set each shift before it starts. Times are shown in Malaysia time. / 请在班次开始前安排。时间以马来西亚时间显示。</FieldHelp></>}>
      <Space orientation="vertical" className="fullWidth" size={12}>
        <div className="staffShiftWeekHeader">
          <Typography.Text strong>{weekStart.format("D MMM")} – {weekEnd.format("D MMM YYYY")}</Typography.Text>
          <Space>
            <Button aria-label="Previous week" icon={<LeftOutlined />} onClick={() => setDate(selectedDay.subtract(7, "day").format(dateFormat))} />
            <Button aria-label="Next week" icon={<RightOutlined />} onClick={() => setDate(selectedDay.add(7, "day").format(dateFormat))} />
          </Space>
        </div>
        {isHr && <div className="hrEntryActions">
          <Button onClick={() => setScheduleEntry({ type: "roster" })}>Auto-generate Broker roster / 自动排经纪人班</Button>
          <Button onClick={() => setScheduleEntry({ type: "swap" })}>Swap shifts / 交换班次</Button>
        </div>}
        {generation && <Alert type="success" showIcon title={`Generated ${generation.created} Broker shifts / 已生成 ${generation.created} 个经纪人班次`} />}
        {!!generation?.uncoveredDates.length && <Alert type="warning" showIcon title="Fewer than three Brokers scheduled / 经纪人排班不足三人"
          description={generation.uncoveredDates.map(day => dayjs(day).format("ddd D MMM")).join(", ")} />}
        {schedules && <ul className="staffShiftWeekPeople">
          {employeeIds.map(id => {
            const shifts = shiftsByEmployee.get(id) ?? [];
            return <li key={id}>
              <strong>{name(id)}</strong>
              {shifts.length ? <ul className="staffShiftWeekDays">{shifts.sort(chronological).map(shift =>
                <li key={shift.id}>
                  <Button type="text" aria-pressed={shift.attendanceDate === date} onClick={() => setDate(shift.attendanceDate)}>
                    <strong>{dayjs(shift.attendanceDate).format("ddd D MMM")}</strong> {shiftHours(shift)}
                  </Button>
                </li>
              )}</ul> : <Typography.Text type="secondary">No shifts this week / 本周没有班次</Typography.Text>}
            </li>;
          })}
        </ul>}
      </Space>
    </Card>
    {currentUser?.id && brokerIds.has(currentUser.id) && schedules && <BrokerShiftSwaps formatTime={malaysiaTime}
      schedules={schedules.filter(item => item.staffUserId === currentUser.id)} onChanged={refresh} />}
    {isHr && scheduleEntry?.type === "roster" && <HrEntryDialog name="hr-generate-roster" title="Auto-generate Broker roster / 自动排经纪人班" submitLabel="Generate roster / 生成排班" onClose={closeScheduleEntry} initialValues={{ startDate: rosterStart, endDate: rosterEnd }} onFinish={async values => {
      const result = await generateHrWorkSchedules({ startDate: values.startDate.format("YYYY-MM-DD"), endDate: values.endDate.format("YYYY-MM-DD") });
      setGeneration(result);
      setDate(values.startDate.format(dateFormat));
      await refreshAfterScheduleSave();
    }}>
      <Form.Item name="startDate" label="Roster from / 开始" rules={[{ required: true }]}>
        <DatePicker className="fullWidth" format={dateFormat} minDate={dayjs(today)} />
      </Form.Item>
      <Form.Item name="endDate" label="Roster to / 结束" tooltip="Up to one calendar year, including the start and end dates. / 起止日期均计入，最多一个日历年。"
        dependencies={["startDate"]} rules={[{ required: true }, ({ getFieldValue }) => ({
          validator: (_, endDate: dayjs.Dayjs | undefined) => {
            const startDate: dayjs.Dayjs | undefined = getFieldValue("startDate");
            if (!startDate || !endDate) return Promise.resolve();
            if (endDate.isBefore(startDate, "day")) {
              return Promise.reject(new Error("Choose an end date on or after the start date. / 结束日期不得早于开始日期。"));
            }
            return endDate.isBefore(rosterEndExclusive(startDate), "day")
              ? Promise.resolve()
              : Promise.reject(new Error("Choose a roster range of at most one calendar year. / 排班日期范围最多一个日历年。"));
          }
        })]}>
        <DatePicker className="fullWidth" format={dateFormat} minDate={dayjs(today)} />
      </Form.Item>
    </HrEntryDialog>}
    {isHr && scheduleEntry?.type === "swap" && <HrEntryDialog name="hr-swap-shifts" title="Swap shifts / 交换班次" submitLabel="Apply swap / 执行换班" onClose={closeScheduleEntry} initialValues={{ firstAttendanceDate: selectedDay }} onFinish={async values => {
      await swapHrWorkSchedules({ firstStaffUserId: values.firstStaffUserId, firstAttendanceDate: values.firstAttendanceDate.format("YYYY-MM-DD"), secondStaffUserId: values.secondStaffUserId, secondAttendanceDate: values.secondAttendanceDate.format("YYYY-MM-DD") });
      await refreshAfterScheduleSave();
    }}>
      <Form.Item name="firstStaffUserId" label="From / 原班员工" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={staffOptions} /></Form.Item>
      <Form.Item name="firstAttendanceDate" label="Original shift date / 原班日期" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
      <Form.Item name="secondStaffUserId" label="With / 交换员工" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={staffOptions} /></Form.Item>
      <Form.Item name="secondAttendanceDate" label="Swap shift date / 交换班次日期" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
    </HrEntryDialog>}
    {isHr && scheduleEntry?.type === "shift" && <HrEntryDialog name="hr-shift" title={scheduleEntry.shift ? "Edit shift / 编辑班次" : "Add shift / 新增班次"} submitLabel="Save schedule / 保存时间表" onClose={closeScheduleEntry}
      initialValues={scheduleEntry.shift ? { staffUserId: scheduleEntry.shift.staffUserId } : undefined}
      onFinish={async values => {
        await saveHrWorkSchedule({ staffUserId: values.staffUserId, attendanceDate: date,
          startAt: malaysiaUtc(selectedDay.hour(9).minute(30)), endAt: malaysiaUtc(selectedDay.hour(18).minute(0)) });
        await refreshAfterScheduleSave();
      }}>
      <Form.Item name="staffUserId" label="Broker / 经纪人" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" options={scheduleEntry.shift ? [{ value: scheduleEntry.shift.staffUserId, label: name(scheduleEntry.shift.staffUserId) }] : addShiftOptions} disabled={Boolean(scheduleEntry.shift)} /></Form.Item>
      <Typography.Text>Working hours / 工作时间 · 9:30 AM – 6:00 PM</Typography.Text>
    </HrEntryDialog>}
  </Space>;
}
