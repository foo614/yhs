import { staffAttendanceReview } from "./attendanceReview";
import { malaysiaDate, malaysiaInput, malaysiaUtc } from "./HrAttendanceWorkflow";
import { PayslipStatusTag, payrollActions, HrStatutorySummary, statutoryPreviewValues } from "./HrPayrollReview";
import type { CurrentUser, HrPayslip } from "../../api";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import dayjs from "dayjs";
import type { HrAttendanceDashboardSummary } from "../../api";
import { canCancelBusinessTrip, malaysiaBusinessDate } from "./HrSalaryPage";
import { HrAttendanceDashboard, HrRecordFilterControls, HrSalaryPage, businessTripFromValues, businessTripSearchText, datePickerValueToDateString, filterHrRecords, leavePolicyTableConfig, paginateHrRecords, payrollSelectionsFromPreview, payPeriodDefaults, payPeriodFromValues, profileFromValues, shouldShowOptionalMcUpload, submitHrDecision, withHrRecordFilterValue } from "./HrSalaryPage";

describe("HR record list helpers", () => {
  it.each([
    ["Pending", "2026-09-19", false],
    ["Approved", "2026-09-19", false],
    ["Pending", "2026-09-20", true],
    ["Approved", "2026-09-20", true],
    ["Approved", "2026-09-21", true],
    ["Rejected", "2026-09-21", false],
    ["Cancelled", "2026-09-21", false]
  ] as const)("cancellation eligibility for %s ending %s is %s", (status, endDate, allowed) => {
    const trip = { id: "trip-1", staffUserId: "staff-1", status, startDate: "2026-09-18", endDate, location: "Kulai", purpose: "Customer visit", isUrgentException: false, requestedAt: "2026-09-18T00:00:00Z" };
    expect(canCancelBusinessTrip(trip, "2026-09-20")).toBe(allowed);
  });

  it("uses the Malaysia date across UTC midnight boundaries", () => {
    expect(malaysiaBusinessDate(new Date("2026-09-19T15:59:59Z"))).toBe("2026-09-19");
    expect(malaysiaBusinessDate(new Date("2026-09-19T16:00:00Z"))).toBe("2026-09-20");
    expect(malaysiaBusinessDate(new Date("2026-09-20T00:00:00Z"))).toBe("2026-09-20");
  });

  const records = [
    { label: "Alicia Tan annual leave", status: "Pending" },
    { label: "Ben Lim medical leave", status: "Approved" },
    { label: "Alicia Tan attendance", status: "Present" }
  ];

  it("applies keyword and status filters to the same record set", () => {
    expect(filterHrRecords(records, { keyword: " alicia " }, (record) => record.label, (record) => record.status))
      .toEqual([records[0], records[2]]);
    expect(filterHrRecords(records, { keyword: "leave", status: "Approved" }, (record) => record.label, (record) => record.status))
      .toEqual([records[1]]);
  });

  it("clamps an out-of-range page and returns ten records per page by default", () => {
    const page = paginateHrRecords(Array.from({ length: 12 }, (_, index) => index + 1), 9);

    expect(page.current).toBe(2);
    expect(page.items).toEqual([11, 12]);
    expect(paginateHrRecords(records, 0).current).toBe(1);
  });

  it("preserves spaces while a multi-word keyword is being typed", () => {
    expect(withHrRecordFilterValue({}, "keyword", "Alicia ")).toEqual({ keyword: "Alicia " });
    expect(withHrRecordFilterValue({ keyword: "Alicia " }, "keyword", "Alicia T")).toEqual({ keyword: "Alicia T" });
  });

  it("filters the manager business trip queue by visible details and status", () => {
    const trips = [
      { id: "trip-1", staffUserId: "staff-1", status: "Pending" as const, startDate: "2026-08-29", endDate: "2026-08-30", location: "Kulai", purpose: "Customer visit", isUrgentException: false, requestedAt: "2026-08-28T08:00:00Z" },
      { id: "trip-2", staffUserId: "staff-2", status: "Approved" as const, startDate: "2026-09-01", endDate: "2026-09-01", location: "Muar", purpose: "Stock inspection", isUrgentException: false, requestedAt: "2026-08-28T09:00:00Z" }
    ];
    const staffNames: Record<string, string> = { "staff-1": "Alicia Tan", "staff-2": "Ben Lim" };

    expect(filterHrRecords(
      trips,
      { keyword: "kulai", status: "Pending" },
      (trip) => businessTripSearchText(trip, staffNames[trip.staffUserId]),
      (trip) => trip.status
    )).toEqual([trips[0]]);
    expect(businessTripSearchText(trips[1], staffNames[trips[1].staffUserId])).toContain("Stock inspection");
  });

  it("keeps the keyword input visible alongside status filters", () => {
    const markup = renderToStaticMarkup(createElement(HrRecordFilterControls, {
      filters: { keyword: "Alicia" },
      total: 3,
      filtered: 2,
      keywordPlaceholder: "Search staff or date",
      statusOptions: [{ value: "Present", label: "Present" }],
      onKeywordChange: () => {},
      onStatusChange: () => {},
      onClear: () => {}
    }));

    expect(markup).toContain('placeholder="Search staff or date"');
    expect(markup).toContain("2 of 3 matching");
    expect(markup).toContain("Clear filters");
  });

  it("keeps policy editing to the existing rows and disables row creation", () => {
    expect(leavePolicyTableConfig).toEqual({
      pagination: false
    });
  });

  it("formats month and date picker values into the existing pay-period contract", () => {
    const period = payPeriodFromValues({
      payPeriod: dayjs("2026-06-01"),
      startDate: dayjs("2026-06-01"),
      endDate: dayjs("2026-06-30"),
      workingDays: 22
    });

    expect(period).toMatchObject({
      name: "June 2026",
      startDate: "2026-06-01",
      endDate: "2026-06-30",
      workingDays: 22
    });
    expect(datePickerValueToDateString("2026-07-01")).toBe("2026-07-01");
  });

  it("uses the refreshed payroll preview token after special-loan review", () => {
    expect(payrollSelectionsFromPreview([
      { staffUserId: "staff-1", staffName: "Alicia", existingPayslip: null, draft: null, action: "Prepare", blockingReason: null, previewToken: "fresh-token" },
      { staffUserId: "staff-2", staffName: "Ben", existingPayslip: null, draft: null, action: "Prepare", blockingReason: null, previewToken: null }
    ], { "staff-1": "Prepare", "staff-2": "Prepare" })).toEqual([
      { staffUserId: "staff-1", action: "Prepare", previewToken: "fresh-token" }
    ]);
  });

  it("fills the selected month's boundaries and Monday-to-Friday working days", () => {
    const defaults = payPeriodDefaults(dayjs("2026-02-14"));

    expect(defaults.payPeriod.format("YYYY-MM-DD")).toBe("2026-02-01");
    expect(defaults.startDate.format("YYYY-MM-DD")).toBe("2026-02-01");
    expect(defaults.endDate.format("YYYY-MM-DD")).toBe("2026-02-28");
    expect(defaults.workingDays).toBe(20);
  });

  it("maps business trip date pickers to the API shape with a valid request id", () => {
    const trip = businessTripFromValues({
      staffUserId: "staff-1",
      startDate: dayjs("2026-09-24"),
      endDate: dayjs("2026-09-25"),
      location: "Kluang Mall",
      purpose: "Customer visit",
      isUrgentException: true
    }, "fallback-staff");

    expect(trip).toMatchObject({
      staffUserId: "staff-1",
      startDate: "2026-09-24",
      endDate: "2026-09-25",
      location: "Kluang Mall",
      purpose: "Customer visit",
      isUrgentException: true
    });
    expect(trip.id).toEqual(expect.any(String));
    expect(trip.id).not.toBe("");
  });

  it("shows the optional MC picker only for medical leave", () => {
    expect(shouldShowOptionalMcUpload("MedicalLeave")).toBe(true);
    expect(shouldShowOptionalMcUpload("AnnualLeave")).toBe(false);
  });

  it("contains a rejected parent decision and returns a staff-facing error", async () => {
    const errors: string[] = [];

    await expect(submitHrDecision(async () => { throw new Error("Request failed with status (500)"); }, (message) => errors.push(message))).resolves.toBe(false);

    expect(errors).toEqual(["The server could not complete this request. Please try again. If the problem continues, contact an administrator."]);
  });
});

