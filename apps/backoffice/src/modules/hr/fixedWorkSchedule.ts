export type WorkSchedule = { staffUserId: string; staffDisplayName: string; earnedRestDates?: string[]; workSchedule: string };

export function staffOnFixedRestDay(schedules: WorkSchedule[], weekday: number) {
  return schedules.filter(item => (weekday === 6 && item.workSchedule === "SaturdayOff")
    || (weekday === 0 && item.workSchedule === "SundayOff"));
}
