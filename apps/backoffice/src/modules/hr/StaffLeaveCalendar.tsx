import { CalendarOutlined, LeftOutlined, RightOutlined, UserOutlined } from "@ant-design/icons";
import { Alert, Button, DatePicker, Spin } from "antd";
import dayjs from "dayjs";
import type { Dayjs } from "dayjs";
import { useEffect, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { humanizeApiError } from "../../api";
import type { HrCalendarAvailability } from "../../api";
import { malaysiaDate } from "./HrAttendanceWorkflow";
import "./StaffLeaveCalendar.css";

type LoadState =
  | { status: "loading" }
  | { status: "ready"; days: Map<string, Map<string, string>> }
  | { status: "error"; message: string };

const weekdays = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
const loading: LoadState = { status: "loading" };
const dateFormat = "YYYY-MM-DD";
const monthFormat = "YYYY-MM";
const dayKeyOffsets: Record<string, number> = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -7, ArrowDown: 7 };

export type StaffCalendarMarker = {
  kind: "work" | "duty" | "rest" | "holiday" | "unassigned";
  label: string;
  shortLabel: string;
  preview?: string;
};

function staffByDate(entries: HrCalendarAvailability[], month: string) {
  const days = new Map<string, Map<string, string>>();
  for (const { date, staffUserId, staffName } of entries) {
    if (date.slice(0, 7) !== month) continue;
    const staff = days.get(date) ?? new Map<string, string>();
    staff.set(staffUserId, staffName);
    days.set(date, staff);
  }
  return days;
}

