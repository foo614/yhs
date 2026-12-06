import { test, expect } from "playwright/test";
import { readFile } from "node:fs/promises";
import { fixtureTemplate, emptyCollectionTemplate } from "./responsive-check.mjs";

// Critical coverage beyond geometry: financial failures must not become empty
// registers, private file bytes must stay authenticated, and reachable footer
// saves must retain validation. Every API request is intercepted locally.
const tabs = [
  "Sales Invoices & Collections / 销售发票与收款", "Settlement / 结算",
  "Broker Commission / 经纪佣金", "Debt Recovery / 欠款追讨",
  "Approvals & Vouchers / 审核与付款凭证", "Daily Spend / 日常支出",
  "Cash Handover / Official Receipts"
];

function syntheticPdf() {
  const stream = "BT /F1 18 Tf 30 220 Td (Synthetic Finance PDF) Tj ET";
  const objects = [
    "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 420 300] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
    "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", `<< /Length ${stream.length} >>\nstream\n${stream}\nendstream`
  ];
  let content = "%PDF-1.4\n";
  const offsets = [];
  objects.forEach((object, index) => { offsets.push(Buffer.byteLength(content)); content += `${index + 1} 0 obj\n${object}\nendobj\n`; });
  const start = Buffer.byteLength(content);
  content += `xref\n0 6\n0000000000 65535 f \n${offsets.map(offset => `${String(offset).padStart(10, "0")} 00000 n \n`).join("")}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n${start}\n%%EOF`;
  return Buffer.from(content);
}

function financeFixtures() {
  const data = structuredClone(fixtureTemplate);
  const payment = {
    id: "test-payment", vehicleId: "test-vehicle", customerId: "test-customer", financeWorkflowVersion: 2,
    nettPrice: 98000, collectedAmount: 1000, balanceAmount: 97000, availableToAllocate: 97000,
    receivableStatus: "PartiallyPaid", status: "Pending", createdAt: "2026-09-01T00:00:00Z",
    invoice: { id: "test-sales-invoice", invoiceNumber: "TEST-SINV-2026-000001", amount: 98000 },
    collections: [{ id: "test-collection", paymentRecordId: "test-payment", amount: 1000, method: "BankTransfer", status: "Pending", receivedDate: "2026-09-01", createdAt: "2026-09-01T00:00:00Z", reference: "SYNTHETIC-REF" }]
  };
  data["/api/payments"] = [payment];
  data["/api/vehicles/test-vehicle/documents"] = [
    ["pdf", "Synthetic long bilingual receipt 收款凭证 and transfer confirmation 2026.pdf", "application/pdf"],
    ["image", "Synthetic receipt image 图片.png", "image/png"],
    ["unsupported", "Synthetic unsupported file.html", "text/html"]
  ].map(([id, fileName, mimeType]) => ({ id, fileName, mimeType, category: "PaymentReceipt", paymentRecordId: payment.id, collectionTransactionId: "test-collection", uploadedAt: "2026-09-01T00:00:00Z" }));
  data["/api/broker-commissions"] = [
    { id: "commission-open", vehicleId: "test-vehicle", brokerName: "Synthetic broker awaiting CP58", amount: 12345678.9, isPaid: false, cp58Required: true, cp58Prepared: false },
    { id: "commission-paid", vehicleId: "test-vehicle", brokerName: "Synthetic paid broker", amount: 500, isPaid: true, cp58Required: true, cp58Prepared: true }
  ];
  data["/api/debt-recoveries"] = [{ id: "test-debt", vehicleId: "test-vehicle", customerId: "test-customer", balanceAmount: 500, status: "Open", followUpDate: "2026-09-01", notes: "Synthetic follow-up" }];
  data["/api/daily-spends"] = [{ id: "test-spend", description: "Synthetic paid electricity bill", amount: 480, dueDate: "2026-09-01", isPaid: true }];
  data["/api/payment-vouchers"] = [{ id: "12345678-1234-1234-1234-123456789abc", vehicleId: "test-vehicle", payeeName: "Synthetic voucher payee", amount: 300, purpose: "Synthetic allowance", status: "Pending", issuedDate: "2026-09-01" }];
  data["/api/cash-handovers"] = [{ id: "test-cash", paymentRecordId: payment.id, vehicleId: "test-vehicle", customerId: "test-customer", plateNumber: "TEST1234", customerName: "Synthetic Customer", amount: 1000, collectedAt: "2026-09-01T00:00:00Z", collectedByUserId: "synthetic-sales", collectedByName: "Synthetic Sales", status: "Receipted", transactionMatches: true, officialReceiptId: "test-receipt", officialReceiptNumber: "TEST-OR-2026-000001", paymentStatus: "Reconciled" }];
  const invoice = data["/api/purchase-invoices"][0];
  invoice.currentRevision = { id: "test-revision", revisionNumber: 1, invoiceNumber: invoice.invoiceNumber, invoiceDate: "2026-09-01", purchaseDate: "2026-09-01", amount: 80000, sellerName: "Synthetic previous owner", vehiclePlateNumber: "TEST1234", vehicleDescription: "Synthetic vehicle", accountingStatus: "FinanceConfirmed", createdAt: "2026-09-01T00:00:00Z", createdBy: "Synthetic staff", lines: [{ lineType: "VehiclePurchase", description: "Synthetic vehicle purchase", amount: 80000 }] };
  data["/api/purchase-invoices/test-invoice/revisions"] = [invoice.currentRevision];
  data["/api/delivery-accounting-charges"] = [{ id: "test-charge", vehicleId: "test-vehicle", chargeType: "Insurance", providerName: "Synthetic long bilingual provider 合成测试保险供应商", invoiceDate: "2026-09-01", amount: 12345678.9, accountingStatus: "Draft" }];
  return data;
}

