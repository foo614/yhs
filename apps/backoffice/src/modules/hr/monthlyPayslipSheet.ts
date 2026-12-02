import type { Worksheet } from "exceljs";

const currency = '#,##0.00;[Red](#,##0.00);0.00';

// Each block follows the supplied monthly worksheet. The register supplies
// the inputs, while the totals on the printable payslip remain Excel formulas.
export function addMonthlyPayslips(ws: Worksheet, register: Worksheet, from: string) {
  const month = new Date(from + "T00:00:00Z");
  const monthName = month.toLocaleDateString("en-GB", { month: "short", year: "2-digit", timeZone: "UTC" }).replace(" ", "");
  ws.name = monthName;
  Object.assign(ws.pageSetup, { paperSize: 9, fitToPage: true, fitToWidth: 1, fitToHeight: 0 });
  [2, 5, 16, 12, 8, 15, 24, 9, 15, 16, 18, 8, 14, 12].forEach((width, i) => { ws.getColumn(i + 1).width = width; });
  ws.getCell("K1").value = "Days in month";
  ws.getCell("N1").value = new Date(Date.UTC(month.getUTCFullYear(), month.getUTCMonth()+1, 0)).getUTCDate();
  let count = 0;
  for (let index = 2; index <= register.rowCount; index++) {
    const source = register.getRow(index);
    if (source.getCell("E").value == null) continue;
    const start = count++ * 48;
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
      for (const col of ["C","F","G","J"]) cell(col,row).font = { bold: true };
    };
    cell("B",1).value = "YS HENG AUTOMOTIVE SDN BHD";
    cell("B",1).font = { size: 14, bold: true };
    cell("B",3).value = "MONTHLY SALARY SUMMARY PAYSLIP";
    cell("I",3).value = "MONTH:";
    cell("J",3).value = monthName;
    cell("C",6).value = "Name:";
    cell("D",6).value = String(source.getCell("A").value);
    cell("C",8).value = "Staff ID:";
    cell("D",8).value = String(source.getCell("B").value);
    cell("G",6).value = "Payslip status:";
    cell("J",6).value = String(source.getCell("C").value);
    cell("G",8).value = String(source.getCell("X").value);
    section(10, "SALARY:", "DEDUCTIONS:");
    cell("F",10).value = "RM"; cell("J",10).value = "RM";
    const hourly = source.getCell("D").value === "Hourly";
    const earnings: [number,string,string][] = [[12,hourly ? "Attendance pay" : "Gross salary",hourly ? "H" : "E"],[14,"Commission","L"],[16,"Allowance","J"],[18,"Bonus","M"],[20,"Overtime","I"],[22,"Extra credited-day pay","K"]];
    const deductions: [number,string,string][] = [[12,"EPF Contribution","R"],[14,"SOCSO Contribution","S"],[16,"EIS Contribution","T"],[18,"PCB deduction","U"],[20,"Unpaid leaves","O"],[22,"Advance / manual deductions","Q"],[24,"Worker day deduction","P"]];
    for (const [row,label,col] of earnings) { cell("C",row).value = label; input("F",row,col); }
    for (const [row,label,col] of deductions) { cell("G",row).value = label; input("J",row,col); }
    input("H",20,"AB"); cell("I",20).value = "Days";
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
    if (start > 0) ws.getRow(start).addPageBreak();
  }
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
}
