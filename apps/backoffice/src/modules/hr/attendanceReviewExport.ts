import { addMonthlyPayslips } from "./monthlyPayslipSheet";
import ExcelJS from "exceljs";
import type { HrAttendanceDashboardPerson, HrPayrollCandidate, HrPayslip } from "../../api";
import type { StaffAttendance } from "./attendanceReview";

function displayTime(value?: string) {
  return value ? new Intl.DateTimeFormat("en-MY", {
    timeZone: "Asia/Kuala_Lumpur", dateStyle: "medium", timeStyle: "short"
  }).format(new Date(value)) : "";
}

function statusFor(person: HrAttendanceDashboardPerson) {
  const status: string[] = [];
  if (person.checkedIn) status.push(person.checkedOut ? "Checked in and out" : "Checked in, open");
  if (!person.checkedIn && person.checkedOut) status.push("Checked out");
  if (person.fullDayLeave) status.push("Full-day leave");
  if (person.outstation) status.push("Outstation");
  if (person.needsCheckInReview) status.push("Needs check-in review");
  if (!status.length && person.scheduledStartAt) status.push("Scheduled");
  return status.join("; ") || "No record";
}

function sheet(book: ExcelJS.Workbook, name: string, headings: string[]) {
  const ws = book.addWorksheet(name, { views: [{ state: "frozen", xSplit: 1, ySplit: 1 }] });
  ws.columns = headings.map(header => ({ header, width: Math.max(18, header.length + 3) }));
  ws.getRow(1).font = { bold: true, color: { argb: "FFFFFFFF" } };
  ws.getRow(1).fill = { type: "pattern", pattern: "solid", fgColor: { argb: "FF116759" } };
  ws.autoFilter = { from: { row: 1, column: 1 }, to: { row: 1, column: headings.length } };
  return ws;
}

function addPayroll(book: ExcelJS.Workbook, slips: HrPayslip[], rows: StaffAttendance[], candidates: HrPayrollCandidate[], from: string) {
  const ws = sheet(book, "Payroll", ["Staff", "Staff ID", "Payslip status", "Pay basis", "Base salary", "Hours", "Hourly rate", "Attendance pay",
    "Overtime", "Allowances", "Extra day pay", "Loan commission", "Bonus", "Gross pay", "Unpaid leave", "Worker days deduction",
    "Manual deductions", "Employee EPF", "Employee SOCSO", "Employee EIS", "PCB", "Total deductions", "Calculated pay", "Statutory inputs",
    "Employer EPF", "Employer SOCSO", "Employer EIS", "Unpaid leave days", "Salary divisor", "Reviewed credited days", "Calendar days", "NRIC"]);
  const names = new Map(rows.map(row => [row.id, row.name]));
  // Keep formula references stable and expose rates only for historical hourly payslips.
  ws.getColumn("G").hidden = !slips.some(slip => slip.employmentType === "Hourly");
  const byStaff = new Map(slips.map(slip => [slip.staffUserId, slip]));
  const labels = new Map<string, string>();
  const unresolved = new Map(rows.map(row => [row.id, { name: row.name, reason: "No payslip prepared" }]));
  for (const candidate of candidates) {
    const saved = candidate.existingPayslip ?? byStaff.get(candidate.staffUserId);
    if (saved) byStaff.set(candidate.staffUserId, saved);
    else if (candidate.draft) {
      byStaff.set(candidate.staffUserId, candidate.draft);
      labels.set(candidate.staffUserId, "Estimate");
    } else unresolved.set(candidate.staffUserId, { name: candidate.staffName || candidate.staffUserId, reason: candidate.blockingReason || "No payslip prepared" });
  }
  const calendarDays = new Date(Date.UTC(Number(from.slice(0,4)), Number(from.slice(5,7)), 0)).getUTCDate();
  for (const s of byStaff.values()) {
    unresolved.delete(s.staffUserId);
    const nric = (s as HrPayslip & { nric?: string | null }).nric;
    const row = ws.addRow([s.staffName || names.get(s.staffUserId) || s.staffUserId, s.staffUserId, labels.get(s.staffUserId) ?? s.status, s.employmentType,
      s.baseSalary, s.workedHours, s.hourlyRate, null, s.overtimePay, s.allowances, s.workerExtraDayPay ?? 0, s.adminLoanCommission ?? 0,
      s.bonus ?? 0, null, s.unpaidLeaveDeduction, s.workerDayDeduction ?? 0, s.manualDeductions, s.employeeEpf, s.employeeSocso, s.employeeEis,
      s.pcb, null, null, [s.employeeEpf,s.employeeSocso,s.employeeEis,s.pcb,s.employerEpf,s.employerSocso,s.employerEis].some(v => v == null) ? "Incomplete – provisional" : "Complete",
      s.employerEpf, s.employerSocso, s.employerEis, s.unpaidLeaveDays, s.workingDays, s.reviewedCreditedDays, calendarDays, nric ?? null]);
    const r = row.number;
    row.getCell("H").value = { formula: `ROUND(F${r}*G${r},2)`, result: s.attendancePay };
    if (s.monthlyPayrollMethod === "ClericalCalendar" && s.workingDays > 0)
      row.getCell("O").value = { formula: `ROUND(E${r}*AB${r}/AC${r},2)`, result: s.unpaidLeaveDeduction };
    if (s.monthlyPayrollMethod === "Worker26" && s.reviewedCreditedDays != null) {
      row.getCell("K").value = { formula: `ROUND(MAX(0,AD${r}-26)*E${r}/26,2)`, result: s.workerExtraDayPay ?? 0 };
      row.getCell("P").value = { formula: `ROUND(MAX(0,26-AD${r})*E${r}/AE${r},2)`, result: s.workerDayDeduction ?? 0 };
    }
    row.getCell("N").value = { formula: `ROUND(E${r}+SUM(H${r}:M${r}),2)`, result: s.grossPay };
    row.getCell("V").value = { formula: `ROUND(SUM(O${r}:U${r}),2)`, result: Number((s.grossPay-s.netPay).toFixed(2)) };
    row.getCell("W").value = { formula: `ROUND(N${r}-V${r},2)`, result: s.netPay };
  }
  for (const [id, row] of unresolved) ws.addRow([row.name, id, row.reason]);
  for (let col = 5; col <= 27; col++) if (col !== 24) ws.getColumn(col).numFmt = "#,##0.00";
  return ws;
}