for (const width of [320, 820, 1440]) {
  test(`Finance file, action and failure workflows at ${width}px`, async ({ page, context, baseURL }, testInfo) => {
    if (!["localhost", "127.0.0.1"].includes(new URL(baseURL).hostname)) throw new Error("Finance fixtures require a local server.");
    const data = financeFixtures();
    const failed = new Set();
    const writes = [];
    const unknown = new Set();
    const pdf = syntheticPdf();
    const png = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aMxkAAAAASUVORK5CYII=", "base64");
    let releaseDaily;
    let holdDaily = false;
    let expireDownload = false;
    await context.addInitScript(() => {
      localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("responsive-test:BossAdmin")}:${encodeURIComponent("/finance")}`, "seen");
      window.__financeUrls = { created: [], revoked: [] };
      const create = URL.createObjectURL.bind(URL), revoke = URL.revokeObjectURL.bind(URL);
      URL.createObjectURL = blob => { const url = create(blob); window.__financeUrls.created.push(url); return url; };
      URL.revokeObjectURL = url => { window.__financeUrls.revoked.push(url); revoke(url); };
    });
    await context.route("**/api/**", async route => {
      const request = route.request(), path = new URL(request.url()).pathname;
      if (request.method() !== "GET") {
        writes.push(path);
        await route.fulfill({ status: 422, json: { message: "Synthetic validation only: no record saved." } });
        return;
      }
      if (expireDownload && path === "/api/auth/me") { await route.fulfill({ status: 401, json: { message: "Synthetic session expired" } }); return; }
      if (holdDaily && path === "/api/daily-spends") await new Promise(resolve => { releaseDaily = resolve; });
      if (failed.has(path)) { await route.fulfill({ status: 503, json: { message: "Synthetic register unavailable" } }); return; }
      if (/\/(content|pdf)$/.test(path)) {
        if (expireDownload && path.includes("payment-vouchers")) { await route.fulfill({ status: 401, json: { message: "Synthetic session expired. Sign in again." } }); return; }
        const image = path.includes("/image/"), unsupported = path.includes("/unsupported/");
        // No disposition header also exercises the documented cross-origin filename fallback.
        await route.fulfill({ status: 200, contentType: image ? "image/png" : unsupported ? "text/html" : "application/pdf", body: image ? png : unsupported ? "<p>Synthetic unsupported file</p>" : pdf });
        return;
      }
      if (!(path in data) && !emptyCollectionTemplate.has(path)) unknown.add(path);
      await route.fulfill({ status: 200, json: path in data ? data[path] : [] });
    });
    await page.setViewportSize({ width, height: 900 });
    await page.goto(`${baseURL}/finance?tab=payments`);
    const activate = async index => {
      if (width < 768) {
        await page.locator(".responsiveSectionPicker .responsiveSectionSelect").click();
        const dropdown = page.locator(".responsiveSectionDropdown:visible");
        await dropdown.locator(".ant-select-item-option").filter({ hasText: tabs[index] }).click();
        await dropdown.waitFor({ state: "hidden" });
      } else {
        const escapedTabLabel = tabs[index].replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
        const tab = page.getByRole("tab", { name: new RegExp(`${escapedTabLabel}$`) });
        await tab.focus(); await tab.press("Enter"); await expect(tab).toHaveAttribute("aria-selected", "true");
      }
    };
    const record = name => page.locator(width <= 720 ? ".mobileRecordCard" : ".ant-table-row").filter({ visible: true }).filter({ hasText: name }).first();
    const close = async () => { const dialogs = page.getByRole("dialog").filter({ visible: true }); const count = await dialogs.count(); await page.locator(".businessDialog:visible .ant-modal-close,.ant-modal-close:visible").last().click(); await expect(dialogs).toHaveCount(count - 1); };
    const capture = async name => {
      await page.evaluate(async () => { await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))); await Promise.all(document.getAnimations().filter(a => a.playState === "running" && Number.isFinite(a.effect?.getComputedTiming().activeDuration)).map(a => a.finished.catch(() => {}))); });
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
      const overlay = page.locator(".businessDialog:visible .ant-modal-container,.ant-modal:visible").last();
      if (await overlay.isVisible().catch(() => false)) await overlay.screenshot({ path: testInfo.outputPath(`${name}.png`) });
      else await page.screenshot({ path: testInfo.outputPath(`${name}.png`), fullPage: true });
    };

    const invoiceRow = record("TEST1234");
    await expect(invoiceRow).toContainText("97,000.00");
    await expect(invoiceRow).not.toContainText("98,000.00");
    await expect(invoiceRow.locator('a[href*="customer-360"]')).toHaveCount(0);
    if (width > 720) {
      await expect(page.getByRole("columnheader", { name: /Customer \/ 客户|Sales Invoice Total/ })).toHaveCount(0);
      const filters = page.locator(".ant-pro-table-search:visible");
      await expect(filters.getByText("Plate", { exact: true })).toBeVisible();
      await expect(filters.getByText(/^(Customer|Customer Receipt|Sales Invoice|Bank)$/)).toHaveCount(0);
    }
    await invoiceRow.getByRole("button", { name: "Details", exact: true }).click();
    const evidence = page.locator(".secureDocumentEvidence").filter({ hasText: "Synthetic long bilingual receipt" });
    await expect(evidence.getByRole("button", { name: /Preview$/ })).toBeVisible();
    await expect(page.locator(".secureDocumentEvidence iframe")).toHaveCount(0);
    await expect(page.locator(".secureDocumentThumbnail img")).toBeVisible();
    await expect(page.locator(".secureDocumentEvidence").filter({ hasText: "Synthetic unsupported" }).getByRole("button", { name: /Preview$/ })).toHaveCount(0);
    await capture("collection-details");
    await evidence.getByRole("button", { name: /Preview$/ }).click();
    const viewer = page.locator(".documentPreviewDrawer");
    await expect(viewer.locator("iframe")).toHaveAttribute("src", /^blob:/);
    expect(await viewer.locator("iframe").getAttribute("sandbox")).toBeNull();
    const privateUrl = await viewer.locator("iframe").getAttribute("src");
    await capture("uploaded-pdf-preview"); await close();
    await expect(viewer).toHaveCount(0); await close();
    await expect.poll(() => page.evaluate(url => window.__financeUrls.revoked.includes(url), privateUrl)).toBe(true);

    await activate(2);
    const commission = record("Synthetic broker awaiting CP58");
    await expect(commission.getByRole("button", { name: "Mark CP58 prepared", exact: true })).toBeEnabled();
    await expect(commission.getByRole("button", { name: "Reopen", exact: true })).toBeDisabled();
    await expect(record("Synthetic paid broker").getByRole("button", { name: "Reopen", exact: true })).toBeEnabled();
    await commission.getByRole("button", { name: "Details", exact: true }).click();
    await page.getByLabel("Broker / 经纪人", { exact: true }).fill("");
    await page.getByRole("button", { name: "Update Commission", exact: true }).click();
    await expect(page.locator(".ant-form-item-explain-error")).toBeVisible();
    await capture("commission-validation-footer"); await close();

    await activate(3);
    await expect(record("TEST1234").getByRole("button", { name: "Customer 360", exact: true })).toBeEnabled();
    await expect(record("TEST1234").getByRole("button", { name: "Mark followed up", exact: true })).toBeEnabled();
    await activate(5);
    await expect(record("Synthetic paid electricity bill").getByRole("button", { name: "Mark paid", exact: true })).toBeDisabled();
    await expect(record("Synthetic paid electricity bill").getByRole("button", { name: "Reopen", exact: true })).toBeEnabled();
    await activate(4);
    const voucher = record("Synthetic voucher payee");
    await expect(voucher.getByRole("button", { name: /Preview PDF$/ })).toBeVisible();
    await voucher.getByRole("button", { name: "Details", exact: true }).click();
    await expect(page.locator(".financeDetailDocuments").getByRole("button", { name: /Download PDF$/ })).toBeVisible();
    await capture("voucher-details-footer"); await close();
    const [download] = await Promise.all([page.waitForEvent("download"), voucher.getByRole("button", { name: /Download PDF$/ }).click()]);
    expect(download.suggestedFilename()).toBe("YSV-20260901-123456.pdf");
    expect((await readFile(await download.path())).equals(pdf)).toBe(true);
    await page.getByRole("button", { name: "Details", exact: true }).filter({ visible: true }).first().click();
    await expect(page.getByText("Purchase Invoice Version History / 收车发票版本记录", { exact: true }).filter({ visible: true }).first()).toBeVisible();
    await capture("purchase-version-details"); await close();
    await activate(6);
    await record("Synthetic Customer").getByRole("button", { name: "Details", exact: true }).click();
    await expect(page.locator(".financeDetailDocuments").getByRole("button", { name: /Preview receipt$/ })).toBeVisible();
    await capture("cash-details-receipt"); await close();

    const failedLists = ["/api/payments", "/api/settlement-reminders", "/api/daily-spends", "/api/broker-commissions", "/api/debt-recoveries", "/api/payment-vouchers", "/api/cash-handovers", "/api/purchase-invoices", "/api/delivery-accounting-charges"];
    failedLists.forEach(path => failed.add(path));
    await page.reload();
    for (const [index, label] of [[0, "Finance records are unavailable"], [1, "Settlement records could not be loaded"], [2, "Broker commissions unavailable"], [3, "Debt recovery unavailable"], [4, "Payment vouchers unavailable"], [5, "Daily spend unavailable"], [6, "Cash custody data is unavailable"]]) {
      await activate(index);
      await expect(page.getByRole("alert").filter({ hasText: label })).toBeVisible();
      await expect(page.locator(".financeSummaryStrip")).toContainText("Unavailable");
      await expect(page.locator(".mobileRecordList").getByText(/^No .* yet\.$/)).toHaveCount(0);
      await capture(`unavailable-${index}`);
    }
    await activate(4);
    await expect(page.getByRole("alert").filter({ hasText: "Purchase invoices unavailable" })).toBeVisible();
    await expect(page.getByRole("alert").filter({ hasText: "Delivery accounting unavailable" })).toBeVisible();
    // A single pending retry must leave other successful registers accessible.
    failed.clear(); failed.add("/api/daily-spends"); await page.reload(); await activate(5);
    failed.delete("/api/daily-spends"); holdDaily = true;
    await page.getByRole("alert").filter({ hasText: "Daily spend unavailable" }).getByRole("button", { name: "Retry", exact: true }).click();
    await expect.poll(() => Boolean(releaseDaily)).toBe(true);
    await activate(0); await expect(record("TEST1234").getByRole("button", { name: "Details", exact: true })).toBeVisible();
    data["/api/daily-spends"] = []; holdDaily = false; releaseDaily(); await activate(5);
    await expect(page.getByText("No daily spend records yet.", { exact: true }).filter({ visible: true })).toBeVisible();
    await capture("successful-empty-after-retry");

    expect(writes).toEqual([]); expect([...unknown]).toEqual([]);
    await activate(4); expireDownload = true;
    const downloads = []; page.on("download", file => downloads.push(file));
    await record("Synthetic voucher payee").getByRole("button", { name: /Download PDF$/ }).click();
    await expect(page.getByRole("button", { name: /^Sign in$/i })).toBeVisible();
    expect(downloads).toEqual([]);
    await capture("expired-session");
  });
}

// Record the operator's actual amount and date on the linked receivable.
// Keep the original case balance while the collection is pending, including on retry.
for (const width of [320, 820, 1440]) {
  test(`Debt payment uses the linked receivable at ${width}px`, async ({ page, context, baseURL }) => {
    if (!["localhost", "127.0.0.1"].includes(new URL(baseURL).hostname)) throw new Error("Use local fixtures only.");
    const data = financeFixtures();
    const [payment] = data["/api/payments"];
    Object.assign(payment.invoice, { paymentRecordId: payment.id, vehicleId: payment.vehicleId, customerId: payment.customerId, createdAt: payment.createdAt });
    let [debt] = data["/api/debt-recoveries"];
    const [collection] = payment.collections;
    const writes = [];
    let reconciled = false;
    await context.addInitScript(() => {
      localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("responsive-test:BossAdmin")}:${encodeURIComponent("/finance")}`, "seen");
    });
    await context.route("**/api/**", async route => {
      const request = route.request();
      const url = new URL(request.url());
      const path = url.pathname;
      if (request.method() === "GET") {
        if (path === "/api/debt-recoveries") return route.fulfill({ json: [debt] });
        return route.fulfill({ json: data[path] ?? [] });
      }
      if (path === "/api/vehicles/test-vehicle/documents" && request.method() === "POST") {
        expect(url.searchParams.get("paymentRecordId")).toBe(payment.id);
        expect(url.searchParams.get("collectionTransactionId")).toBe("debt-repayment");
        const evidence = { ...data[path][0], id: "debt-evidence", collectionTransactionId: "debt-repayment" };
        data[path].push(evidence);
        return route.fulfill({ json: evidence });
      }
      if (path === "/api/collection-transactions/debt-repayment/reconcile" && request.method() === "POST") {
        payment.collections[1].status = "Reconciled";
        payment.collections[1].officialReceiptNumber = "DEBT-OR-1";
        // The debt register can be ahead of the last payment aggregate served to the client.
        debt = { ...debt, balanceAmount: 95_749.50 };
        reconciled = true;
        return route.fulfill({ json: payment });
      }
      const body = request.postDataJSON();
      writes.push({ path, body });
      if (path === `/api/debt-recoveries/${debt.id}` && request.method() === "PUT") {
        debt = { ...body, balanceAmount: payment.balanceAmount };
        return route.fulfill({ json: debt });
      }
      if (path === `/api/payments/${payment.id}/collections` && request.method() === "POST") {
        if (writes.length === 2) return route.fulfill({ status: 503, json: { message: "Synthetic payment retry required." } });
        payment.collections = [collection, { ...collection, ...body, id: "debt-repayment" }];
        payment.availableToAllocate -= body.amount;
        return route.fulfill({ json: payment });
      }
      return route.fulfill({ status: 400, json: { message: "Unexpected write" } });
    });
    await page.setViewportSize({ width, height: 900 });
    await page.goto(`${baseURL}/finance?tab=debt`);
    const list = page.locator("#debt-recovery-list-card");
    const row = list.locator(".mobileRecordCard:visible, .ant-table-row:visible").filter({ hasText: "TEST1234" });
    const add = row.getByRole("button", { name: "Add payment", exact: true });
    await expect(row).toBeVisible();
    await expect(add).toHaveCount(0);
    await row.getByRole("button", { name: "Details", exact: true }).click();
    const details = page.getByRole("dialog", { name: /^Debt Case Details/ });
    await details.getByLabel("Sales invoice / 销售发票", { exact: true }).click();
    await page.locator(".ant-select-item-option:visible").filter({ hasText: payment.invoice.invoiceNumber }).click();
    await details.getByRole("button", { name: "Update Debt Case" }).click();
    await expect(details).toBeHidden();
    await add.click();
    expect(writes[0]).toMatchObject({ path: `/api/debt-recoveries/${debt.id}`, body: { paymentRecordId: payment.id } });

    const entry = page.getByRole("dialog", { name: /^Add debt payment/ });
    const amount = entry.getByRole("spinbutton", { name: /Amount received/ });
    const date = entry.getByRole("textbox", { name: /Received date/ });
    const submit = entry.getByRole("button", { name: /Add payment$/ });
    await expect(amount).toHaveValue("");
    await expect(date).toHaveValue("");
    await amount.fill("1250.50");
    await entry.getByRole("textbox", { name: /Payment reference/ }).fill("DEBT-1250");
    await submit.click();
    await expect(date).toHaveAttribute("aria-invalid", "true");
    expect(writes).toHaveLength(1);
    await date.fill("2026-09-08");
    await date.press("Tab");
    await amount.fill("97000.01");
    await submit.click();
    await expect(page.getByText(/cannot exceed the available balance/)).toBeVisible();
    expect(writes).toHaveLength(1);

    await amount.fill("1250.50");
    await submit.click();
    await expect(page.getByText("Synthetic payment retry required.")).toBeVisible();
    await expect(amount).toHaveValue(/^1,250\.50?$/);
    await expect(date).toHaveValue("2026-09-08");
    await expect(submit).not.toHaveClass(/ant-btn-loading/);
    await submit.click();
    await expect(details).toBeVisible();
    const history = details.getByRole("region", { name: "Collection history" });
    const repayment = history.locator("article").filter({ hasText: "DEBT-1250" });
    await expect(repayment).toContainText("RM 1,250.50");
    await expect(repayment).toContainText("2026-09-08");
    await expect(repayment).toContainText("Pending");
    await expect(repayment.getByRole("button", { name: "Reconcile", exact: true })).toBeDisabled();
    await expect(row).toContainText("RM 97,000.00");
    expect(writes).toHaveLength(3);
    expect(writes[1]).toMatchObject({ path: `/api/payments/${payment.id}/collections`, body: { amount: 1250.5, receivedDate: "2026-09-08", reference: "DEBT-1250", idempotencyKey: expect.any(String) } });
    expect(writes[2]).toEqual(writes[1]);

    await repayment.locator('input[type="file"]').setInputFiles({ name: "debt-transfer.pdf", mimeType: "application/pdf", buffer: syntheticPdf() });
    await repayment.getByRole("button", { name: "Reconcile", exact: true }).click();
    await page.getByRole("button", { name: "Reconcile & issue receipt" }).click();
    await expect(repayment).toContainText("Official receipt issued");
    await expect(row).toContainText("RM 95,749.50");
    expect(reconciled).toBe(true);
  });
}

