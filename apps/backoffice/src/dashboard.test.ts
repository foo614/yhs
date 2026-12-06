import { describe, expect, it } from "vitest";
import { dashboardActionWorkload, filterDashboardActions, dashboardAnalyticsPeriodForPreset, dashboardDrilldownFromRouteUrl, dashboardMetricTarget, dashboardPriorityEntries, dashboardReminderTarget, filterDashboardReminders, financeRiskTarget, priorityActionTarget, reminderDueLabel, reminderDueTagColor, sidebarActionBadges, singaporeTodayIsoDate, urgentDashboardReminders } from "./dashboard";
import type { DashboardReminder } from "./api";

describe("dashboard reminder helpers", () => {
  it("counts pending Loan work in the sidebar while routing to the loan list", () => {
    const badges = sidebarActionBadges(
      [{ type: "LoanFollowUp", title: "Loan", vehiclePlate: "AAA1", vehicleId: "vehicle-1", dueDate: "2026-05-30" }],
      [{ type: "LeadFollowUp", title: "Lead", target: "Leads", dueDate: "2026-06-02" }],
      "2026-05-31"
    );
    expect(badges["/loans"]).toEqual({ count: 1, urgent: true, target: "/loans" });
    expect(badges["/leads"]).toEqual({ count: 1, urgent: false, target: "/leads" });
  });

  it("labels Daily Spend through the ten-day due-soon boundary without changing other reminders", () => {
    expect(reminderDueLabel({ type: "DailySpendDue", dueDate: "2026-05-30" }, "2026-05-31")).toBe("Overdue");
    expect(reminderDueLabel({ type: "DailySpendDue", dueDate: "2026-05-31" }, "2026-05-31")).toBe("Due today");
    expect(reminderDueLabel({ type: "DailySpendDue", dueDate: "2026-06-10" }, "2026-05-31")).toBe("Due soon");
    expect(reminderDueLabel({ type: "DailySpendDue", dueDate: "2026-06-11" }, "2026-05-31")).toBe("Upcoming");
    expect(reminderDueLabel({ type: "SettlementDue", dueDate: "2026-06-01" }, "2026-05-31")).toBe("Upcoming");
  });

  it("keeps Daily Spend due soon lower urgency than overdue and due today", () => {
    expect(reminderDueTagColor({ type: "DailySpendDue", dueDate: "2026-05-30" }, "2026-05-31")).toBe("red");
    expect(reminderDueTagColor({ type: "DailySpendDue", dueDate: "2026-05-31" }, "2026-05-31")).toBe("orange");
    expect(reminderDueTagColor({ type: "DailySpendDue", dueDate: "2026-06-01" }, "2026-05-31")).toBe("blue");
    expect(reminderDueTagColor({ type: "SettlementDue", dueDate: "2026-06-01" }, "2026-05-31")).toBe("default");
  });

  it("filters dashboard reminders by type and due bucket", () => {
    const reminders: DashboardReminder[] = [
      { type: "LoanFollowUp", title: "Loan", vehiclePlate: "AAA1", vehicleId: "vehicle-1", dueDate: "2026-05-30" },
      { type: "SettlementDue", title: "Settlement", vehiclePlate: "BBB2", vehicleId: "vehicle-2", dueDate: "2026-05-31" },
      { type: "DailySpendDue", title: "Daily soon", vehiclePlate: "General", vehicleId: "vehicle-3", dueDate: "2026-06-03" },
      { type: "PaymentBankFollowUp", title: "Bank", vehiclePlate: "CCC3", vehicleId: "vehicle-4", dueDate: "2026-06-03" }
    ];

    expect(filterDashboardReminders(reminders, { due: "Overdue" }, "2026-05-31").map((reminder) => reminder.title)).toEqual(["Loan"]);
    expect(filterDashboardReminders(reminders, { type: "SettlementDue", due: "DueToday" }, "2026-05-31").map((reminder) => reminder.title)).toEqual(["Settlement"]);
    expect(filterDashboardReminders(reminders, { type: "DailySpendDue", due: "DueSoon" }, "2026-05-31").map((reminder) => reminder.title)).toEqual(["Daily soon"]);
    expect(filterDashboardReminders(reminders, { type: "All", due: "Upcoming" }, "2026-05-31").map((reminder) => reminder.title)).toEqual(["Bank"]);
  });

  it("maps dashboard drill-downs to module targets", () => {
    expect(dashboardMetricTarget("payments")).toBe("/finance?tab=payments&attention=open");
    expect(dashboardMetricTarget("sold")).toBe("/vehicles?dashboard=sold");
    expect(dashboardMetricTarget("sold", { from: "2026-06-01", to: "2026-06-30" })).toBe("/vehicles?dashboard=sold&from=2026-06-01&to=2026-06-30");
    expect(dashboardMetricTarget("profit", { from: "2026-06-01", to: "2026-06-30" })).toBe("/vehicles?dashboard=profit");
    expect(dashboardMetricTarget("watch")).toBe("/vehicles?dashboard=watch");
    expect(financeRiskTarget("Unpaid Settlement")).toBe("/finance?tab=settlements&attention=open");
    expect(dashboardReminderTarget({
      type: "DebtRecoveryFollowUp",
      vehicleId: "vehicle 1"
    })).toBe("/finance?tab=debt&vehicleId=vehicle%201&attention=open");
    expect(dashboardReminderTarget({ type: "DailySpendDue", vehicleId: "vehicle-1" })).toBe("/finance?tab=daily&attention=dueSoon");
    expect(priorityActionTarget({ type: "SettlementDue", target: "Finance" })).toBe("/finance?tab=settlements&attention=due");
    expect(priorityActionTarget({ type: "SettlementDue", target: "Finance", vehicleId: "same-vehicle", sourceType: "SettlementReminder", sourceId: "specific-id" })).toBe("/finance?tab=settlements&settlementId=specific-id");
    expect(priorityActionTarget({ type: "RepairWorkInProgress", target: "Repairs", vehicleId: "same-vehicle", sourceType: "RepairJob", sourceId: "repair-two" })).toBe("/repairs?repairId=repair-two");
    expect(priorityActionTarget({ type: "LeaveApproval", target: "HrSalary", sourceType: "HrLeaveRequest", sourceId: "leave-two" })).toBe("/hr-salary?leaveId=leave-two");
    expect(dashboardReminderTarget({ type: "SettlementCollectionDue", sourceType: "SettlementReminder", sourceId: "id with space" })).toBe("/finance?tab=settlements&settlementId=id%20with%20space");
    expect(dashboardDrilldownFromRouteUrl("/finance?tab=settlements&settlementId=specific-id").settlementId).toBe("specific-id");
    expect(priorityActionTarget({ type: "PaymentVoucherFollowUp", target: "Finance" })).toBe("/finance?tab=vouchers&attention=open");
    expect(priorityActionTarget({ type: "DailySpendDue", target: "Finance" })).toBe("/finance?tab=daily&attention=dueSoon");
  });

  it("puts overdue reminders first in the boss priority queue", () => {
    const reminders: DashboardReminder[] = [
      { type: "LoanFollowUp", title: "Due today", vehiclePlate: "TODAY1", vehicleId: "vehicle-1", dueDate: "2026-05-31" },
      { type: "SettlementDue", title: "Older overdue", vehiclePlate: "OLD1", vehicleId: "vehicle-2", dueDate: "2026-05-29", amount: 1000 },
      { type: "PaymentStatusFollowUp", title: "Later overdue", vehiclePlate: "LATE1", vehicleId: "vehicle-3", dueDate: "2026-05-30", amount: 5000 },
      { type: "DailySpendDue", title: "Daily soon", vehiclePlate: "General", vehicleId: "vehicle-4", dueDate: "2026-06-03", amount: 500 },
      { type: "PaymentBankFollowUp", title: "Upcoming", vehiclePlate: "NEXT1", vehicleId: "vehicle-4", dueDate: "2026-06-01" }
    ];

    expect(urgentDashboardReminders(reminders, "2026-05-31").map((reminder) => reminder.title)).toEqual(["Older overdue", "Later overdue", "Due today", "Daily soon"]);
  });

  it("merges role actions into the dashboard priority queue", () => {
    const entries = dashboardPriorityEntries(
      [{ type: "LoanFollowUp", title: "Loan", vehiclePlate: "AAA1", vehicleId: "vehicle-1", dueDate: "2026-05-31" }],
      [{ type: "LeadFollowUp", title: "New enquiry", target: "Leads", subject: "Customer", dueDate: "2026-05-30" }],
      "2026-05-31"
    );

    expect(entries.map((entry) => entry.title)).toEqual(["New enquiry", "Loan"]);
    expect(entries[0].target).toBe("/leads");
  });

  it("keeps same-looking source records distinct, including applications on one vehicle", () => {
    const leave = { type: "LeaveApproval" as const, title: "Leave request awaiting decision", target: "HrSalary" as const, subject: "AnnualLeave", dueDate: "2026-05-31", sourceType: "HrLeaveRequest" };
    const entries = dashboardPriorityEntries([], [
      { ...leave, sourceId: "11111111-1111-4111-8111-111111111111" },
      { ...leave, sourceId: "22222222-2222-4222-8222-222222222222" }
    ], "2026-05-31");
    expect(entries).toHaveLength(2);
    expect(new Set(entries.map(entry => entry.key)).size).toBe(2);
    const loan = { type: "LoanFollowUp" as const, title: "Loan follow-up", target: "Loans" as const, subject: "TEST1", vehicleId: "vehicle-1", dueDate: "2026-05-31", sourceType: "LoanApplication" };
    expect(dashboardPriorityEntries([], [{ ...loan, sourceId: "loan-1" }, { ...loan, sourceId: "loan-2" }], "2026-05-31")).toHaveLength(2);
  });

  // Filtering must never collapse distinct applications or rewrite their destinations.
  it("filters the distinct queue without changing identities, workload totals or global badges", () => {
    const actions = [
      { type: "LoanFollowUp" as const, title: "Loan", target: "Loans" as const, dueDate: "2026-05-30", sourceType: "LoanApplication", sourceId: "loan-one" },
      { type: "LoanFollowUp" as const, title: "Loan", target: "Loans" as const, dueDate: "2026-05-31", sourceType: "LoanApplication", sourceId: "loan-two" },
      { type: "LeaveApproval" as const, title: "Leave", target: "HrSalary" as const, dueDate: "2026-06-01", sourceType: "HrLeaveRequest", sourceId: "leave-one" }
    ];
    const queue = dashboardPriorityEntries([], actions, "2026-05-31");
    const before = structuredClone(queue);
    expect(dashboardActionWorkload(queue)).toEqual([{ department: "Loans", count: 2 }, { department: "HR", count: 1 }]);
    const today = filterDashboardActions(queue, { type: "LoanFollowUp", department: "Loans", due: "Today" }, "2026-05-31");
    expect(today).toEqual([queue[1]]);
    expect(today[0].target).toBe("/loans?loanId=loan-two");
    expect(filterDashboardActions(queue, { type: "All", department: "Loans", due: "Overdue" }, "2026-05-31")).toEqual([queue[0]]);
    expect(filterDashboardActions(queue, { type: "LeaveApproval", department: "Loans", due: "All" }, "2026-05-31")).toEqual([]);
    expect(queue).toEqual(before);
    expect(sidebarActionBadges([], actions, "2026-05-31")["/loans"].count).toBe(2);
  });

  it("merges the same Loan or Delivery action once and opens its exact source record", () => {
    for (const sample of [
      { type: "LoanFollowUp" as const, target: "Loans" as const, sourceType: "LoanApplication", expected: "/loans?loanId=record-1" },
      { type: "DeliveryPreparation" as const, target: "Delivery" as const, sourceType: "DeliverySchedule", expected: "/delivery?deliveryId=record-1" }
    ]) {
      const reminder = { type: sample.type, title: "Follow-up", vehiclePlate: "TEST1", vehicleId: "vehicle-1", dueDate: "2026-05-31", sourceType: sample.sourceType, sourceId: "record-1" };
      const action = { type: sample.type, title: "Follow-up", target: sample.target, subject: "TEST 1", dueDate: "2026-05-30", sourceType: sample.sourceType, sourceId: "record-1", vehicleId: "vehicle-1" };
      const entries = dashboardPriorityEntries([reminder], [action], "2026-05-31");
      expect(entries).toHaveLength(1);
      expect(entries[0].target).toBe(sample.expected);
      expect(dashboardReminderTarget(reminder)).toBe(sample.expected);
      expect(priorityActionTarget(action)).toBe(sample.expected);
    }
  });

  it("never infers legacy action identity from matching text, vehicle or dates", () => {
    const action = { type: "LeaveApproval" as const, title: "Leave", target: "HrSalary" as const, subject: "AnnualLeave", dueDate: "2026-05-31" };
    const entries = dashboardPriorityEntries([], [action, { ...action }, { ...action, sourceType: "HrLeaveRequest", sourceId: "" }, { ...action, sourceType: "HrLeaveRequest", sourceId: "00000000-0000-0000-0000-000000000000" }], "2026-05-31");
    expect(entries).toHaveLength(4);
    expect(new Set(entries.map(entry => entry.key)).size).toBe(4);
  });

  it("keeps one action when a backend priority action already represents the reminder", () => {
    const entries = dashboardPriorityEntries(
      [{ type: "SettlementDue", title: "Settlement due", vehiclePlate: "VPK1234", vehicleId: "vehicle-1", dueDate: "2026-05-31", amount: 1000, sourceType: "SettlementReminder", sourceId: "settlement-1" }],
      [{ type: "SettlementDue", title: "Settlement due", target: "Finance", subject: "VPK 1234", dueDate: "2026-05-31", amount: 1000, sourceType: "SettlementReminder", sourceId: "settlement-1" }],
      "2026-05-31"
    );
    expect(entries).toHaveLength(1);
    expect(entries[0].source).toBe("action");
    expect(entries[0].target).toBe("/finance?tab=settlements&settlementId=settlement-1");
  });

  it("keeps different follow-ups on the same payment and uses safe legacy destinations", () => {
    const payment = { title: "Payment", target: "Finance" as const, sourceType: "PaymentRecord", sourceId: "payment-1", dueDate: "2026-05-31" };
    expect(dashboardPriorityEntries([], [
      { ...payment, type: "PaymentBankFollowUp" },
      { ...payment, type: "PaymentStatusFollowUp" }
    ], "2026-05-31")).toHaveLength(2);
    expect(priorityActionTarget({ type: "LoanFollowUp", target: "Loans", sourceType: "DeliverySchedule", sourceId: "delivery-1", vehicleId: "vehicle-1" })).toBe("/loans?vehicleId=vehicle-1");
    expect(dashboardReminderTarget({ type: "DeliveryPreparation", sourceType: "DeliverySchedule", sourceId: "", vehicleId: "vehicle-1" })).toBe("/delivery?vehicleId=vehicle-1");
    expect(priorityActionTarget({ type: "DeliveryPreparation", target: "Delivery", sourceType: "DeliverySchedule", sourceId: "00000000-0000-0000-0000-000000000000" })).toBe("/delivery");
    expect(priorityActionTarget({ type: "DeliveryInvoiceUpdate", target: "Finance", sourceType: "DeliverySchedule", sourceId: "delivery-1" })).toBe("/finance?tab=payments&attention=open");
    const legacy = { type: "LoanFollowUp" as const, title: "Loan", vehicleId: "vehicle-1", dueDate: "2026-05-31" };
    expect(dashboardPriorityEntries([{ ...legacy, vehiclePlate: "TEST1" }], [{ ...legacy, target: "Loans", subject: "TEST1" }], "2026-05-31")).toHaveLength(2);
  });

  it("parses supported dashboard drill-downs and uses the Singapore business day", () => {
    expect(dashboardDrilldownFromRouteUrl("/vehicles?dashboard=aging")).toMatchObject({ vehicleFocus: "aging" });
    expect(dashboardDrilldownFromRouteUrl("/vehicles?dashboard=fresh")).toMatchObject({ vehicleFocus: "fresh" });
    expect(dashboardDrilldownFromRouteUrl("/vehicles?dashboard=sold")).toMatchObject({ vehicleFocus: "sold" });
    expect(dashboardDrilldownFromRouteUrl("/vehicles?dashboard=sold&from=2026-06-01&to=2026-06-30")).toMatchObject({ vehicleFocus: "sold", analyticsPeriod: { from: "2026-06-01", to: "2026-06-30" } });
    expect(dashboardDrilldownFromRouteUrl("/loans?status=Pending")).toMatchObject({ loanStatus: "Pending" });
    expect(dashboardDrilldownFromRouteUrl("/finance?tab=payments&vehicleId=vehicle-1&attention=open")).toMatchObject({ vehicleId: "vehicle-1", attention: "open" });
    expect(dashboardDrilldownFromRouteUrl("/finance?tab=daily&attention=dueSoon")).toMatchObject({ attention: "dueSoon" });
    expect(singaporeTodayIsoDate(new Date("2026-06-01T17:00:00.000Z"))).toBe("2026-06-02");
  });

  it("builds the dashboard's standard analytics presets from the Singapore business day", () => {
    expect(dashboardAnalyticsPeriodForPreset("ThisMonth", "2026-06-15")).toEqual({ from: "2026-06-01", to: "2026-06-15" });
    expect(dashboardAnalyticsPeriodForPreset("LastMonth", "2026-06-15")).toEqual({ from: "2026-05-01", to: "2026-05-31" });
    expect(dashboardAnalyticsPeriodForPreset("YearToDate", "2026-06-15")).toEqual({ from: "2026-01-01", to: "2026-06-15" });
    expect(dashboardAnalyticsPeriodForPreset("AllTime", "2026-06-15")).toEqual({});
  });
});
