import ExcelJS from "exceljs";
import JSZip from "jszip";
import { expect, it } from "vitest";
import type { HrPayslip } from "../../api";
import { exportAttendanceReview } from "./attendanceReviewExport";

it("exports Excel formulas with worker day deductions, one bonus and separate employer contributions", async () => {
  const slip: HrPayslip = {
    id: "slip", staffUserId: "worker", staffName: "Worker", payPeriodId: "period", status: "Draft",
    employmentType: "Monthly", monthlyPayrollMethod: "Worker26", reviewedCreditedDays: 24,
    baseSalary: 1950, hourlyRate: 0, workedHours: 0, attendancePay: 0, workingDays: 26, dailySalary: 75,
    unpaidLeaveDays: 0, unpaidLeaveDeduction: 0, workerDayDeduction: 130, overtimePay: 0, allowances: 0,
    manualDeductions: 0, bonus: 100, grossPay: 2050, netPay: 1900, employeeEpf: 20, employerEpf: 30,
    generatedAt: "2026-05-01T00:00:00Z"
  };
  const secondSlip = { ...slip, id: "second-slip", staffUserId: "second", staffName: "Second worker", bonus: 25, grossPay: 1975, netPay: 1825 };
  const blob = await exportAttendanceReview([{ id: "other", name: "Other", attended: 0, records: [] }], "2026-04-01", "2026-04-30", [slip, secondSlip]);
  const book = new ExcelJS.Workbook();
  await book.xlsx.load(await blob.arrayBuffer());
  const monthly = book.worksheets[0];
  expect(monthly.name).toBe("Apr26");
  expect(monthly.getCell("F27").value).toEqual({ formula: "SUM(F10:F26)", result: 2050 });
  expect(monthly.getCell("J29").value).toEqual({ formula: "F27-J27", result: 1900 });
  expect(monthly.getCell("J32").value).toEqual({ formula: "'Payroll'!Y2", result: 30 });
  expect(monthly.getCell("D62").value).toBe("Second worker");
  expect(monthly.getCell("F74").value).toEqual({ formula: "'Payroll'!M3", result: 25 });
  expect(monthly.getCell("J85").value).toEqual({ formula: "F83-J83", result: 1825 });
  expect(monthly.pageSetup.printArea).toBe("A1:J101");
  expect(monthly.pageSetup.orientation).toBe("portrait");
  expect(monthly.pageSetup.paperSize).toBe(9);
  const zip = await JSZip.loadAsync(await blob.arrayBuffer());
  const monthlyXml = await zip.file("xl/worksheets/sheet1.xml")!.async("string");
  expect(monthlyXml).toMatch(/<rowBreaks[^>]*count="1"/);
  expect(monthlyXml).toMatch(/<brk[^>]*id="57"/);
  expect(monthlyXml).toMatch(/<sheetView[^>]*view="pageBreakPreview"/);
  expect(monthly.getCell("B2").value).toBe("SSM No.: 201703266862(JM0817819-U)");
  expect(monthly.getCell("D8").value).toBeNull();
  expect(monthly.getCell("D62").value).not.toContain("960602-01-5153");
  expect(monthly.getCell("M11").value).toMatchObject({ formula: "F12-J20+F68-J76" });
  expect(monthly.getColumn("C").width).toBeCloseTo(13.11, 1);
  expect(monthly.getCell("C10").font.name).toBe("Arial");
  expect((monthly.getCell("J29").fill as { fgColor?: { argb?: string } }).fgColor?.argb).toBe("FFD8D8D8");
  expect(monthly.getCell("C45").value).toBe("Company's authorisation");
  expect(monthly.getCell("M13").result).toBe(3725);
  const sheet = book.getWorksheet("Payroll")!;
  expect(sheet.getColumn("G").hidden).toBe(true);
  expect(sheet.getCell("M2").value).toBe(100);
  expect(sheet.getCell("P2").value).toEqual({ formula: "ROUND(MAX(0,26-AD2)*E2/AE2,2)", result: 130 });
  expect(sheet.getCell("V2").value).toEqual({ formula: "ROUND(SUM(O2:U2),2)", result: 150 });
  expect(sheet.getCell("W2").value).toEqual({ formula: "ROUND(N2-V2,2)", result: 1900 });
  expect(sheet.getCell("AE2").value).toBe(30);
  expect(sheet.getCell("C4").value).toBe("No payslip prepared");
  expect(book.getWorksheet("Staff Summary")!.getCell("C2").value).toBe(0);
});
