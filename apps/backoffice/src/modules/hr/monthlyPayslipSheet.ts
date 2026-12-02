import type { Worksheet } from "exceljs";

const currency = '#,##0.00;[Red](#,##0.00);0.00';
const blockHeight = 56;
const thin = { style: "thin" as const, color: { argb: "FF000000" } };

function borderWithVerticals(row: ReturnType<Worksheet["getRow"]>) {
  for (const col of ["B", "C", "G"] as const) row.getCell(col).border = { ...row.getCell(col).border, left: thin };
  row.getCell("J").border = { ...row.getCell("J").border, right: thin };
}

function styleBlock(ws: Worksheet, start: number) {
  for (let offset = 0; offset < blockHeight; offset++) {
    const row = ws.getRow(start + offset);
    row.height = 13.2;
    for (let col = 2; col <= 10; col++) {
      const cell = row.getCell(col);
      cell.font = { name: "Arial", size: 9, ...(cell.font ?? {}) };
    }
  }
  ws.getRow(start + 28).height = 25.8;
  for (let offset = 5; offset <= 36; offset++) borderWithVerticals(ws.getRow(start + offset));
  for (const rowNumber of [start + 9, start + 26, start + 28, start + 36]) {
    const row = ws.getRow(rowNumber);
    for (let col = 2; col <= 10; col++) row.getCell(col).border = { ...row.getCell(col).border, top: thin };
  }
  for (const col of ["B", "C", "D", "E", "F", "G", "H", "I", "J"] as const) {
    const cell = ws.getCell(`${col}${start + 28}`);
    cell.border = { ...cell.border, top: thin, bottom: thin };
  }
  ws.getCell(`J${start + 28}`).fill = { type: "pattern", pattern: "solid", fgColor: { argb: "FFD8D8D8" } };
}

