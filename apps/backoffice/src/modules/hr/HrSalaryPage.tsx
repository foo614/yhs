import { AttendanceMinutes } from "./AttendanceMinutes";
import { isOfficeAdminOnly } from "../../access";
import { HrEntryDialog } from "./HrEntryDialog";
import { BusinessDialog } from "../shared/BusinessDialog";
import { HrWorkerDayReview } from "./HrWorkerDayReview";
import { staffAttendanceReview } from "./attendanceReview";

import { FieldHelp, fieldTooltip } from "../shared/FieldHelp";
import { dialogWidths } from "../shared/dialogSizing";
import { HrAttendanceWorkflow, malaysiaDate, malaysiaTime } from "./HrAttendanceWorkflow";
import { HrPayrollReview, hasCompleteStatutory, payrollAmountLabel, statutoryFields } from "./HrPayrollReview";
import { getHrAttendanceDashboard, getHrCheckOutPreview, getHrCheckInPreview, getHrLoanReviewCandidates, humanizeApiError, previewHrPayslips, reviewHrLoanCandidate } from "../../api";
import type { HrCheckOutInput } from "../../api";
import { BrokerRestDayReviewPanel } from "./BrokerRestDayReviewPanel";
﻿import { ClockCircleOutlined, UploadOutlined } from "@ant-design/icons";
import { DownloadOutlined, QrcodeOutlined, ReloadOutlined } from "@ant-design/icons";
import { QRCodeSVG } from "qrcode.react";
import { Alert, Button, Checkbox, Collapse, DatePicker, Descriptions, Empty, Form, Input, InputNumber, Modal, Pagination, Popconfirm, Select, Space, Switch, Tabs, Tag, Tooltip, Typography, Upload } from "antd";
import { ProCard } from "@ant-design/pro-components";
import type { ProColumns } from "@ant-design/pro-components";
import { OperationsProTable, operationsKeywordFromFields } from "../shared/OperationsProTable";
import { DocumentPreviewButton } from "../shared/DocumentPreviewButton";
import { StaffShiftCalendar } from "./StaffShiftCalendar";
import dayjs from "dayjs";
import { compareRecordDates, newestRecordsFirst } from "../../recordDates";
import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import type { TabsProps } from "antd";
import type { ColumnsType } from "antd/es/table";
import type { TablePaginationConfig } from "antd/es/table/interface";
import { getHrLeaveRequestsStrict, getHrMedicalCertificateContent, previewHrLeaveRequest } from "../../api";
import { MissingUploadReminder } from "../shared/MissingUploadReminder";
import { formatMoneyInput, parseMoneyInput } from "../../money";
import "./HrSalaryPage.css";
import "./HrAttendanceDashboard.css";
import type {
  CurrentUser,
  HrAttendanceAction,
  HrAttendanceDashboardPerson,
  HrAttendanceDashboardSummary,
  HrAttendanceReminderItem,
  HrAttendanceReminderPolicy,
  HrAttendanceReminderType,
  HrAttendanceRecord,
  HrAvailabilityCalendarItem,
  HrAttendanceQrChallenge,
  HrAttendanceQrRedemptionRequest,
  HrBusinessTrip,
  HrBusinessTripStatus,
  HrOutstationAttendanceRequest,
  HrAttendanceNetwork,
  HrCalendarAvailability,
  HrLeaveAdjustment,
  HrLeaveAdjustmentRequest,
  HrLeaveCalculationPreview,
  HrLeaveBalance,
  HrLeavePolicy,
  HrLeaveRequest,
  HrPublicHoliday,
  HrLeaveStatus,
  HrLeaveType,
  HrPayPeriod,
  HrLoanReviewCandidate,
  HrPayrollCandidate,
  HrPayslipSelection,
  HrPayrollProfile,
  HrPayslip,
  StaffRole,
  StaffUser
} from "../../api";

const defaultPayrollProfile = { employmentType: "Monthly", monthlyBaseSalary: 0, hourlyRate: 0, overtimeHours: 0, overtimeRate: 0, allowances: 0, manualDeductions: 0 };

type HrSalaryPageProps = {
  currentUser: CurrentUser | null;
  initialLeaveId?: string;
  onCloseLeaveTarget?: () => void;
  staffUsers: StaffUser[];
  attendance: HrAttendanceRecord[];
  attendanceDashboard: HrAttendanceDashboardSummary | null;
  availabilityCalendar: HrAvailabilityCalendarItem[];
  attendanceReminders: HrAttendanceReminderItem[];
  attendanceReminderPolicies: HrAttendanceReminderPolicy[];
  bossCalendar: HrCalendarAvailability[];
  attendanceNetworks: HrAttendanceNetwork[];
  leaveRequests: HrLeaveRequest[];
  publicHolidays?: HrPublicHoliday[];
  leaveBalances: HrLeaveBalance[];
  leavePolicies: HrLeavePolicy[];
  leaveAdjustments: HrLeaveAdjustment[];
  payrollProfiles: HrPayrollProfile[];
  payPeriods: HrPayPeriod[];
  payslips: HrPayslip[];
  attendanceQrChallenge: HrAttendanceQrChallenge | null;
  attendanceQrToken?: string;
  businessTrips: HrBusinessTrip[];
  onClearAttendanceQrToken: () => void;
  onCheckIn: (input?: { reason?: string }) => Promise<void>;
  onCheckOut: (input?: HrCheckOutInput) => Promise<void>;
  onWorkflowChanged?: () => Promise<void>;
  onCreateQrChallenge: () => Promise<void>;
  onRedeemQr: (request: HrAttendanceQrRedemptionRequest) => Promise<void>;
  onCreateBusinessTrip: (trip: HrBusinessTrip) => Promise<void>;
  onDecideBusinessTrip: (tripId: string, status: Exclude<HrBusinessTripStatus, "Pending" | "Cancelled">, decisionNotes?: string) => Promise<void>;
  onCancelBusinessTrip: (tripId: string) => Promise<void>;
  onStartOutstation: (request: HrOutstationAttendanceRequest) => Promise<void>;
  onEndOutstation: (request: HrOutstationAttendanceRequest) => Promise<void>;
  onUpdateReminderPolicy: (type: HrAttendanceReminderType, policy: Pick<HrAttendanceReminderPolicy, "isEnabled" | "leadHours">) => Promise<void>;
  onLoadBossCalendar: (from: string, to: string) => Promise<HrCalendarAvailability[] | void>;
  onSaveAttendanceNetwork: (network: HrAttendanceNetwork) => Promise<void>;
  onCreateLeave: (leave: HrLeaveRequest) => Promise<HrLeaveRequest>;
  onDecideLeave: (leaveId: string, status: HrLeaveStatus, decisionNotes?: string) => Promise<void>;
  onUploadMc: (leaveId: string, file: File) => Promise<void>;
  mcContentUrl: (leaveId: string) => string;
  onUpdateBalance: (balance: HrLeaveBalance) => Promise<void>;
  onUpdatePolicy: (policy: HrLeavePolicy) => Promise<void>;
  onCreateAdjustment: (adjustment: HrLeaveAdjustmentRequest) => Promise<void>;
  onUpdatePayrollProfile: (profile: HrPayrollProfile) => Promise<void>;
  onCreatePayPeriod: (period: HrPayPeriod) => Promise<HrPayPeriod>;
  onGeneratePayslips: (payPeriodId: string, selections: HrPayslipSelection[]) => Promise<void>;
  onLoadPayslip?: (payslip: HrPayslip) => Promise<Blob>;
  onDownloadPayslip?: (payslip: HrPayslip) => Promise<void>;
};

export async function submitHrDecision(action: () => Promise<void>, onError: (message: string) => void) {
  try {
    await action();
    return true;
  } catch (error) {
    onError(humanizeApiError(error, "The decision could not be saved. Please try again."));
    return false;
  }
}

const leaveTypes: HrLeaveType[] = ["AnnualLeave", "MedicalLeave", "UnpaidLeave"];
const adjustmentTypes = [
  { value: "AnnualLeave", label: "AL / Annual Leave / 年假" },
  { value: "MedicalLeave", label: "MC / Medical Leave / 病假" }
];
const adjustmentDirections = [
  { value: "Increase", label: "Increase / 增加" },
  { value: "Decrease", label: "Decrease / 减少" }
];
const halfDayOptions = [
  { value: "AM", label: "AM / 上午" },
  { value: "PM", label: "PM / 下午" }
];
const hrRecordPageSize = 10;
const businessTripPageSize = 10;

export type HrRecordFilters = {
  keyword?: string;
  status?: string;
};

type HrRecordListKey = "attendance" | "businessTrips" | "leave" | "balances" | "adjustments" | "payslips";

const initialHrRecordPages: Record<HrRecordListKey, number> = {
  attendance: 1,
  businessTrips: 1,
  leave: 1,
  balances: 1,
  adjustments: 1,
  payslips: 1
};

const initialHrRecordFilters: Record<HrRecordListKey, HrRecordFilters> = {
  attendance: {},
  businessTrips: {},
  leave: {},
  balances: {},
  adjustments: {},
  payslips: {}
};

export function filterHrRecords<T>(
  records: T[],
  filters: HrRecordFilters,
  searchableText: (record: T) => string,
  statusFor?: (record: T) => string
) {
  const keyword = filters.keyword?.trim().toLocaleLowerCase();

  return records.filter((record) => {
    if (keyword && !searchableText(record).toLocaleLowerCase().includes(keyword)) return false;
    if (filters.status && (!statusFor || statusFor(record) !== filters.status)) return false;
    return true;
  });
}

export function paginateHrRecords<T>(records: T[], page: number, pageSize = hrRecordPageSize) {
  const pageCount = Math.max(1, Math.ceil(records.length / pageSize));
  const current = Math.min(Math.max(1, page), pageCount);
  return {
    current,
    items: records.slice((current - 1) * pageSize, current * pageSize)
  };
}

export function withHrRecordFilterValue(filters: HrRecordFilters, key: keyof HrRecordFilters, value?: string) {
  return { ...filters, [key]: value === "" ? undefined : value };
}

export function businessTripSearchText(trip: HrBusinessTrip, staffDisplayName: string) {
  return [
    staffDisplayName,
    trip.startDate,
    trip.endDate,
    trip.location,
    trip.purpose,
    businessTripStatusLabel(trip.status),
    trip.decisionNotes
  ].filter(Boolean).join(" ");
}

export const leavePolicyTableConfig = {
  pagination: false
} as const;

export function payrollSelectionsFromPreview(candidates: HrPayrollCandidate[], selected: Record<string, "Prepare" | "Recalculate">): HrPayslipSelection[] {
  return candidates
    .filter(candidate => selected[candidate.staffUserId] && candidate.previewToken && candidate.action === selected[candidate.staffUserId])
    .map(candidate => ({ staffUserId: candidate.staffUserId, action: candidate.action!, previewToken: candidate.previewToken! }));
}

export function attendanceDashboardMetricValue(value: number | null | undefined) {
  return typeof value === "number" && Number.isFinite(value) ? value : 0;
}

function AttendanceMetric({ label, value, tone }: { label: string; value: number; tone: string }) {
  return (
    <div className={`hrAttendanceMetric ${tone}`}>
      <dt>{label}</dt>
      <dd>{attendanceDashboardMetricValue(value)}</dd>
    </div>
  );
}

function personStatusTags(person: HrAttendanceDashboardPerson) {
  return <Space size={[4, 4]} wrap>
    {person.checkedIn && <Tag color="green">Checked in / 已打卡</Tag>}
    {person.fullDayLeave && <Tag color="gold">Full-day leave / 全天休假</Tag>}
    {person.outstation && <Tag color="blue">Outstation / 外勤</Tag>}
    {person.needsCheckInReview && <Tag color="red">Review check-in / 核对打卡</Tag>}
    {!person.checkedIn && !person.fullDayLeave && !person.outstation && !person.needsCheckInReview && <Tag>Scheduled / 已排班</Tag>}
  </Space>;
}

const attendanceMethodLabels = {
  OfficeQr: "Office QR / 办公室二维码",
  OfficeIp: "Office network / 办公室网络",
  Outstation: "Outstation / 外勤",
  ManualException: "Manual exception / 人工例外",
  Manual: "Manual / 人工"
};

function AttendanceRecordFields({ person }: { person: HrAttendanceDashboardPerson }) {
  return <dl>
    <div><dt>First check-in / 首次上班打卡</dt><dd>{malaysiaTime(person.firstCheckInAt)}</dd></div>
    <div><dt>Last check-out / 最后下班打卡</dt><dd>{person.checkedIn && !person.lastCheckOutAt ? "Not recorded / 未记录" : malaysiaTime(person.lastCheckOutAt)}</dd></div>
    <div><dt>Method / 方式</dt><dd>{person.verificationMethod ? attendanceMethodLabels[person.verificationMethod] ?? person.verificationMethod : "–"}</dd></div>
    <div><dt>Schedule / 排班</dt><dd>{person.scheduledStartAt ? `${malaysiaTime(person.scheduledStartAt)} – ${malaysiaTime(person.scheduledEndAt)}` : "Not recorded / 未记录"}</dd></div>
  </dl>;
}

function attendanceRecordsTabLabel(english: string, chinese: string) {
  return <span className="hrAttendanceTabLabel" aria-label={`${english} / ${chinese}`}>
    {english}<span aria-hidden="true"> / </span><span>{chinese}</span>
  </span>;
}

