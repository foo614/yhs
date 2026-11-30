import type { HrAttendanceDashboardDay, HrAttendanceDashboardPerson } from "../../api";

export type StaffAttendance = {
  id: string;
  name: string;
  attended: number;
  records: { date: string; person: HrAttendanceDashboardPerson }[];
};

export function staffAttendanceReview(days: HrAttendanceDashboardDay[], staff: { id: string; displayName: string }[] = []) {
  const rows = new Map<string, StaffAttendance>();
  for (const user of staff) {
    rows.set(user.id, { id: user.id, name: user.displayName, attended: 0, records: [] });
  }
  // The dashboard returns one person per Malaysia attendance date, including multi-session days.
  for (const day of [...days].sort((a, b) => b.date.localeCompare(a.date))) {
    for (const person of day.people) {
      const row = rows.get(person.staffUserId) ?? { id: person.staffUserId, name: person.staffDisplayName, attended: 0, records: [] };
      row.records.push({ date: day.date, person });
      if (person.checkedIn) row.attended++;
      rows.set(row.id, row);
    }
  }
  return [...rows.values()].sort((a, b) => b.attended - a.attended || a.name.localeCompare(b.name) || a.id.localeCompare(b.id));
}
