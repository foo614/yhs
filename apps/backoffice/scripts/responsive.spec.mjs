import { test, expect } from "playwright/test";
import path from "node:path";
import { fixtureTemplate, routes, runResponsiveWidth, widths } from "./responsive-check.mjs";

test.describe.configure({ mode: "parallel" });

for (const width of widths) {
  test(`back-office responsive layout at ${width}px`, async ({ page, context }, testInfo) => {
    const configuredOutput = process.env.RESPONSIVE_OUTPUT
      ? path.resolve(process.cwd(), process.env.RESPONSIVE_OUTPUT, `width-${width}`)
      : testInfo.outputPath("responsive");

    await runResponsiveWidth({
      page,
      context,
      width,
      output: configuredOutput,
      visualEvidence: process.env.RESPONSIVE_VISUAL_EVIDENCE === "1"
    });
  });
}


test("repair receipt preserves split totals and keeps OCR open after the first upload", async ({ page, context }) => {
  test.skip(!routes.includes("repairs"));
  test.setTimeout(60_000);
  const vehicle = { id: "qa-receipt-vehicle", plateNumber: "QA1234", year: 2020, make: "Honda", model: "City" };
  const repair = { id: "qa-receipt-repair", vehicleId: vehicle.id, whatToDo: "Synthetic repair", cost: 80, checklistDone: false, approvalStatus: "Pending" };
  const document = { id: "qa-document", vehicleId: vehicle.id, fileName: "qa.png", mimeType: "image/png" };
  const job = { id: "qa-ocr", documentId: document.id, category: "RepairInvoice", status: "NeedsReview", progress: 100,
    result: { fields: { invoiceNumber: "QA-001", amount: "80" }, lineItems: [], rawText: "", warnings: [], confidence: 0.9, fieldConfidence: {} },
    warnings: [], createdAt: "2026-12-04T00:00:00Z", reviewDecision: "Pending" };
  const receipts = [{ id: "source-1", sourceReceiptId: "source-1", supplierName: "QA Workshop", invoiceNumber: "QA-001",
    invoiceDate: "2026-12-04", totalAmount: 190, createdAt: "2026-12-04T00:00:00Z", warnings: [], document,
    allocations: [
      { receiptId: "allocation-1", repairId: repair.id, vehicleId: vehicle.id, plateNumber: "QA1234", invoiceNumber: "QA-001(1)", amount: 80,
        items: [{ id: "line-1", repairReceiptId: "allocation-1", description: "Brake pad", quantity: "2", unit: "pc", unitPrice: 40, amount: 80, sortOrder: 0 }] },
      { receiptId: "allocation-2", repairId: "other-repair", vehicleId: "other", plateNumber: "QA5678", invoiceNumber: "QA-001(2)", amount: 110,
        items: [{ id: "line-2", repairReceiptId: "allocation-2", description: "Tyres", amount: 110, sortOrder: 0 }] }
    ], ocrJobs: [] }];
  let list = receipts;
  let uploadCount = 0;
  await context.addInitScript(() => localStorage.setItem(
    `ysheng:module-guide:v2:${encodeURIComponent("qa-boss:BossAdmin")}:${encodeURIComponent("/repairs")}`, "seen"));
  await context.route("**/api/**", async route => {
    const request = route.request();
    const url = new URL(request.url());
    if (url.pathname === "/api/auth/me") return route.fulfill({ json: { id: "qa-boss", name: "QA Boss", roles: ["BossAdmin"], isAuthenticated: true } });
    if (url.pathname === "/api/vehicle-lookup") return route.fulfill({ json: [vehicle] });
    if (url.pathname === "/api/repairs") return route.fulfill({ json: [repair] });
    if (url.pathname === `/api/repairs/${repair.id}/receipt-list`) return route.fulfill({ json: list });
    if (url.pathname === `/api/vehicles/${vehicle.id}/documents` && request.method() === "POST") {
      uploadCount++;
      list = [{ id: "document:qa-document", createdAt: job.createdAt, document, allocations: [], ocrJobs: [], warnings: [] }];
      return route.fulfill({ status: 201, json: { ...document, category: "RepairInvoice" } });
    }
    if (url.pathname === `/api/documents/${document.id}/ocr-jobs` && request.method() === "POST") {
      await new Promise(resolve => setTimeout(resolve, 300));
      return route.fulfill({ status: 201, json: job });
    }
    if (url.pathname === `/api/ocr-jobs/${job.id}`) return route.fulfill({ json: job });
    if (url.pathname === `/api/vehicles/${vehicle.id}/documents/${document.id}/content`) {
      return route.fulfill({ contentType: "image/png", body: Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+XlX8AAAAASUVORK5CYII=", "base64") });
    }
    if (request.method() !== "GET") return route.fulfill({ status: 422, json: { message: "Unexpected synthetic mutation." } });
    return route.fulfill({ json: fixtureTemplate[url.pathname] ?? [] });
  });
  await page.addLocatorHandler(page.locator(".ant-tour-close"), () => page.locator(".ant-tour-close").click());
  for (const width of [390, 1440]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto(`/repairs?repairId=${repair.id}`);
    const listView = page.locator(".repairReceiptList");
    await expect(listView.getByText("QA-001", { exact: true })).toBeVisible();
    await expect(listView.getByText("Confirmed / 已确认")).toBeVisible();
    await expect(listView.getByText("RM 190.00")).toBeVisible();
    await expect(listView.getByText("RM 80.00")).toBeVisible();
    await listView.getByText("QA-001", { exact: true }).click();
    for (const value of ["QA1234", "QA5678", "Brake pad", "Tyres"]) {
      await expect(listView.getByText(value)).toBeVisible();
    }
    await expect(listView.getByText(/QA-001\(1\)/)).toBeVisible();
    await expect(listView.getByText(/QA-001\(2\)/)).toBeVisible();
    await expect(listView.getByText(/2 · pc · RM 40.00/)).toBeVisible();
    await listView.getByRole("button", { name: "Preview" }).click();
    const preview = page.getByRole("dialog", { name: /Document preview/ });
    await expect(preview.getByRole("img", { name: "Preview of qa.png" })).toBeVisible();
    await preview.getByRole("button", { name: /Close/ }).first().click();
    const downloaded = page.waitForEvent("download");
    await listView.getByRole("button", { name: "Download" }).click();
    expect((await downloaded).suggestedFilename()).toBe("qa.png");
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
  }

  list = [];
  await page.setViewportSize({ width: 390, height: 900 });
  await page.goto(`/repairs?repairId=${repair.id}`);
  await expect(page.getByRole("button", { name: /Upload repair receipt/ })).toBeVisible();
  await page.locator("input[type=file]").first().setInputFiles({ name: "qa.png", mimeType: "image/png", buffer: Buffer.from("synthetic") });
  await expect(page.getByText("Check the details we found")).toBeVisible();
  await expect(page.locator(".repairReceiptList").getByText("qa.png", { exact: true })).toBeVisible();
  expect(uploadCount).toBe(1);
});


test("completed loan signing date can be recorded only by Boss Admin", async ({ page, context }) => {
  const vehicle = { id: "qa-signing-vehicle", plateNumber: "QA1111", year: 2020, make: "Honda", model: "City", status: "LoanProcessing", customerId: "qa-signing-buyer" };
  const customer = { id: "qa-signing-buyer", name: "QA buyer", phone: "000000" };
  let loan = { id: "qa-signing-loan", vehicleId: vehicle.id, customerId: customer.id, status: "Done", louApproved: true, louDone: true, takenByUserId: "qa-boss" };
  let role = "BossAdmin";
  let attempts = 0;
  await context.addInitScript(() => localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("qa-boss:BossAdmin")}:${encodeURIComponent("/loans")}`, "seen"));
  await context.route("**/api/**", async route => {
    const request = route.request(); const url = new URL(request.url());
    if (url.pathname === "/api/auth/me") return route.fulfill({ json: { id: "qa-boss", name: "QA Boss", roles: [role], isAuthenticated: true } });
    if (url.pathname === "/api/vehicle-lookup") return route.fulfill({ json: [vehicle] });
    if (url.pathname === "/api/customers") return route.fulfill({ json: [customer] });
    if (url.pathname === "/api/loans") return route.fulfill({ json: [loan] });
    if (url.pathname === `/api/loans/${loan.id}/document-check`) return route.fulfill({ json: { isComplete: true, missingCategories: [] } });
    if (url.pathname === `/api/loans/${loan.id}/agreement-signing-date` && request.method() === "POST") {
      attempts++;
      if (attempts === 1) return route.fulfill({ status: 409, json: { message: "Please retry" } });
      expect(request.postDataJSON()).toEqual({ agreementSignedAt: "2026-01-01", reason: "QA record" });
      loan = { ...loan, agreementSignedAt: "2026-01-01" };
      return route.fulfill({ json: loan });
    }
    if (request.method() !== "GET") return route.fulfill({ status: 422, json: { message: "Unexpected mutation" } });
    return route.fulfill({ json: fixtureTemplate[url.pathname] ?? [] });
  });
  await page.addLocatorHandler(page.locator(".ant-tour-close"), () => page.locator(".ant-tour-close").click());
  await page.setViewportSize({ width: 390, height: 900 });
  await page.goto(`/loans?loanId=${loan.id}`);
  await page.getByText("View all deal details / 查看全部成交资料").click();
  await page.getByRole("button", { name: /Record signing date/ }).click();
  const dialog = page.getByRole("dialog", { name: /Record signing date/ });
  const save = dialog.getByRole("button", { name: /Record date/ });
  await expect(save).toBeDisabled();
  await dialog.getByLabel("Reason / 原因").fill("QA record");
  await dialog.getByLabel("Signing date / 签约日期").fill("01 Jan 2099");
  await dialog.getByLabel("Signing date / 签约日期").press("Enter");
  await expect(save).toBeDisabled();
  await dialog.getByLabel("Reason / 原因").clear();
  await dialog.getByLabel("Signing date / 签约日期").fill("01 Jan 2026");
  await dialog.getByLabel("Signing date / 签约日期").press("Enter");
  await expect(save).toBeDisabled();
  await dialog.getByLabel("Reason / 原因").fill("QA record");
  await expect(save).toBeEnabled();
  await save.click();
  await page.getByRole("button", { name: "OK", exact: true }).click();
  await expect(dialog.getByText("Please retry")).toBeVisible();
  await expect(dialog.getByLabel("Reason / 原因")).toHaveValue("QA record");
  await save.click();
  await page.getByRole("button", { name: "OK", exact: true }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText("01 Jan 2026", { exact: true })).toBeVisible();
  await expect(page.getByRole("button", { name: /Record signing date/ })).toHaveCount(0);
  expect(attempts).toBe(2);
  loan = { ...loan, agreementSignedAt: undefined };
  role = "Loan";
  await page.reload();
  await page.getByText("View all deal details / 查看全部成交资料").click();
  await expect(page.getByRole("button", { name: /Record signing date/ })).toHaveCount(0);
});