describe("HR attendance dashboard", () => {
  const populatedSummary = {
    today: "2026-11-23",
    checkedInToday: 1,
    checkedOutToday: 0,
    openSessionsToday: 1,
    officeQrSessionsToday: 0,
    manualSessionsToday: 1,
    outstationSessionsToday: 0,
    pendingBusinessTripRequests: 0,
    activeOutstationToday: 0,
    upcomingApprovedTrips: 0,
    fullDayLeaveToday: 1,
    outstationToday: 1,
    scheduledReviewToday: 1,
    days: [{
      date: "2026-11-23",
      checkedIn: 1,
      fullDayLeave: 1,
      outstation: 1,
      scheduledReview: 1,
      people: [
        { staffUserId: "staff-1", staffDisplayName: "Alicia Tan", checkedIn: true, checkedOut: false, fullDayLeave: false, outstation: false, needsCheckInReview: false, firstCheckInAt: "2026-11-23T01:00:00Z", verificationMethod: "Manual" },
        { staffUserId: "staff-2", staffDisplayName: "Ben Lim", checkedIn: false, checkedOut: false, fullDayLeave: true, outstation: false, needsCheckInReview: false },
        { staffUserId: "staff-3", staffDisplayName: "Chong Wei", checkedIn: false, checkedOut: false, fullDayLeave: false, outstation: true, needsCheckInReview: false },
        { staffUserId: "staff-4", staffDisplayName: "Devi Rao", checkedIn: false, checkedOut: false, fullDayLeave: false, outstation: false, needsCheckInReview: true, scheduledStartAt: "2026-11-23T01:00:00Z", scheduledEndAt: "2026-11-23T09:00:00Z" }
      ]
    }]
  } satisfies HrAttendanceDashboardSummary;

  it("counts checked-in dates per staff ID and keeps zero-attendance staff in the review", () => {
    const today = populatedSummary.days[0];
    const earlier = { ...today, date: "2026-11-22", people: [today.people[0]] };
    const rows = staffAttendanceReview([earlier, today], [{ id: "no-records", displayName: "Alicia Tan" }]);
    expect(rows.map(row => [row.id, row.attended])).toEqual([
      ["staff-1", 2], ["no-records", 0], ["staff-2", 0], ["staff-3", 0], ["staff-4", 0]
    ]);
    expect(rows[0].records.map(record => record.date)).toEqual([today.date, earlier.date]);
    expect(rows[1].records).toEqual([]);
  });

  it("shows today's staff by status and provides named attendance detail actions", () => {
    const markup = renderToStaticMarkup(createElement(HrAttendanceDashboard, {
      summary: populatedSummary,
      onReviewAttendance: () => {}
    }));

    expect(markup).toContain("Today’s workforce / 今日员工状态");
    expect(markup).toContain("Alicia Tan");
    expect(markup).toContain("Ben Lim");
    expect(markup).toContain("Chong Wei");
    expect(markup).toContain("Devi Rao");
    expect(markup).toContain("Missing or incomplete schedules are never marked absent automatically");
    expect(markup).toMatch(/<button[^>]*aria-haspopup="dialog"[^>]*><span>Devi Rao<\/span><\/button>/);
    expect(markup).toContain("Review attendance / 核对打卡");
    expect(markup).not.toContain("leave reason");
  });

  it("keeps the personal punch log available when attendance analytics are missing", () => {
    const punchLog = createElement("div", { id: "personal-punch-log" });
    for (const summary of [populatedSummary, null]) {
      const markup = renderToStaticMarkup(createElement(HrAttendanceDashboard, { summary, punchLog }));
      expect(markup).toContain('id="personal-punch-log"');
      expect(markup).not.toContain("Export Excel");
    }
  });

  it("removes the attendance reminders card while retaining the page API compatibility props", () => {
    const noOp = async () => {};
    const props: Parameters<typeof HrSalaryPage>[0] = {
      currentUser: { isAuthenticated: true, id: "staff-1", name: "Alicia Tan", roles: ["HrSalary"] },
      staffUsers: [{ id: "staff-1", email: "alicia@example.com", displayName: "Alicia Tan", roles: ["HrSalary"], isActive: true }],
      attendance: [],
      attendanceDashboard: populatedSummary,
      availabilityCalendar: [],
      attendanceReminders: [],
      attendanceReminderPolicies: [],
      bossCalendar: [],
      attendanceNetworks: [],
      leaveRequests: [],
      leaveBalances: [],
      leavePolicies: [],
      leaveAdjustments: [],
      payrollProfiles: [],
      payPeriods: [],
      payslips: [],
      attendanceQrChallenge: null,
      businessTrips: [],
      onClearAttendanceQrToken: noOp,
      onCheckIn: noOp,
      onCheckOut: noOp,
      onCreateQrChallenge: noOp,
      onRedeemQr: noOp,
      onCreateBusinessTrip: noOp,
      onDecideBusinessTrip: noOp,
      onCancelBusinessTrip: noOp,
      onStartOutstation: noOp,
      onEndOutstation: noOp,
      onUpdateReminderPolicy: noOp,
      onLoadBossCalendar: noOp,
      onSaveAttendanceNetwork: noOp,
      onCreateLeave: async (leave) => leave,
      onDecideLeave: noOp,
      onUploadMc: noOp,
      mcContentUrl: () => "",
      onUpdateBalance: noOp,
      onUpdatePolicy: noOp,
      onCreateAdjustment: noOp,
      onUpdatePayrollProfile: noOp,
      onCreatePayPeriod: async period => period,
      onGeneratePayslips: noOp
    };

    const markup = renderToStaticMarkup(createElement(HrSalaryPage, props));

    expect(markup).not.toContain("Attendance Reminders / 打卡提醒");
    expect(markup).not.toContain("Reminder settings / 提醒设置");
    expect(markup).not.toContain("Attendance Dashboard / 打卡概览");
    expect(markup).toContain("Today’s workforce / 今日员工状态");
    expect(markup).toContain('aria-label="Punch log / 打卡明细"');

    const officeMarkup = renderToStaticMarkup(createElement(HrSalaryPage, {
      ...props,
      currentUser: { isAuthenticated: true, id: "staff-1", name: "Alicia Tan", roles: ["OfficeAdmin"] }
    }));
    expect(officeMarkup).toContain("Staff Calendar / 员工日历");
    expect(officeMarkup).toContain("Leave / MC");
    expect(officeMarkup).toContain("Manual Check In / 手动上班");
    expect(officeMarkup).not.toContain("Payroll setup / 薪资设置");
    expect(officeMarkup).not.toContain("Request HR correction / 申请HR更正");
  });
});


