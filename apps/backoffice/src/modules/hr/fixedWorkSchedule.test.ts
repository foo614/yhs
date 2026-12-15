import { describe, expect, it } from "vitest";
import { staffOnFixedRestDay } from "./fixedWorkSchedule";

describe("fixed weekly rest", () => {
  const schedules = [
    { staffUserId: "a", staffDisplayName: "A", workSchedule: "SaturdayOff" },
    { staffUserId: "b", staffDisplayName: "B", workSchedule: "SundayOff" },
    { staffUserId: "c", staffDisplayName: "C", workSchedule: "BrokerRotation" }
  ];
  it("shows each fixed rest on its configured weekday and excludes brokers", () => {
    expect(staffOnFixedRestDay(schedules, 6).map(item => item.staffUserId)).toEqual(["a"]);
    expect(staffOnFixedRestDay(schedules, 0).map(item => item.staffUserId)).toEqual(["b"]);
    expect(staffOnFixedRestDay(schedules, 1)).toEqual([]);
  });
});
