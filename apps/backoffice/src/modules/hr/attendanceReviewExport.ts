import type { HrAttendanceDashboardPerson } from "../../api";
import type { StaffAttendance } from "./attendanceReview";

const excelMimeType = "application/vnd.ms-excel;charset=utf-8";

export type AttendanceReviewExportRow = StaffAttendance;

function escapeXml(value: unknown) {
  return String(value ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&apos;");
}

function displayTime(value?: string) {
  if (!value) return "Not recorded";
  return new Intl.DateTimeFormat("en-MY", {
    timeZone: "Asia/Kuala_Lumpur",
    dateStyle: "medium",
    timeStyle: "short"
  }).format(new Date(value));
}

function statusFor(person: HrAttendanceDashboardPerson) {
  const status: string[] = [];
  if (person.checkedIn) status.push(person.checkedOut ? "Checked in and out" : "Checked in, open");
  if (!person.checkedIn && person.checkedOut) status.push("Checked out");
  if (person.fullDayLeave) status.push("Full-day leave");
  if (person.outstation) status.push("Outstation");
  if (person.needsCheckInReview) status.push("Needs check-in review");
  if (status.length === 0 && (person.scheduledStartAt || person.scheduledEndAt)) status.push("Scheduled");
  return status.join("; ") || "No record";
}

function textCell(value: unknown) {
  return `<Cell><Data ss:Type="String">${escapeXml(value)}</Data></Cell>`;
}

function numberCell(value: number) {
  return `<Cell><Data ss:Type="Number">${value}</Data></Cell>`;
}

function worksheet(name: string, columns: string[], rows: string[]) {
  return `<Worksheet ss:Name="${escapeXml(name)}"><Table>
    <Row>${columns.map(textCell).join("")}</Row>
    ${rows.join("\n    ")}
  </Table></Worksheet>`;
}

/**
 * Builds an Excel SpreadsheetML 2003 workbook containing separate Staff
 * Summary and Daily Details worksheets. The returned Blob is intentionally
 * download-agnostic so callers can use the existing browser download pattern.
 * Use an `.xml` filename because SpreadsheetML is an XML workbook format.
 */
export function exportAttendanceReview(rows: AttendanceReviewExportRow[], from: string, to: string): Blob {
  const sortedRows = [...rows].sort((left, right) => left.name.localeCompare(right.name));
  const summaryRows = sortedRows.map(row => {
    const records = row.records;
    const checkedOutDays = records.filter(record => record.person.checkedOut).length;
    const leaveDays = records.filter(record => record.person.fullDayLeave).length;
    const outstationDays = records.filter(record => record.person.outstation).length;
    const reviewDays = records.filter(record => record.person.needsCheckInReview).length;
    return `<Row>
      ${textCell(row.name)}${textCell(row.id)}${numberCell(row.attended)}${numberCell(checkedOutDays)}${numberCell(leaveDays)}${numberCell(outstationDays)}${numberCell(reviewDays)}
    </Row>`;
  });

  const detailRows = sortedRows
    .flatMap(row => row.records.map(record => ({ row, ...record })))
    .sort((left, right) => left.date.localeCompare(right.date) || left.row.name.localeCompare(right.row.name))
    .map(({ row, date, person }) => `<Row>
      ${textCell(date)}${textCell(row.name)}${textCell(row.id)}${textCell(statusFor(person))}${textCell(displayTime(person.firstCheckInAt))}${textCell(displayTime(person.lastCheckOutAt))}${textCell(displayTime(person.scheduledStartAt))}${textCell(displayTime(person.scheduledEndAt))}${textCell(person.verificationMethod ?? "")}
    </Row>`);

  const summary = worksheet(
    "Staff Summary",
    ["Staff", "Staff ID", "Attendance days", "Checked-out days", "Full-day leave", "Outstation days", "Review days"],
    summaryRows.length ? summaryRows : [`<Row>${textCell("No staff records")}</Row>`]
  );
  const details = worksheet(
    "Daily Details",
    ["Date", "Staff", "Staff ID", "Status", "Check-in", "Check-out", "Scheduled start", "Scheduled end", "Verification method"],
    detailRows.length ? detailRows : [`<Row>${textCell("No daily records")}</Row>`]
  );
  const workbook = `<?xml version="1.0" encoding="UTF-8"?>
<?mso-application progid="Excel.Sheet"?>
<Workbook xmlns="urn:schemas-microsoft-com:office:spreadsheet"
  xmlns:o="urn:schemas-microsoft-com:office:office"
  xmlns:x="urn:schemas-microsoft-com:office:excel"
  xmlns:ss="urn:schemas-microsoft-com:office:spreadsheet"
  xmlns:html="http://www.w3.org/TR/REC-html40">
  <DocumentProperties xmlns="urn:schemas-microsoft-com:office:office"><Title>YS Heng Attendance Review</Title><Subject>${escapeXml(from)} to ${escapeXml(to)}</Subject></DocumentProperties>
  <ExcelWorkbook xmlns="urn:schemas-microsoft-com:office:excel"><ProtectStructure>False</ProtectStructure><ProtectWindows>False</ProtectWindows></ExcelWorkbook>
  ${summary}
  ${details}
</Workbook>`;

  return new Blob(["\ufeff", workbook], { type: excelMimeType });
}