// Legacy financial approval and reconciliation must remain reachable without
// Dashboard access, require confirmation, and send only one pending mutation.
for (const width of [320, 820, 1440]) {
  test(`Legacy payment review and reconciliation at ${width}px`, async ({ page, context, baseURL }, testInfo) => {
    page.setDefaultTimeout(15000);
    if (!["localhost", "127.0.0.1"].includes(new URL(baseURL).hostname)) throw new Error("Use local fixtures only.");
    const data = structuredClone(fixtureTemplate);
    let role = "BossAdmin";
    let payment = { id: "test-legacy", vehicleId: "test-vehicle", nettPrice: 98000, salesPrice: 98000, status: "Disbursed", receiptNumber: "TEST-RCPT", invoiceNumber: "TEST-INV", bossChecked: false, documentsPrepared: true, checklistValidated: true, financeWorkflowVersion: 1 };
    const writes = [];
    let release;
    await context.addInitScript(() => {
      for (const role of ["BossAdmin", "Finance", "Sales"]) localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent(`responsive-test:${role}`)}:${encodeURIComponent("/finance")}`, "seen");
    });
    await context.route("**/api/**", async route => {
      const req = route.request();
      const path = new URL(req.url()).pathname;
      if (req.method() !== "GET") {
        writes.push({ path, method: req.method(), body: req.postDataJSON() });
        if (path.endsWith("/management-review")) {
          await new Promise(resolve => { release = resolve; });
          payment = { ...payment, bossChecked: true };
        } else {
          expect(path).toBe("/api/payments/test-legacy");
          payment = req.postDataJSON();
        }
        return route.fulfill({ status: 200, json: payment });
      }
      if (path === "/api/auth/me") return route.fulfill({ status: 200, json: { isAuthenticated: true, id: "responsive-test", name: "Layout Test", roles: [role] } });
      if (path === "/api/payments") return route.fulfill({ status: 200, json: [payment] });
      return route.fulfill({ status: 200, json: data[path] ?? [] });
    });
    await page.setViewportSize({ width, height: 900 });
    const openLegacy = async () => {
      await page.goto(`${baseURL}/finance?tab=payments`);
      await page.getByRole("button", { name: /Legacy payment records/ }).click();
      await page.getByRole("combobox", { name: "Review legacy payment record", exact: true }).click();
      await page.locator(".ant-select-item-option").filter({ hasText: "TEST-INV" }).click();
    };
    const drawer = page.locator(".businessDialog:visible").filter({ hasText: "Payment Details / 收款详情" });
    const confirm = page.locator(".ant-modal-confirm:visible");
    try {
      await openLegacy();
      const approve = drawer.getByRole("button", { name: "Approve Management Review", exact: true });
      await approve.click();
      await expect(confirm).toContainText("TEST1234");
      await expect(confirm).toContainText("98,000");
      await confirm.getByRole("button", { name: "Cancel", exact: true }).click();
      expect(writes).toHaveLength(0);
      await approve.click();
      const confirmReview = confirm.getByRole("button", { name: /Approve management review/ });
      await confirmReview.click();
      await expect.poll(() => Boolean(release)).toBe(true);
      await expect(confirmReview).toHaveClass(/ant-btn-loading/);
      await confirmReview.dispatchEvent("click");
      expect(writes).toHaveLength(1);
      release();
      await expect(confirm).toBeHidden();
      await expect(drawer).toContainText("Reviewed");
      await drawer.screenshot({ path: testInfo.outputPath("legacy-reviewed.png") });

      role = "Finance";
      await openLegacy();
      await expect(drawer.getByRole("button", { name: "Approve Management Review", exact: true })).toHaveCount(0);
      await drawer.getByRole("combobox", { name: "Status", exact: true }).click();
      await page.locator(".ant-select-item-option").filter({ hasText: /^Reconciled$/ }).click();
      await drawer.getByRole("button", { name: "Update Payment", exact: true }).click();
      await expect(confirm).toContainText("Reconcile legacy payment?");
      await confirm.getByRole("button", { name: "Cancel", exact: true }).click();
      expect(writes).toHaveLength(1);
      await expect(drawer).toBeVisible();
      await drawer.getByRole("button", { name: "Update Payment", exact: true }).click();
      await confirm.getByRole("button", { name: "Reconcile payment", exact: true }).click();
      await expect(confirm).toBeHidden();
      expect(writes).toHaveLength(2);
      expect(writes[1]).toMatchObject({ path: "/api/payments/test-legacy", method: "PUT", body: { status: "Reconciled", bossChecked: true } });

      role = "Sales";
      await page.goto(`${baseURL}/finance?tab=payments`);
      await expect(page.getByText("Cash Handover / Official Receipts", { exact: true }).filter({ visible: true }).first()).toBeVisible();
      await expect(page.getByRole("button", { name: /Legacy payment records/ })).toHaveCount(0);
    } finally {
      release?.();
      await context.unrouteAll({ behavior: "wait" });
    }
  });
}

for (const width of [320, 820, 1440]) {
  test(`Trade-in credit selects two books and checks available seller payable at ${width}px`, async ({ page, context, baseURL }) => {
    const data = financeFixtures();
    const tradeInPath = "/api/payments/test-payment/trade-in-options";
    const collectionPath = "/api/payments/test-payment/collections";
    const savedBooks = { salesAccountingBook: "YSHengAuto", purchaseAccountingBook: "YSHengAutomotive" };
    data[tradeInPath] = [{
      tradeInVehicleId: "old-car", plateNumber: "OLD1234", purchaseInvoiceId: "old-pi",
      purchaseInvoiceNumber: "PI-TRADE-001", sellerPayableAmount: 10000, availableAmount: 6500,
      ...(width === 820 ? savedBooks : {})
    }];
    const drafts = [];

    await context.addInitScript(() => {
      localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("responsive-test:BossAdmin")}:${encodeURIComponent("/finance")}`, "seen");
    });
    await context.route("**/api/**", async (route) => {
      const request = route.request();
      const pathname = new URL(request.url()).pathname;
      if (request.method() !== "GET") {
        if (pathname !== collectionPath) return route.fulfill({ status: 405 });
        const draft = request.postDataJSON();
        drafts.push(draft);
        const payment = data["/api/payments"][0];
        const collection = { ...draft, id: "trade-credit", status: "Pending", paymentRecordId: payment.id, tradeInPlateNumber: "OLD1234", createdAt: "2026-12-06T00:00:00Z" };
        payment.collections.push(collection);
        return route.fulfill({ json: payment });
      }
      return route.fulfill({ json: data[pathname] ?? [] });
    });
    await page.setViewportSize({ width, height: 900 });
    await page.goto(`${baseURL}/finance?tab=payments`);
    await page.getByRole("button", { name: "Details", exact: true }).click();
    await page.getByRole("dialog", { name: "Sales invoice & collection details / 销售发票与收款详情" })
      .getByRole("button", { name: "Add payment", exact: true }).click();
    const dialog = page.getByRole("dialog", { name: "Add payment / 新增收款" });
    const choose = async (label, option) => {
      const select = dialog.getByRole("combobox", { name: label });
      await select.click();
      await expect(select).toHaveAttribute("aria-expanded", "true");
      const popupId = await select.getAttribute("aria-controls");
      const dropdown = page.locator(`.ant-select-dropdown:has([id="${popupId}"])`);
      if (label === "Payment method / 收款方式") {
        await expect(dropdown.locator(".ant-select-item-option").filter({ hasText: /^Trade-in credit$/ })).toBeVisible();
      }
      await dropdown.locator(".ant-select-item-option").filter({ hasText: option }).click();
      await expect(select).toHaveAttribute("aria-expanded", "false");
    };
    await choose("Payment method / 收款方式", "Trade-in credit");
    await expect(dialog.getByText("Trade-in credit", { exact: true }).filter({ visible: true }).first()).toBeVisible();
    await choose("Trade-in vehicle / 置换车辆", "OLD1234");
    if (width === 820) {
      await expect(dialog.getByRole("combobox", { name: "Sales invoice book / 销售发票账套" })).toBeDisabled();
      await expect(dialog.getByRole("combobox", { name: "Old-car purchase invoice book / 旧车收车发票账套" })).toBeDisabled();
    } else {
      await choose("Sales invoice book / 销售发票账套", /^YS Heng Auto$/);
      await choose("Old-car purchase invoice book / 旧车收车发票账套", /^YS Heng Automotive Sdn Bhd$/);
    }
    await expect(dialog.getByText("Cross-company offset / 跨公司抵扣")).toBeVisible();
    await expect(dialog.getByText("RM 10,000.00")).toBeVisible();
    const amount = dialog.getByRole("spinbutton", { name: "Net credit / 实际抵扣金额" });
    await amount.fill("6500.01");
    await dialog.getByRole("textbox", { name: "Trade-in agreement reference / 置换协议编号" }).fill("AG-001");
    await dialog.getByRole("button", { name: "Review credit / 检查抵扣" }).click();
    await expect(page.getByText(/The credit exceeds the seller payable/)).toBeVisible();
    expect(drafts).toHaveLength(0);
    await amount.fill("6500");
    await dialog.getByRole("button", { name: "Review credit / 检查抵扣" }).click();
    await page.getByRole("button", { name: "Add credit / 添加抵扣" }).click();
    const details = page.getByRole("dialog", { name: "Sales invoice & collection details / 销售发票与收款详情" });
    await expect(details.getByText("Trade-in credit", { exact: true })).toBeVisible();
    await expect(details.getByText("OLD1234")).toBeVisible();
    await expect(details.getByText("Awaiting posting / 待入账")).toBeVisible();
    await expect(details.getByRole("button", { name: "Post credit / 抵扣入账" })).toBeDisabled();
    expect(drafts).toEqual([expect.objectContaining({
      method: "TradeInCredit", tradeInVehicleId: "old-car", amount: 6500, reference: "AG-001",
      ...savedBooks
    })]);
  });
}