export function StaffLeaveCalendar({ date, onSelectDate, shiftCounts, selectedDayShifts, loadMonth, markers, legend }: {
  date: string;
  onSelectDate: (date: string) => void;
  shiftCounts?: ReadonlyMap<string, number>;
  selectedDayShifts: ReactNode;
  loadMonth?: (from: string, to: string) => Promise<HrCalendarAvailability[] | void>;
  markers?: ReadonlyMap<string, readonly StaffCalendarMarker[]>;
  legend?: readonly StaffCalendarMarker[];
}) {
  const today = malaysiaDate(new Date());
  const [requestVersion, setRequestVersion] = useState(0);
  const [result, setResult] = useState<{ key: string; state: LoadState }>();
  const month = date.slice(0, 7);
  const requestKey = `${month}:${requestVersion}`;
  const loadState = result?.key === requestKey ? result.state : loading;
  const firstDay = dayjs(`${month}-01`);
  const leadingDays = (firstDay.day() + 6) % weekdays.length;
  const cellCount = Math.ceil((leadingDays + firstDay.daysInMonth()) / weekdays.length) * weekdays.length;
  const selectedStaff = loadState.status === "ready" ? loadState.days.get(date) : undefined;

  useEffect(() => {
    if (!loadMonth) return;
    let active = true;
    const start = `${month}-01`;
    const end = dayjs(start).endOf("month").format(dateFormat);
    void loadMonth(start, end).then((entries) => {
      if (!active) return;
      if (!entries) throw new Error("The calendar returned no data.");
      setResult({ key: requestKey, state: { status: "ready", days: staffByDate(entries, month) } });
    }).catch((error: unknown) => {
      if (active) {
        setResult({ key: requestKey, state: { status: "error", message: humanizeApiError(error, "Please try again.") } });
      }
    });
    return () => { active = false; };
  }, [loadMonth, month, requestKey]);

  function showMonth(value: Dayjs) {
    if (value.format(monthFormat) !== month) setRequestVersion((version) => version + 1);
    onSelectDate(value.isSame(dayjs(today), "month") ? today : value.startOf("month").format(dateFormat));
  }

  function moveDayFocus(event: KeyboardEvent<HTMLButtonElement>, day: Dayjs) {
    const offset = dayKeyOffsets[event.key];
    if (!offset) return;
    event.preventDefault();
    const nextDay = day.add(offset, "day");
    if (!nextDay.isSame(firstDay, "month")) return;
    const nextDate = nextDay.format(dateFormat);
    onSelectDate(nextDate);
    event.currentTarget.closest(".staffLeaveMonthGrid")?.querySelector<HTMLButtonElement>(`[data-leave-date="${nextDate}"]`)?.focus();
  }

  return (
    <section className="staffLeaveCalendar" aria-labelledby="staff-leave-calendar-title">
      <header className="staffLeaveCalendarHeader">
        <div>
          <h2 id="staff-leave-calendar-title">Staff Calendar / 员工日历</h2>
          <p>Malaysia dates / 马来西亚日期</p>
        </div>
        <div className="staffLeaveCalendarControls">
          <div className="staffLeaveMonthControls">
            <Button aria-label="Previous month" icon={<LeftOutlined />} onClick={() => showMonth(firstDay.subtract(1, "month"))} />
            <DatePicker
              aria-label="Jump to month"
              picker="month"
              value={firstDay}
              format="MMM YYYY"
              allowClear={false}
              onChange={(value) => { if (value) showMonth(value); }}
            />
            <Button aria-label="Next month" icon={<RightOutlined />} onClick={() => showMonth(firstDay.add(1, "month"))} />
          </div>
          <Button onClick={() => showMonth(dayjs(today))}>Today / 今天</Button>
        </div>
      </header>

      {loadMonth && loadState.status === "loading" && (
        <div className="staffLeaveCalendarNotice" role="status">
          <Spin size="small" /> Loading approved leave / 正在加载已批准的请假
        </div>
      )}
      {loadMonth && loadState.status === "error" && (
        <Alert
          className="staffLeaveCalendarNotice"
          type="error"
          showIcon
          title="Approved leave could not be loaded / 无法加载已批准的请假"
          description={loadState.message}
          action={<Button onClick={() => setRequestVersion((version) => version + 1)}>Retry / 重试</Button>}
        />
      )}
      {loadMonth && loadState.status === "ready" && loadState.days.size === 0 && (
        <p className="staffLeaveCalendarNotice" role="status">No approved leave this month / 本月没有已批准的请假</p>
      )}

      <div className="staffLeaveCalendarBody">
        <div className="staffLeaveMonth" role="group" aria-label={firstDay.format("MMMM YYYY")}>
          <div className="staffLeaveWeekdays" aria-hidden="true">
            {weekdays.map((weekday) => <span key={weekday}>{weekday}</span>)}
          </div>
          <div className="staffLeaveMonthGrid" aria-busy={Boolean(loadMonth) && loadState.status === "loading"}>
            {Array.from({ length: cellCount }, (_, index) => {
              const day = firstDay.add(index - leadingDays, "day");
              const dayKey = day.format(dateFormat);
              if (day.format(monthFormat) !== month) return <span className="staffLeaveOutsideMonth" aria-hidden="true" key={dayKey} />;
              const staff = loadState.status === "ready" ? loadState.days.get(dayKey) : undefined;
              const count = staff?.size ?? 0;
              const shiftCount = shiftCounts?.get(dayKey) ?? 0;
              const dayMarkers = markers?.get(dayKey) ?? [];
              const preview = staff ? Array.from(staff.entries()).slice(0, 2) : [];
              return (
                <button
                  className="staffLeaveDate"
                  type="button"
                  key={dayKey}
                  data-leave-date={dayKey}
                  tabIndex={dayKey === date ? 0 : -1}
                  aria-current={dayKey === today ? "date" : undefined}
                  aria-pressed={dayKey === date}
                  aria-label={[
                    day.format("dddd, D MMMM YYYY"),
                    ...(count ? [`${count} on approved leave`] : []),
                    ...(shiftCount ? [`${shiftCount} scheduled shifts`] : []),
                    ...dayMarkers.map(marker => marker.preview ? `${marker.label} · ${marker.preview}` : marker.label)
                  ].join(", ")}
                  onKeyDown={(event) => moveDayFocus(event, day)}
                  onClick={() => onSelectDate(dayKey)}
                >
                  <span className="staffLeaveDateNumber" aria-hidden="true">{day.date()}</span>
                  {count > 0 && (
                    <span className="staffLeaveDateCount" aria-hidden="true">{count}</span>
                  )}
                  {shiftCount > 0 && <span className="staffShiftDateCount" aria-hidden="true">{shiftCount}</span>}
                  {dayMarkers.length > 0 && <span className="staffOfficeCalendarMarkers" aria-hidden="true">
                    {dayMarkers.map(marker => <span key={marker.kind} className="staffOfficeCalendarMarker" data-kind={marker.kind}>
                      <span className="staffOfficeCalendarMarkerCompact">{marker.shortLabel}</span>
                      <span className="staffOfficeCalendarMarkerFull">{marker.preview ?? marker.label.split(" / ")[0]}</span>
                    </span>)}
                  </span>}
                  {preview.length > 0 && (
                    <span className="staffLeaveDateNames" aria-hidden="true">
                      {preview.map(([id, name]) => <span key={id}>{name}</span>)}
                      {count > preview.length && <span className="staffLeaveMore">+{count - preview.length} more</span>}
                    </span>
                  )}
                </button>
              );
            })}
          </div>
          <div className="staffCalendarLegend">
            {shiftCounts && <p className="staffLeaveMonthLegend staffShiftMonthLegend"><span aria-hidden="true" /> Shifts / 班次</p>}
            {loadMonth && <p className="staffLeaveMonthLegend"><span aria-hidden="true" /> Staff on leave / 请假人数</p>}
            {legend?.map(marker => <p className="staffLeaveMonthLegend" key={marker.kind}>
              <span className="staffOfficeCalendarMarker staffOfficeCalendarLegendMarker" data-kind={marker.kind} aria-hidden="true">{marker.shortLabel}</span> {marker.label}
            </p>)}
          </div>
        </div>

        <div className="staffCalendarDay">
          {selectedDayShifts}
          {loadMonth && <section className="staffLeaveAgenda" aria-labelledby="staff-leave-agenda-title">
            <div className="staffLeaveAgendaHeader">
              <CalendarOutlined aria-hidden="true" />
              <div>
                <h3 id="staff-leave-agenda-title">Selected day leave / 当日请假</h3>
                <p>{dayjs(date).format("ddd, D MMM YYYY")}</p>
              </div>
            </div>
            {loadState.status === "ready" && (
              selectedStaff?.size
                ? <ul className="staffLeaveAgendaNames">
                    {Array.from(selectedStaff, ([id, name]) => (
                      <li key={id}><UserOutlined aria-hidden="true" /> <span>{name}</span></li>
                    ))}
                  </ul>
                : <p className="staffLeaveAgendaEmpty">No approved leave on this date / 当日没有已批准的请假</p>
            )}
          </section>}
        </div>
      </div>
    </section>
  );
}