export function HrAttendanceDashboard({ summary, staff, onReviewAttendance, punchLog }: { staff?: StaffUser[]; summary: HrAttendanceDashboardSummary | null; onReviewAttendance?: () => void; punchLog?: ReactNode }) {
  const [data, setData] = useState(summary);
  const [range, setRange] = useState<"7" | "30" | "custom">("30");
  const [recordsView, setRecordsView] = useState<string>();
  const [detail, setDetail] = useState<{ id: string; name: string; day?: { date: string; person: HrAttendanceDashboardPerson } }>();
  const [expandedDate, setExpandedDate] = useState<string | null>();
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    setData(summary);
    setExpandedDate(undefined);
    setRange("30");
  }, [summary]);

  if (!data) return punchLog ?? null;

  const activeRecordsView = recordsView ?? (punchLog && !staff ? "log" : "day");
  const days = [...(data.days ?? [])].sort((left, right) => left.date.localeCompare(right.date));
  const todayDay = days.find(day => day.date === data.today);
  const todayRoster = todayDay ?? summary?.days?.find(day => day.date === data.today);
  const todayPeople = todayRoster?.people ?? [];
  const checkedInPeople = todayPeople.filter(person => person.checkedIn);
  const leavePeople = todayPeople.filter(person => person.fullDayLeave);
  const outstationPeople = todayPeople.filter(person => person.outstation);
  const reviewPeople = todayPeople.filter(person => person.needsCheckInReview);
  const rows = staffAttendanceReview(days, staff?.filter(user => user.isActive));
  const detailRecords = detail ? rows.find(row => row.id === detail.id)?.records.filter(record => record.date !== detail.day?.date) ?? [] : [];
  const firstDate = days[0]?.date;
  const lastDate = days.at(-1)?.date;
  const openDate = expandedDate === undefined ? lastDate : expandedDate;

  const downloadReview = async () => {
    if (!firstDate || !lastDate) return;
    setError("");
    try {
      const { downloadWorkbook, exportAttendanceReview } = await import("./attendanceReviewExport");
      const allStaff = staffAttendanceReview(days, staff);
      downloadWorkbook(await exportAttendanceReview(allStaff, firstDate, lastDate), `attendance-${firstDate}-to-${lastDate}.xlsx`);
    } catch (cause) {
      setError(humanizeApiError(cause, "Excel export failed. Please retry."));
    }
  };

  const loadRange = async (from: string, to: string, nextRange: typeof range) => {
    setLoading(true);
    setError("");
    try {
      const next = await getHrAttendanceDashboard(from, to);
      setData(next);
      setRange(nextRange);
      setExpandedDate(undefined);
    } catch (cause) {
      setError(humanizeApiError(cause, "Attendance analytics could not be loaded. Please retry."));
    } finally {
      setLoading(false);
    }
  };

  const choosePreset = (next: "7" | "30") => {
    const end = data.today;
    void loadRange(dayjs(end).subtract(Number(next) - 1, "day").format("YYYY-MM-DD"), end, next);
  };

  const todayGroups = [
    { label: "Checked in / 已打卡", people: checkedInPeople },
    { label: "Full-day leave / 全天休假", people: leavePeople },
    { label: "Outstation / 外勤", people: outstationPeople }
  ].filter(group => group.people.length > 0);

  const openPersonDay = (person: HrAttendanceDashboardPerson, date: string) => {
    setDetail({ id: person.staffUserId, name: person.staffDisplayName, day: { date, person } });
  };

  const personButton = (person: HrAttendanceDashboardPerson, date: string) => (
    <Button type="link" className="hrAttendancePersonButton" aria-haspopup="dialog" onClick={() => openPersonDay(person, date)}>{person.staffDisplayName}</Button>
  );

  const roster = <section aria-labelledby="hr-attendance-day-heading" className="hrAttendanceRecordView">
    <Typography.Title level={4} id="hr-attendance-day-heading">Day roster / 每日员工状态</Typography.Title>
    {days.length === 0
      ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No attendance dates in this period / 此期间没有出勤日期" />
      : <ul className="hrAttendanceDateList">{[...days].reverse().map(day => {
        const isOpen = openDate === day.date;
        const detailsId = `hr-attendance-day-${day.date}`;
        return <li className="hrAttendanceDateItem" key={day.date}>
          <button
            type="button"
            className="hrAttendanceDateButton"
            aria-expanded={isOpen}
            aria-controls={detailsId}
            disabled={loading}
            onClick={() => setExpandedDate(isOpen ? null : day.date)}
          >
            <time dateTime={day.date}>{dayjs(day.date).format("ddd, DD MMM YYYY")}</time>
            <span className="hrAttendanceStatusRow">
              <Tag color={day.checkedIn ? "green" : undefined}>{day.checkedIn} Checked in / 已打卡</Tag>
              <Tag color={day.fullDayLeave ? "gold" : undefined}>{day.fullDayLeave} Full-day leave / 全天休假</Tag>
              <Tag color={day.outstation ? "blue" : undefined}>{day.outstation} Outstation / 外勤</Tag>
              <Tag color={day.scheduledReview ? "red" : undefined}>{day.scheduledReview} To review / 待核对</Tag>
            </span>
            <span className="hrAttendanceDateChevron" aria-hidden="true" />
          </button>
          <div className="hrAttendanceDateDetails" id={detailsId} hidden={!isOpen}>
            {isOpen && (day.people.length === 0
              ? <Typography.Text type="secondary">No attendance, leave, outstation, or schedule records / 没有打卡、休假、外勤或排班记录</Typography.Text>
              : <ul className="hrAttendanceRecordList">{day.people.map(person => <li key={person.staffUserId}>
                <div className="hrAttendanceRecordTitle">{personButton(person, day.date)}{personStatusTags(person)}</div>
                <AttendanceRecordFields person={person} />
              </li>)}</ul>)}
          </div>
        </li>;
      })}</ul>}
  </section>;

  const staffHistory = <section aria-labelledby="hr-attendance-staff-heading" className="hrAttendanceRecordView">
    <div className="hrAttendanceHeadingWithHelp">
      <Typography.Title level={4} id="hr-attendance-staff-heading">Check-in days / 打卡天数</Typography.Title>
      <FieldHelp label="About check-in days / 关于打卡天数">Days with at least one recorded check-in. Select a staff member to open their daily records. / 按有上班打卡的天数统计。选择员工查看每日记录。</FieldHelp>
    </div>
    {!rows.length
      ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No staff attendance records / 暂无员工打卡记录" />
      : <ul className="hrAttendanceStaffList">
        {rows.map(row => <li key={row.id}>
          <Button aria-haspopup="dialog" onClick={() => setDetail({ id: row.id, name: row.name })}>
            <strong>{row.name}</strong><span>{row.attended} {row.attended === 1 ? "day" : "days"} / 天</span>
            <span className="hrAttendanceStaffBar" aria-hidden="true"><span style={{ width: `${100 * row.attended / Math.max(1, days.length)}%` }} /></span>
          </Button>
        </li>)}
      </ul>}
  </section>;

  return (
    <div className="hrAttendanceDashboard">
      <section className="hrAttendanceSurface" aria-labelledby="hr-attendance-today-heading">
        <div className="hrAttendanceSectionHeading">
          <div className="hrAttendanceHeadingWithHelp">
            <Typography.Title level={3} id="hr-attendance-today-heading">{punchLog && !staff ? "My attendance today / 我的今日出勤" : "Today’s workforce / 今日员工状态"}</Typography.Title>
            <FieldHelp label="How today's attendance is counted / 今日出勤统计说明">People are counted once in each relevant status. Missing or incomplete schedules are never marked absent automatically. / 每个相关状态按员工人数计算；排班缺失或不完整不会自动视为缺勤。</FieldHelp>
          </div>
          <time className="hrAttendanceMalaysiaDate" dateTime={data.today}><strong>{dayjs(data.today).format("ddd, DD MMM YYYY")}</strong><span>Malaysia time / 马来西亚时间</span></time>
        </div>
        <dl className="hrAttendanceMetrics">
          <AttendanceMetric label="Checked in / 已打卡" value={data.checkedInToday} tone="isCheckedIn" />
          <AttendanceMetric label="Full-day leave / 全天休假" value={data.fullDayLeaveToday} tone="isLeave" />
          <AttendanceMetric label="Outstation / 外勤" value={data.outstationToday} tone="isOutstation" />
          <AttendanceMetric label="Check-in review / 待核对打卡" value={data.scheduledReviewToday} tone={data.scheduledReviewToday ? "isReview" : ""} />
        </dl>
        <section className={`hrAttendanceReviewPanel${reviewPeople.length ? " hasReviews" : ""}`} aria-labelledby="hr-attendance-review-heading">
          <div className="hrAttendanceSectionHeading">
            <div className="hrAttendanceHeadingWithHelp">
              <Typography.Title level={4} id="hr-attendance-review-heading">Needs check-in review / 需要核对打卡</Typography.Title>
              <FieldHelp label="Which check-ins need review / 待核对打卡说明">Only due schedules with no check-in, approved full-day leave, or approved outstation record appear here. / 仅显示已到上班时间但没有打卡、全天休假或已批准外勤记录的排班。</FieldHelp>
            </div>
            {reviewPeople.length > 0 && onReviewAttendance && <Button type="primary" onClick={onReviewAttendance}>Review attendance / 核对打卡</Button>}
          </div>
          {reviewPeople.length === 0
            ? <Typography.Text type="secondary">No scheduled check-ins need review / 暂无待核对排班</Typography.Text>
            : <ul className="hrAttendanceReviewList">{reviewPeople.map(person => <li key={person.staffUserId}>
              {personButton(person, data.today)}<span>Scheduled / 排班 {malaysiaTime(person.scheduledStartAt)} – {malaysiaTime(person.scheduledEndAt)}</span>
            </li>)}</ul>}
        </section>
        {todayGroups.length > 0 && <details className="hrAttendanceTodayPeople">
          <summary>Today’s staff by status / 按状态查看今日员工</summary>
          <dl>{todayGroups.map(({ label, people }) => <div key={label}><dt>{label}</dt><dd>{people.map(person => <span key={person.staffUserId}>{personButton(person, data.today)}</span>)}</dd></div>)}</dl>
        </details>}
      </section>

      <section className="hrAttendanceSurface" aria-labelledby="hr-attendance-records-heading" aria-busy={loading}>
        <div className="hrAttendanceSectionHeading">
          <div>
            <Typography.Title level={3} id="hr-attendance-records-heading">Attendance records / 打卡记录</Typography.Title>
            {activeRecordsView !== "log" && <div className="hrAttendancePeriod" role="status">{firstDate && lastDate ? `${dayjs(firstDate).format("DD MMM YYYY")} – ${dayjs(lastDate).format("DD MMM YYYY")}` : "No dates in this period / 此期间无日期"}</div>}
          </div>
          {staff && activeRecordsView !== "log" && <Button icon={<DownloadOutlined />} disabled={loading || !firstDate || !staff.length && !rows.length} onClick={downloadReview}>Export Excel / 导出 Excel</Button>}
        </div>
        {activeRecordsView !== "log" && <div className="hrAttendanceRangeControls">
          <div className="hrAttendanceRangeOptions" role="group" aria-label="Attendance period / 出勤期间">
            <Button disabled={loading} type={range === "7" ? "primary" : "default"} aria-pressed={range === "7"} onClick={() => choosePreset("7")}>7 days / 7天</Button>
            <Button disabled={loading} type={range === "30" ? "primary" : "default"} aria-pressed={range === "30"} onClick={() => choosePreset("30")}>30 days / 30天</Button>
            <Button disabled={loading} type={range === "custom" ? "primary" : "default"} aria-pressed={range === "custom"} onClick={() => setRange("custom")}>Custom / 自定义</Button>
          </div>
          {range === "custom" && <DatePicker.RangePicker
              format="DD MMM YYYY"
              placeholder={["Start date / 开始日期", "End date / 结束日期"]}
              allowClear={false}
              disabled={loading}
              disabledDate={date => date.isAfter(dayjs(data.today), "day")}
              onChange={values => {
                if (!values?.[0] || !values[1]) return;
                const from = values[0].format("YYYY-MM-DD");
                const to = values[1].format("YYYY-MM-DD");
                if (values[1].diff(values[0], "day") > 92) { setError("Choose 93 days or fewer. / 请选择不超过93天。"); return; }
                void loadRange(from, to, "custom");
              }}
          />}
        </div>}
        {error && <Alert type="error" showIcon message={error} />}
        {loading && <Typography.Text type="secondary" role="status">Loading attendance records / 正在加载打卡记录</Typography.Text>}
        <Tabs className="hrAttendanceRecordTabs" activeKey={activeRecordsView} onChange={setRecordsView} items={[
          { key: "day", label: attendanceRecordsTabLabel("By date", "按日期"), children: roster },
          { key: "staff", label: attendanceRecordsTabLabel("By staff", "按员工"), children: staffHistory },
          ...(punchLog ? [{ key: "log", label: attendanceRecordsTabLabel("Punch log", "打卡明细"), children: punchLog }] : [])
        ]} />
      </section>
      <BusinessDialog
        title={detail?.name}
        open={Boolean(detail)}
        onClose={() => setDetail(undefined)}
        className="hrAttendanceDetailDialog"
        footer={<Button onClick={() => setDetail(undefined)}>Close / 关闭</Button>}
      >
        {detail && <div className="hrAttendanceDetail">
          <Typography.Text type="secondary">Malaysia time / 马来西亚时间</Typography.Text>
          {detail.day && <ul className="hrAttendanceRecordList hrAttendanceSelectedRecord">
            <li>
              <div className="hrAttendanceRecordTitle"><strong><time dateTime={detail.day.date}>{dayjs(detail.day.date).format("ddd, DD MMM YYYY")}</time></strong>{personStatusTags(detail.day.person)}</div>
              <AttendanceRecordFields person={detail.day.person} />
            </li>
          </ul>}
          <Typography.Title level={4}>{detail.day ? "Other dates in period / 期间其他日期" : "Daily records / 每日记录"}</Typography.Title>
          {firstDate && lastDate && <div className="hrAttendancePeriod">{dayjs(firstDate).format("DD MMM YYYY")} – {dayjs(lastDate).format("DD MMM YYYY")}</div>}
          {detailRecords.length > 0
            ? <ul className="hrAttendanceRecordList">{detailRecords.map(({ date, person }) => <li key={date}>
              <div className="hrAttendanceRecordTitle"><strong><time dateTime={date}>{dayjs(date).format("ddd, DD MMM YYYY")}</time></strong>{personStatusTags(person)}</div>
              <AttendanceRecordFields person={person} />
            </li>)}</ul>
            : <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={detail.day ? "No other records in this period / 此期间无其他记录" : "No records in this period / 此期间无记录"} />}
        </div>}
      </BusinessDialog>
    </div>
  );
}