test("Boss Admin can classify a historical paid voucher without changing its payment", async ({ page, context, baseURL }) => {
  const data = financeFixtures();
  const voucher = data["/api/payment-vouchers"][0];
  voucher.status = "Paid";
  voucher.paysVehicleSeller = null;
  const writes = [];
  await context.addInitScript(() => {
    localStorage.setItem("ysheng:module-guide:v2:responsive-test%3ABossAdmin:%2Ffinance", "seen");
  });
  await context.route("**/api/**", async route => {
    const req = route.request(), path = new URL(req.url()).pathname;
    if (req.method() === "GET") return route.fulfill({ json: data[path] ?? [] });
    if (req.method() !== "POST" || path !== `/api/payment-vouchers/${voucher.id}/classify-seller-payment`) return route.fulfill({ status: 405 });
    const body = req.postDataJSON();
    writes.push(body);
    Object.assign(voucher, { paysVehicleSeller: body.paysVehicleSeller, sellerClassificationReason: body.reason });
    return route.fulfill({ json: voucher });
  });
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(`${baseURL}/finance?tab=vouchers`);
  const row = page.getByRole("row").filter({ hasText: voucher.payeeName });
  const classify = row.getByRole("button", { name: "Classify payment / 分类付款" });
  await classify.click();
  const dialog = page.getByRole("dialog", { name: "Classify voucher payment / 分类凭证付款" });
  await dialog.getByRole("combobox", { name: "Payment for / 付款用途分类" }).click();
  await page.locator(".ant-select-item-option:visible").filter({ hasText: "Other vehicle expense / 其他车辆费用" }).click();
  await dialog.getByRole("textbox", { name: "Classification reason / 分类原因" }).fill("WORKSHOP RECEIPT MATCHED TO A SEPARATE REPAIR.");
  await dialog.getByRole("button", { name: "Save classification / 保存分类" }).click();
  await expect(dialog).toBeHidden();
  await expect(classify).toHaveCount(0);
  await expect(row).toContainText("Paid");
  await expect(row).toContainText("300.00");
  expect(writes).toEqual([{ paysVehicleSeller: false, reason: "WORKSHOP RECEIPT MATCHED TO A SEPARATE REPAIR." }]);
});