describe("HR attendance corrections and payroll review", () => {
  it("requires explicit standard eligibility and leaves PCB out of calculated contributions", () => {
    expect(profileFromValues({}).standardMalaysianContributions).toBe(false);
    expect(profileFromValues({ standardMalaysianContributions: true }).standardMalaysianContributions).toBe(true);
    const values = statutoryPreviewValues({ employeeEpf: 110, employerEpf: 130, employeeSocso: 5, employerSocso: 17, employeeEis: 2, employerEis: 2, epfWages: 1000, socsoWages: 1000, reference: "MY-AUTO: example" });
    expect(values.employeeEpf).toBe(110);
    expect(values).not.toHaveProperty("pcb");
    expect(values).not.toHaveProperty("epfWages");
  });
  it("shows approval progress using the stored payroll statuses", () => {
    for (const [status, label, color] of [
      ["Draft", "Draft / 草稿", "default"],
      ["PendingBoss", "Pending Approval / 待审批", "orange"],
      ["Published", "Confirmed / 已确认", "green"],
    ] as const) {
      const markup = renderToStaticMarkup(createElement(PayslipStatusTag, { status }));
      expect(markup).toContain(label);
      expect(markup).toContain("ant-tag-" + color);
    }
  });

  it("keeps Malaysian date and entered clock times independent of browser timezone", () => {
    expect(malaysiaDate(new Date("2026-09-19T23:00:00Z"))).toBe("2026-09-20");
    expect(malaysiaInput("2026-09-19T23:00:00Z")?.format("YYYY-MM-DD HH:mm")).toBe("2026-09-20 07:00");
    expect(malaysiaUtc(dayjs("2026-09-20T07:00:00"))).toBe("2026-09-19T23:00:00.000Z");
  });
  it("offers direct Boss Admin approval while preserving separation of duties", () => {
    const slip = { status: "PendingBoss", staffUserId: "worker", preparedBy: "hr", submittedBy: "hr" } as HrPayslip;
    const finance = { id: "finance", roles: ["Finance"] } as CurrentUser;
    const boss = { id: "boss", roles: ["BossAdmin"] } as CurrentUser;
    expect(payrollActions({ ...slip, status: "Draft" }, { id: "hr", roles: ["HrSalary"] } as CurrentUser)).toEqual(["Submit"]);
    expect(payrollActions(slip, finance)).toEqual([]);
    expect(payrollActions(slip, boss)).toEqual(["BossApprove", "Return"]);
    expect(payrollActions(slip, { ...boss, id: "hr" })).toEqual(["Return"]);
    expect(payrollActions(slip, { ...boss, id: "worker" })).toEqual(["Return"]);
    expect(payrollActions({ ...slip, status: "Published" }, boss)).toEqual([]);
  });
  it("shows missing statutory inputs distinctly from explicit zero", () => {
    const markup = renderToStaticMarkup(createElement(HrStatutorySummary, { slip: { employeeEpf: 0 } as HrPayslip }));
    expect(markup).toContain("RM 0.00");
    expect(markup).toContain("Not entered");
    expect(markup).toContain("Employer SOCSO");
    expect(markup).toContain("PCB");
  });
});