export function HrSalaryPage({
  currentUser,
  initialLeaveId,
  onCloseLeaveTarget,
  staffUsers,
  attendance,
  attendanceDashboard,
  availabilityCalendar,
  attendanceNetworks,
  leaveRequests,
  publicHolidays = [],
  leaveBalances,
  leavePolicies,
  leaveAdjustments,
  payrollProfiles,
  payPeriods,
  payslips,
  attendanceQrChallenge,
  attendanceQrToken,
  businessTrips,
  onClearAttendanceQrToken,
  onCheckIn,
  onCheckOut,
  onWorkflowChanged,
  onCreateQrChallenge,
  onRedeemQr,
  onCreateBusinessTrip,
  onDecideBusinessTrip,
  onCancelBusinessTrip,
  onStartOutstation,
  onEndOutstation,
  onLoadBossCalendar,
  onSaveAttendanceNetwork,
  onCreateLeave,
  onDecideLeave,
  onUploadMc,
  mcContentUrl,
  onUpdateBalance,
  onUpdatePolicy,
  onCreateAdjustment,
  onUpdatePayrollProfile,
  onCreatePayPeriod,
  onGeneratePayslips,
  onLoadPayslip,
  onDownloadPayslip
}: HrSalaryPageProps) {
  const isHrManager = Boolean(currentUser?.roles.some((role) => role === "BossAdmin" || role === "HrSalary"));
  const isBossAdmin = Boolean(currentUser?.roles.includes("BossAdmin"));
  const isOfficeOnly = isOfficeAdminOnly(currentUser?.roles);
  const [entry, setEntry] = useState<"trip" | "network" | "leave" | "balance" | "adjustment" | "profile" | "month" | "period">();
  const [editingProfile, setEditingProfile] = useState<HrPayrollProfile>();
  const [selectedPunch, setSelectedPunch] = useState<HrAttendanceRecord>();
  const [createdLeaveId, setCreatedLeaveId] = useState<string>();
  const closeEntry = () => {
    setEntry(undefined);
    setEditingProfile(undefined);
    setSelectedMedicalCertificate(null);
    setCreatedLeaveId(undefined);
  };
  const [leaveForm] = Form.useForm();
  const [selectedMedicalCertificate, setSelectedMedicalCertificate] = useState<File | null>(null);
  const [earlyForm] = Form.useForm();
  const [lateForm] = Form.useForm();
  const [lateAction, setLateAction] = useState<{ qr: boolean }>();
  const [earlyAction, setEarlyAction] = useState<{ qr: boolean; scheduledEndAt?: string }>();
  const [correctionOpenKey, setCorrectionOpenKey] = useState(0);
  const [clockError, setClockError] = useState("");
  const [clockBusy, setClockBusy] = useState(false);
  const [payrollPreview, setPayrollPreview] = useState<HrPayrollCandidate[]>([]);
  const [loanReviewCandidates, setLoanReviewCandidates] = useState<HrLoanReviewCandidate[]>([]);
  const [loanReviewInputs, setLoanReviewInputs] = useState<Record<string, { approve: boolean; amount: number; staffUserId: string; comment: string }>>({});
  const [loanReviewError, setLoanReviewError] = useState("");
  const [previewError, setPreviewError] = useState("");
  const [previewBusy, setPreviewBusy] = useState(false);
  const [previewGeneratePeriodId, setPreviewGeneratePeriodId] = useState<string>();
  const [previewRecalculateStaffId, setPreviewRecalculateStaffId] = useState<string>();
  const [previewSelections, setPreviewSelections] = useState<Record<string, "Prepare" | "Recalculate">>({});
  const [previewReviewing, setPreviewReviewing] = useState(false);
  const [preparingPayslips, setPreparingPayslips] = useState(false);
  const [payrollNotice, setPayrollNotice] = useState("");
  const previewRequestRef = useRef(0);
  const [clockNow, setClockNow] = useState(() => new Date());
  const [leaveCalculationPreview, setLeaveCalculationPreview] = useState<HrLeaveCalculationPreview | null>(null);
  const [leaveCalculationPreviewError, setLeaveCalculationPreviewError] = useState<string | null>(null);
  const [leaveCalculationPreviewBusy, setLeaveCalculationPreviewBusy] = useState(false);
  const leaveCalculationPreviewRequestRef = useRef(0);

  const [decisionSubmitting, setDecisionSubmitting] = useState<string | null>(null);
  const [decisionError, setDecisionError] = useState<string | null>(null);
  const decisionSubmittingRef = useRef(false);
  const [activeTab, setActiveTab] = useState("attendance");
  const [targetLeaveRevision, setTargetLeaveRevision] = useState(0);
  const [targetLeaveResult, setTargetLeaveResult] = useState<{ id: string; record?: HrLeaveRequest; error?: string }>();
  useEffect(() => { setDecisionError(null); }, [initialLeaveId]);
  useLayoutEffect(() => {
    if (!initialLeaveId || !currentUser || !isHrManager) return;
    let active = true;
    setActiveTab("leave");
    setTargetLeaveResult(undefined);
    void getHrLeaveRequestsStrict().then(records => {
      if (active) setTargetLeaveResult({ id: initialLeaveId, record: records.find(record => record.id.toLowerCase() === initialLeaveId.toLowerCase()) });
    }).catch(error => {
      if (active) setTargetLeaveResult({ id: initialLeaveId, error: humanizeApiError(error, "Leave request could not be loaded.") });
    });
    return () => { active = false; };
  }, [initialLeaveId, currentUser?.id, isHrManager, targetLeaveRevision]);
  const targetLeave = targetLeaveResult && targetLeaveResult.id === initialLeaveId ? targetLeaveResult.record : undefined;
  const [savedPayslipPeriodId, setSavedPayslipPeriodId] = useState<string>();
  const [draftPayMonth, setDraftPayMonth] = useState<dayjs.Dayjs>();
  const selectedPayslipPeriodId = draftPayMonth ? undefined : savedPayslipPeriodId;
  const [selectedPayslipId, setSelectedPayslipId] = useState<string>();
  const selectedPayslip = selectedPayslipId ? payslips.find((slip) => slip.id === selectedPayslipId) : undefined;
  const [recordFilters, setRecordFilters] = useState<Record<HrRecordListKey, HrRecordFilters>>(initialHrRecordFilters);
  const [recordPageSize, setRecordPageSize] = useState(10);
  const [recordPages, setRecordPages] = useState<Record<HrRecordListKey, number>>(initialHrRecordPages);
  const staffOptions = staffUsers.map((staff) => ({ value: staff.id, label: staffLabel(staff) }));
  const selfId = currentUser?.id ?? "";
  const selfName = currentUser?.name ?? "Current staff";
  const today = malaysiaDate(new Date());
  const cancellationBusinessDate = malaysiaBusinessDate(clockNow);
  const openSession = attendance.find((record) => record.staffUserId === selfId && record.checkInAt && !record.checkOutAt);
  const attendanceActionText = openSession ? "Checked in now / 已上班" : "Ready to check in / 可以打卡";
  const qrAction: HrAttendanceAction = openSession ? "CheckOut" : "CheckIn";
  const qrUrl = attendanceQrChallenge ? `${window.location.origin}/hr-salary#attendanceQr=${attendanceQrChallenge.token}` : "";
  const qrSecondsRemaining = attendanceQrChallenge ? Math.max(0, Math.ceil((new Date(attendanceQrChallenge.expiresAt).getTime() - clockNow.getTime()) / 1000)) : 0;
  const visibleStaff = staffUsers.length ? staffUsers : [{ id: selfId, email: currentUser?.name ?? "", displayName: selfName, roles: [], isActive: true }];
  const ownBusinessTrips = businessTrips.filter((trip) => trip.staffUserId === selfId);
  const approvedTripForToday = ownBusinessTrips.find((trip) => businessTripCoversDate(trip, today));
  const missingMedicalCertificateCount = leaveRequests.filter((record) => record.type === "MedicalLeave" && !record.medicalCertificateDocumentId).length;
  const leaveStartDate = datePickerValueToDateString(Form.useWatch("startDate", leaveForm));
  const leaveEndDate = datePickerValueToDateString(Form.useWatch("endDate", leaveForm));
  const leaveStartHalf = Form.useWatch("startHalf", leaveForm) as "AM" | "PM" | undefined;
  const leaveEndHalf = Form.useWatch("endHalf", leaveForm) as "AM" | "PM" | undefined;
  const leaveType = Form.useWatch("type", { form: leaveForm, preserve: true }) as HrLeaveType | undefined;
  const leaveStaffUserId = String(Form.useWatch("staffUserId", leaveForm) || selfId);
  const selectedLeaveBalance = leaveBalances.find(balance => balance.staffUserId === leaveStaffUserId);
  const calculatedLeaveDays = useMemo(
    () => leaveCalculationPreview?.days ?? calculateLeaveDays(leaveStartDate || today, leaveEndDate || today, leaveStartHalf || "AM", leaveEndHalf || "PM", new Set(publicHolidays.map(item => item.date))),
    [leaveCalculationPreview, leaveEndDate, leaveEndHalf, leaveStartDate, leaveStartHalf, publicHolidays, today]
  );

  useEffect(() => {
    let active = true;
    if (entry !== "leave" || !leaveStartDate || !leaveEndDate || !leaveStartHalf || !leaveEndHalf || !leaveStaffUserId || !parseDateOnly(leaveStartDate) || !parseDateOnly(leaveEndDate) || leaveEndDate < leaveStartDate) {
      setLeaveCalculationPreview(null);
      setLeaveCalculationPreviewError(null);
      setLeaveCalculationPreviewBusy(false);
      return () => { active = false; };
    }
    const requestId = ++leaveCalculationPreviewRequestRef.current;
    setLeaveCalculationPreviewBusy(true);
    setLeaveCalculationPreviewError(null);
    void previewHrLeaveRequest({ staffUserId: leaveStaffUserId, startDate: leaveStartDate, endDate: leaveEndDate, startSession: leaveStartHalf, endSession: leaveEndHalf })
      .then((preview) => { if (active && requestId === leaveCalculationPreviewRequestRef.current) setLeaveCalculationPreview(preview); })
      .catch((error) => { if (active && requestId === leaveCalculationPreviewRequestRef.current) { setLeaveCalculationPreview(null); setLeaveCalculationPreviewError(humanizeApiError(error, "Leave days could not be previewed. Please retry.")); } })
      .finally(() => { if (active && requestId === leaveCalculationPreviewRequestRef.current) setLeaveCalculationPreviewBusy(false); });
    return () => { active = false; };
  }, [currentUser?.id, entry, leaveEndDate, leaveEndHalf, leaveStartDate, leaveStartHalf, leaveStaffUserId]);

  useEffect(() => {
    if (!createdLeaveId && !shouldShowOptionalMcUpload(leaveType)) setSelectedMedicalCertificate(null);
  }, [createdLeaveId, leaveType]);

  useEffect(() => {
    setSavedPayslipPeriodId((current) => current && payPeriods.some((period) => period.id === current) ? current : payPeriods[0]?.id);
  }, [payPeriods]);

  useEffect(() => {
    if (selectedPayslipId && !payslips.some((slip) => slip.id === selectedPayslipId)) setSelectedPayslipId(undefined);
  }, [payslips, selectedPayslipId]);

  useEffect(() => {
    const timer = window.setInterval(() => setClockNow(new Date()), 1000);
    return () => window.clearInterval(timer);
  }, []);

  useEffect(() => {
    if (!previewGeneratePeriodId) return;
    previewRequestRef.current += 1;
    setPreviewGeneratePeriodId(undefined);
    setPayrollPreview([]);
    setPreviewSelections({});
    setPreviewError("");
    setPreviewBusy(false);
  }, [payslips, payrollProfiles, attendance, leaveRequests]);

  const finishCheckIn = async (qr: boolean, reason?: string) => {
    if (qr && attendanceQrToken) { await onRedeemQr({ token: attendanceQrToken, action: "CheckIn", reason }); onClearAttendanceQrToken(); }
    else await onCheckIn({ reason });
  };
  const clockIn = async (qr = false) => {
    setClockBusy(true); setClockError("");
    try {
      const preview = await getHrCheckInPreview();
      if (preview.isLate) { lateForm.resetFields(); setLateAction({ qr }); return; }
      await finishCheckIn(qr);
    } catch (error) { setClockError(humanizeApiError(error)); } finally { setClockBusy(false); }
  };
  const finishClock = async (qr: boolean, input: HrCheckOutInput = {}) => {
    if (qr && attendanceQrToken) { await onRedeemQr({ token: attendanceQrToken, action: "CheckOut", ...input }); onClearAttendanceQrToken(); }
    else await onCheckOut(input);
  };
  const clockOut = async (qr = false) => {
    if (qr && qrAction === "CheckIn") { await clockIn(true); return; }
    setClockBusy(true); setClockError("");
    try {
      const preview = await getHrCheckOutPreview();
      if (preview.isEarly) { earlyForm.resetFields(); setEarlyAction({ qr, scheduledEndAt: preview.scheduledEndAt }); return; }
      await finishClock(qr);
    } catch (error) { setClockError(humanizeApiError(error)); } finally { setClockBusy(false); }
  };
  const closePayrollPreview = () => {
    previewRequestRef.current += 1;
    setPreviewGeneratePeriodId(undefined); setPayrollPreview([]); setPreviewSelections({}); setLoanReviewCandidates([]); setLoanReviewInputs({}); setLoanReviewError(""); setPreviewError(""); setPreviewBusy(false);
  };
  const selectPayslipPeriod = (periodId?: string, draftMonth?: dayjs.Dayjs) => {
    closePayrollPreview();
    if (periodId) setSavedPayslipPeriodId(periodId);
    setDraftPayMonth(draftMonth);
    setSelectedPayslipId(undefined);
    setPayrollNotice("");
    setRecordPages((current) => ({ ...current, payslips: 1 }));
  };
  const selectPayrollMonth = (month: dayjs.Dayjs) => {
    const { startDate, endDate } = payPeriodDefaults(month);
    const saved = payPeriods.find(period => period.startDate === startDate.format("YYYY-MM-DD") && period.endDate === endDate.format("YYYY-MM-DD"));
    selectPayslipPeriod(saved?.id, saved ? undefined : month);
  };
  const loadPayrollPreview = async (recalculateStaffId?: string, periodId = selectedPayslipPeriodId) => {
    if (!isHrManager || !periodId) return;
    const requestId = ++previewRequestRef.current;
    setPreviewRecalculateStaffId(recalculateStaffId);
    setPreviewBusy(true); setPreviewError(""); setLoanReviewError(""); setPayrollNotice(""); setPayrollPreview([]); setPreviewSelections({}); setLoanReviewCandidates([]); setLoanReviewInputs({}); setPreviewReviewing(Boolean(recalculateStaffId)); setPreviewGeneratePeriodId(periodId);
    try {
      const [candidates, reviewCandidates] = await Promise.all([
        previewHrPayslips(periodId),
        isBossAdmin ? getHrLoanReviewCandidates(periodId) : Promise.resolve([] as HrLoanReviewCandidate[])
      ]);
      if (previewRequestRef.current !== requestId) return;
      setLoanReviewCandidates(reviewCandidates);
      setLoanReviewInputs(Object.fromEntries(reviewCandidates.map(candidate => [candidate.loanId, {
        approve: candidate.status !== "Rejected",
        amount: candidate.amount || 100,
        staffUserId: candidate.staffUserId,
        comment: candidate.status === "Rejected" ? "Excluded from this payslip." : "Reviewed before payslip generation."
      }])));
      if (recalculateStaffId) {
        const candidate = candidates.find(item => item.staffUserId === recalculateStaffId);
        if (!candidate || candidate.action !== "Recalculate" || !candidate.previewToken) {
          if (candidate) { setPayrollPreview([candidate]); setPreviewReviewing(false); }
          else setPreviewError("This payslip cannot be recalculated. Refresh the list. / 此薪资单无法重新计算，请刷新列表。");
          return;
        }
        setPayrollPreview([candidate]); setPreviewSelections({ [candidate.staffUserId]: "Recalculate" });
      } else setPayrollPreview(candidates.filter(candidate => !candidate.existingPayslip));
    } catch (error) {
      if (previewRequestRef.current === requestId) setPreviewError(humanizeApiError(error));
    } finally {
      if (previewRequestRef.current === requestId) setPreviewBusy(false);
    }
  };
  const canRecalculatePayslip = (slip: HrPayslip) => {
    if (!isHrManager) return false;
    if (slip.status === "Draft") return true;
    const period = payPeriods.find(item => item.id === slip.payPeriodId);
    return slip.status === "Generated" && Boolean(period && (period.endDate >= today || malaysiaDate(new Date(slip.generatedAt)) <= period.endDate));
  };

  const reviewAndGeneratePayslips = async () => {
    if (!previewGeneratePeriodId || preparingPayslips) return;
    const selectedStaffIds = new Set(Object.keys(previewSelections));
    const selectedReviewCandidates = loanReviewCandidates.filter(candidate => selectedStaffIds.has(candidate.staffUserId) || candidate.uploaders.some(uploader => selectedStaffIds.has(uploader.staffUserId)));
    const unresolved = selectedReviewCandidates.filter(candidate => candidate.status !== "Approved" && candidate.status !== "Rejected");
    const invalid = unresolved.find(candidate => {
      const input = loanReviewInputs[candidate.loanId];
      const staffUserId = input?.staffUserId || candidate.uploaders.find(uploader => selectedStaffIds.has(uploader.staffUserId))?.staffUserId || "";
      return !staffUserId || !input?.comment.trim() || input.amount < 0 || input.amount > 10000;
    });
    if (invalid) {
      setLoanReviewError(`Complete the Boss review for ${invalid.plate} before generating payslips. / 生成薪资单前请完成 ${invalid.plate} 的老板审核。`);
      return;
    }
    setPreparingPayslips(true);
    setPreviewError("");
    setLoanReviewError("");
    const refreshPreview = async () => {
      const refreshed = await previewHrPayslips(previewGeneratePeriodId);
      setPayrollPreview(Object.values(previewSelections).includes("Recalculate")
        ? refreshed.filter(candidate => selectedStaffIds.has(candidate.staffUserId))
        : refreshed.filter(candidate => !candidate.existingPayslip));
      return payrollSelectionsFromPreview(refreshed, previewSelections);
    };
    let submitted = false;
    try {
      // Refresh first so a retry after a partial failure skips decisions that were already saved.
      const latestCandidates = isBossAdmin ? await getHrLoanReviewCandidates(previewGeneratePeriodId) : [];
      const latestByLoan = new Map(latestCandidates.map(candidate => [candidate.loanId, candidate]));
      setLoanReviewCandidates(latestCandidates);
      const reviewedCaseStaff = new Set<string>();
      for (const candidate of selectedReviewCandidates) {
        const latest = latestByLoan.get(candidate.loanId) ?? candidate;
        if (latest.status === "Approved" || latest.status === "Rejected") continue;
        const input = loanReviewInputs[candidate.loanId];
        const staffUserId = input.staffUserId || latest.uploaders.find(uploader => selectedStaffIds.has(uploader.staffUserId))?.staffUserId || "";
        await reviewHrLoanCandidate(candidate.loanId, {
          payPeriodId: previewGeneratePeriodId,
          approve: input.approve,
          comment: input.comment.trim(),
          ...(input.approve ? { amount: input.amount } : { amount: 0 }),
          staffUserId
        });
        reviewedCaseStaff.add(staffUserId);
        latest.uploaders.forEach(uploader => reviewedCaseStaff.add(uploader.staffUserId));
        const staffName = latest.uploaders.find(uploader => uploader.staffUserId === staffUserId)?.staffName ?? latest.staffName;
        setLoanReviewCandidates(current => current.map(item => item.loanId === candidate.loanId
          ? { ...item, status: input.approve ? "Approved" : "Rejected", staffUserId, staffName, amount: input.approve ? input.amount : 0 }
          : item));
      }

      const selections = await refreshPreview();
      if (!selections.length || selections.length !== selectedStaffIds.size) {
        throw new Error("Payroll changed after review. Refresh the preview and review the changes before confirming. / 审核后薪资资料已改变，请刷新预览并重新核对。");
      }
      const reviewed = new Map(payrollPreview.map(candidate => [candidate.staffUserId, candidate]));
      if (selections.some(selection => {
        const previous = reviewed.get(selection.staffUserId);
        const newlyCleared = !previous?.previewToken && previous?.blockingReason?.includes("special loan") && reviewedCaseStaff.has(selection.staffUserId);
        return !newlyCleared && previous?.previewToken !== selection.previewToken;
      })) {
        setLoanReviewError("Payroll changed. Review the updated figures below, then confirm. / 薪资资料已更新，请核对以下金额后确认。");
        return;
      }
      submitted = true;
      await onGeneratePayslips(previewGeneratePeriodId, selections);
      closePayrollPreview();
    } catch (error) {
      const message = error instanceof Error && error.message ? error.message : humanizeApiError(error);
      setLoanReviewError(`${message} The review remains open so you can retry safely. / 审核窗口仍会保留，方便安全重试。`);
      if (submitted) {
        try { await refreshPreview(); } catch { /* The next confirmation checks the displayed token again. */ }
      }
    } finally {
      setPreparingPayslips(false);
    }
  };
  const selectedLoanReviewCandidates = loanReviewCandidates.filter(candidate => previewSelections[candidate.staffUserId] || candidate.uploaders.some(uploader => previewSelections[uploader.staffUserId]));

  const updateRecordFilter = (list: HrRecordListKey, key: keyof HrRecordFilters, value?: string) => {
    setRecordFilters((current) => ({
      ...current,
      [list]: withHrRecordFilterValue(current[list], key, value)
    }));
    setRecordPages((current) => ({ ...current, [list]: 1 }));
  };
  const clearRecordFilters = (list: HrRecordListKey) => {
    setRecordFilters((current) => ({ ...current, [list]: {} }));
    setRecordPages((current) => ({ ...current, [list]: 1 }));
  };
  const setRecordPage = (list: HrRecordListKey, page: number) => {
    setRecordPages((current) => ({ ...current, [list]: page }));
  };
  const recordNativeSearch = (
    list: HrRecordListKey,
    keywordFields: Array<{ name: string; label: string }>,
    statusOptions?: Array<{ value: string; label: string }>
  ) => ({
    fields: [
      ...keywordFields,
      ...(statusOptions ? [{ name: "status", label: "Status / 状态", placeholder: "All statuses / 全部状态", options: statusOptions }] : [])
    ],
    values: { status: recordFilters[list].status },
    onSubmit: (values: Record<string, unknown>) => {
      setRecordFilters((current) => ({
        ...current,
        [list]: {
          keyword: operationsKeywordFromFields(values, keywordFields.map((field) => field.name)) || undefined,
          status: values.status ? String(values.status) : undefined
        }
      }));
      setRecordPages((current) => ({ ...current, [list]: 1 }));
    },
    onReset: () => clearRecordFilters(list)
  });
  const changeTab = (tab: string) => {
    setActiveTab(tab);
    setRecordPages(initialHrRecordPages);
  };
  const runDecision = async (actionKey: string, action: () => Promise<void>) => {
    if (decisionSubmittingRef.current) return;

    decisionSubmittingRef.current = true;
    setDecisionSubmitting(actionKey);
    setDecisionError(null);
    try {
      await submitHrDecision(action, setDecisionError);
    } finally {
      decisionSubmittingRef.current = false;
      setDecisionSubmitting(null);
    }
  };
  const leaveDecisionButtons = (record: HrLeaveRequest, compact = false) => {
    const approveAction = `leave:${record.id}:Approved`;
    const rejectAction = `leave:${record.id}:Rejected`;
    const approveButton = <Button size={compact ? "small" : undefined} type="primary" loading={decisionSubmitting === approveAction} disabled={Boolean(decisionSubmitting)}>Approve / 批准</Button>;
    return <>
      {record.type === "MedicalLeave" && !record.medicalCertificateDocumentId ? <Popconfirm title="Approve without MC? / 无病假单仍批准？" description="Annual leave will cover the full request if sufficient at approval; otherwise the full request is unpaid leave. / 批准时年假足够则全额扣年假，否则全额按无薪假处理。" onConfirm={() => runDecision(approveAction, () => onDecideLeave(record.id, "Approved"))}>{approveButton}</Popconfirm> : <Button size={compact ? "small" : undefined} type="primary" loading={decisionSubmitting === approveAction} disabled={Boolean(decisionSubmitting)} onClick={() => { void runDecision(approveAction, () => onDecideLeave(record.id, "Approved")); }}>Approve / 批准</Button>}
      <Button size={compact ? "small" : undefined} danger loading={decisionSubmitting === rejectAction} disabled={Boolean(decisionSubmitting)} onClick={() => { void runDecision(rejectAction, () => onDecideLeave(record.id, "Rejected")); }}>Reject / 拒绝</Button>
    </>;
  };
  const businessTripDecisionButtons = (trip: HrBusinessTrip, compact = false) => {
    const approveAction = `businessTrip:${trip.id}:Approved`;
    const rejectAction = `businessTrip:${trip.id}:Rejected`;
    return <>
      <Button size={compact ? "small" : undefined} type="primary" loading={decisionSubmitting === approveAction} disabled={Boolean(decisionSubmitting)} onClick={() => { void runDecision(approveAction, () => onDecideBusinessTrip(trip.id, "Approved")); }}>Approve / 批准</Button>
      <Button size={compact ? "small" : undefined} danger loading={decisionSubmitting === rejectAction} disabled={Boolean(decisionSubmitting)} onClick={() => { void runDecision(rejectAction, () => onDecideBusinessTrip(trip.id, "Rejected")); }}>Reject / 拒绝</Button>
    </>;
  };
  const businessTripCancellationButton = (trip: HrBusinessTrip, compact = false) => {
    const cancelAction = `businessTrip:${trip.id}:Cancelled`;
    return (
      <Popconfirm
        title="Cancel outstation request? / 取消外勤申请？"
        description="This request will be marked cancelled. / 此申请将标记为已取消。"
        okText="Cancel request / 确认取消"
        cancelText="Keep / 保留"
        onConfirm={() => { void runDecision(cancelAction, () => onCancelBusinessTrip(trip.id)); }}
      >
        <Button size={compact ? "small" : undefined} loading={decisionSubmitting === cancelAction} disabled={Boolean(decisionSubmitting)}>Cancel / 取消</Button>
      </Popconfirm>
    );
  };

  const attendanceColumns: ColumnsType<HrAttendanceRecord> = [
    { title: "Staff / 员工", dataIndex: "staffUserId", render: (id: string, record) => <Button type="link" className="hrStaffNameAction" onClick={() => setSelectedPunch(record)}>{staffName(id, visibleStaff)}</Button> },
    { title: "Date / 日期", dataIndex: "attendanceDate" },
    { title: "Status / 状态", dataIndex: "status", render: (status: HrAttendanceRecord["status"]) => <Tag color={attendanceStatusColor(status)}>{attendanceStatusLabel(status)}</Tag> },
    { title: "In / 上班", dataIndex: "checkInAt", render: formatDateTime },
    { title: "Out / 下班", dataIndex: "checkOutAt", render: formatDateTime },
    { title: "Method / 方式", render: (_, record) => record.officeNetworkLabel ? <Tag color="blue">Office IP: {record.officeNetworkLabel}</Tag> : attendanceVerificationMethodLabel(record.verificationMethod) }
  ];

  const leaveColumns: ColumnsType<HrLeaveRequest> = [
    { title: "Staff / 员工", dataIndex: "staffUserId", render: (id: string) => staffName(id, visibleStaff) },
    { title: "Type / 类型", dataIndex: "type", render: (type: HrLeaveType) => <Tag>{leaveTypeLabel(type)}</Tag> },
    { title: "Dates / 日期", render: (_, record) => leaveDateRangeLabel(record) },
    { title: "Days / 天数", dataIndex: "days" },
    { title: "Status / 状态", dataIndex: "status", render: (status: HrLeaveStatus) => <Tag color={leaveStatusColor(status)}>{leaveStatusLabel(status)}</Tag> },
    { title: "Reason / 原因", dataIndex: "reason", render: (value?: string) => value || "-" },
    {
      title: "MC",
      render: (_, record) => (
        <Space className="tableActionGroup" wrap size={6}>
          {record.medicalCertificateDocumentId ? <DocumentPreviewButton
            fileName="Medical certificate / 病假单"
            downloadUrl={mcContentUrl(record.id)}
            loadContent={() => getHrMedicalCertificateContent(record.id)}
            previewLabel="Preview MC"
            downloadLabel="Download MC"
          /> : record.type === "MedicalLeave" ? <Tag color="red">MC Missing / 缺少</Tag> : <Tag>Not required / 不需要</Tag>}
          <Upload beforeUpload={(file) => { void onUploadMc(record.id, file); return false; }} showUploadList={false}>
            <Button icon={<UploadOutlined />} disabled={record.type !== "MedicalLeave"} />
          </Upload>
        </Space>
      )
    },
    {
      title: "Action / 操作",
      fixed: "right",
      width: 220,
      render: (_, record) => record.status === "Pending" ? (
        <Space className="tableActionGroup" wrap size={6}>
          {isHrManager && leaveDecisionButtons(record)}
        </Space>
      ) : record.decisionNotes || "-"
    }
  ];

  const balanceColumns: ColumnsType<HrLeaveBalance> = [
    { title: "Staff / 员工", dataIndex: "staffUserId", render: (id: string) => staffName(id, visibleStaff) },
    { title: "Role / 角色", dataIndex: "staffUserId", render: (id: string) => roleLabel(staffPrimaryRole(id, visibleStaff)) },
    { title: "Default / 默认", dataIndex: "staffUserId", render: (id: string) => defaultLeaveLabel(staffPrimaryRole(id, visibleStaff), leavePolicies) },
    { title: shortformLabel("Current AL", "Remaining annual leave / 剩余年假"), dataIndex: "annualLeaveDays" },
    { title: shortformLabel("Current MC", "Remaining medical leave / 剩余病假"), dataIndex: "medicalLeaveDays" },
    { title: "Notes / 备注", dataIndex: "notes", render: (value?: string) => value || "-" }
  ];

  const policyColumns: ProColumns<HrLeavePolicy>[] = [
    { title: "Role / 角色", dataIndex: "role", editable: false, render: (_, policy) => roleLabel(policy.role) },
    { title: "Annual Leave / 年假", dataIndex: "annualLeaveDays", valueType: "digit", fieldProps: { min: 0, step: 0.5 } },
    { title: "MC entitlement / 病假", dataIndex: "medicalLeaveDays", valueType: "digit", fieldProps: { min: 0, step: 0.5 } },
    { title: "Notes / 备注", dataIndex: "notes", valueType: "text", render: (_, policy) => policy.notes || "-", fieldProps: { placeholder: "Optional notes" } }
  ];

  const adjustmentColumns: ColumnsType<HrLeaveAdjustment> = [
    { title: "Date / 日期", dataIndex: "createdAt", render: formatDateTime },
    { title: "Staff / 员工", dataIndex: "staffUserId", render: (id: string) => staffName(id, visibleStaff) },
    { title: "Type / 类型", dataIndex: "type", render: leaveAdjustmentTypeLabel },
    { title: "Action / 操作", dataIndex: "direction", render: leaveAdjustmentDirectionLabel },
    { title: "Days / 天数", dataIndex: "days" },
    { title: "After / 调整后", render: (_, record) => `AL ${record.annualLeaveAfter} / MC ${record.medicalLeaveAfter}` },
    { title: "Reason / 原因", dataIndex: "reason" },
    { title: "By / 操作者", dataIndex: "adjustedBy", render: (value: string) => staffName(value, visibleStaff) }
  ];

  const payslipColumns: ColumnsType<HrPayslip> = [
    { title: "Staff / 员工", dataIndex: "staffUserId", render: (id: string, record: HrPayslip) => record.staffName || staffName(id, visibleStaff) },
    { title: "Status / 状态", dataIndex: "status", render: (status: HrPayslip["status"]) => <Tag>{payslipStatusLabel(status)}</Tag> },
    { title: "Type / 类型", dataIndex: "employmentType", render: employmentTypeLabel },
    { title: "Gross / 应发", dataIndex: "grossPay", render: money },
    { title: "Pay amount / 薪资金额", dataIndex: "netPay", render: (value: number, record) => <Space direction="vertical" size={0}><Typography.Text strong>{money(value)}</Typography.Text><Typography.Text type={hasCompleteStatutory(record) ? "secondary" : "warning"}>{payrollAmountLabel(record)}</Typography.Text></Space> },
    { title: "Action / 操作", fixed: "right", render: (_, record) => <Space className="tableActionGroup" wrap>
      <Button size="small" onClick={() => setSelectedPayslipId(record.id)}>Details / 详情</Button>
      {canRecalculatePayslip(record) && <Button size="small" disabled={previewBusy || preparingPayslips} onClick={() => void loadPayrollPreview(record.staffUserId)}>Recalculate / 重新计算</Button>}
    </Space> }
  ];

  const payrollProfileColumns: ColumnsType<HrPayrollProfile> = [
    { title: "Staff / 员工", dataIndex: "staffUserId", render: (id: string, profile) => <>
        {staffName(id, visibleStaff)}
        <div className="hrAvailabilityMobileSummary">
          {profile.employmentType === "Hourly" ? "Hourly / 时薪" : "Monthly / 月薪"}
          <strong>{money(profile.employmentType === "Hourly" ? profile.hourlyRate : profile.monthlyBaseSalary)}</strong>
        </div>
      </> },
    { title: "Type / 类型", dataIndex: "employmentType", responsive: ["sm"], render: (type: HrPayrollProfile["employmentType"]) => type === "Hourly" ? <Tag color="purple">Hourly / 时薪</Tag> : <Tag color="blue">Monthly / 月薪</Tag> },
    { title: "Base / 底薪", dataIndex: "monthlyBaseSalary", responsive: ["sm"], render: money },
    { title: "Hourly rate / 时薪", dataIndex: "hourlyRate", responsive: ["sm"], render: money },
    { title: "Action / 操作", fixed: "right", render: (_, profile) => <Button size="small" onClick={() => { setEditingProfile(profile); setEntry("profile"); }}>Edit / 编辑</Button> }
  ];

  const attendanceStatusOptions = ["Present", "Late", "HalfDay", "Absent"].map((value) => ({ value, label: attendanceStatusLabel(value as HrAttendanceRecord["status"]) }));
  const businessTripStatusOptions = ["Pending", "Approved", "Rejected", "Cancelled"].map((value) => ({ value, label: businessTripStatusLabel(value as HrBusinessTripStatus) }));
  const leaveStatusOptions = ["Pending", "Approved", "Rejected", "Cancelled"].map((value) => ({ value, label: leaveStatusLabel(value as HrLeaveStatus) }));
  const payslipStatusOptions = ["Draft", "Generated", "PendingFinance", "PendingBoss", "Published"].map((value) => ({ value, label: payslipStatusLabel(value as HrPayslip["status"]) }));
  const filteredAttendance = filterHrRecords(
    newestRecordsFirst(attendance, record => record.attendanceDate),
    recordFilters.attendance,
    (record) => [staffName(record.staffUserId, visibleStaff), record.attendanceDate, attendanceStatusLabel(record.status), record.notes, formatDateTime(record.checkInAt), formatDateTime(record.checkOutAt)].filter(Boolean).join(" "),
    (record) => record.status
  );
  const filteredBusinessTrips = filterHrRecords(
    newestRecordsFirst(businessTrips, record => record.requestedAt),
    recordFilters.businessTrips,
    (trip) => businessTripSearchText(trip, staffName(trip.staffUserId, visibleStaff)),
    (trip) => trip.status
  );
  const filteredLeaveRequests = filterHrRecords(
    newestRecordsFirst(leaveRequests, record => record.createdAt),
    recordFilters.leave,
    (record) => [staffName(record.staffUserId, visibleStaff), leaveTypeLabel(record.type), leaveStatusLabel(record.status), record.startDate, record.endDate, record.reason].filter(Boolean).join(" "),
    (record) => record.status
  );
  const filteredLeaveBalances = filterHrRecords(
    leaveBalances,
    recordFilters.balances,
    (record) => [staffName(record.staffUserId, visibleStaff), roleLabel(staffPrimaryRole(record.staffUserId, visibleStaff)), defaultLeaveLabel(staffPrimaryRole(record.staffUserId, visibleStaff), leavePolicies), record.annualLeaveDays, record.medicalLeaveDays, record.notes].filter(Boolean).join(" ")
  );
  const filteredLeaveAdjustments = filterHrRecords(
    newestRecordsFirst(leaveAdjustments, record => record.createdAt),
    recordFilters.adjustments,
    (record) => [formatDateTime(record.createdAt), staffName(record.staffUserId, visibleStaff), leaveAdjustmentTypeLabel(record.type), leaveAdjustmentDirectionLabel(record.direction), record.days, record.annualLeaveAfter, record.medicalLeaveAfter, record.reason, staffName(record.adjustedBy, visibleStaff)].filter(Boolean).join(" ")
  );
  const payslipsForPeriod = selectedPayslipPeriodId ? payslips.filter((record) => record.payPeriodId === selectedPayslipPeriodId) : [];
  const filteredPayslips = filterHrRecords(
    newestRecordsFirst(payslipsForPeriod, record => record.generatedAt),
    recordFilters.payslips,
    (record) => [record.staffName || staffName(record.staffUserId, visibleStaff), payslipStatusLabel(record.status), record.netPay].filter(Boolean).join(" "),
    (record) => record.status
  );
  const attendancePage = paginateHrRecords(filteredAttendance, recordPages.attendance, recordPageSize);
  const businessTripPage = paginateHrRecords(filteredBusinessTrips, recordPages.businessTrips, recordPageSize);
  const leavePage = paginateHrRecords(filteredLeaveRequests, recordPages.leave, recordPageSize);
  const balancePage = paginateHrRecords(filteredLeaveBalances, recordPages.balances, recordPageSize);
  const adjustmentPage = paginateHrRecords(filteredLeaveAdjustments, recordPages.adjustments, recordPageSize);
  const payslipPage = paginateHrRecords(filteredPayslips, recordPages.payslips, recordPageSize);
  const attendanceEmptyText = hrRecordEmptyText(attendance.length, filteredAttendance.length, "No attendance records yet / 暂无打卡记录", "No attendance records match the current filters / 没有符合筛选条件的打卡记录");
  const businessTripEmptyText = hrRecordEmptyText(businessTrips.length, filteredBusinessTrips.length, "No outstation requests yet / 暂无外勤申请", "No outstation requests match the current filters / 没有符合筛选条件的外勤申请");
  const leaveEmptyText = hrRecordEmptyText(leaveRequests.length, filteredLeaveRequests.length, "No leave requests yet / 暂无请假记录", "No leave requests match the current filters / 没有符合筛选条件的请假记录");
  const balanceEmptyText = hrRecordEmptyText(leaveBalances.length, filteredLeaveBalances.length, "No leave balances yet / 暂无假期余额", "No leave balances match the current filters / 没有符合筛选条件的假期余额");
  const adjustmentEmptyText = hrRecordEmptyText(leaveAdjustments.length, filteredLeaveAdjustments.length, "No leave adjustments yet / 暂无假期调整记录", "No leave adjustments match the current filters / 没有符合筛选条件的假期调整记录");
  const [exportingPayroll, setExportingPayroll] = useState(false);
  const downloadPayroll = async () => {
    const period = payPeriods.find(item => item.id === selectedPayslipPeriodId);
    if (!isHrManager || !period || exportingPayroll) return;
    setExportingPayroll(true);
    setPayrollNotice("");
    try {
      const { downloadWorkbook, exportAttendanceReview } = await import("./attendanceReviewExport");
      const end = period.endDate < today ? period.endDate : today;
      const [dashboard, candidates] = await Promise.all([
        period.startDate <= end ? getHrAttendanceDashboard(period.startDate, end) : Promise.resolve({ days: [] }),
        previewHrPayslips(period.id)
      ]);
      const rows = staffAttendanceReview(dashboard.days, visibleStaff);
      const blob = await exportAttendanceReview(rows, period.startDate, period.endDate, payslipsForPeriod, candidates);
      downloadWorkbook(blob, `payroll-${period.startDate}-to-${period.endDate}.xlsx`);
    } catch (error) {
      setPayrollNotice(humanizeApiError(error, "Payroll export failed. Please retry."));
    } finally {
      setExportingPayroll(false);
    }
  };
  const payslipEmptyText = hrRecordEmptyText(payslipsForPeriod.length, filteredPayslips.length, "No payslips for this month / 此月份暂无薪资单", "No payslips match the current filters / 没有符合筛选条件的薪资单");
  const attendanceNetworkColumns: ColumnsType<HrAttendanceNetwork> = [
    { title: "Label / 标签", dataIndex: "label" },
    { title: "CIDR range / 网段", dataIndex: "cidr" },
    { title: "Status / 状态", dataIndex: "isActive", render: (active: boolean) => <Tag color={active ? "green" : "default"}>{active ? "Active / 启用" : "Disabled / 停用"}</Tag> },
    {
      title: "Action / 操作",
      fixed: "right",
      render: (_, network) => <Button size="small" disabled={!network.isActive} onClick={() => void onSaveAttendanceNetwork({ ...network, isActive: false })}>Disable / 停用</Button>
    }
  ];
  const tabLabel = (label: string, count: number) => <span className="tabLabelWithCount">{label}<Tag>{count}</Tag></span>;

  const attendanceMobileCards = (
    <div className="mobileRecordList">
      {filteredAttendance.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={attendanceEmptyText} />}
      {attendancePage.items.map((record) => (
        <article className="mobileRecordCard" key={record.id}>
          <div className="mobileRecordHeader">
            <div>
              <Typography.Text className="mobileRecordEyebrow">Attendance / 打卡</Typography.Text>
              <Button className="hrStaffNameAction" type="link" onClick={() => setSelectedPunch(record)}>{staffName(record.staffUserId, visibleStaff)}</Button>
            </div>
            <Tag color={attendanceStatusColor(record.status)}>{attendanceStatusLabel(record.status)}</Tag>
          </div>
          <div className="mobileRecordGrid">
            <div><span>Date / 日期</span><strong>{record.attendanceDate}</strong></div>
            <div><span>In / 上班</span><strong>{formatDateTime(record.checkInAt)}</strong></div>
            <div><span>Out / 下班</span><strong>{formatDateTime(record.checkOutAt)}</strong></div>
          </div>
        </article>
      ))}
      {filteredAttendance.length > 0 && <Pagination current={attendancePage.current} pageSize={recordPageSize} total={filteredAttendance.length} showSizeChanger pageSizeOptions={[10, 20, 30]} onChange={(page, size) => { setRecordPage("attendance", page); setRecordPageSize(size); }} />}
    </div>
  );

  const businessTripMobileCards = (
    <div className="mobileRecordList">
      {filteredBusinessTrips.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={businessTripEmptyText} />}
      {businessTripPage.items.map((trip) => (
        <article className="mobileRecordCard" key={trip.id}>
          <div className="mobileRecordHeader">
            <div>
              <Typography.Text className="mobileRecordEyebrow">Outstation Request / 外勤申请</Typography.Text>
              <Typography.Title level={5}>{staffName(trip.staffUserId, visibleStaff)}</Typography.Title>
            </div>
            <Tag color={businessTripStatusColor(trip.status)}>{businessTripStatusLabel(trip.status)}</Tag>
          </div>
          <div className="mobileRecordGrid">
            <div><span>Start / 开始</span><strong>{trip.startDate}</strong></div>
            <div><span>End / 结束</span><strong>{trip.endDate}</strong></div>
            <div><span>Location / 地点</span><strong>{trip.location}</strong></div>
          </div>
          <div className="mobileRecordSection">
            <Typography.Text className="mobileRecordLabel">Purpose / 目的</Typography.Text>
            <div className="mobileRecordTextBlock"><span>{trip.purpose}</span></div>
          </div>
          <div className="mobileRecordFooter hrMobileActions">
            {trip.isUrgentException && <Tag color="red">Urgent / 紧急</Tag>}
            {trip.status === "Pending" && businessTripDecisionButtons(trip, true)}
            {canCancelBusinessTrip(trip, cancellationBusinessDate) && businessTripCancellationButton(trip, true)}
            {trip.status !== "Pending" && trip.decisionNotes && <Typography.Text type="secondary">{trip.decisionNotes}</Typography.Text>}
            {!canCancelBusinessTrip(trip, cancellationBusinessDate) && <Typography.Text type="secondary">{businessTripCancellationMessage(trip, cancellationBusinessDate)}</Typography.Text>}
          </div>
        </article>
      ))}
      {filteredBusinessTrips.length > 0 && <Pagination current={businessTripPage.current} pageSize={recordPageSize} total={filteredBusinessTrips.length} showSizeChanger pageSizeOptions={[10, 20, 30]} onChange={(page, size) => { setRecordPage("businessTrips", page); setRecordPageSize(size); }} />}
    </div>
  );

  const leaveMobileCards = (
    <div className="mobileRecordList">
      {filteredLeaveRequests.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={leaveEmptyText} />}
      {leavePage.items.map((record) => (
        <article className="mobileRecordCard" key={record.id}>
          <div className="mobileRecordHeader">
            <div>
              <Typography.Text className="mobileRecordEyebrow">{shortformLabel("Leave / MC", "Leave and medical certificate")}</Typography.Text>
              <Typography.Title level={5}>{staffName(record.staffUserId, visibleStaff)}</Typography.Title>
            </div>
            <Tag color={leaveStatusColor(record.status)}>{leaveStatusLabel(record.status)}</Tag>
          </div>
          <div className="mobileRecordGrid">
            <div><span>Type / 类型</span><strong>{leaveTypeLabel(record.type)}</strong></div>
            <div><span>Days / 天数</span><strong>{record.days}</strong></div>
            <div><span>Dates / 日期</span><strong>{leaveDateRangeLabel(record)}</strong></div>
          </div>
          <div className="mobileRecordSection">
            <Typography.Text className="mobileRecordLabel">Reason / 原因</Typography.Text>
            <div className="mobileRecordTextBlock"><span>{record.reason || "-"}</span></div>
          </div>
          {record.decisionNotes && <Typography.Text type="secondary">{record.decisionNotes}</Typography.Text>}
          <div className="mobileRecordFooter hrMobileActions">
            {record.medicalCertificateDocumentId ? <DocumentPreviewButton
              fileName="Medical certificate / 病假单"
              downloadUrl={mcContentUrl(record.id)}
              loadContent={() => getHrMedicalCertificateContent(record.id)}
              previewLabel="Preview MC"
              downloadLabel="Download MC"
            /> : <Tooltip title="Medical certificate / 病假单"><Tag color={record.type === "MedicalLeave" ? "red" : undefined}>MC: {record.type === "MedicalLeave" ? "Missing / 缺少" : "Not required / 不需要"}</Tag></Tooltip>}
            <Upload beforeUpload={(file) => { void onUploadMc(record.id, file); return false; }} showUploadList={false}>
              <Tooltip title="Upload medical certificate / 上传病假单">
                <Button size="small" icon={<UploadOutlined />} disabled={record.type !== "MedicalLeave"}>Upload MC / 上传MC</Button>
              </Tooltip>
            </Upload>
            {isHrManager && record.status === "Pending" && (
              <>
                {leaveDecisionButtons(record, true)}
              </>
            )}
          </div>
        </article>
      ))}
      {filteredLeaveRequests.length > 0 && <Pagination current={leavePage.current} pageSize={recordPageSize} total={filteredLeaveRequests.length} showSizeChanger pageSizeOptions={[10, 20, 30]} onChange={(page, size) => { setRecordPage("leave", page); setRecordPageSize(size); }} />}
    </div>
  );

  const balanceMobileCards = (
    <div className="mobileRecordList">
      {filteredLeaveBalances.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={balanceEmptyText} />}
      {balancePage.items.map((record) => (
        <article className="mobileRecordCard" key={record.id}>
          <div className="mobileRecordHeader">
            <div>
              <Typography.Text className="mobileRecordEyebrow">{shortformLabel("AL/MC Balance", "Annual leave and medical leave balance")}</Typography.Text>
              <Typography.Title level={5}>{staffName(record.staffUserId, visibleStaff)}</Typography.Title>
            </div>
            <Tag>{record.annualLeaveDays + record.medicalLeaveDays} days / 天</Tag>
          </div>
          <div className="mobileRecordGrid">
            <div><span>Annual Leave / 年假</span><strong>{record.annualLeaveDays}</strong></div>
            <div><span>Medical Leave / 病假</span><strong>{record.medicalLeaveDays}</strong></div>
          </div>
          <div className="mobileRecordSection">
            <Typography.Text className="mobileRecordLabel">Notes / 备注</Typography.Text>
            <div className="mobileRecordTextBlock"><span>{record.notes || "-"}</span></div>
          </div>
        </article>
      ))}
      {filteredLeaveBalances.length > 0 && <Pagination current={balancePage.current} pageSize={recordPageSize} total={filteredLeaveBalances.length} showSizeChanger pageSizeOptions={[10, 20, 30]} onChange={(page, size) => { setRecordPage("balances", page); setRecordPageSize(size); }} />}
    </div>
  );

  const adjustmentMobileCards = (
    <div className="mobileRecordList">
      {filteredLeaveAdjustments.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={adjustmentEmptyText} />}
      {adjustmentPage.items.map((record) => (
        <article className="mobileRecordCard" key={record.id}>
          <div className="mobileRecordHeader">
            <div>
              <Typography.Text className="mobileRecordEyebrow">Leave Adjustment / 假期调整</Typography.Text>
              <Typography.Title level={5}>{staffName(record.staffUserId, visibleStaff)}</Typography.Title>
            </div>
            <Tag color={record.direction === "Increase" ? "green" : "orange"}>{leaveAdjustmentDirectionLabel(record.direction)}</Tag>
          </div>
          <div className="mobileRecordGrid">
            <div><span>Type / 类型</span><strong>{leaveAdjustmentTypeLabel(record.type)}</strong></div>
            <div><span>Days / 天数</span><strong>{record.days}</strong></div>
            <div><span>AL After / 年假调整后</span><strong>{record.annualLeaveAfter}</strong></div>
            <div><span>MC After / 病假调整后</span><strong>{record.medicalLeaveAfter}</strong></div>
          </div>
          <div className="mobileRecordSection">
            <Typography.Text className="mobileRecordLabel">Reason / 原因</Typography.Text>
            <div className="mobileRecordTextBlock"><span>{record.reason}</span></div>
          </div>
        </article>
      ))}
      {filteredLeaveAdjustments.length > 0 && <Pagination current={adjustmentPage.current} pageSize={recordPageSize} total={filteredLeaveAdjustments.length} showSizeChanger pageSizeOptions={[10, 20, 30]} onChange={(page, size) => { setRecordPage("adjustments", page); setRecordPageSize(size); }} />}
    </div>
  );

  const payslipMobileCards = (
    <div className="mobileRecordList">
      {filteredPayslips.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={payslipEmptyText} />}
      {payslipPage.items.map((record) => (
        <article className="mobileRecordCard" key={record.id}>
          <div className="mobileRecordHeader">
            <div><Typography.Text className="mobileRecordEyebrow">{payPeriodName(record.payPeriodId, payPeriods)}</Typography.Text><Typography.Title level={5}>{record.staffName || staffName(record.staffUserId, visibleStaff)}</Typography.Title></div>
            <Tag>{payslipStatusLabel(record.status)}</Tag>
          </div>
          <div className="mobileRecordGrid">
            <div><span>Type / 类型</span><strong>{record.employmentType === "Hourly" ? "Hourly / 时薪" : "Monthly / 月薪"}</strong></div>
            <div><span>Gross / 应发</span><strong>{money(record.grossPay)}</strong></div>
            <div><span>{payrollAmountLabel(record)}</span><strong>{money(record.netPay)}</strong></div>
            <div><span>Statutory / 法定金额</span><strong>{hasCompleteStatutory(record) ? "Recorded / 已填写" : "Incomplete / 未填齐"}</strong></div>
          </div>
          <div className="mobileRecordFooter"><Space className="tableActionGroup" wrap>
            <Button size="small" onClick={() => setSelectedPayslipId(record.id)}>Details / 详情</Button>
            {canRecalculatePayslip(record) && <Button size="small" disabled={previewBusy || preparingPayslips} onClick={() => void loadPayrollPreview(record.staffUserId)}>Recalculate / 重新计算</Button>}
          </Space></div>
        </article>
      ))}
      {filteredPayslips.length > 0 && <Pagination current={payslipPage.current} pageSize={recordPageSize} total={filteredPayslips.length} showSizeChanger pageSizeOptions={[10, 20, 30]} onChange={(page, size) => { setRecordPage("payslips", page); setRecordPageSize(size); }} />}
    </div>
  );

  const punchLog = (<>
    <HrRecordFilterControls
      filters={recordFilters.attendance}
      total={attendance.length}
      filtered={filteredAttendance.length}
      keywordPlaceholder="Search staff or date / 搜索员工或日期"
      statusOptions={attendanceStatusOptions}
      onKeywordChange={(value) => updateRecordFilter("attendance", "keyword", value)}
      onStatusChange={(value) => updateRecordFilter("attendance", "status", value)}
      onClear={() => clearRecordFilters("attendance")}
    />
    {attendanceMobileCards}
    <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={attendanceColumns} dataSource={filteredAttendance} nativeSearch={recordNativeSearch("attendance", [{ name: "staff", label: "Staff / 员工" }, { name: "date", label: "Date / 日期" }], attendanceStatusOptions)} pagination={{ ...tablePagination(recordPageSize), current: attendancePage.current, onChange: (page, size) => { setRecordPage("attendance", page); setRecordPageSize(size); } }} scroll={{ x: "max-content" }} locale={{ emptyText: attendanceEmptyText }} />
  </>);

  const personalPunch = (
      <section aria-label="Today Attendance / 今日打卡" className="hrTodayAttendance">
        <div className="attendancePunchCard">
          <div className="attendancePunchStatus">
            <Typography.Title level={4}>{attendanceActionText}</Typography.Title>
            {openSession && <Typography.Text>Checked in / 上班时间: {malaysiaTime(openSession.checkInAt)}</Typography.Text>}
            <div className="attendanceLiveClock" aria-label="Current time">
              <ClockCircleOutlined />
              <span>{formatLiveClock(clockNow)}</span>
              <small>{formatLiveDate(clockNow)}</small>
            </div>
          </div>
          {attendanceQrToken ? <div className="attendancePunchActions">
            <Typography.Text>Office QR detected / 已识别办公室二维码</Typography.Text>
            <Button type="primary" icon={<QrcodeOutlined aria-hidden />} loading={clockBusy} onClick={() => void clockOut(true)}>
              {qrAction === "CheckIn" ? "Confirm QR Check In / 确认上班" : "Confirm QR Check Out / 确认放工"}
            </Button>
            <Button disabled={clockBusy} onClick={() => { onClearAttendanceQrToken(); setClockError(""); }}>Use manual attendance / 改用手动打卡</Button>
            {!isOfficeOnly && <Button type="link" onClick={() => { setActiveTab("corrections"); setCorrectionOpenKey(key => key + 1); }}>Request HR correction / 申请HR更正</Button>}
          </div> : <>
            <div className="attendanceQrInstructions">
              <QrcodeOutlined aria-hidden />
              <div>
                <Typography.Text strong>Office QR / 办公室二维码<FieldHelp label="Office QR attendance guidance">Use your phone camera to scan the office QR, then confirm. If QR is unavailable, use manual attendance. / 用手机相机扫描办公室二维码，再确认打卡。二维码无法使用时可手动打卡。</FieldHelp></Typography.Text>
              </div>
            </div>
            <div className="attendancePunchActions">
              <Button type="primary" icon={<ClockCircleOutlined aria-hidden />} loading={clockBusy} onClick={() => void (openSession ? clockOut() : clockIn())}>
                {openSession ? "Manual Check Out / 手动放工" : "Manual Check In / 手动上班"}
              </Button>
              {!isOfficeOnly && <Button type="link" onClick={() => { setActiveTab("corrections"); setCorrectionOpenKey(key => key + 1); }}>Request HR correction / 申请HR更正</Button>}
            </div>
          </>}
          {clockError && <Alert type="error" showIcon message={clockError} />}
        </div>
      </section>
  );

  const sectionItems: NonNullable<TabsProps["items"]> = [
          {
            key: "attendance",
            label: tabLabel("Attendance / 打卡记录", attendance.length),
            children: <div className="hrAttendanceWorkspace">
              {personalPunch}
              <AttendanceMinutes isBoss={isBossAdmin} revision={JSON.stringify(attendance)} />
              {isOfficeOnly ? punchLog :
                <HrAttendanceDashboard staff={isHrManager ? staffUsers : undefined} summary={attendanceDashboard}
                  punchLog={punchLog} onReviewAttendance={() => setActiveTab("corrections")} />}
            </div>
          },
          {
            key: "corrections",
            label: "Corrections / 打卡更正",
            children: <HrAttendanceWorkflow currentUser={currentUser} staff={staffUsers} attendance={attendance} onChanged={onWorkflowChanged} openRequestKey={correctionOpenKey} />
          },
          {
            key: "business-trips",
            label: tabLabel("Outstation / 外勤", businessTrips.length),
            children: (
              <ProCard className="hrEntryListCard" extra={<Button type="primary" onClick={() => setEntry("trip")}>Request outstation / 申请外勤</Button>} title={<>Business Trip / Outstation Duty / 出差外勤<FieldHelp label="Outstation attendance guidance">Outstation attendance requires an approved trip. If there is no approved trip, submit an urgent exception request first; it must still be approved by HR/Admin. / 外勤打卡必须先有已批准的出差安排；没有安排时先提交临时例外申请，仍需 HR/Admin 批准。</FieldHelp></>}>
                <Space direction="vertical" size={14} className="fullWidth">

                  {entry === "trip" && <HrEntryDialog title="Request outstation / 申请外勤" submitLabel="Submit request / 提交申请" onClose={closeEntry} name="hrBusinessTrip" onFinish={(values) => onCreateBusinessTrip(businessTripFromValues(values, selfId))} initialValues={{ staffUserId: selfId, startDate: dayjs(today), endDate: dayjs(today), isUrgentException: false }}>
                    <div className="leaveDetailsGrid businessTripDetailsGrid">
                      {isHrManager && <Form.Item name="staffUserId" label="Staff / 员工" rules={[{ required: true }]}><Select options={staffOptions} /></Form.Item>}
                      <Form.Item name="startDate" label="Start / 开始" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
                      <Form.Item name="endDate" label="End / 结束" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
                      <Form.Item name="location" label="Location / 地点" rules={[{ required: true }]}><Input placeholder="Customer site / 客户地点" /></Form.Item>
                      <div className="businessTripPurposeRow">
                        <Form.Item name="purpose" label="Purpose / 目的" rules={[{ required: true }]}><Input placeholder="Sales visit / 跑销" /></Form.Item>
                        <Form.Item name="isUrgentException" label="Urgent exception / 临时外勤例外" valuePropName="checked"><Checkbox>Apply / 申请</Checkbox></Form.Item>
                      </div>
                    </div>
                  </HrEntryDialog>}
                  <Space wrap>
                    {ownBusinessTrips.slice(0, 4).map((trip) => (
                      <Space key={trip.id} className="tableActionGroup" wrap>
                        <Tag color={businessTripStatusColor(trip.status)}>{businessTripStatusLabel(trip.status)}</Tag>
                        <Typography.Text>{trip.startDate} to {trip.endDate} · {trip.location}</Typography.Text>
                        {trip.status === "Approved" && approvedTripForToday?.id === trip.id && !openSession && <Tooltip title="Outstation attendance is not available yet. Use office IP attendance or ask HR for a correction."><Button size="small" disabled>Start Duty / 开始外勤</Button></Tooltip>}
                        {trip.status === "Approved" && approvedTripForToday?.id === trip.id && openSession && <Tooltip title="Outstation attendance is not available yet. Use office IP attendance or ask HR for a correction."><Button size="small" disabled>End Duty / 结束外勤</Button></Tooltip>}
                        {!isHrManager && canCancelBusinessTrip(trip, cancellationBusinessDate) && businessTripCancellationButton(trip, true)}
                        {!isHrManager && !canCancelBusinessTrip(trip, cancellationBusinessDate) && <Typography.Text type="secondary">{businessTripCancellationMessage(trip, cancellationBusinessDate)}</Typography.Text>}
                      </Space>
                    ))}
                    {ownBusinessTrips.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No outstation requests / 暂无外勤申请" />}
                  </Space>
                  {isHrManager && <>
                    <HrRecordFilterControls
                      filters={recordFilters.businessTrips}
                      total={businessTrips.length}
                      filtered={filteredBusinessTrips.length}
                      keywordPlaceholder="Search staff, location or purpose / 搜索员工、地点或目的"
                      statusOptions={businessTripStatusOptions}
                      onKeywordChange={(value) => updateRecordFilter("businessTrips", "keyword", value)}
                      onStatusChange={(value) => updateRecordFilter("businessTrips", "status", value)}
                      onClear={() => clearRecordFilters("businessTrips")}
                    />
                    {businessTripMobileCards}
                    <OperationsProTable
                      className="desktopDataTable"
                      rowKey="id"
                      size="small"
                      pagination={{ ...tablePagination(recordPageSize), current: businessTripPage.current, onChange: (page, size) => { setRecordPage("businessTrips", page); setRecordPageSize(size); } }}
                      scroll={{ x: "max-content" }}
                      locale={{ emptyText: businessTripEmptyText }}
                      dataSource={filteredBusinessTrips}
                      columns={[
                        { title: "Staff / 员工", dataIndex: "staffUserId", render: (id: string) => staffName(id, visibleStaff) },
                        { title: "Dates / 日期", render: (_: unknown, trip: HrBusinessTrip) => `${trip.startDate} to ${trip.endDate}` },
                        { title: "Location / 地点", dataIndex: "location" },
                        { title: "Purpose / 目的", dataIndex: "purpose" },
                        { title: "Status / 状态", dataIndex: "status", render: (status: HrBusinessTripStatus) => <Tag color={businessTripStatusColor(status)}>{businessTripStatusLabel(status)}</Tag> },
                        {
                          title: "Action / 操作",
                          fixed: "right",
                          width: 260,
                          render: (_: unknown, trip: HrBusinessTrip) => {
                            const canCancel = canCancelBusinessTrip(trip, cancellationBusinessDate);
                            const hasWorkflowActions = trip.status === "Pending" || canCancel;
                            return (
                              <Space direction="vertical" size={4} className="tableActionGroup">
                                {hasWorkflowActions && <Space wrap size={6}>
                                  {trip.status === "Pending" && businessTripDecisionButtons(trip, true)}
                                  {canCancel && businessTripCancellationButton(trip, true)}
                                </Space>}
                                {trip.decisionNotes && <Typography.Text type="secondary">{trip.decisionNotes}</Typography.Text>}
                                {!canCancel && <Typography.Text type="secondary">{businessTripCancellationMessage(trip, cancellationBusinessDate)}</Typography.Text>}
                              </Space>
                            );
                          }
                        }
                      ]}
                    />
                  </>}
                </Space>
              </ProCard>
            )
          },
          {
            key: "staff-calendar",
            label: "Staff Calendar / 员工日历",
            destroyOnHidden: true,
            children: <StaffShiftCalendar key={currentUser?.id} currentUser={currentUser} staff={staffUsers}
              loadLeaveMonth={isBossAdmin ? onLoadBossCalendar : undefined} onChanged={onWorkflowChanged} />
          },
          ...(isBossAdmin ? [{
            key: "office-network",
            label: "Office Network / 办公室网络",
            children: (
              <Space direction="vertical" size={16} className="fullWidth">
                <Alert type="warning" showIcon message="Attendance is accepted only from an active office CIDR range." description="Configure production office ranges before staff use this check-in method. Raw client IP history is not retained." />
                <ProCard className="hrEntryListCard" title="Office network allow-list / 办公室网络白名单" extra={<Button type="primary" onClick={() => setEntry("network")}>Add office network / 新增办公室网络</Button>}>
                  {entry === "network" && <HrEntryDialog title="Add office network / 新增办公室网络" submitLabel="Save / 保存" onClose={closeEntry}
                    name="hrAttendanceNetwork"
                    className="formGrid"
                    initialValues={{ isActive: true }}
                    onFinish={(values) => {
                      const network: HrAttendanceNetwork = {
                        id: crypto.randomUUID(),
                        label: String(values.label || ""),
                        cidr: String(values.cidr || ""),
                        isActive: Boolean(values.isActive),
                        createdAt: new Date().toISOString()
                      };
                      return onSaveAttendanceNetwork(network);
                    }}
                  >
                    <Form.Item name="label" label="Office label / 办公室标签" rules={[{ required: true }]}><Input placeholder="e.g. Showroom" /></Form.Item>
                    <Form.Item name="cidr" label="CIDR range / 网段" rules={[{ required: true }]}><Input placeholder="e.g. 203.0.113.0/24" /></Form.Item>
                    <Form.Item name="isActive" label="Status / 状态"><Select options={[{ value: true, label: "Active / 启用" }, { value: false, label: "Disabled / 停用" }]} /></Form.Item>
                  </HrEntryDialog>}
                  <OperationsProTable rowKey="id" columns={attendanceNetworkColumns} dataSource={attendanceNetworks} pagination={{ defaultPageSize: 10, showSizeChanger: true }} scroll={{ x: "max-content" }} locale={{ emptyText: "No office network configured / 尚未配置办公室网络" }} />
                </ProCard>
              </Space>
            )
          }] : []),
          ...(isHrManager ? [{
            key: "qr-display",
            label: "QR Display / 二维码",
            children: (
              <ProCard title={<>Office Attendance QR / 办公室打卡二维码<FieldHelp label="Office QR guidance">Employees scan this QR at both the start and end of their shift. Manual Punch In/Out is the fallback. / 员工上班和放工都扫描此二维码，手动打卡只作备用。</FieldHelp></>} extra={<Button icon={<ReloadOutlined />} onClick={() => void onCreateQrChallenge()}>Generate 5-minute QR / 生成5分钟二维码</Button>}>
                <Space direction="vertical" size={16} align="center" className="fullWidth">
                  {attendanceQrChallenge ? <>
                    <QRCodeSVG value={qrUrl} size={260} includeMargin />
                    <Typography.Text strong>Expires in {Math.floor(qrSecondsRemaining / 60)}:{String(qrSecondsRemaining % 60).padStart(2, "0")} / 剩余时间</Typography.Text>

                  </> : <Empty description="Generate a QR code for the office display / 先生成办公室二维码" />}
                </Space>
              </ProCard>
            )
          }] : []),
          {
            key: "availability",
            label: "Staff Availability / 员工忙碌安排",
            children: (
              <Space direction="vertical" size={12} className="fullWidth">
                  <Typography.Text type="secondary">Only approved dates affect staff availability. / 仅已批准的日期计入员工安排。</Typography.Text>
                  <OperationsProTable
                    rowKey={(item) => `${item.kind}-${item.requestId}`}
                    dataSource={availabilityCalendar}
                    pagination={{ defaultPageSize: 10, showSizeChanger: true, pageSizeOptions: [10, 20, 30] }}
                    columns={[
                      { title: "Staff / 员工", dataIndex: "staffDisplayName", render: (name: string, item: HrAvailabilityCalendarItem) => <>
                        {name}
                        <div className="hrAvailabilityMobileSummary">
                          <span>{leaveDateRangeLabel(item)}</span>
                          <span>{availabilityTypeLabel(item.kind)}</span>
                        </div>
                      </> },
                      { title: "Dates / 日期", dataIndex: "startDate", responsive: ["sm"], defaultSortOrder: "descend", sorter: (a, b, order) => compareRecordDates(a.startDate, b.startDate, order ?? "ascend"), render: (_: unknown, item: HrAvailabilityCalendarItem) => leaveDateRangeLabel(item) },
                      { title: "Type / 类型", dataIndex: "kind", responsive: ["sm"], render: availabilityTypeLabel },
                      { title: "Status / 状态", dataIndex: "status", render: (status: HrAvailabilityCalendarItem["status"]) => <Tag color={leaveStatusColor(status)}>{leaveStatusLabel(status)}</Tag> }
                    ]}
                    locale={{ emptyText: "No leave or outstation decisions / 暂无请假或外勤审批记录" }}
                  />
              </Space>
            )
          },
          {
            key: "leave",
            label: tabLabel("Leave / MC", leaveRequests.length),
            children: (
              <Space direction="vertical" size={16} className="fullWidth">
                <div className="hrEntryActions"><Button type="primary" onClick={() => setEntry("leave")}>Request leave / 申请请假</Button></div>
                  {entry === "leave" && <HrEntryDialog title="Request leave / 申请请假" submitLabel={createdLeaveId ? "Finish / 完成" : "Submit request / 提交申请"} onClose={closeEntry} submitDisabled={!createdLeaveId && (calculatedLeaveDays <= 0 || leaveCalculationPreviewBusy || Boolean(leaveCalculationPreviewError))}
                    name="hrLeaveRequest"
                    width={dialogWidths.formWide}
                    form={leaveForm}
                    className="leaveRequestForm"
                    onFinish={async (values) => {
                      const id = createdLeaveId ?? (await onCreateLeave(leaveFromValues(values, selfId, calculatedLeaveDays))).id;
                      setCreatedLeaveId(id);
                      if (selectedMedicalCertificate) await onUploadMc(id, selectedMedicalCertificate);
                    }}
                    initialValues={{ staffUserId: selfId, type: "AnnualLeave", startDate: dayjs(today), startHalf: "AM", endDate: dayjs(today), endHalf: "PM" }}
                  >
                    {createdLeaveId && <Alert type="info" showIcon message="Leave request saved. Retry the MC upload. / 请假申请已保存，请重试上传病假单。" />}
                    {!createdLeaveId && <><div className="leaveIdentityGrid">
                      {isHrManager && <Form.Item name="staffUserId" label="Staff / 员工"><Select options={staffOptions} /></Form.Item>}
                      <Form.Item name="type" label="Leave Type / 请假类型" rules={[{ required: true }]}><Select options={leaveTypes.map((value) => ({ value, label: `${leaveTypeLabel(value)}${value === "AnnualLeave" ? ` · ${selectedLeaveBalance?.annualLeaveDays ?? 0} days left` : value === "MedicalLeave" ? ` · ${selectedLeaveBalance?.medicalLeaveDays ?? 0} days left` : ""}` }))} /></Form.Item>
                    </div>
                    <div className="leaveDatePanel">
                      <Typography.Text className="leaveSectionTitle">Leave Period / 请假日期</Typography.Text>
                      <div className="leaveDateGrid">
                        <Form.Item name="startDate" label="Start Date / 开始日期" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
                        <Form.Item name="startHalf" label="Start Session / 开始时段" rules={[{ required: true }]}><Select options={halfDayOptions} /></Form.Item>
                        <Form.Item name="endDate" label="End Date / 结束日期" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
                        <Form.Item name="endHalf" label="End Session / 结束时段" rules={[{ required: true }]}><Select options={halfDayOptions} /></Form.Item>
                      </div>
                    </div>
                    <div className="fullWidth">
                      <Form.Item name="reason" label="Reason / 原因"><Input.TextArea rows={3} /></Form.Item>
                    </div>
                    {leaveCalculationPreviewError && <Alert type="warning" showIcon message={leaveCalculationPreviewError} />}</>}
                    {(createdLeaveId || shouldShowOptionalMcUpload(leaveType)) && (
                      <Form.Item label="MC document (optional) / 病假单（可选）" tooltip={fieldTooltip("Upload a PDF or image before approval. Without an MC at approval, annual leave is used if it covers the full request; otherwise the full request is unpaid leave. Maximum 10 MB.", "MC document (optional) / 病假单（可选） guidance")}>
                        <Space direction="vertical" size={4}>
                          <Upload
                            accept=".pdf,image/png,image/jpeg,image/webp"
                            beforeUpload={(file) => {
                              setSelectedMedicalCertificate(file);
                              return false;
                            }}
                            showUploadList={false}
                          >
                            <Button icon={<UploadOutlined />}>{selectedMedicalCertificate ? "Replace MC document / 更换病假单" : "Choose MC document / 选择病假单"}</Button>
                          </Upload>
                          {selectedMedicalCertificate && <Space size={6}><Typography.Text type="secondary">Selected: {selectedMedicalCertificate.name}</Typography.Text><Button type="link" size="small" onClick={() => setSelectedMedicalCertificate(null)}>Remove / 移除</Button></Space>}
                        </Space>
                      </Form.Item>
                    )}
                  </HrEntryDialog>}
                <MissingUploadReminder
                  items={missingMedicalCertificateCount > 0 ? [{ label: `${missingMedicalCertificateCount} medical leave request${missingMedicalCertificateCount === 1 ? "" : "s"}`, isPresent: false }] : []}
                  title="Medical certificates need attention / 病假单需注意"
                  description="Medical certificate uploads are optional when a request is created. Use Upload MC in the corresponding leave row when the certificate is available."
                />
                <HrRecordFilterControls
                  filters={recordFilters.leave}
                  total={leaveRequests.length}
                  filtered={filteredLeaveRequests.length}
                  keywordPlaceholder="Search staff, leave type, date or reason / 搜索员工、假期、日期或原因"
                  statusOptions={leaveStatusOptions}
                  onKeywordChange={(value) => updateRecordFilter("leave", "keyword", value)}
                  onStatusChange={(value) => updateRecordFilter("leave", "status", value)}
                  onClear={() => clearRecordFilters("leave")}
                />
                {leaveMobileCards}
                <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={leaveColumns} dataSource={filteredLeaveRequests} nativeSearch={recordNativeSearch("leave", [{ name: "staff", label: "Staff / 员工" }, { name: "leaveType", label: "Leave type / 假期" }, { name: "date", label: "Date / 日期" }, { name: "reason", label: "Reason / 原因" }], leaveStatusOptions)} pagination={{ ...tablePagination(recordPageSize), current: leavePage.current, onChange: (page, size) => { setRecordPage("leave", page); setRecordPageSize(size); } }} scroll={{ x: "max-content" }} locale={{ emptyText: leaveEmptyText }} />
              </Space>
            )
          },
          {
            key: "balances",
            label: tabLabel(isOfficeOnly ? "My leave balance / 我的假期余额" : "AL/MC Control", leaveBalances.length),
            children: (
              <Space direction="vertical" size={16} className="fullWidth">
                {isHrManager && (
                  <>
                    <ProCard title="Leave Policies / 假期政策">
                      <OperationsProTable<HrLeavePolicy>
                        rowKey="id"
                        columns={policyColumns as ColumnsType<HrLeavePolicy>}
                        dataSource={leavePolicies}
                        {...leavePolicyTableConfig}
                        editable={{
                          type: "multiple",
                          onSave: async (_, policy) => onUpdatePolicy(policy)
                        }}
                        scroll={{ x: 780 }}
                        locale={{ emptyText: "No leave policies yet / 暂无假期政策" }}
                      />
                    </ProCard>

                    <div className="hrEntryActions"><Button type="primary" onClick={() => setEntry("balance")}>Apply default balance / 套用默认假期</Button>
                      <Button type="primary" onClick={() => setEntry("adjustment")}>Add leave adjustment / 新增假期调整</Button></div>
                      {entry === "balance" && <HrEntryDialog title="Apply default balance / 套用默认假期" submitLabel="Apply / 套用" onClose={closeEntry} name="hrLeaveBalance" className="formGrid" onFinish={(values) => onUpdateBalance(balanceFromPolicyValues(values, leavePolicies, leaveBalances, visibleStaff))}>
                        <Form.Item name="staffUserId" label="Staff / 员工" rules={[{ required: true }]}><Select options={staffOptions} /></Form.Item>
                        <Form.Item name="role" label="Use Role Policy / 使用角色政策" rules={[{ required: true }]}><Select options={leavePolicies.map(({ role }) => ({ value: role, label: roleLabel(role) }))} /></Form.Item>
                      </HrEntryDialog>}
                      {entry === "adjustment" && <HrEntryDialog title="Add leave adjustment / 新增假期调整" submitLabel="Save / 保存" onClose={closeEntry} name="hrLeaveAdjustment" className="formGrid" onFinish={(values) => onCreateAdjustment(adjustmentFromValues(values))} initialValues={{ type: "AnnualLeave", direction: "Increase", days: 0.5 }}>
                        <Form.Item name="staffUserId" label="Staff / 员工" rules={[{ required: true }]}><Select options={staffOptions} /></Form.Item>
                        <Form.Item name="type" label="Leave Type / 假期类型" rules={[{ required: true }]}><Select options={adjustmentTypes} /></Form.Item>
                        <Form.Item name="direction" label="Action / 操作" rules={[{ required: true }]}><Select options={adjustmentDirections} /></Form.Item>
                        <Form.Item name="days" label="Days / 天数" rules={[{ required: true }]}><InputNumber className="fullWidth" min={0.5} step={0.5} /></Form.Item>
                        <Form.Item name="reason" label="Reason / 原因" rules={[{ required: true }]}><Input /></Form.Item>
                      </HrEntryDialog>}
                  </>
                )}
                <HrRecordFilterControls
                  filters={recordFilters.balances}
                  total={leaveBalances.length}
                  filtered={filteredLeaveBalances.length}
                  keywordPlaceholder="Search staff, role or notes / 搜索员工、角色或备注"
                  onKeywordChange={(value) => updateRecordFilter("balances", "keyword", value)}
                  onClear={() => clearRecordFilters("balances")}
                />
                {balanceMobileCards}
                <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={balanceColumns} dataSource={filteredLeaveBalances} nativeSearch={recordNativeSearch("balances", [{ name: "staff", label: "Staff / 员工" }, { name: "role", label: "Role / 角色" }, { name: "notes", label: "Notes / 备注" }])} pagination={{ ...tablePagination(recordPageSize), current: balancePage.current, onChange: (page, size) => { setRecordPage("balances", page); setRecordPageSize(size); } }} locale={{ emptyText: balanceEmptyText }} />
                <HrRecordFilterControls
                  filters={recordFilters.adjustments}
                  total={leaveAdjustments.length}
                  filtered={filteredLeaveAdjustments.length}
                  keywordPlaceholder="Search staff, action, date or reason / 搜索员工、操作、日期或原因"
                  onKeywordChange={(value) => updateRecordFilter("adjustments", "keyword", value)}
                  onClear={() => clearRecordFilters("adjustments")}
                />
                {adjustmentMobileCards}
                <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={adjustmentColumns} dataSource={filteredLeaveAdjustments} nativeSearch={recordNativeSearch("adjustments", [{ name: "staff", label: "Staff / 员工" }, { name: "action", label: "Action / 操作" }, { name: "date", label: "Date / 日期" }, { name: "reason", label: "Reason / 原因" }])} pagination={{ ...tablePagination(recordPageSize), current: adjustmentPage.current, onChange: (page, size) => { setRecordPage("adjustments", page); setRecordPageSize(size); } }} scroll={{ x: "max-content" }} locale={{ emptyText: adjustmentEmptyText }} />
              </Space>
            )
          },
          ...(isHrManager ? [{
            key: "brokerMonthEnd", label: "Broker month-end / 经纪人月结",
            children: <BrokerRestDayReviewPanel currentUser={currentUser} staffUsers={staffUsers} />
          }] : []),
          {
            key: "payroll",
            label: tabLabel("Pay Slip / 薪资单", payslips.length),
            children: (
              <Space direction="vertical" size={16} className="fullWidth">
                {isHrManager && <Collapse items={[{ key: "setup", label: "Payroll setup / 薪资设置", children: (
                  <>
                    <ProCard className="hrEntryListCard" title="Payroll Profile / 薪资资料" extra={<Button type="primary" onClick={() => setEntry("profile")}>Add profile / 新增资料</Button>}>
                      {entry === "profile" && <HrEntryDialog title={editingProfile ? "Edit payroll profile / 编辑薪资资料" : "Add payroll profile / 新增薪资资料"} submitLabel="Save / 保存" onClose={closeEntry} name="hrPayrollProfile" className="formGrid" onFinish={(values) => onUpdatePayrollProfile(profileFromValues({ ...editingProfile, ...values }))} initialValues={editingProfile ?? defaultPayrollProfile}>
                        <Form.Item name="id" hidden><Input /></Form.Item>
                        <Form.Item name="staffUserId" label="Staff / 员工" rules={[{ required: true }]}><Select showSearch optionFilterProp="label" disabled={Boolean(editingProfile)}
                          options={editingProfile ? staffOptions : staffOptions.filter(option => !payrollProfiles.some(profile => profile.staffUserId === option.value))} /></Form.Item>
                        <Form.Item name="employmentType" label="Employment type / 雇用类型" rules={[{ required: true }]}><Select options={[{ value: "Monthly", label: "Monthly / 月薪" }, { value: "Hourly", label: "Hourly / 时薪" }]} /></Form.Item>
                        <Form.Item noStyle shouldUpdate={(previous, current) => previous.employmentType !== current.employmentType}>{({ getFieldValue }) => getFieldValue("employmentType") !== "Hourly" && <Form.Item name="monthlyPayrollMethod" label="Monthly calculation / 月薪计算方式" rules={[{ required: true }]}><Select options={[{ value: "Worker26", label: "Worker (mechanic / car wash): 26-day basis / 工人：26天" }, { value: "ClericalCalendar", label: "Clerical: calendar days / 文职：日历天" }, { value: "Legacy", label: "Existing period working days / 原工作天数" }]} /></Form.Item>}</Form.Item>
                        <Form.Item name="monthlyBaseSalary" label="Base / 底薪"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
                        <Form.Item name="hourlyRate" label="Hourly rate / 时薪"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
                        <Form.Item name="allowances" label="Allowances / 津贴"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
                        <Form.Item name="manualDeductions" label="Deductions / 扣除"><InputNumber className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
                      </HrEntryDialog>}
                      <OperationsProTable rowKey="id" columns={payrollProfileColumns} dataSource={payrollProfiles} pagination={{ defaultPageSize: 10, showSizeChanger: true }} scroll={{ x: "max-content" }} locale={{ emptyText: "No payroll profiles yet / 暂无薪资资料" }} />
                    </ProCard>
                  </>
                ) }]} />}
                <div className="hrPayslipPeriodBar">
                  <div className="hrPayslipMonthGroup">
                    <Typography.Text strong>Pay month / 薪资月份{isHrManager && <FieldHelp label="Payroll preparation guidance">Select staff, review the amounts, then confirm. Existing payslips are only changed through their separate Recalculate action. / 选择员工、核对金额后再确认；现有薪资单须另行点击重新计算。</FieldHelp>}{(isHrManager || currentUser?.roles.includes("Finance")) && <FieldHelp label="Payroll approval guidance">{"HR prepares → Finance approves → Admin approves & publishes"}<br />{"Enter employee and employer statutory amounts from the applicable assessment. Published and finalized historical payslips are locked. / 法定金额须按适用计算另行填写；已发布及已结算的旧薪资单已锁定。"}</FieldHelp>}</Typography.Text>
                    <Select
                      aria-label="Selected pay month / 选择薪资月份"
                      className="hrPayslipPeriodSelect"
                      value={draftPayMonth ? "unsaved-month" : selectedPayslipPeriodId}
                      options={[
                        ...(isHrManager ? [{ value: "choose-month", label: "Choose another month / 选择其他月份" }] : []),
                        ...payPeriods.map((period) => ({ value: period.id, label: `${period.name} / ${period.workingDays} days / 天` })),
                        ...(draftPayMonth ? [{ value: "unsaved-month", label: `${draftPayMonth.format("MMMM YYYY")} · Unsaved / 未保存` }] : [])
                      ]}
                      onChange={(value) => {
                        if (value === "choose-month") setEntry("month");
                        else if (value !== "unsaved-month") selectPayslipPeriod(value);
                      }}
                      disabled={(!isHrManager && !payPeriods.length) || previewBusy || preparingPayslips}
                      placeholder={isHrManager || payPeriods.length ? "Select pay month / 选择月份" : "No saved pay periods / 暂无薪资月份"}
                    />
                  </div>
                  {isHrManager && <div className="hrPayslipPeriodActions">
                    <Button loading={exportingPayroll} disabled={!selectedPayslipPeriodId} onClick={() => void downloadPayroll()}>Export attendance &amp; payroll / 导出考勤与薪资</Button>
                    <Button type="primary" disabled={(!selectedPayslipPeriodId && !draftPayMonth) || previewBusy || preparingPayslips} onClick={() => {
                      if (draftPayMonth) setEntry("period");
                      else void loadPayrollPreview();
                    }}>Prepare new payslips / 准备新薪资单</Button>
                  </div>}
                </div>
                {isHrManager && entry === "month" && <HrEntryDialog title="Choose another month / 选择其他月份" submitLabel="Select month / 选择月份" onClose={closeEntry} name="hrPayMonth"
                  initialValues={{ month: draftPayMonth ?? dayjs(payPeriods.find(period => period.id === selectedPayslipPeriodId)?.startDate ?? today) }}
                  onFinish={(values) => selectPayrollMonth(values.month)}>
                  <Form.Item name="month" label="Payroll month / 薪资月份" rules={[{ required: true }]}><DatePicker picker="month" className="fullWidth" format="MMMM YYYY" /></Form.Item>
                </HrEntryDialog>}
                {isHrManager && entry === "period" && draftPayMonth && <HrEntryDialog title="Review pay period / 核对薪资月份" submitLabel="Confirm & continue / 确认并继续" onClose={closeEntry} name="hrPayPeriod" className="formGrid"
                  onFinish={async values => {
                    const period = await onCreatePayPeriod(payPeriodFromValues({ ...values, payPeriod: draftPayMonth }));
                    selectPayslipPeriod(period.id);
                    void loadPayrollPreview(undefined, period.id);
                  }}
                  initialValues={payPeriodDefaults(draftPayMonth)}>
                  <Typography.Paragraph style={{ gridColumn: "1 / -1" }}>{draftPayMonth.format("MMMM YYYY")} · Confirm these dates and working days to save the pay period and review staff. / 请确认日期和工作天数，以保存薪资月份并核对员工薪资。</Typography.Paragraph>
                  <Form.Item name="startDate" label="Start / 开始" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" disabled /></Form.Item>
                  <Form.Item name="endDate" label="End / 结束" rules={[{ required: true }]}><DatePicker className="fullWidth" format="YYYY-MM-DD" disabled /></Form.Item>
                  <Form.Item name="workingDays" label="Working Days / 工作天" tooltip={fieldTooltip("Auto-filled for Monday–Friday. Adjust for public holidays if needed.", "Working Days / 工作天 guidance")} rules={[{ required: true }, { type: "integer", min: 1 }]}><InputNumber className="fullWidth" min={1} precision={0} /></Form.Item>
                </HrEntryDialog>}
                {payrollNotice && <Alert type="error" showIcon message={payrollNotice} />}
                <HrRecordFilterControls
                  filters={recordFilters.payslips}
                  total={payslipsForPeriod.length}
                  filtered={filteredPayslips.length}
                  keywordPlaceholder="Search staff / 搜索员工"
                  statusOptions={payslipStatusOptions}
                  onKeywordChange={(value) => updateRecordFilter("payslips", "keyword", value)}
                  onStatusChange={(value) => updateRecordFilter("payslips", "status", value)}
                  onClear={() => clearRecordFilters("payslips")}
                />
                <HrPayrollReview currentUser={currentUser} slip={selectedPayslip} period={selectedPayslip ? payPeriods.find((period) => period.id === selectedPayslip.payPeriodId) : undefined} onClose={() => setSelectedPayslipId(undefined)} onChanged={onWorkflowChanged} onLoadPayslip={onLoadPayslip} onDownloadPayslip={onDownloadPayslip} />

                {payslipMobileCards}
                <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={payslipColumns} dataSource={filteredPayslips} nativeSearch={recordNativeSearch("payslips", [{ name: "staff", label: "Staff / 员工" }], payslipStatusOptions)} pagination={{ ...tablePagination(recordPageSize), current: payslipPage.current, onChange: (page, size) => { setRecordPage("payslips", page); setRecordPageSize(size); } }} scroll={{ x: "max-content" }} locale={{ emptyText: payslipEmptyText }} />
              </Space>
            )
          }
  ];

  const visibleSectionItems = isOfficeOnly
    ? sectionItems.filter((item) => ["attendance", "staff-calendar", "leave", "balances"].includes(String(item.key)))
    : sectionItems;

  return (
    <Space direction="vertical" size={16} className="fullWidth hrSalaryPage">
      {decisionError && <Alert type="error" showIcon closable message="The HR decision was not saved" description={decisionError} onClose={() => setDecisionError(null)} />}
      <div className="hrMobileSectionPicker">
        <label htmlFor="hr-section">HR section / 人事功能</label>
        <Select
          id="hr-section"
          value={activeTab}
          onChange={changeTab}
          options={visibleSectionItems.map(item => ({ value: item.key, label: item.label }))}
          popupClassName="hrSectionOptions"
          virtual={false}
          className="fullWidth"
        />
      </div>
      <Tabs className="hrSectionTabs" activeKey={activeTab} onChange={changeTab} items={visibleSectionItems} />
      {initialLeaveId && <BusinessDialog open title="Leave request / 请假申请" onClose={() => { if (!decisionSubmitting) onCloseLeaveTarget?.(); }}
        closable={!decisionSubmitting} keyboard={!decisionSubmitting}
        footer={<Button disabled={Boolean(decisionSubmitting)} onClick={() => onCloseLeaveTarget?.()}>Close / 关闭</Button>}>
        {!currentUser ? <Typography.Text>Loading / 加载中</Typography.Text>
          : !isHrManager ? <Alert type="warning" showIcon message="Only HR or Boss Admin can review leave requests / 只有人事或 Boss Admin 可以审核请假申请" />
          : !targetLeaveResult || targetLeaveResult.id !== initialLeaveId ? <Typography.Text>Loading leave request / 正在加载请假申请</Typography.Text>
          : targetLeaveResult.error ? <Alert type="error" showIcon message={targetLeaveResult.error} action={<Button onClick={() => setTargetLeaveRevision(value => value + 1)}>Retry / 重试</Button>} />
          : !targetLeave ? <Alert type="warning" showIcon message="This leave request is no longer available / 请假申请不可用" />
          : <Space direction="vertical" className="fullWidth">
            <Descriptions column={1} size="small" items={[
              { key: "staff", label: "Staff / 员工", children: staffName(targetLeave.staffUserId, visibleStaff) },
              { key: "type", label: "Type / 类型", children: leaveTypeLabel(targetLeave.type) },
              { key: "dates", label: "Dates / 日期", children: leaveDateRangeLabel(targetLeave) },
              { key: "days", label: "Days / 天数", children: targetLeave.days },
              { key: "status", label: "Status / 状态", children: <Tag color={leaveStatusColor(targetLeave.status)}>{leaveStatusLabel(targetLeave.status)}</Tag> },
              { key: "reason", label: "Reason / 原因", children: targetLeave.reason || "-" },
              ...(targetLeave.decisionNotes ? [{ key: "decision", label: "Decision notes / 审核备注", children: targetLeave.decisionNotes }] : [])
            ]} />
            {targetLeave.medicalCertificateDocumentId ? <DocumentPreviewButton fileName="Medical certificate / 病假单" downloadUrl={mcContentUrl(targetLeave.id)} loadContent={() => getHrMedicalCertificateContent(targetLeave.id)} previewLabel="Preview MC" downloadLabel="Download MC" />
              : targetLeave.type === "MedicalLeave" && <Tag color="red">MC Missing / 缺少病假单</Tag>}
            {decisionError && <Alert type="error" showIcon message="The HR decision was not saved" description={decisionError} />}
            {targetLeave.status === "Pending" && <Space wrap>
              {(["Approved", "Rejected"] as const).map(status => <Popconfirm key={status}
                title={status === "Approved" ? "Approve this leave request? / 批准此请假申请？" : "Reject this leave request? / 拒绝此请假申请？"}
                description={status === "Approved" && targetLeave.type === "MedicalLeave" && !targetLeave.medicalCertificateDocumentId
                  ? "Without MC, annual leave will cover the full request if sufficient; otherwise it will be unpaid. / 无病假单时，年假足够则全额扣年假，否则按无薪假处理。" : undefined}
                onConfirm={() => runDecision(`leave:${targetLeave.id}:${status}`, async () => {
                  try { await onDecideLeave(targetLeave.id, status); }
                  finally { setTargetLeaveRevision(value => value + 1); }
                })}>
                <Button type={status === "Approved" ? "primary" : "default"} danger={status === "Rejected"} disabled={Boolean(decisionSubmitting)} loading={decisionSubmitting === `leave:${targetLeave.id}:${status}`}>
                  {status === "Approved" ? "Approve / 批准" : "Reject / 拒绝"}
                </Button>
              </Popconfirm>)}
            </Space>}
          </Space>}
      </BusinessDialog>}
      {selectedPunch && <BusinessDialog open title={staffName(selectedPunch.staffUserId, visibleStaff)} onClose={() => setSelectedPunch(undefined)}
        footer={<Button onClick={() => setSelectedPunch(undefined)}>Close / 关闭</Button>}>
        <Descriptions title="Punch details / 打卡明细" size="small" column={1} items={[
          { key: "date", label: "Date / 日期", children: selectedPunch.attendanceDate },
          { key: "status", label: "Status / 状态", children: attendanceStatusLabel(selectedPunch.status) },
          { key: "in", label: "Check-in / 上班", children: malaysiaTime(selectedPunch.checkInAt) },
          { key: "out", label: "Check-out / 放工", children: malaysiaTime(selectedPunch.checkOutAt) },
          { key: "method", label: "Method / 方式", children: selectedPunch.officeNetworkLabel || attendanceVerificationMethodLabel(selectedPunch.verificationMethod) },
          ...(selectedPunch.lateCheckInReason ? [{ key: "late-reason", label: "Late reason / 迟到原因", children: selectedPunch.lateCheckInReason }] : []),
          ...(selectedPunch.earlyCheckOutReason ? [{ key: "early-reason", label: "Early leave reason / 早退原因", children: selectedPunch.earlyCheckOutReason }] : [])
        ]} />
      </BusinessDialog>}
      <Modal width={dialogWidths.compact} centered mask={{ closable: false }} title="Late check-in / 迟到打卡" zIndex={2100} open={Boolean(lateAction)} confirmLoading={clockBusy} onCancel={() => setLateAction(undefined)} onOk={() => lateForm.submit()} okText="Confirm check in / 确认上班">
        <Typography.Paragraph>Check-in is more than 30 minutes late. Please enter a reason. / 上班迟到超过 30 分钟，请填写原因。</Typography.Paragraph>
        {clockError && <Alert type="error" message={clockError} showIcon />}
        <Form form={lateForm} layout="vertical" onFinish={async values => { if (!lateAction) return; setClockBusy(true); setClockError(""); try { await finishCheckIn(lateAction.qr, values.reason); setLateAction(undefined); } catch (error) { setClockError(humanizeApiError(error)); } finally { setClockBusy(false); } }}><Form.Item name="reason" label="Reason / 原因" rules={[{ required: true, whitespace: true }]}><Input.TextArea maxLength={1000} /></Form.Item></Form>
      </Modal>
      <Modal width={dialogWidths.compact} centered mask={{ closable: false }} title="Clock out early? / 提早放工？" zIndex={2100} open={Boolean(earlyAction)} confirmLoading={clockBusy} onCancel={() => setEarlyAction(undefined)} onOk={() => earlyForm.submit()} okText="Confirm clock out / 确认放工">
        <Typography.Paragraph>Your scheduled finish is {malaysiaTime(earlyAction?.scheduledEndAt)}. Enter a reason to clock out now.</Typography.Paragraph>
        {clockError && <Alert type="error" message={clockError} />}
        <Form form={earlyForm} layout="vertical" onFinish={async values => { if (!earlyAction) return; setClockBusy(true); setClockError(""); try { await finishClock(earlyAction.qr, { confirmEarly: true, reason: values.reason }); setEarlyAction(undefined); } catch (error) { setClockError(humanizeApiError(error)); } finally { setClockBusy(false); } }}><Form.Item name="reason" label="Reason / 原因" rules={[{ required: true, whitespace: true }]}><Input.TextArea maxLength={1000} /></Form.Item></Form>
      </Modal>
      <Modal centered
        title={<>{<>{previewReviewing ? "Review selected payslips / 核对所选薪资单" : "Select staff / 选择员工"}{(!previewReviewing) && <FieldHelp label="Payslip selection guidance">Choose new payslips only. Existing payslips are unchanged; use Recalculate from their row if needed. / 仅选择需新增薪资单的员工，现有薪资单不受影响。</FieldHelp>}</>}{(previewReviewing) && <FieldHelp label="Payslip review guidance">These are drafts, not approved payments. Enter statutory amounts next, then submit to Finance and Admin for approval. / 生成的是草稿，尚未批准支付；下一步填写法定金额，再提交财务及管理员审批。</FieldHelp>}</>}
        open={Boolean(previewGeneratePeriodId)}
        width={dialogWidths.data}
        closable={!preparingPayslips}
        mask={{ closable: false }}
        keyboard={!preparingPayslips}
        onCancel={closePayrollPreview}
        footer={<Space wrap>
          <Button disabled={preparingPayslips} onClick={closePayrollPreview}>Cancel / 取消</Button>
          {previewError && <Button disabled={previewBusy || preparingPayslips} onClick={() => void loadPayrollPreview(previewRecalculateStaffId, previewGeneratePeriodId)}>Retry preview / 重试预览</Button>}
          {previewReviewing && !Object.values(previewSelections).includes("Recalculate") && <Button disabled={preparingPayslips} onClick={() => setPreviewReviewing(false)}>Back to selection / 返回选择</Button>}
          {!previewReviewing ? <Button type="primary" disabled={previewBusy || Boolean(previewError) || Object.keys(previewSelections).length === 0} onClick={() => setPreviewReviewing(true)}>Review selected / 核对所选 ({Object.keys(previewSelections).length})</Button> :
            <Button type="primary" loading={preparingPayslips} disabled={previewBusy || Boolean(previewError) || Object.keys(previewSelections).length === 0} onClick={() => void reviewAndGeneratePayslips()}>{Object.values(previewSelections).includes("Recalculate") ? "Confirm recalculation / 确认重新计算" : "Confirm & prepare drafts / 确认生成草稿"} ({Object.keys(previewSelections).length})</Button>}
        </Space>}
      >
        <Typography.Paragraph strong>{payPeriods.find(item => item.id === previewGeneratePeriodId)?.name} · {payPeriods.find(item => item.id === previewGeneratePeriodId)?.workingDays} working days / 工作天</Typography.Paragraph>
        {previewError && <Alert type="error" showIcon message={previewError} />}
        {loanReviewError && <Alert type="error" showIcon message={loanReviewError} />}
        {previewBusy && <Typography.Paragraph>Loading current payroll data… / 正在读取当前薪资资料…</Typography.Paragraph>}
        {!previewReviewing && !previewBusy && !previewError && <>

          {payrollPreview.length === 0 && <Empty description="No new staff to prepare. Check Payroll setup or use Recalculate for an editable payslip. / 暂无可新增员工，请检查薪资设置或重新计算现有草稿。" />}
          {payrollPreview.some(candidate => (candidate.action === "Prepare" && candidate.previewToken) || (isBossAdmin && candidate.blockingReason?.includes("special loan"))) && <Button onClick={() => setPreviewSelections(Object.fromEntries(payrollPreview.filter(candidate => (candidate.action === "Prepare" && candidate.previewToken) || (isBossAdmin && candidate.blockingReason?.includes("special loan"))).map(candidate => [candidate.staffUserId, "Prepare"]))) }>Select all eligible new staff / 全选可新增员工</Button>}
          <Space direction="vertical" size={12} className="fullWidth" style={{ marginTop: 16 }}>
            {payrollPreview.map(candidate => <div key={candidate.staffUserId}>
              <Checkbox style={{ minHeight: 44, alignItems: "center" }} checked={Boolean(previewSelections[candidate.staffUserId])} disabled={candidate.action !== "Prepare" && !(isBossAdmin && candidate.blockingReason?.includes("special loan"))} onChange={event => setPreviewSelections(current => {
                const next = { ...current };
                if (event.target.checked) next[candidate.staffUserId] = "Prepare"; else delete next[candidate.staffUserId];
                return next;
              })}>{candidate.staffName || "Employee / 员工"}</Checkbox>
              {candidate.blockingReason && <Typography.Paragraph type="warning">{candidate.blockingReason}</Typography.Paragraph>}
              {(!candidate.blockingReason || candidate.blockingReason.includes("HR must review credited days")) && previewGeneratePeriodId && payrollProfiles.find(profile => profile.staffUserId === candidate.staffUserId)?.monthlyPayrollMethod === "Worker26" && payPeriods.find(period => period.id === previewGeneratePeriodId) && <HrWorkerDayReview period={payPeriods.find(period => period.id === previewGeneratePeriodId)!} staffUserId={candidate.staffUserId} attendance={attendance} leaves={leaveRequests} holidays={publicHolidays} trips={businessTrips} onSaved={() => loadPayrollPreview(candidate.existingPayslip ? candidate.staffUserId : undefined)} />}
              {candidate.draft && <Typography.Paragraph type="secondary">Gross / 应发: {money(candidate.draft.grossPay)} · Provisional / 暂算: {money(candidate.draft.netPay)}</Typography.Paragraph>}
            </div>)}
          </Space>
        </>}
        {previewReviewing && <>
          {Object.values(previewSelections).includes("Recalculate") && <Alert type="warning" showIcon message="This replaces the selected editable payslip. / 将替换此可编辑薪资单。" description="All seven statutory amounts and the calculation reference will be cleared for rechecking. Other staff are unchanged. / 七项法定金额及计算依据将清空待重新核对；其他员工不受影响。" />}
          {isBossAdmin && selectedLoanReviewCandidates.length > 0 && <Space direction="vertical" size={12} className="fullWidth" style={{ marginTop: 16 }}>
            <Typography.Title level={4} style={{ margin: 0 }}>Special loan cases / 特殊贷款个案</Typography.Title>
            <Alert type="info" showIcon message="Review these uploaded loan documents before generating payslips. / 生成薪资单前请审核这些已上传的贷款文件。" description="Each loan is counted once. Approved cases use the saved amount; pending cases need a Boss decision and uploader selection when more than one employee uploaded documents. / 每宗贷款只计算一次；已批准个案使用已保存金额，待审核个案如有多位上传者须先选择员工。" />
            {selectedLoanReviewCandidates.map(candidate => {
              const selectedUploaderId = candidate.uploaders.find(uploader => previewSelections[uploader.staffUserId])?.staffUserId || "";
              const input = loanReviewInputs[candidate.loanId] ?? { approve: candidate.status !== "Rejected", amount: candidate.amount || 100, staffUserId: candidate.staffUserId || selectedUploaderId, comment: "Reviewed before payslip generation." };
              const locked = candidate.status === "Approved" || candidate.status === "Rejected";
              return <div key={candidate.loanId} style={{ border: "1px solid #d9d9d9", borderRadius: 8, padding: 12 }}>
                <Space direction="vertical" size={8} className="fullWidth">
                  <Space wrap>
                    <Typography.Text strong>{candidate.plate} · {candidate.staffName || "Select employee / 选择员工"}</Typography.Text>
                    <Tag color={candidate.status === "Approved" ? "green" : candidate.status === "Rejected" ? "red" : "gold"}>{candidate.status ?? "Pending review / 待审核"}</Tag>
                    <Typography.Text type="secondary">Estimated / 预计: {money(input.approve ? input.amount : 0)}</Typography.Text>
                  </Space>
                  <Typography.Text type="secondary">Documents / 文件 ({candidate.uploadCount}): {candidate.uploadFileNames.join(", ") || "No filename / 没有文件名"}</Typography.Text>
                  {candidate.bankVersions.length > 0 && <Typography.Text type="secondary">Bank versions / 银行版本: {candidate.bankVersions.map(version => `${version.bankName} (${version.version})`).join(", ")}</Typography.Text>}
                  {locked ? <Typography.Text>{candidate.status === "Approved" ? `Approved amount / 已批准金额: ${money(candidate.amount)}` : "Excluded / 已排除"}</Typography.Text> : <>
                    <Space wrap>
                      <Checkbox checked={input.approve} onChange={event => setLoanReviewInputs(current => ({ ...current, [candidate.loanId]: { ...input, approve: event.target.checked, comment: event.target.checked ? input.comment : "Excluded from this payslip." } }))}>Approve / 批准</Checkbox>
                      <InputNumber min={0} max={10000} precision={2} value={input.amount} disabled={!input.approve} onChange={value => setLoanReviewInputs(current => ({ ...current, [candidate.loanId]: { ...input, amount: Number(value ?? 0) } }))} addonBefore="RM" />
                    </Space>
                    <Select
                      className="fullWidth"
                      placeholder="Uploaded by / 上传者"
                      value={input.staffUserId || selectedUploaderId || undefined}
                      onChange={value => setLoanReviewInputs(current => ({ ...current, [candidate.loanId]: { ...input, staffUserId: value } }))}
                      options={candidate.uploaders.map(uploader => ({ value: uploader.staffUserId, label: uploader.staffName }))}
                      disabled={candidate.uploaders.length <= 1}
                    />
                    <Input value={input.comment} maxLength={1000} placeholder="Review comment / 审核备注" onChange={event => setLoanReviewInputs(current => ({ ...current, [candidate.loanId]: { ...input, comment: event.target.value } }))} />
                  </>}
                </Space>
              </div>;
            })}
          </Space>}
          {payrollPreview.filter(candidate => previewSelections[candidate.staffUserId]).map(candidate => {
            const proposed = candidate.draft;
            if (!proposed) return null;
            const currentItems = candidate.existingPayslip ? payrollReviewItems(candidate.existingPayslip) : undefined;
            return <div key={candidate.staffUserId} style={{ marginTop: 16 }}>
              <Typography.Title level={5}>{candidate.staffName || "Employee / 员工"}</Typography.Title>
              {candidate.draft?.monthlyPayrollMethod === "Worker26" && previewGeneratePeriodId && payPeriods.find(period => period.id === previewGeneratePeriodId) && <HrWorkerDayReview period={payPeriods.find(period => period.id === previewGeneratePeriodId)!} staffUserId={candidate.staffUserId} attendance={attendance} leaves={leaveRequests} holidays={publicHolidays} trips={businessTrips} onSaved={() => loadPayrollPreview(candidate.existingPayslip ? candidate.staffUserId : undefined)} />}
              <Descriptions bordered size="small" layout="vertical" column={{ xs: 1, sm: 2, md: 2, lg: 2, xl: 2, xxl: 2 }} items={payrollReviewItems(proposed).map((item, index) => ({
                ...item,
                children: currentItems ? <><Typography.Text type="secondary">Current / 当前: {currentItems[index].children}</Typography.Text><br /><Typography.Text strong>Proposed / 建议: {item.children}</Typography.Text></> : item.children
              }))} />
            </div>;
          })}

        </>}
      </Modal>
    </Space>
  );
}

export function HrRecordFilterControls({
  filters,
  total,
  filtered,
  keywordPlaceholder,
  statusOptions,
  onKeywordChange,
  onStatusChange,
  onClear
}: {
  filters: HrRecordFilters;
  total: number;
  filtered: number;
  keywordPlaceholder: string;
  statusOptions?: Array<{ value: string; label: string }>;
  onKeywordChange: (value: string) => void;
  onStatusChange?: (value?: string) => void;
  onClear: () => void;
}) {
  const filterActive = Boolean(filters.keyword?.trim() || filters.status);

  return (
    <Space wrap size={8} className="toolbarForm pageFilterMobileOnly">
      <Input.Search aria-label={keywordPlaceholder} allowClear placeholder={keywordPlaceholder} value={filters.keyword} style={{ width: 280 }} onChange={(event) => onKeywordChange(event.target.value)} />
      {statusOptions && <Select allowClear placeholder="Status / 状态" value={filters.status} options={statusOptions} style={{ minWidth: 160 }} onChange={onStatusChange} />}
      <Tag color={filterActive ? "blue" : "default"}>{filterActive ? `${filtered} of ${total} matching / 相符` : `${total} record${total === 1 ? "" : "s"} / 记录`}</Tag>
      {filterActive && <Button size="small" onClick={onClear}>Clear filters / 清除筛选</Button>}
    </Space>
  );
}

function leaveFromValues(values: Record<string, unknown>, currentUserId: string, calculatedDays: number): HrLeaveRequest {
  return {
    id: crypto.randomUUID(),
    staffUserId: String(values.staffUserId || currentUserId),
    type: values.type as HrLeaveType,
    status: "Pending",
    startDate: datePickerValueToDateString(values.startDate),
    endDate: datePickerValueToDateString(values.endDate),
    startSession: values.startHalf === "PM" ? "PM" : "AM",
    endSession: values.endHalf === "AM" ? "AM" : "PM",
    days: calculatedDays,
    reason: values.reason ? String(values.reason) : undefined,
    createdAt: new Date().toISOString()
  };
}

function balanceFromPolicyValues(values: Record<string, unknown>, policies: HrLeavePolicy[], balances: HrLeaveBalance[], staffUsers: StaffUser[]): HrLeaveBalance {
  const staffUserId = String(values.staffUserId || "");
  const role = String(values.role || staffPrimaryRole(staffUserId, staffUsers)) as StaffRole;
  const policy = policies.find((item) => item.role === role);
  if (!policy) throw new Error("Set a leave policy for this role first / 请先设置此角色的假期政策");
  const existing = balances.find((item) => item.staffUserId === staffUserId);
  return {
    id: existing?.id || crypto.randomUUID(),
    staffUserId,
    annualLeaveDays: policy.annualLeaveDays,
    medicalLeaveDays: policy.medicalLeaveDays,
    notes: `Applied ${roleLabel(role)} default / 已套用角色默认假期`
  };
}

function adjustmentFromValues(values: Record<string, unknown>): HrLeaveAdjustmentRequest {
  return {
    staffUserId: String(values.staffUserId || ""),
    type: String(values.type || "AnnualLeave") as HrLeaveAdjustmentRequest["type"],
    direction: String(values.direction || "Increase") as HrLeaveAdjustmentRequest["direction"],
    days: Number(values.days ?? 0),
    reason: String(values.reason || "")
  };
}

function calculateLeaveDays(startDate: string, endDate: string, startHalf: "AM" | "PM", endHalf: "AM" | "PM", holidayDates = new Set<string>()) {
  const start = parseDateOnly(startDate);
  const end = parseDateOnly(endDate);
  if (!start || !end || end < start) return 0;

  let days = 0;
  const current = new Date(start);
  while (current <= end) {
    const date = formatDateOnly(current);
    if (!holidayDates.has(date) && isWorkday(current)) {
      const isStart = sameDate(current, start);
      const isEnd = sameDate(current, end);
      if (isStart && isEnd) {
        days += sameDayLeaveValue(startHalf, endHalf);
      } else if (isStart) {
        days += startHalf === "AM" ? 1 : 0.5;
      } else if (isEnd) {
        days += endHalf === "PM" ? 1 : 0.5;
      } else {
        days += 1;
      }
    }
    current.setDate(current.getDate() + 1);
  }

  return Math.max(0, days);
}

function formatDateOnly(value: Date) {
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, "0")}-${String(value.getDate()).padStart(2, "0")}`;
}

function sameDayLeaveValue(startHalf: "AM" | "PM", endHalf: "AM" | "PM") {
  if (startHalf === "AM" && endHalf === "PM") return 1;
  if (startHalf === endHalf) return 0.5;
  return 0;
}

function parseDateOnly(value: string) {
  if (!value) return null;
  const date = new Date(`${value}T00:00:00`);
  return Number.isNaN(date.getTime()) ? null : date;
}

function sameDate(left: Date, right: Date) {
  return left.getFullYear() === right.getFullYear() && left.getMonth() === right.getMonth() && left.getDate() === right.getDate();
}

function isWorkday(date: Date) {
  const day = date.getDay();
  return day !== 0 && day !== 6;
}

function profileFromValues(values: Record<string, unknown>): HrPayrollProfile {
  return {
    id: String(values.id || crypto.randomUUID()),
    staffUserId: String(values.staffUserId || ""),
    monthlyBaseSalary: Number(values.monthlyBaseSalary ?? 0),
    employmentType: values.employmentType === "Hourly" ? "Hourly" : "Monthly",
    monthlyPayrollMethod: values.employmentType === "Hourly" ? "Legacy" : values.monthlyPayrollMethod === "Worker26" ? "Worker26" : values.monthlyPayrollMethod === "ClericalCalendar" ? "ClericalCalendar" : "Legacy",
    hourlyRate: Number(values.hourlyRate ?? 0),
    overtimeHours: Number(values.overtimeHours ?? 0),
    overtimeRate: Number(values.overtimeRate ?? 0),
    allowances: Number(values.allowances ?? 0),
    manualDeductions: Number(values.manualDeductions ?? 0),
    notes: values.notes ? String(values.notes) : undefined
  };
}

export function payPeriodFromValues(values: Record<string, unknown>): HrPayPeriod {
  return {
    id: crypto.randomUUID(),
    name: payPeriodNameFromValue(values.payPeriod ?? values.name),
    startDate: datePickerValueToDateString(values.startDate),
    endDate: datePickerValueToDateString(values.endDate),
    workingDays: Number(values.workingDays ?? 22),
    createdAt: new Date().toISOString()
  };
}

export function payPeriodDefaults(value: dayjs.Dayjs) {
  const payPeriod = value.startOf("month");
  const startDate = payPeriod.startOf("month");
  const endDate = payPeriod.endOf("month");
  let workingDays = 0;
  for (let date = startDate; date.isBefore(endDate) || date.isSame(endDate, "day"); date = date.add(1, "day")) {
    if (date.day() !== 0 && date.day() !== 6) workingDays += 1;
  }

  return { payPeriod, startDate, endDate, workingDays };
}

export function shouldShowOptionalMcUpload(type?: HrLeaveType) {
  return type === "MedicalLeave";
}

export function datePickerValueToDateString(value: unknown) {
  if (dayjs.isDayjs(value)) return value.format("YYYY-MM-DD");
  return typeof value === "string" ? value : "";
}

export function payPeriodNameFromValue(value: unknown) {
  if (dayjs.isDayjs(value)) return value.format("MMMM YYYY");
  const parsed = dayjs(String(value || ""));
  return parsed.isValid() ? parsed.format("MMMM YYYY") : "";
}

function staffLabel(staff: StaffUser) {
  return `${staff.displayName || staff.email} / ${staff.email}`;
}

function staffName(id: string, staffUsers: StaffUser[]) {
  const staff = staffUsers.find((item) => item.id === id || item.email === id);
  return staff?.displayName || staff?.email || "Unknown staff / 未知员工";
}

function staffPrimaryRole(id: string, staffUsers: StaffUser[]): StaffRole {
  return staffUsers.find((staff) => staff.id === id)?.roles[0] ?? "Sales";
}

function roleLabel(role: StaffRole) {
  return {
    BossAdmin: "Admin / 管理员",
    Sales: "Broker",
    Loan: "Loan / 贷款",
    Delivery: "Delivery / 出车",
    Finance: "Finance / 财务",
    Repair: "Repair / 整备",
    HrSalary: "HR Payroll / 人事薪资",
    OfficeAdmin: "Office Admin / 文员"
  }[role];
}

function defaultLeaveLabel(role: StaffRole, policies: HrLeavePolicy[]) {
  const policy = policies.find((item) => item.role === role);
  return policy ? `AL ${policy.annualLeaveDays} / MC ${policy.medicalLeaveDays}` : "-";
}

function shortformLabel(short: string, long: string) {
  return `${short} / ${long}`;
}

function formatDateTime(value?: string) {
  if (!value) return "-";
  return new Date(value).toLocaleString(undefined, { hour: "2-digit", minute: "2-digit" });
}

function formatLiveClock(value: Date) {
  return value.toLocaleTimeString(undefined, { hour: "2-digit", minute: "2-digit", second: "2-digit" });
}

function formatLiveDate(value: Date) {
  return value.toLocaleDateString(undefined, { weekday: "short", year: "numeric", month: "short", day: "numeric" });
}

function payPeriodName(id: string, payPeriods: HrPayPeriod[]) {
  return payPeriods.find((period) => period.id === id)?.name || "Unknown period / 未知月份";
}

function money(value?: number) {
  return `RM ${new Intl.NumberFormat("en-MY", { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(Number(value ?? 0))}`;
}

function payrollReviewItems(slip: HrPayslip) {
  return [
    { key: "type", label: "Employment / 雇用类型", children: slip.employmentType === "Hourly" ? "Hourly / 时薪" : "Monthly / 月薪" },
    { key: "method", label: "Calculation / 计算方式", children: slip.monthlyPayrollMethod === "Worker26" ? "Worker 26-day / 工人26天" : slip.monthlyPayrollMethod === "ClericalCalendar" ? "Clerical calendar days / 文职日历天" : "Existing method / 原方式" },
    { key: "days", label: "Salary divisor / 计算天数", children: String(slip.workingDays) },
    { key: "credited", label: "Reviewed credited days / 已核对计薪天数", children: slip.reviewedCreditedDays == null ? "–" : String(slip.reviewedCreditedDays) },
    { key: "workerExtra", label: "Extra credited days / 额外计薪天数", children: money(slip.workerExtraDayPay ?? 0) },
    { key: "workerDeduction", label: "Credited-day deficit / 计薪天数不足", children: money(slip.workerDayDeduction ?? 0) },
    { key: "dayNotes", label: "Day review / 天数核对", children: slip.dayReviewNotes || "–" },
    { key: "base", label: "Base salary / 底薪", children: money(slip.baseSalary) },
    { key: "daily", label: "Daily salary / 日薪", children: money(slip.dailySalary) },
    { key: "hours", label: "Hours / 工作小时", children: String(slip.workedHours) },
    { key: "rate", label: "Hourly rate / 时薪", children: money(slip.hourlyRate) },
    { key: "attendance", label: "Attendance pay / 出勤薪资", children: money(slip.attendancePay) },
    { key: "ot", label: "Overtime / 加班费", children: money(slip.overtimePay) },
    { key: "bonus", label: "Bonus / 奖金", children: money(slip.bonus ?? 0) },
    { key: "allowances", label: "Allowances / 津贴", children: money(slip.allowances) },
    { key: "adminCommission", label: `Admin loan document commission (${slip.adminLoanClaimCount ?? 0}) / 行政贷款文件佣金`, children: money(slip.adminLoanCommission ?? 0) },
    { key: "unpaidDays", label: "Unpaid leave days / 无薪假天数", children: String(slip.unpaidLeaveDays) },
    { key: "unpaid", label: "Unpaid leave deduction / 无薪假扣款", children: money(slip.unpaidLeaveDeduction) },
    { key: "manual", label: "Manual deductions / 手动扣款", children: money(slip.manualDeductions) },
    { key: "gross", label: "Gross pay / 应发薪资", children: money(slip.grossPay) },
    ...statutoryFields.map(([key, label]) => ({ key, label, children: slip[key] == null ? "Not recorded / 未填写" : money(slip[key]!) })),
    { key: "reference", label: "Calculation reference / 计算依据", children: slip.statutoryReference || "Not recorded / 未填写" },
    { key: "net", label: "Pay amount / 薪资金额", children: `${payrollAmountLabel(slip)}: ${money(slip.netPay)}` }
  ];
}

function tablePagination(pageSize = hrRecordPageSize): TablePaginationConfig {
  return {
    pageSize,
    showSizeChanger: true, pageSizeOptions: [10, 20, 30],
    showTotal: (total, range) => `${range[0]}-${range[1]} of ${total} / 共 ${total} 条`
  };
}

function hrRecordEmptyText(total: number, filtered: number, emptyText: string, filteredEmptyText: string) {
  return total > 0 && filtered === 0 ? filteredEmptyText : emptyText;
}

function availabilityTypeLabel(kind: HrAvailabilityCalendarItem["kind"]) {
  return kind === "Outstation" ? "Outstation / 外勤" : "Leave / 请假";
}

function leaveDateRangeLabel({ startDate, endDate, startSession, endSession }: Pick<HrAvailabilityCalendarItem, "startDate" | "endDate" | "startSession" | "endSession">) {
  const startHalf = startSession?.toUpperCase();
  const endHalf = endSession?.toUpperCase();
  if (startDate === endDate) {
    return startHalf && startHalf === endHalf ? `${startDate} (${startHalf})` : startDate;
  }
  return `${startDate}${startHalf === "PM" ? " (PM)" : ""} to ${endDate}${endHalf === "AM" ? " (AM)" : ""}`;
}

function leaveTypeLabel(type: HrLeaveType) {
  return {
    AnnualLeave: "Annual Leave / 年假",
    MedicalLeave: "Medical Leave / 病假",
    EmergencyLeave: "Emergency Leave / 紧急假",
    UnpaidLeave: "Unpaid Leave / 无薪假"
  }[type];
}

function leaveStatusLabel(status: HrLeaveStatus) {
  return {
    Pending: "Pending / 待处理",
    Approved: "Approved / 已批准",
    Rejected: "Rejected / 已拒绝",
    Cancelled: "Cancelled / 已取消"
  }[status];
}

function attendanceStatusLabel(status: HrAttendanceRecord["status"]) {
  return {
    Present: "Present / 出勤",
    Late: "Late / 迟到",
    HalfDay: "Half day / 半天",
    Absent: "Absent / 缺勤"
  }[status];
}

function attendanceStatusColor(status: HrAttendanceRecord["status"]) {
  return status === "Present" ? "green" : status === "Late" ? "orange" : status === "Absent" ? "red" : "blue";
}

function attendanceVerificationMethodLabel(method: HrAttendanceRecord["verificationMethod"]) {
  return method === "OfficeIp" ? "Office IP / 办公室网络" : method === "OfficeQr" ? "Office QR / 办公室二维码" : method === "Outstation" ? "Outstation / 外勤" : method === "ManualException" ? "Manual Exception / 人工例外" : "Manual / 手动";
}

export function malaysiaBusinessDate(date = new Date()) {
  return new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Kuala_Lumpur", year: "numeric", month: "2-digit", day: "2-digit" }).format(date);
}

export function canCancelBusinessTrip(trip: HrBusinessTrip, malaysiaDate: string) {
  return (trip.status === "Pending" || trip.status === "Approved") && trip.endDate >= malaysiaDate;
}

export function businessTripCancellationMessage(trip: HrBusinessTrip, malaysiaDate: string) {
  if (trip.status === "Rejected") return "No action — request was rejected / 无可操作项，申请已拒绝";
  if (trip.status === "Cancelled") return "No action — request was cancelled / 无可操作项，申请已取消";
  if (trip.endDate < malaysiaDate) return "Cancellation unavailable — trip has ended / 无法取消，行程已结束";
  return "No action available / 无可用操作";
}

function businessTripCoversDate(trip: HrBusinessTrip, date: string) {
  return trip.status === "Approved" && trip.startDate <= date && trip.endDate >= date;
}

function businessTripStatusLabel(status: HrBusinessTripStatus) {
  return status === "Approved" ? "Approved / 已批准" : status === "Rejected" ? "Rejected / 已拒绝" : status === "Cancelled" ? "Cancelled / 已取消" : "Pending / 待审批";
}

function businessTripStatusColor(status: HrBusinessTripStatus) {
  return status === "Approved" ? "green" : status === "Rejected" ? "red" : status === "Cancelled" ? "default" : "orange";
}

export function businessTripFromValues(values: Record<string, unknown>, fallbackStaffUserId: string): HrBusinessTrip {
  return {
    id: crypto.randomUUID(),
    staffUserId: String(values.staffUserId || fallbackStaffUserId),
    status: "Pending",
    startDate: datePickerValueToDateString(values.startDate),
    endDate: datePickerValueToDateString(values.endDate),
    location: String(values.location || "").trim(),
    purpose: String(values.purpose || "").trim(),
    isUrgentException: Boolean(values.isUrgentException),
    requestedAt: new Date().toISOString()
  };
}

function employmentTypeLabel(type: HrPayslip["employmentType"]) {
  return type === "Hourly" ? <Tag color="purple">Hourly / 时薪</Tag> : <Tag color="blue">Monthly / 月薪</Tag>;
}

function payslipStatusLabel(status: HrPayslip["status"]) {
  return ({ Draft: "Draft / 草稿", Generated: "Legacy / 旧薪资单", PendingFinance: "Finance review / 财务审核", PendingBoss: "Admin review / 管理员审核", Published: "Published / 已发布" })[status];
}

function leaveAdjustmentTypeLabel(type: HrLeaveAdjustment["type"]) {
  return type === "AnnualLeave" ? "AL / Annual Leave / 年假" : "MC / Medical Leave / 病假";
}

function leaveAdjustmentDirectionLabel(direction: HrLeaveAdjustment["direction"]) {
  return direction === "Increase" ? "Increase / 增加" : "Decrease / 减少";
}

function leaveStatusColor(status: HrLeaveStatus) {
  return status === "Approved" ? "green" : status === "Rejected" ? "red" : status === "Cancelled" ? "default" : "orange";
}