// The API integration tests exercise the ledger. These fixtures exercise the Finance user's normal click path.
for (const width of [375, 1440]) {
  test("Booking credit and bank-document workflow at " + width + "px", async ({ page, context, baseURL }) => {
    test.setTimeout(100000);
    const data = financeFixtures();
    const payment = data["/api/payments"][0];
    payment.invoice.customerId = "test-customer";
    let deposit = { id: "booking-test", vehicleId: "test-vehicle", plateNumber: "TEST1234", customerId: "test-customer", customerName: "Synthetic Buyer", accountingBook: "YSHengAuto", createdBy: "other-recorder", amount: 500, method: "BankTransfer", receivedDate: "2026-09-02", status: "Pending", hasEvidence: true };
    let bank = { id: "bank-test", version: 0, loanId: "test-loan", vehicleId: "test-vehicle", status: "Draft", invoiceDate: "2026-09-02", bankName: "Example Bank", buyerName: "Synthetic Buyer", plateNumber: "TEST1234", vehicleDescription: "Sample vehicle", vehicleYear: 2020, chassisNumber: "EXAMPLE1", engineNumber: "EXAMPLE2", salesPrice: 98000, loanAmount: 80000, depositAmount: 500, downPaymentAmount: 0, insuranceIncludedInPrice: true, roadTaxIncludedInPrice: true, insuranceAmount: 0, roadTaxAmount: 0, registrationFee: 0, discountAmount: 0, otherCharges: 0 };
    const writes = [];
    await context.addInitScript(() => localStorage.setItem("ysheng:module-guide:v2:responsive-test%3ABossAdmin:%2Ffinance", "seen"));
    await context.route("**/api/**", async route => {
      const req = route.request(), path = new URL(req.url()).pathname;
      if (req.method() === "POST") {
        writes.push(path);
        const values = req.postDataJSON();
        if (path.endsWith("/confirm")) deposit = { ...deposit, status: "Confirmed", officialReceiptId: "receipt-test", officialReceiptNumber: "OR-TEST" };
        if (path.endsWith("/link")) {
          expect(values).toEqual({ paymentRecordId: "test-payment", accountingBook: "YSHengAuto" });
          deposit = { ...deposit, status: "Linked" };
        }
        if (path === "/api/bank-invoices") bank = { ...bank, ...values, id: "bank-test", version: 1 };
        if (path.endsWith("/issue")) { expect(values.version).toBe(1); bank = { ...bank, status: "Issued", version: 2, invoiceNumber: "BI-TEST" }; }
        if (path.endsWith("/post")) {
          expect(values).toMatchObject({ version: 2, postedDate: "2026-09-04" });
          bank = { ...bank, status: "Posted", version: 3, postedDate: values.postedDate, followUpDate: "2026-09-09", isFollowUpDue: true };
        }
        return route.fulfill({ json: path.startsWith("/api/bank-invoices") ? bank : deposit });
      }
      if (path.endsWith("/content")) return route.fulfill({ contentType: "application/pdf", body: syntheticPdf() });
      const response = { ...data, "/api/booking-deposits": [deposit], "/api/bank-invoices": bank.version ? [bank] : [], "/api/bank-invoices/eligible-loans": [{ loanId: "test-loan", plateNumber: "TEST1234", bankName: "Example Bank", loanAmount: 80000 }], "/api/bank-invoices/defaults": bank };
      return route.fulfill({ json: response[path] ?? [] });
    });
    await page.setViewportSize({ width, height: 950 });
    await page.goto(baseURL + "/finance?tab=payments");
    await page.getByRole("button", { name: "Booking deposits / 订金" }).click();
    let dialog = page.getByRole("dialog").last();
    await dialog.getByRole("button", { name: /Confirm bank receipt/ }).click();
    await page.getByRole("button", { name: "OK", exact: true }).click();
    await expect(dialog.getByText("OR-TEST", { exact: true })).toBeVisible();
    await dialog.getByRole("button", { name: /Link to sales invoice/ }).click();
    await dialog.getByRole("combobox").nth(0).click();
    await page.locator(".ant-select-item-option:visible").filter({ hasText: "TEST-SINV" }).click();
    await dialog.getByRole("combobox").nth(1).click();
    await page.locator(".ant-select-item-option:visible").getByText("YS Heng Auto", { exact: true }).click();
    await dialog.getByRole("button", { name: /Apply deposit/ }).click();
    await expect(dialog.getByText("Linked", { exact: true })).toBeVisible();
    await expect(dialog.getByRole("button", { name: /Link to sales invoice/ })).toHaveCount(0);
    await dialog.locator(".ant-modal-close").click();
    await page.getByRole("button", { name: "Bank invoices / 银行发票" }).click();
    dialog = page.getByRole("dialog").last();
    await dialog.getByRole("combobox").click();
    await page.locator(".ant-select-item-option:visible").filter({ hasText: "Example Bank" }).click();
    await dialog.getByRole("button", { name: /Save draft/ }).click();
    await dialog.getByRole("button", { name: /Issue invoice/ }).click();
    await page.getByRole("button", { name: "OK", exact: true }).click();
    await expect(dialog.getByText("BI-TEST", { exact: true })).toBeVisible();
    const sent = dialog.getByRole("textbox", { name: "Bank documents sent date" });
    await sent.fill("2026-09-04"); await sent.press("Enter");
    await dialog.getByRole("button", { name: /Mark sent/ }).click();
    await page.getByRole("button", { name: "OK", exact: true }).click();
    await expect(dialog.getByText(/Boss follow-up.*2026-09-09/)).toBeVisible();
    await page.goto(baseURL + "/finance?tab=payments&bankInvoiceId=bank-test");
    await expect(page.getByRole("dialog").getByText("BI-TEST", { exact: true })).toBeVisible();
    expect(writes).toEqual(["/api/booking-deposits/booking-test/confirm", "/api/booking-deposits/booking-test/link", "/api/bank-invoices", "/api/bank-invoices/bank-test/issue", "/api/bank-invoices/bank-test/post"]);
  });
}