// Each block follows the supplied monthly worksheet. The register supplies
// the inputs, while the totals on the printable payslip remain Excel formulas.
export function addMonthlyPayslips(ws: Worksheet, register: Worksheet, from: string) {
  const month = new Date(from + "T00:00:00Z");
  const monthName = month.toLocaleDateString("en-GB", { month: "short", year: "2-digit", timeZone: "UTC" }).replace(" ", "");
  ws.name = monthName;
  ws.views = [{ state: "normal", style: "pageBreakPreview", zoomScale: 85, zoomScaleNormal: 85 }];
  Object.assign(ws.pageSetup, {
    paperSize: 9, orientation: "portrait", fitToPage: true, fitToWidth: 1, fitToHeight: 0,
    margins: { left: 0.472, right: 0.472, top: 0.591, bottom: 0.591, header: 0.3, footer: 0.3 }
  });
  ws.pageSetup.printArea = "A1:J1";
  [1.66, 4.44, 13.11, 9.78, 7.44, 10.11, 20.11, 7.66, 7.55, 10].forEach((width, i) => { ws.getColumn(i + 1).width = width; });
  ws.getColumn("K").width = 11.44;
  ws.getColumn("L").width = 8.66;
  ws.getColumn("M").width = 9.11;
  ws.getColumn("N").width = 10;
  ws.getCell("K1").value = "Number of days in the month";
  ws.getCell("N1").value = new Date(Date.UTC(month.getUTCFullYear(), month.getUTCMonth()+1, 0)).getUTCDate();
  let count = 0;
  const printedRows: number[] = [];
  const hdrfBasisResults: number[] = [];
  for (let index = 2; index <= register.rowCount; index++) {
    const source = register.getRow(index);
    if (source.getCell("E").value == null) continue;
    const start = count++ * blockHeight;
    printedRows.push(start);
    const cell = (col: string, row: number) => ws.getCell(col + (row + start));
    const input = (col: string, row: number, ref: string) => {
      const value = source.getCell(ref);
      if (value.value == null) return;
      cell(col, row).value = { formula: `'Payroll'!${ref}${index}`, result: Number(value.result ?? value.value) };
      cell(col, row).numFmt = currency;
    };
    const section = (row: number, left: string, right: string) => {
      cell("C", row).value = left;
      cell("G", row).value = right;
      for (const col of ["C","F","G","J"]) cell(col,row).font = { ...cell(col, row).font, name: "Arial", size: 9, bold: true };
    };
    styleBlock(ws, start + 1);
    cell("B",1).value = "YS HENG AUTOMOTIVE SDN BHD";
    cell("B",1).font = { name: "Arial", size: 9, bold: true };
    cell("B",2).value = "SSM No.: 201703266862(JM0817819-U)";
    cell("B",2).font = { name: "Arial", size: 9, bold: true };
    cell("B",3).value = "MONTHLY SALARY SUMMARY PAYSLIP";
    cell("B",3).font = { name: "Arial", size: 9, bold: true };
    cell("I",3).value = "MONTH:";
    cell("J",3).value = month;
    cell("J",3).numFmt = "mmm-yyyy";
    cell("B",6).value = count;
    cell("C",6).value = "Name:";
    cell("D",6).value = String(source.getCell("A").value);
    cell("C",8).value = "NRIC:";
    const nric = source.getCell("AF").value;
    if (typeof nric === "string" && nric.trim()) cell("D",8).value = nric.trim();
    section(10, "SALARY:", "DEDUCTIONS:");
    cell("F",10).value = "RM"; cell("J",10).value = "RM";
    const hourly = source.getCell("D").value === "Hourly";
    const earnings: [number,string,string][] = [[12,hourly ? "Attendance pay" : "Gross salary",hourly ? "H" : "E"],[14,"Commission","L"],[16,"Allowance","J"],[18,"Bonus","M"],[20,"Overtime","I"],[22,"Extra credited-day pay","K"]];
    const deductions: [number,string,string][] = [[12,"EPF Contribution","R"],[14,"SOCSO Contribution","S"],[16,"EIS Contribution","T"],[18,"PCB deduction","U"],[20,"Unpaid leaves","O"],[22,"Advance / manual deductions","Q"],[24,"Worker day deduction","P"]];
    for (const [row,label,col] of earnings) { cell("C",row).value = label; input("F",row,col); }
    for (const [row,label,col] of deductions) { cell("G",row).value = label; input("J",row,col); }
    input("H",20,"AB"); cell("I",20).value = "Days";
    hdrfBasisResults.push(Number(cell("F", 12).result ?? cell("F", 12).value ?? 0) - Number(cell("J", 20).result ?? cell("J", 20).value ?? 0));
    section(27, "Total salary", "Total deduction");
    for (const [col,ref] of [["F","N"],["J","V"]]) {
      cell(col,27).value = { formula: `SUM(${col}${start+10}:${col}${start+26})`, result: Number(source.getCell(ref).result) };
      cell(col,27).numFmt = currency;
    }
    cell("I",29).value = "NET SALARY";
    cell("J",29).value = { formula: `F${start+27}-J${start+27}`, result: Number(source.getCell("W").result) };
    cell("J",29).numFmt = currency;
    section(30,"","EMPLOYER'S CONTRIBUTION:");
    cell("J",30).value = "RM";
    for (const [row,label,col] of [[32,"EPF Contribution","Y"],[34,"SOCSO Contribution","Z"],[36,"EIS Contribution","AA"]] as const) {
      cell("G",row).value = label; input("J",row,col);
    }
    for (const col of ["C","G"]) cell(col,44).value = ".............................................";
    cell("C",45).value = "Company's authorisation";
    cell("G",45).value = "Employee's signature";
    ws.mergeCells(`C${start + 45}:D${start + 45}`);
    if (start > 0) ws.getRow(start + 1).addPageBreak();
  }
  const lastPrintedRow = printedRows.length ? printedRows[printedRows.length - 1] + 45 : 1;
  ws.pageSetup.printArea = `A1:J${lastPrintedRow}`;
  // Totals refer to the printed employee blocks so Excel also reflects edits on this tab.
  const totals: [number, string, string, string[]][] = [
    [3, "EPF", "EPF Contribution", ["R","Y"]], [5, "SOCSO", "SOCSO Contribution", ["S","Z"]],
    [7, "EIS", "EIS Contribution", ["T","AA"]], [9, "PCB", "PCB deduction", ["U"]],
    [13, "NET SALARY", "NET SALARY", ["W"]]
  ];
  for (const [line, label, lookup, columns] of totals) {
    ws.getCell("K" + line).value = label;
    const labelColumn = label === "NET SALARY" ? "I" : "G";
    let cached = 0;
    register.eachRow((row, i) => {
      if (i > 1 && row.getCell("E").value != null) {
        for (const col of columns) cached += Number(row.getCell(col).result ?? row.getCell(col).value ?? 0);
      }
    });
    const total = ws.getCell("M" + line);
    total.value = { formula: `SUMIF(${labelColumn}:${labelColumn},"${lookup}",J:J)`, result: Number(cached.toFixed(2)) };
    total.numFmt = currency;
  }
  const blockHdrfBasisRefs = printedRows.map(start => `F${start + 12}-J${start + 20}`);
  ws.getCell("K11").value = "HDRF basis";
  const hdrfFormula = blockHdrfBasisRefs.length <= 400
    ? blockHdrfBasisRefs.join("+") || "0"
    : 'SUMIF(C:C,"Gross salary",F:F)+SUMIF(C:C,"Attendance pay",F:F)-SUMIF(G:G,"Unpaid leaves",J:J)';
  ws.getCell("M11").value = { formula: hdrfFormula, result: Number(hdrfBasisResults.reduce((sum, value) => sum + value, 0).toFixed(2)) };
  ws.getCell("M11").numFmt = currency;
}