export async function exportAttendanceReview(rows: StaffAttendance[], from: string, to: string, slips?: HrPayslip[], candidates: HrPayrollCandidate[] = []): Promise<Blob> {
  const book = new ExcelJS.Workbook();
  book.title = `YS Heng • ${from} – ${to}`;
  book.calcProperties.fullCalcOnLoad = true;
  if (slips) {
    // Reserve the first tab for the printable salary blocks.
    const month = book.addWorksheet("Monthly payslips");
    const register = addPayroll(book, slips, rows, candidates, from);
    addMonthlyPayslips(month, register, from);
  }
  const summary = sheet(book, "Staff Summary", ["Staff", "Staff ID", "Attendance days", "Checked-out days", "Full-day leave", "Outstation days", "Review days"]);
  const detail = sheet(book, "Daily Details", ["Date (MYT)", "Staff", "Staff ID", "Status", "First check-in (MYT)", "Last check-out (MYT)", "Scheduled start", "Scheduled end", "Verification method"]);
  for (const row of [...rows].sort((a,b) => a.name.localeCompare(b.name))) {
    const people = row.records.map(record => record.person);
    summary.addRow([row.name, row.id, row.attended, people.filter(p => p.checkedOut).length, people.filter(p => p.fullDayLeave).length,
      people.filter(p => p.outstation).length, people.filter(p => p.needsCheckInReview).length]);
    for (const {date, person} of [...row.records].sort((a,b) => a.date.localeCompare(b.date))) detail.addRow([date,row.name,row.id,statusFor(person),
      displayTime(person.firstCheckInAt), displayTime(person.lastCheckOutAt), displayTime(person.scheduledStartAt), displayTime(person.scheduledEndAt), person.verificationMethod]);
  }
  const bytes = await book.xlsx.writeBuffer();
  return new Blob([new Uint8Array(bytes)], { type: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" });
}

export function downloadWorkbook(blob: Blob, filename: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = filename;
  link.click();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}