test("verified missing seller bank debt replaces only the selected record after confirmation", async ({ page, context }) => {
  test.setTimeout(60_000);
  const vehicle = { id: "qa-debt-vehicle", plateNumber: "QA1234", year: 2020, make: "Honda", model: "City" };
  const otherVehicle = { id: "qa-other-vehicle", plateNumber: "QA5678", year: 2021, make: "Toyota", model: "Vios" };
  const records = [
    { id: "old-empty", vehicleId: vehicle.id, direction: "PaySeller", amount: 300, bankDebtAmount: null, deadline: "2026-12-08", isPaid: false },
    { id: "old-known", vehicleId: otherVehicle.id, direction: "PaySeller", amount: 800, bankDebtAmount: 700, deadline: "2026-12-09", isPaid: false }
  ];
  const writes = [];
  await context.addInitScript(() => {
    for (const path of ["/finance", "/"]) localStorage.setItem(
      `ysheng:module-guide:v2:${encodeURIComponent("qa-boss:BossAdmin")}:${encodeURIComponent(path)}`, "seen");
  });
  await context.route("**/api/**", route => {
    const request = route.request();
    const url = new URL(request.url());
    if (request.method() === "POST" && url.pathname === "/api/bank-settlements") {
      const input = request.postDataJSON();
      writes.push(input);
      records.find(record => record.id === input.replacesSettlementId).supersededById = "new-bank";
      const created = { id: "new-bank", vehicleId: input.vehicleId, direction: "PayBank", amount: input.bankDebtAmount,
        bankDebtAmount: input.bankDebtAmount, bankName: input.bankName, bankAccountNumber: input.bankAccountNumber,
        deadline: input.deadline, isPaid: false };
      records.push(created);
      return route.fulfill({ status: 201, json: created });
    }
    if (request.method() !== "GET") return route.fulfill({ status: 422, json: { message: "Unexpected synthetic write." } });
    if (url.pathname === "/api/auth/me") return route.fulfill({ json: { id: "qa-boss", name: "QA Boss", roles: ["BossAdmin"], isAuthenticated: true } });
    if (url.pathname === "/api/vehicle-lookup") return route.fulfill({ json: [vehicle, otherVehicle] });
    if (url.pathname === "/api/priority-actions") return route.fulfill({ json: [{
      type: "SettlementDue", title: "QA pending seller", target: "Finance", vehicleId: vehicle.id,
      sourceType: "SettlementReminder", sourceId: "old-empty", dueDate: "2026-12-01", subject: vehicle.plateNumber, amount: 300
    }] });
    if (url.pathname === "/api/settlement-reminders") return route.fulfill({ json: records });
    return route.fulfill({ json: fixtureTemplate[url.pathname] ?? [] });
  });

  await page.addLocatorHandler(page.locator(".ant-tour-close"), () => page.locator(".ant-tour-close").click());
  await page.setViewportSize({ width: 390, height: 900 });
  await page.goto("/");
  await page.getByRole("button", { name: "Open QA pending seller" }).filter({ visible: true }).click();
  await expect(page).toHaveURL(/settlementId=old-empty/);
  let dialog = page.getByRole("dialog", { name: /Review and replace seller settlement/ });
  await expect(dialog.getByText(/300\.00/)).toBeVisible();
  await expect(dialog.getByRole("spinbutton", { name: /Bank-confirmed debt/ })).toHaveValue("");
  await dialog.getByRole("button", { name: /Confirm replacement/ }).click();
  expect(writes).toHaveLength(0);
  await dialog.getByRole("button", { name: "Cancel" }).click();
  expect(writes).toHaveLength(0);

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto("/finance?tab=settlements&settlementId=old-empty");
  dialog = page.getByRole("dialog", { name: /Review and replace seller settlement/ });
  await dialog.getByRole("spinbutton", { name: /Bank-confirmed debt/ }).fill("250");
  await dialog.getByRole("combobox", { name: /Bank name/ }).fill("QA Bank");
  await dialog.getByRole("textbox", { name: /Bank account number/ }).fill("123456");
  await dialog.getByRole("button", { name: /Confirm replacement/ }).click();
  await expect(dialog).toBeHidden();
  expect(writes).toHaveLength(1);
  expect(writes[0]).toMatchObject({
    vehicleId: vehicle.id, replacesSettlementId: "old-empty", bankDebtAmount: 250, confirmUnrecordedBankDebt: true
  });
  const newBankRow = page.locator("tr").filter({ hasText: vehicle.plateNumber }).filter({ hasText: "250.00" });
  await expect(newBankRow).toBeVisible();

  await page.goto("/finance?tab=settlements&settlementId=old-empty");
  dialog = page.getByRole("dialog", { name: /Settlement details/ });
  await expect(dialog.getByText(/replaced by a bank settlement/)).toBeVisible();
  await expect(dialog.getByText(/300\.00/)).toBeVisible();
  await page.goto("/finance?tab=settlements&settlementId=old-known");
  dialog = page.getByRole("dialog", { name: /Review and replace seller settlement/ });
  await expect(dialog.getByRole("spinbutton", { name: /Outstanding bank debt/ })).toHaveValue("700.00");
  expect(writes).toHaveLength(1);
});


