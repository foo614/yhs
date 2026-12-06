import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { eventsOnDate, hasScheduledDeliveryTime, operationsCalendarCellKinds, operationsCalendarEventDetail, operationsCalendarVehicleLabel, SelectedDayEvents, shouldOpenCalendarDayDrawer } from "./OperationsCalendar";
import { DebtReminderAgenda } from "./DebtReminderAgenda";
import type { OperationsCalendarEvent } from "../../api";

describe("shared operations calendar", () => {
  const events: OperationsCalendarEvent[] = [
    { id: "delivery", kind: "Delivery", title: "TEST 1", vehicleYear: 2024, vehicleMake: "Honda", vehicleModel: "Civic", startDate: "2026-09-06", endDate: "2026-09-06", time: "10:00", status: "Scheduled", customerName: "Ali Tan", customerContact: "0123456789", customerAccess: "Full" },
    { id: "busy", kind: "Busy", title: "Staff", startDate: "2026-09-05", endDate: "2026-09-07", time: null, status: null }
  ];
  it("includes deliveries and availability on the selected day", () => { expect(eventsOnDate(events, "2026-09-06")).toEqual(events); });
  it("shows a partial payment and its remaining balance together, and distinguishes unknown payments from zero", () => {
    const base = { debtRecoveryId: "case-1", vehicleId: "car-1", vehiclePlate: "TEST 1", dueDate: "2026-12-25", outstandingAmount: 900 };
    const render = (monthlyRepaidAmount: number | null, canOpenCase = false) => renderToStaticMarkup(createElement(DebtReminderAgenda, {
      canOpenCase,
      data: { availability: "Available", reminderDate: base.dueDate, localMinuteOfDay: 540, reminders: [{ ...base, monthlyRepaidAmount }] }
    }));
    expect(render(100)).not.toContain("/finance?");
    expect(render(100, true)).toContain("/finance?");
    expect(render(100)).toContain("RM 100.00");
    expect(render(100)).toContain("RM 900.00");
    expect(render(0)).toContain("RM 0.00");
    expect(render(null)).not.toContain("RM 0.00");
  });
  it("includes both boundaries of multi-day availability", () => { expect(eventsOnDate(events, "2026-09-05")).toEqual([events[1]]); expect(eventsOnDate(events, "2026-09-07")).toEqual([events[1]]); });
  it("does not show events outside their dates", () => { expect(eventsOnDate(events, "2026-09-08")).toEqual([]); });
  it("shows delivery status while preserving privacy for busy availability", () => {
    expect(operationsCalendarEventDetail(events[0])).toEqual({ time: "10:00", status: "Scheduled" });
    expect(operationsCalendarEventDetail(events[1])).toEqual({ time: "2026-09-05 – 2026-09-07", status: undefined });
    for (const availabilityKind of [undefined, "Leave", "BusinessTrip", "CompensatoryRest"] as const) {
      const availability = { ...events[1], availabilityKind, description: "PRIVATE_HR_DETAILS" };
      const markup = renderToStaticMarkup(createElement(SelectedDayEvents, { events: [availability] }));
      expect(markup).not.toContain("PRIVATE_HR_DETAILS");
      expect(operationsCalendarEventDetail(availability)).toEqual({ time: "2026-09-05 – 2026-09-07", status: undefined });
      expect(operationsCalendarCellKinds([availability])).toEqual({ delivery: 0, busy: 1, officeDuty: 0, holiday: 0 });
      expect(eventsOnDate([availability], "2026-09-05")).toEqual([availability]);
      expect(eventsOnDate([availability], "2026-09-07")).toEqual([availability]);
    }
  });
  it("returns aligned delivery and busy cues for dates with mixed events", () => {
    const duty: OperationsCalendarEvent = { ...events[1], kind: "OfficeAdminDuty", availabilityKind: null };
    expect(operationsCalendarCellKinds([duty])).toEqual({ delivery: 0, busy: 0, officeDuty: 1, holiday: 0 });
    expect(operationsCalendarCellKinds(events)).toEqual({ delivery: 1, busy: 1, officeDuty: 0, holiday: 0 });
    expect(operationsCalendarCellKinds([events[1]])).toEqual({ delivery: 0, busy: 1, officeDuty: 0, holiday: 0 });
  });
  it("only marks a delivery as timed when it has an actual scheduled time", () => {
    expect(hasScheduledDeliveryTime(events[0])).toBe(true);
    expect(hasScheduledDeliveryTime(events[1])).toBe(false);
    expect(hasScheduledDeliveryTime({ ...events[0], time: null })).toBe(false);
  });
  it("opens the mobile drawer only after a date choice, not month or year navigation", () => {
    expect(shouldOpenCalendarDayDrawer("date", true)).toBe(true);
    expect(shouldOpenCalendarDayDrawer("month", true)).toBe(false);
    expect(shouldOpenCalendarDayDrawer("year", true)).toBe(false);
    expect(shouldOpenCalendarDayDrawer("date", false)).toBe(false);
  });
  it("shows the exact-delivery action only when a parent authorizes it", () => {
    const readonly = renderToStaticMarkup(createElement(SelectedDayEvents, { events }));
    const authorized = renderToStaticMarkup(createElement(SelectedDayEvents, { events, onOpenDelivery: () => {} }));

    expect(readonly).not.toContain("Open delivery");
    expect(authorized).toContain("Open delivery");
  });
  it("puts the clock icon immediately before an actual delivery time", () => {
    const markup = renderToStaticMarkup(createElement(SelectedDayEvents, { events }));
    const noTimeMarkup = renderToStaticMarkup(createElement(SelectedDayEvents, { events: [{ ...events[0], time: null }, events[1]] }));
    expect(markup).toContain("operationsCalendarTimeIcon");
    expect(markup.indexOf("operationsCalendarTimeIcon")).toBeLessThan(markup.indexOf("10:00"));
    expect(noTimeMarkup).not.toContain("operationsCalendarTimeIcon");
  });
  it("shows the API-scoped customer context and a clear unlinked state", () => {
    const full = renderToStaticMarkup(createElement(SelectedDayEvents, { events }));
    const hidden = renderToStaticMarkup(createElement(SelectedDayEvents, { events: [{ ...events[0], customerName: "Customer linked", customerContact: null, customerAccess: "Hidden" }] }));
    const unlinked = renderToStaticMarkup(createElement(SelectedDayEvents, { events: [{ ...events[0], customerName: "No customer linked", customerContact: null, customerAccess: "NotLinked" }] }));
    expect(full).toContain("Ali Tan");
    expect(full).toContain("0123456789");
    expect(hidden).toContain("Customer linked");
    expect(hidden).not.toContain("0123456789");
    expect(unlinked).toContain("No customer linked");
  });
  it("shows the vehicle year, make, and model beside the delivery plate", () => {
    expect(operationsCalendarVehicleLabel(events[0])).toBe("2024 Honda Civic");
    const markup = renderToStaticMarkup(createElement(SelectedDayEvents, { events }));
    expect(markup.indexOf("TEST 1")).toBeLessThan(markup.indexOf("2024 Honda Civic"));
  });
});
