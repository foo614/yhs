import { test, expect } from "playwright/test";
import { fixtureTemplate } from "./responsive-check.mjs";

for (const width of [375, 1440]) {
  test(`Insurance policy review checks the plate and requires an explicit save at ${width}px`, async ({ page, context, baseURL }) => {
    if (!["localhost", "127.0.0.1"].includes(new URL(baseURL).hostname)) throw new Error("Policy review fixtures require a local server.");
    const fixtures = structuredClone(fixtureTemplate);
    const original = fixtures["/api/insurance"][0];
    const casePath = `/api/insurance/${original.record.id}`;
    const previewPath = `${casePath}/attachments/${original.attachments[0].id}/policy-preview`;
    const drafts = [];
    const rejectedWrites = [];
    let previews = 0;

    await context.addInitScript(() => {
      localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("responsive-test:BossAdmin")}:${encodeURIComponent("/insurance")}`, "seen");
    });
    await context.route("**/api/**", async (route) => {
      const request = route.request();
      const { pathname } = new URL(request.url());
      if (pathname === previewPath && request.method() === "POST") {
        const plate = previews++ === 0 ? "WRONG987" : "test-1234";
        return route.fulfill({ json: {
          fields: {
            plateNumber: plate, policyNumber: "OCR-DEMO-015", insurerName: "Synthetic Reviewed Insurer",
            coverStartDate: "2027-01-15", coverEndDate: "2028-01-14", premium: "528.40"
          },
          warnings: []
        } });
      }
      if (pathname === casePath && request.method() === "PUT") {
        const payload = request.postDataJSON();
        drafts.push(payload);
        Object.assign(original.record, payload, { version: 2 });
        return route.fulfill({ json: original });
      }
      if (request.method() !== "GET") {
        rejectedWrites.push(pathname);
        return route.fulfill({ status: 405 });
      }
      return route.fulfill({ json: fixtures[pathname] ?? [] });
    });

    await page.setViewportSize({ width, height: 900 });
    await page.goto(`${baseURL}/insurance`);
    await page.getByRole("button", { name: "Details / 详情", exact: true }).click();
    const details = page.getByRole("dialog", { name: /TEST1234.*Synthetic Customer/ });
    const readPolicy = details.getByRole("button", { name: "Read policy / 读取保单" });
    const review = page.getByRole("dialog", { name: "Review policy / 复核保单" });
    const reviewChanges = review.getByRole("button", { name: "Review case changes / 检查个案更改" });

    await readPolicy.click();
    await expect(review.getByText("WRONG987")).toBeVisible();
    await expect(review.getByText(/Check the original against case plate TEST1234/)).toBeVisible();
    await expect(reviewChanges).toBeDisabled();
    await expect(review.getByRole("button", { name: "View original / 查看原件" })).toBeEnabled();
    expect(drafts).toHaveLength(0);
    await review.getByRole("button", { name: "Close", exact: true }).click();

    await readPolicy.click();
    await expect(review.getByText("OCR-DEMO-015")).toBeVisible();
    await expect(review.getByText("528.40")).toBeVisible();
    await expect(reviewChanges).toBeEnabled();
    expect(drafts).toHaveLength(0);
    await reviewChanges.click();

    const editor = page.getByRole("dialog", { name: /Edit insurance case/ });
    const policyNumber = editor.getByRole("textbox", { name: "Policy number / 保单号码" });
    await expect(policyNumber).toHaveValue("OCR-DEMO-015");
    await expect(editor.getByRole("textbox", { name: "Policy effective date / 保单生效日期" })).toHaveValue("15 Jan 2027");
    await policyNumber.fill("OCR-DEMO-015-VERIFIED");
    expect(drafts).toHaveLength(0);
    await editor.getByRole("button", { name: "Review & save / 检查保存", exact: true }).click();
    const confirmation = page.getByRole("dialog", { name: "Save case changes? / 保存更改？" });
    await expect(confirmation).toBeVisible();
    expect(drafts).toHaveLength(0);

    await confirmation.getByRole("button", { name: "Confirm save / 确认保存" }).click();
    await expect(details.getByText("OCR-DEMO-015-VERIFIED", { exact: true })).toBeVisible();
    expect(drafts).toEqual([expect.objectContaining({
      id: "insurance-layout-case", version: 1, plateNumber: "TEST1234",
      insurer: "Synthetic Reviewed Insurer", policyNumber: "OCR-DEMO-015-VERIFIED",
      coverStartDate: "2027-01-15", expiryDate: "2028-01-14", insuranceAmount: 1230.23
    })]);
    expect(rejectedWrites).toEqual([]);
    expect(previews).toBe(2);
  });
}
for (const width of [375, 1440]) {
  test(`Office Admin can only edit optional insurance identity at ${width}px`, async ({ page, context, baseURL }) => {
    const fixtures = structuredClone(fixtureTemplate);
    fixtures["/api/auth/me"] = { isAuthenticated: true, id: "office-qa", name: "Office QA", roles: ["OfficeAdmin"] };
    const record = { id: "case-qa", plateNumber: "TEST1234", customerName: "Synthetic Customer", identityNumber: "QA-123456", expiryDate: "2027-12-01", version: 1 };
    const reads = [];
    const writes = [];
    let conflict = true;
    await context.addInitScript(() => localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("office-qa:OfficeAdmin")}:${encodeURIComponent("/insurance")}`, "seen"));
    await context.route("**/api/**", async route => {
      const request = route.request();
      const path = new URL(request.url()).pathname;
      if (request.method() === "GET") {
        reads.push(path);
        if (path === "/api/insurance/identity") return route.fulfill({ json: [record] });
        return route.fulfill({ json: fixtures[path] ?? [] });
      }
      writes.push({ method: request.method(), path, data: request.postDataJSON() });
      if (path !== "/api/insurance/identity/case-qa" || request.method() !== "PATCH") return route.fulfill({ status: 403 });
      if (conflict) { conflict = false; return route.fulfill({ status: 409, json: { message: "Case changed. Refresh before saving." } }); }
      Object.assign(record, { identityNumber: request.postDataJSON().identityNumber, version: record.version + 1 });
      return route.fulfill({ json: record });
    });
    await page.setViewportSize({ width, height: 900 });
    await page.goto(`${baseURL}/insurance`);
    await expect(page.getByText("TEST1234", { exact: false }).first()).toBeVisible();
    await expect(page.getByText("QA-123456")).toHaveCount(0);
    await expect(page.getByRole("button", { name: /New case|Import listing/ })).toHaveCount(0);
    await page.getByRole("button", { name: "Edit / 编辑" }).click();
    const modal = page.getByRole("dialog", { name: "Edit identity number / 编辑身份证号码" });
    const identity = modal.getByRole("textbox", { name: /IC \/ company number/ });
    await expect(identity).toHaveValue("QA-123456");
    await identity.fill("");
    await modal.getByRole("button", { name: "Save / 保存" }).click();
    await expect(modal.getByText("Case changed. Refresh before saving.")).toBeVisible();
    await modal.getByRole("button", { name: "Refresh case list / 刷新名单" }).click();
    await page.getByRole("button", { name: "Edit / 编辑" }).click();
    await modal.getByRole("textbox", { name: /IC \/ company number/ }).fill("");
    await modal.getByRole("button", { name: "Save / 保存" }).click();
    await expect(modal).toBeHidden();
    expect(writes).toEqual([
      { method: "PATCH", path: "/api/insurance/identity/case-qa", data: { identityNumber: null, version: 1 } },
      { method: "PATCH", path: "/api/insurance/identity/case-qa", data: { identityNumber: null, version: 1 } }
    ]);
    expect(reads).not.toContain("/api/insurance");
    expect(reads).not.toContain("/api/insurance/autocount-monthly");
  });
}