test("sales bank and loan information distinguishes issued, loan-only and uncertain records", async ({ page, context }) => {
  test.setTimeout(60_000);
  const vehicles = ["ISSUED", "LOAN", "MULTI", "NONE", "SNAP"].map((suffix, index) => ({
    id: `bank-vehicle-${index}`, plateNumber: `QA${suffix}`, year: 2020, make: "Honda", model: "City",
    status: "Available", stockOwner: "YSHeng"
  }));
  const payments = vehicles.map((vehicle, index) => ({
    id: `bank-payment-${index}`, vehicleId: vehicle.id, customerId: `customer-${index}`,
    financeWorkflowVersion: 2, status: "Pending", receivableStatus: "ReadyToCollect",
    nettPrice: 50000, collectedAmount: 0, balanceAmount: 50000, availableToAllocate: 50000,
    createdAt: "2026-12-01T00:00:00Z", invoice: { id: `invoice-${index}`, invoiceNumber: `QA-${index}`, amount: 50000 },
    collections: []
  }));
  const bankStatuses = [
    { paymentRecordId: payments[0].id, source: "BankInvoice", bankName: "PBB", loanAmount: 35000, status: "Posted" },
    { paymentRecordId: payments[1].id, source: "Loan", bankName: "CIMB", loanAmount: 22000, status: "Pending" },
    { paymentRecordId: payments[2].id, source: "Ambiguous", bankName: null, loanAmount: null, status: null },
    { paymentRecordId: payments[3].id, source: "Unavailable", bankName: null, loanAmount: null, status: null },
    { paymentRecordId: payments[4].id, source: "InvoiceSnapshot", bankName: "RHB", loanAmount: null, status: null }
  ];
  let unavailable = false;
  await context.addInitScript(() => localStorage.setItem(
    `ysheng:module-guide:v2:${encodeURIComponent("responsive-test:BossAdmin")}:${encodeURIComponent("/finance")}`, "seen"));
  await context.route("**/api/**", route => {
    const request = route.request(), path = new URL(request.url()).pathname;
    if (request.method() !== "GET") return route.fulfill({ status: 422, json: { message: "Synthetic write blocked" } });
    if (path === "/api/vehicle-lookup") return route.fulfill({ json: vehicles });
    if (path === "/api/payments") return route.fulfill({ json: payments });
    if (path === "/api/bank-invoices/sales-status") return unavailable
      ? route.fulfill({ status: 503, json: { message: "Synthetic bank lookup failed" } })
      : route.fulfill({ json: bankStatuses });
    return route.fulfill({ json: fixtureTemplate[path] ?? [] });
  });
  await page.addLocatorHandler(page.locator(".ant-tour-close"), () => page.locator(".ant-tour-close").click());
  for (const width of [390, 1440]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto("/finance?tab=payments");
    const row = plate => (width < 768 ? page.locator(".financeV2MobileCard") : page.locator("tr")).filter({ hasText: plate });
    await expect(row("QAISSUED").getByText(/PBB.*35,000.00/)).toBeVisible();
    await expect(row("QAISSUED").getByText(/Posted/)).toBeVisible();
    await expect(row("QALOAN").getByText(/CIMB.*22,000.00/)).toBeVisible();
    await expect(row("QALOAN").getByText(/Bank invoice not issued/)).toBeVisible();
    await expect(row("QAMULTI").getByText(/Multiple matching loans/)).toBeVisible();
    await expect(row("QANONE").getByText(/Loan details unavailable/)).toBeVisible();
    await expect(row("QASNAP").getByText(/RHB.*Amount not recorded/)).toBeVisible();
    await expect(row("QASNAP").getByText(/Status unavailable/)).toBeVisible();
    await row("QALOAN").getByRole("button", { name: "Details" }).click();
    const details = page.getByRole("dialog").filter({ hasText: "Bank & loan" });
    await expect(details.getByText(/CIMB.*22,000.00/)).toBeVisible();
    await expect(details.getByText(/Bank invoice not issued/)).toBeVisible();
    await details.getByRole("button", { name: /Close/ }).first().click();
  }
  unavailable = true;
  await page.reload();
  await expect(page.getByText(/Synthetic bank lookup failed/)).toBeVisible();
  await expect(page.getByText("Unavailable / 暂时无法读取").filter({ visible: true }).first()).toBeVisible();
});

test("Paid cash and financed invoices remain searchable by plate after seven days", async ({ page, context, baseURL }) => {
  const data = financeFixtures();
  const open = data["/api/payments"][0];
  await page.clock.setFixedTime(new Date("2026-12-12T02:00:00Z"));
  for (const [index, saleKind] of ["Cash", "Financed"].entries()) {
    const id = "archived-" + index;
    const vehicle = { ...data["/api/vehicle-lookup"][0], id, plateNumber: "ARCH" + index };
    for (const path of ["/api/vehicle-lookup", "/api/vehicles"]) data[path].push(vehicle);
    data["/api/payments"].push({
      ...open, id, vehicleId: id, saleKind,
      invoice: { ...open.invoice, id, invoiceNumber: "INV-" + id },
      collections: [{ ...open.collections[0], id, paymentRecordId: id, status: "Reconciled", amount: open.nettPrice, reconciledAt: "2026-12-04T16:30:00Z" }],
      receivableStatus: "Paid", collectedAmount: open.nettPrice, balanceAmount: 0, availableToAllocate: 0
    });
  }
  await context.addInitScript(() => localStorage.setItem("ysheng:module-guide:v2:responsive-test%3ABossAdmin:%2Ffinance", "seen"));
  await context.route("**/api/**", route => route.fulfill({ json: data[new URL(route.request().url()).pathname] ?? [] }));
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(baseURL + "/finance?tab=payments");
  const rows = page.locator(".ant-table-row:visible");
  const current = rows.filter({ hasText: "TEST1234" });
  await expect(current.getByRole("button", { name: "Add payment", exact: true })).toBeVisible();
  await expect(current.getByText(/Available to collect/)).toBeVisible();
  await expect(rows.filter({ hasText: "ARCH" })).toHaveCount(0);
  await current.getByRole("button", { name: "Details", exact: true }).click();
  const details = page.getByRole("dialog");
  await expect(details.getByRole("button", { name: "Add payment", exact: true })).toBeVisible();
  await details.locator(".ant-modal-close").click();
  await page.getByRole("textbox", { name: /^Plate/ }).fill("ARCH");
  await page.getByRole("button", { name: "Search", exact: true }).click();
  await expect(rows.filter({ hasText: "ARCH0" })).toHaveCount(1);
  await expect(rows.filter({ hasText: "ARCH1" })).toHaveCount(1);
  await page.getByRole("button", { name: "Reset", exact: true }).click();
  await expect(rows.filter({ hasText: "ARCH" })).toHaveCount(0);
});
test("finance details refresh external disbursement before showing its balance", async ({ page, context, baseURL }) => {
  const data = financeFixtures();
  await context.addInitScript(() => {
    localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("responsive-test:BossAdmin")}:${encodeURIComponent("/finance")}`, "seen");
  });
  let failPayments = false;
  await context.route("**/api/**", async route => {
    const path = new URL(route.request().url()).pathname;
    if (path === "/api/payments" && failPayments) return route.fulfill({ status: 503, json: { message: "Synthetic refresh failure" } });
    await route.fulfill({ status: 200, json: data[path] ?? [] });
  });
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(`${baseURL}/finance?tab=payments`);
  const row = page.locator(".ant-table-row:visible").filter({ hasText: "TEST1234" }).first();
  await expect(row).toContainText("97,000.00");
  const payment = data["/api/payments"][0];
  payment.collectedAmount = 41000;
  payment.balanceAmount = 57000;
  payment.availableToAllocate = 57000;
  payment.collections.push({ id: "new-bank", paymentRecordId: payment.id, amount: 40000, method: "BankDisbursement", status: "Reconciled", receivedDate: "2026-12-07", createdAt: "2026-12-07T00:00:00Z", reference: "QA-NEW" });
  await row.getByRole("button", { name: "Details", exact: true }).click();
  const dialog = page.getByRole("dialog").filter({ hasText: "Sales invoice & collection details" });
  await expect(dialog).toContainText("57,000.00");
  await expect(dialog).toContainText("2 records");
  await dialog.locator(".ant-modal-close").click();
  failPayments = true;
  await row.getByRole("button", { name: "Details", exact: true }).click();
  await expect(dialog).toContainText("Invoice details could not be refreshed");
  await expect(dialog).not.toContainText("57,000.00");
  failPayments = false;
  await dialog.getByRole("button", { name: "Retry" }).click();
  await expect(dialog).toContainText("57,000.00");
  await dialog.locator(".ant-modal-close").click();
  payment.collectedAmount = 42000;
  payment.balanceAmount = 56000;
  await page.getByRole("tab", { name: /Settlement \/ 结算/ }).click();
  await page.getByRole("tab", { name: /Sales Invoices & Collections/ }).click();
  await expect(row).toContainText("56,000.00");
});
test("vehicle inventory refreshes after returning from delivery", async ({ page, context, baseURL }) => {
  const data = financeFixtures();
  await context.addInitScript(() => {
    for (const route of ["/vehicles", "/delivery"]) {
      localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("responsive-test:BossAdmin")}:${encodeURIComponent(route)}`, "seen");
    }
  });
  let vehicleFailure = "";
  await context.route("**/api/**", async route => {
    const path = new URL(route.request().url()).pathname;
    if (path === "/api/vehicles" && vehicleFailure === "http") return route.fulfill({ status: 503, json: { message: "Synthetic inventory failure" } });
    if (path === "/api/vehicles" && vehicleFailure === "network") return route.abort("failed");
    await route.fulfill({ status: 200, json: data[path] ?? [] });
  });
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(`${baseURL}/vehicles`);
  const row = page.locator(".ant-table-row:visible").filter({ hasText: "TEST1234" }).first();
  await expect(row).toContainText("Available");
  const plateFilter = page.getByPlaceholder("Plate number");
  await plateFilter.fill("TEST1234");
  await page.getByRole("button", { name: "Search", exact: true }).click();
  await expect(plateFilter).toHaveValue("TEST1234");
  await page.getByRole("menuitem", { name: /Delivery/ }).click();
  data["/api/vehicles"][0].status = "Sold";
  await page.getByRole("menuitem", { name: /Vehicles/ }).click();
  await expect(row).toContainText("Sold");
  await page.getByRole("menuitem", { name: /Delivery/ }).click();
  vehicleFailure = "http";
  await page.getByRole("menuitem", { name: /Vehicles/ }).click();
  await expect(page.getByText("Vehicle inventory could not be refreshed")).toBeVisible();
  await expect(row).toBeHidden();
  vehicleFailure = "network";
  await page.getByRole("button", { name: "Retry", exact: true }).click();
  await expect(page.getByText("Vehicle inventory could not be refreshed")).toBeVisible();
  await expect(row).toBeHidden();
  vehicleFailure = "";
  await page.getByRole("button", { name: "Retry", exact: true }).click();
  await expect(row).toContainText("Sold");
});
