import { test, expect } from "playwright/test";
import { fixtureTemplate, routes, widths } from "./responsive-check.mjs";

test("Office Admin staff save only their own rest day and HR exchanges Sunday duties", async ({ page, context }, testInfo) => {
  test.skip(!routes.includes("hr-salary"));
  test.setTimeout(60_000);
  page.setDefaultTimeout(12_000);
  const path = "/api/hr/office-admin-duty";
  const alice = { staffUserId: "office-alice", staffDisplayName: "Synthetic Alice Office Administrator", isActive: true };
  const ben = { staffUserId: "office-ben", staffDisplayName: "Synthetic Ben Office Administrator", isActive: true };
  const candidates = [alice, ben];
  const memberships = candidates.map(member => ({ ...member, activeFrom: "2026-12-01", activeThrough: null }));
  const duties = [
    { id: "alice-duty", ...alice, sundayDate: "2027-01-03", restDate: null, eligibleRestDates: ["2027-01-05", "2027-01-06"] },
    { id: "ben-duty", ...ben, sundayDate: "2027-01-17", restDate: null, eligibleRestDates: ["2027-01-19"] }
  ];
  const writes = [];
  let role = "Loan";
  await page.clock.setFixedTime(new Date("2026-12-30T04:00:00Z"));
  await context.addInitScript(() => {
    for (const identity of ["office-alice:Loan", "office-hr:HrSalary"]) localStorage.setItem(
      `ysheng:module-guide:v2:${encodeURIComponent(identity)}:${encodeURIComponent("/hr-salary")}`, "seen");
  });
  await context.route("**/api/**", route => {
    const request = route.request();
    const url = new URL(request.url());
    const manager = role === "HrSalary";
    const reply = json => route.fulfill({ json });
    if (request.method() === "GET") {
      if (url.pathname === "/api/auth/me") return reply({ id: manager ? "office-hr" : alice.staffUserId, isAuthenticated: true, roles: [role], name: "Synthetic Office Admin" });
      if (url.pathname === path) {
        const from = url.searchParams.get("from");
        const to = url.searchParams.get("to");
        return reply({
          today: "2026-12-30", roster: candidates, rosterCandidates: manager ? candidates : [], memberships,
          holidayDates: ["2027-01-10"].filter(date => date >= from && date <= to),
          nextPersonalDuty: manager ? null : {
            ...duties.find(duty => duty.staffUserId === alice.staffUserId),
            canReassign: false, isHoliday: false, assignmentConflicts: false, restDateConflicts: false
          },
          duties: duties.filter(duty => duty.sundayDate >= from && duty.sundayDate <= to).map(duty => ({
            ...duty, canReassign: manager, isHoliday: false, assignmentConflicts: false, restDateConflicts: false,
            eligibleRestDates: manager || duty.staffUserId === alice.staffUserId ? duty.eligibleRestDates : []
          }))
        });
      }
      return reply(fixtureTemplate[url.pathname] ?? []);
    }
    const body = request.postDataJSON();
    writes.push([url.pathname, body]);
    if (url.pathname === `${path}/duties/alice-duty/rest-day`) {
      expect(role).toBe("Loan");
      duties[0].restDate = body.restDate;
      return reply(duties[0]);
    }
    if (url.pathname === `${path}/duties/alice-duty/exchange`) {
      expect(role).toBe("HrSalary");
      Object.assign(duties[0], ben, { restDate: null });
      Object.assign(duties[1], alice, { restDate: null });
      return reply(duties);
    }
    return route.fulfill({ status: 422, json: { message: "Unexpected synthetic mutation." } });
  });

  const openCalendar = async width => {
    await page.setViewportSize({ width, height: 960 });
    await page.goto("/hr-salary");
    if (width < 768) {
      await page.locator(".hrMobileSectionPicker .fullWidth").click();
      await page.locator(".hrSectionOptions .ant-select-item-option").filter({ hasText: "Staff Calendar" }).click();
    } else {
      await page.getByRole("tab", { name: /Staff Calendar/ }).click();
    }
    await page.getByText("Office Admin / 办公室行政", { exact: true }).click();
    await page.getByRole("button", { name: "Next month" }).click();
  };
  const calendarDate = (date, label) => page.getByRole("button", { name: new RegExp(`^[A-Za-z]+, ${date} January 2027,.*${label}`) });
  const chooseDate = (date, label) => calendarDate(date, label).click();
  const fits = async () => expect(await page.evaluate(() => ({
    pageFits: document.documentElement.scrollWidth <= innerWidth + 1,
    calendarFits: document.querySelector(".staffLeaveMonthGrid").scrollWidth <= document.querySelector(".staffLeaveMonthGrid").clientWidth + 1
  }))).toEqual({ pageFits: true, calendarFits: true });
  const capture = async width => {
    if (process.env.RESPONSIVE_VISUAL_EVIDENCE === "1") {
      await page.locator(".officeAdminCalendar").screenshot({ path: testInfo.outputPath(`office-admin-${width}.png`), animations: "disabled" });
    }
  };

  await openCalendar(360);
  await chooseDate(4, "Regular work");
  await expect(page.getByRole("region", { name: /Office Admin coverage/ }).getByText(alice.staffDisplayName)).toBeVisible();
  await chooseDate(10, "Public holiday");
  await expect(page.getByRole("region", { name: /Office Admin coverage/ }).getByText(/Public holiday/)).toBeVisible();
  await chooseDate(17, ben.staffDisplayName);
  const coverage = page.getByRole("region", { name: /Office Admin coverage/ });
  await expect(coverage.getByRole("button", { name: /Choose rest day|Manage roster|Exchange Sundays/ })).toHaveCount(0);
  const personalDuty = page.getByRole("region", { name: /My next Sunday duty/ });
  await expect(personalDuty.getByText("Sun, 3 Jan 2027")).toBeVisible();
  await personalDuty.getByRole("button", { name: /Choose rest day/ }).click();
  let dialog = page.getByRole("dialog");
  await dialog.getByRole("radio", { name: "Tue, 5 Jan 2027" }).check();
  await dialog.getByRole("button", { name: /Save rest day/ }).click();
  await expect(personalDuty.getByText(/Confirmed rest day.*Tue, 5 Jan 2027/)).toBeVisible();
  await chooseDate(5, "Compensatory rest.*" + alice.staffDisplayName);
  const restAgenda = page.getByRole("region", { name: /Office Admin coverage/ });
  await expect(restAgenda.getByText(alice.staffDisplayName)).toBeVisible();
  await expect(restAgenda.getByText(ben.staffDisplayName)).toBeVisible();
  await fits();
  await capture(360);
  await page.setViewportSize({ width: 820, height: 960 });
  await fits();
  await capture(820);

  role = "HrSalary";
  await openCalendar(1440);
  await chooseDate(3, alice.staffDisplayName);
  await page.getByRole("button", { name: /Exchange Sundays/ }).click();
  dialog = page.getByRole("dialog");
  await dialog.getByRole("combobox", { name: /Exchange with/ }).click();
  await page.locator(".ant-select-item-option:visible").filter({ hasText: ben.staffDisplayName }).click();
  await dialog.getByRole("button", { name: /Confirm exchange/ }).click();
  await expect(calendarDate(3, ben.staffDisplayName)).toBeVisible();
  await fits();
  await capture(1440);
  expect(writes).toEqual([
    [`${path}/duties/alice-duty/rest-day`, { restDate: "2027-01-05" }],
    [`${path}/duties/alice-duty/exchange`, { otherDutyId: "ben-duty", expectedStaffUserId: alice.staffUserId, expectedOtherStaffUserId: ben.staffUserId }]
  ]);
});

test("retries a failed medical certificate upload on the saved leave request after a refresh failure", async ({ page, context }) => {
  test.skip(!routes.includes("hr-salary") || !widths.includes(1440));
  test.setTimeout(45_000);
  await page.setViewportSize({ width: 1440, height: 960 });
  const user = { id: "synthetic-employee", name: "Synthetic employee", roles: ["Sales"], isAuthenticated: true };
  const savedId = "synthetic-saved-leave";
  let leaveSubmissions = 0;
  let uploadAttempts = 0;
  let refreshFailures = 0;
  await context.addInitScript(() => localStorage.setItem(
    `ysheng:module-guide:v2:${encodeURIComponent("synthetic-employee:Sales")}:${encodeURIComponent("/hr-salary")}`,
    "seen"
  ));
  await context.route("**/api/**", async route => {
    const request = route.request();
    const { pathname } = new URL(request.url());
    if (request.method() === "GET") {
      if (pathname === "/api/auth/me") return route.fulfill({ json: user });
      if (pathname === "/api/hr/dashboard" && leaveSubmissions) {
        refreshFailures++;
        return route.fulfill({ status: 503, json: { message: "HR refresh unavailable" } });
      }
      return route.fulfill({ json: fixtureTemplate[pathname] ?? [] });
    }
    if (request.method() === "POST" && pathname === "/api/hr/leave-requests/preview") {
      return route.fulfill({ json: { staffUserId: user.id, days: 1, scheduledDates: [], holidayDates: [] } });
    }
    if (request.method() === "POST" && pathname === "/api/hr/leave-requests") {
      leaveSubmissions++;
      expect(request.postDataJSON().type).toBe("MedicalLeave");
      return route.fulfill({ status: 201, json: { ...request.postDataJSON(), id: savedId, status: "Pending" } });
    }
    if (request.method() === "POST" && pathname === `/api/hr/leave-requests/${savedId}/mc`) {
      uploadAttempts++;
      return uploadAttempts === 1
        ? route.fulfill({ status: 400, json: { message: "Synthetic certificate upload failure" } })
        : route.fulfill({ status: 201, json: { id: "synthetic-mc-document" } });
    }
    throw Error("Unexpected leave request: " + pathname);
  });

  await page.goto("/hr-salary");
  const leaveTab = page.getByRole("tab", { name: /Leave \/ MC/ });
  await leaveTab.focus();
  await leaveTab.press("Enter");
  await page.getByRole("button", { name: /Request leave/ }).click();
  const dialog = page.getByRole("dialog", { name: /Request leave/ });
  await dialog.getByRole("combobox", { name: /Leave Type/ }).click();
  await page.locator(".ant-select-item-option").filter({ hasText: "Medical Leave" }).click();
  const startDate = dialog.getByRole("textbox", { name: /Start Date/ });
  await startDate.fill("2026-12-07");
  await startDate.press("Enter");
  const endDate = dialog.getByRole("textbox", { name: /End Date/ });
  await endDate.fill("2026-12-07");
  await endDate.press("Enter");
  for (const [label, session] of [[/Start Session/, "AM / 上午"], [/End Session/, "PM / 下午"]]) {
    await dialog.getByRole("combobox", { name: label }).click();
    const option = page.locator(".ant-select-item-option:visible").filter({ hasText: session });
    await option.click();
    await expect(option).toBeHidden();
  }
  await dialog.locator('input[type="file"]').setInputFiles({
    name: "synthetic-mc.pdf",
    mimeType: "application/pdf",
    buffer: Buffer.from("%PDF-1.4 synthetic certificate")
  });
  const submit = dialog.getByRole("button", { name: /Submit request/ });
  await expect(submit).toBeEnabled();
  await submit.click();
  await expect(dialog.getByText(/Leave request saved\. Retry the MC upload/)).toBeVisible();
  await expect(dialog.getByText(/Synthetic certificate upload failure/)).toBeVisible();
  await dialog.getByRole("button", { name: /Finish/ }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByRole("button", { name: "Preview MC" })).toBeVisible();
  expect(leaveSubmissions).toBe(1);
  expect(uploadAttempts).toBe(2);
  expect(refreshFailures).toBe(2);
});

async function openPayrollTab(page, width) {
  await page.goto("/hr-salary");
  if (width <= 767) {
    await page.locator(".hrMobileSectionPicker .fullWidth").click();
    await page.locator(".hrSectionOptions .ant-select-item-option").filter({ hasText: "Pay Slip" }).click();
  } else {
    const tab = page.getByRole("tab", { name: /Pay Slip/ });
    await tab.focus();
    await tab.press("Enter");
  }
  await expect(page.getByRole("combobox", { name: "Selected pay month / 选择薪资月份" })).toBeVisible();
}

for (const width of widths.filter(value => [360, 1440].includes(value))) {
  test(`Boss reviews a special loan once before preparing payroll at ${width}px`, async ({ page, context }) => {
    test.skip(!routes.includes("hr-salary"));
    await page.setViewportSize({ width, height: 960 });
    const period = { id: "apr", name: "April payroll", startDate: "2026-04-01", endDate: "2026-04-30", workingDays: 26 };
    const clerk = { id: "test-Loan", displayName: "Synthetic clerk", email: "synthetic-clerk@example.test", roles: ["Loan"], isActive: true };
    const candidate = {
      loanId: "case-id", payPeriodId: period.id, plate: "TEST123", staffUserId: clerk.id, staffName: clerk.displayName,
      uploadCount: 2, uploadFileNames: ["edited-lou.pdf", "original-lou.pdf"], bankNames: ["Test Bank"],
      uploaders: [{ staffUserId: clerk.id, staffName: clerk.displayName }],
      bankVersions: [
        { bankOptionId: "test-bank", bankName: "Test Bank", documentId: "original-doc", version: "Original" },
        { bankOptionId: "test-bank", bankName: "Test Bank", documentId: "edited-doc", version: "Edited" }
      ]
    };
    let role = "Loan";
    let claim;
    let payslips = [];
    let candidateReads = 0;
    const prepareToken = "preview-with-approved-commission";
    const mutationOrder = [];
    const draftWithCommission = () => ({
      id: "commission-payslip", payPeriodId: period.id, staffUserId: clerk.id, staffName: clerk.displayName,
      status: "Draft", employmentType: "Monthly", monthlyPayrollMethod: "ClericalCalendar", baseSalary: 2200,
      adminLoanCommission: claim.amount, adminLoanClaimCount: 1, grossPay: 2200 + claim.amount,
      netPay: 2200 + claim.amount, version: 1, generatedAt: "2026-05-01T00:00:00Z"
    });
    await context.addInitScript(() => {
      for (const role of ["Loan", "HrSalary", "BossAdmin"]) localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("test-" + role + ":" + role)}:${encodeURIComponent("/hr-salary")}`, "seen");
    });
    await context.route("**/api/**", async route => {
      const req = route.request(), url = new URL(req.url());
      const reply = json => route.fulfill({ json });
      if (req.method() === "GET") {
        if (url.pathname === "/api/auth/me") return reply({ isAuthenticated: true, id: "test-" + role, name: "Synthetic", roles: [role] });
        if (url.pathname === "/api/hr/staff") return reply([clerk]);
        if (url.pathname === "/api/hr/payroll-profiles") return reply([{ staffUserId: clerk.id, employmentType: "Monthly", monthlyPayrollMethod: "ClericalCalendar" }]);
        if (url.pathname === "/api/hr/pay-periods") return reply([period]);
        if (url.pathname === "/api/hr/payslips") return reply(role === "Loan" ? payslips.filter(slip => slip.status === "Published") : payslips);
        if (url.pathname === "/api/hr/loan-document-claims/review-candidates") {
          candidateReads++;
          expect(role).toBe("BossAdmin");
          expect(url.searchParams.get("payPeriodId")).toBe(period.id);
          return reply([{ ...candidate, claimId: claim?.id ?? null, status: claim?.status ?? null, amount: claim?.amount ?? 100 }]);
        }
        if (url.pathname === `/api/hr/pay-periods/${period.id}/preview`) {
          expect(["HrSalary", "BossAdmin"]).toContain(role);
          if (claim) mutationOrder.push("preview with saved decision");
          return reply([{
            staffUserId: clerk.id, staffName: clerk.displayName, existingPayslip: payslips[0] ?? null,
            draft: claim ? draftWithCommission() : null, action: claim ? "Prepare" : null, previewToken: claim ? prepareToken : null,
            blockingReason: claim ? null : "Boss Admin must review special loan document cases before preparing payroll."
          }]);
        }
        return reply(fixtureTemplate[url.pathname] ?? []);
      }
      if (req.method() === "POST" && url.pathname === `/api/hr/loan-document-claims/review-candidates/${candidate.loanId}`) {
        expect(role).toBe("BossAdmin");
        expect(claim).toBeUndefined();
        expect(req.postDataJSON()).toEqual({ payPeriodId: period.id, approve: true, comment: "Both versions checked", amount: 137.5, staffUserId: clerk.id });
        claim = { id: "claim-1", loanId: candidate.loanId, status: "Approved", amount: req.postDataJSON().amount };
        mutationOrder.push("approve once");
        return reply(claim);
      }
      if (req.method() === "POST" && url.pathname === `/api/hr/pay-periods/${period.id}/generate-payslips`) {
        expect(role).toBe("BossAdmin");
        expect(req.postDataJSON()).toEqual({ selections: [{ staffUserId: clerk.id, action: "Prepare", previewToken: prepareToken }] });
        expect(payslips).toEqual([]);
        payslips = [draftWithCommission()];
        mutationOrder.push("prepare draft");
        return reply(payslips);
      }
      throw Error("Unexpected payroll mutation: " + url.pathname);
    });

    const prepare = page.getByRole("button", { name: /Prepare new payslips/ });
    await openPayrollTab(page, width);
    await expect(prepare).toHaveCount(0);
    role = "HrSalary";
    await openPayrollTab(page, width);
    await prepare.click();
    const dlg = page.getByRole("dialog");
    await expect(dlg.getByText(/Boss Admin must review special loan/)).toBeVisible();
    await expect(dlg.getByRole("checkbox", { name: clerk.displayName })).toBeDisabled();
    await expect(dlg.getByRole("button", { name: /Review selected/ })).toBeDisabled();
    expect(candidateReads).toBe(0);
    expect(mutationOrder).toEqual([]);
    await dlg.getByRole("button", { name: /Cancel/ }).click();

    role = "BossAdmin";
    await openPayrollTab(page, width);
    await prepare.click();
    await dlg.getByRole("checkbox", { name: clerk.displayName }).check();
    await dlg.getByRole("button", { name: /Review selected/ }).click();
    await expect(dlg.getByText(/Documents.*\(2\).*edited-lou\.pdf.*original-lou\.pdf/)).toBeVisible();
    await expect(dlg.getByRole("checkbox", { name: /Approve/ })).toBeChecked();
    await dlg.getByRole("spinbutton").fill("137.50");
    await dlg.getByRole("textbox", { name: /Review comment/ }).fill("Both versions checked");
    await dlg.getByRole("button", { name: /Confirm & prepare drafts/ }).click();
    await expect(dlg).toBeHidden();
    expect(mutationOrder).toEqual(["approve once", "preview with saved decision", "prepare draft"]);

    await openPayrollTab(page, width);
    const row = page.locator(width < 768 ? ".mobileRecordCard" : ".ant-table-row").filter({ hasText: clerk.displayName }).filter({ visible: true });
    await row.getByRole("button", { name: "Details / 详情", exact: true }).click();
    const details = page.getByRole("dialog");
    await expect(details.getByText(/Admin loan document commission \(1\)/)).toBeVisible();
    await expect(details.getByText("RM 137.50", { exact: true })).toBeVisible();
    await expect(details.getByText(/RM 2,337\.50/).first()).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
  });
}


for (const width of widths.filter(value => [360, 1440].includes(value))) {
  test(`HR reviews a broker month and Boss confirms it at ${width}px`, async ({ page, context }) => {
    test.skip(!routes.includes("hr-salary"));
    await page.setViewportSize({ width, height: 960 });
    let role = "HrSalary", status = "PendingReview", version = 0, month;
    const staff = { id: "synthetic-broker", displayName: "Test broker", roles: ["Sales"], isActive: true };
    function review() {
      const day = month + "-02";
      return { id: "synthetic-review", brokerUserId: staff.id, brokerName: staff.displayName, month, status,
        version, expectedWorkDates: [day], candidateRestDays: 1, proposedDeduction: 50, basicSalary: 1700, targetBonus: 0,
        dataQuality: "ReadyForReview", reviewMessage: "Review office attendance.", reviewNotes: "",
        confirmedRestDays: status === "Confirmed" ? 1 : null,
        restDayDeduction: status === "Confirmed" ? 50 : null, netBasicSalary: status === "Confirmed" ? 1650 : null,
        dayDetails: [{ date: day, classification: "CandidateRestDay", excluded: false, hasAttendance: false, explanation: "No attendance recorded for this date." }] };
    }
    await context.addInitScript(() => {
      for (const role of ["HrSalary", "BossAdmin"]) localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent("test-" + role + ":" + role)}:${encodeURIComponent("/hr-salary")}`, "seen");
    });
    await context.route("**/api/**", async route => {
      const req = route.request(), url = new URL(req.url());
      const reply = json => route.fulfill({ json });
      if (req.method() === "GET") {
        if (url.pathname === "/api/auth/me") return reply({ id: "test-" + role, isAuthenticated: true, name: "Synthetic", roles: [role] });
        if (url.pathname === "/api/hr/staff") return reply([staff]);
        if (url.pathname === "/api/hr/broker-rest-day-reviews") {
          expect(url.searchParams.get("brokerUserId")).toBe(staff.id);
          month = url.searchParams.get("month"); return reply(review());
        }
        return reply(fixtureTemplate[url.pathname] ?? []);
      }
      if (req.method() === "PUT" && url.pathname === `/api/hr/broker-rest-day-reviews/${staff.id}/${month}`) {
        expect(role).toBe("HrSalary"); expect(req.postDataJSON().version).toBe(0);
        status = "HrReviewed"; version++; return reply(review());
      }
      if (req.method() === "POST" && url.pathname === "/api/hr/broker-rest-day-reviews/synthetic-review/confirm") {
        expect(role).toBe("BossAdmin"); expect(req.postDataJSON().version).toBe(1);
        status = "Confirmed"; version++; return reply(review());
      }
      throw Error("Unexpected broker review operation: " + url.pathname);
    });
    const open = async () => {
      await page.goto("/hr-salary");
      if (width === 360) {
        await page.locator(".hrMobileSectionPicker .fullWidth").click();
        await page.locator(".hrSectionOptions .ant-select-item-option").filter({ hasText: "Broker month-end" }).click();
      } else {
        const tab = page.getByRole("tab", { name: /Broker month-end/ }); await tab.focus(); await tab.press("Enter");
      }
    };
    await open();
    await expect(page.getByText("No attendance recorded for this date.")).toBeVisible();
    await expect(page.getByText(/预计扣款.*50\.00/)).toBeVisible();
    await expect(page.getByRole("button", { name: /Confirm final deduction/i })).toHaveCount(0);
    await page.getByRole("button", { name: /Save HR review/i }).click();
    await expect(page.getByText(/HrReviewed/)).toBeVisible();
    role = "BossAdmin"; await open();
    await expect(page.getByRole("button", { name: /Save HR review/i })).toHaveCount(0);
    await page.getByRole("button", { name: /Confirm final deduction/i }).click();
    await expect(page.getByText(/1,?650\.00/)).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
  });
}

// Critical payroll regression: confirmation must never write unselected staff,
// retry a stale preview automatically, or leave refreshed money/status stale.
for (const width of widths.filter(value => [360, 768, 1440].includes(value))) {
  test(`selected payroll preparation and review at ${width}px`, async ({ page, context }, testInfo) => {
    test.skip(!routes.includes("hr-salary"));
    await page.setViewportSize({ width, height: 1000 });
    const period = { id: "period-test", name: "September 2025", startDate: "2025-09-01", endDate: "2025-09-30", workingDays: 22 };
    const statutoryKeys = ["employeeEpf", "employeeSocso", "employeeEis", "pcb", "employerEpf", "employerSocso", "employerEis"];
    const staff = ["new-a", "new-b", "existing", "locked"].map(id => ({ id, displayName: `Synthetic ${id}`, email: `${id}@example.test`, roles: ["Sales"], isActive: true }));
    let existingPreviewRevision = 1;
    const makeSlip = (id, values = {}) => {
      const allowances = id === "existing" && existingPreviewRevision > 1 ? 100 : 0;
      return {
        id: `slip-${id}`, staffUserId: id, staffName: `Synthetic ${id}`, payPeriodId: period.id, status: "Draft",
        employmentType: "Monthly", baseSalary: 2200, hourlyRate: 0, workedHours: 0, attendancePay: 0,
        workingDays: 22, dailySalary: 100, unpaidLeaveDays: 0, unpaidLeaveDeduction: 0, overtimePay: 0,
        allowances, manualDeductions: 0, grossPay: 2200 + allowances, netPay: 2200 + allowances,
        version: 1, generatedAt: "2025-10-01T00:00:00Z", ...values
      };
    };
    let slips = [makeSlip("existing", { employeeEpf: 100, employerEpf: 200, statutoryReference: "Synthetic original assessment", netPay: 2100 }), makeSlip("locked", { status: "Published", ...Object.fromEntries(statutoryKeys.map(key => [key, 0])), statutoryReference: "Synthetic complete assessment" })];
    const original = structuredClone(slips[0]);
    let role = "BossAdmin";
    let staleNext = false;
    const mutations = [];
    const unexpectedMutations = [];
    let previewRequests = 0;
    const pageErrors = [];
    page.on("pageerror", error => pageErrors.push(error.message));
    await context.addInitScript(() => {
      for (const user of ["flow-test:BossAdmin", "flow-test:Finance", "locked:Sales"]) localStorage.setItem(`ysheng:module-guide:v2:${encodeURIComponent(user)}:${encodeURIComponent("/hr-salary")}`, "seen");
    });
    // Every API request is fulfilled locally; no mutation can reach a server.
    await context.route("**/api/**", async route => {
      const request = route.request();
      const path = new URL(request.url()).pathname;
      const respond = (body, status = 200) => route.fulfill({ status, contentType: "application/json", body: JSON.stringify(body) });
      if (request.method() === "GET") {
        if (path === "/api/auth/me") return respond({ isAuthenticated: true, id: role === "Sales" ? "locked" : "flow-test", name: role === "Sales" ? "Synthetic locked" : "Synthetic Reviewer", roles: [role] });
        if (path === "/api/hr/staff") return respond(staff);
        if (path === "/api/hr/pay-periods") return respond([period]);
        if (path === "/api/hr/payslips") return respond(role === "Sales" ? slips.filter(slip => slip.staffUserId === "locked" && slip.status === "Published") : slips);
        if (path === "/api/hr/payroll-profiles") return respond(staff.map(item => ({ id: `profile-${item.id}`, staffUserId: item.id, employmentType: "Monthly", monthlyBaseSalary: 2200, hourlyRate: 0, overtimeHours: 0, overtimeRate: 0, allowances: 0, manualDeductions: 0 })));
        if (path === `/api/hr/pay-periods/${period.id}/preview`) {
          previewRequests++;
          return respond(staff.map(item => {
            const existingPayslip = slips.find(slip => slip.staffUserId === item.id) ?? null;
            const locked = existingPayslip?.status === "Published";
            const token = item.id === "existing" ? `reviewed-existing-${existingPreviewRevision}` : `reviewed-${item.id}`;
            return { staffUserId: item.id, staffName: item.displayName, existingPayslip, draft: locked ? null : makeSlip(item.id, { version: (existingPayslip?.version ?? 0) + 1 }), action: locked ? null : existingPayslip ? "Recalculate" : "Prepare", blockingReason: locked ? "Published payslip is locked." : null, previewToken: locked ? null : token };
          }));
        }
        if (path === "/api/hr/dashboard") return respond({ checkedInToday: 0, checkedOutToday: 0, openSessionsToday: 0, pendingBusinessTripRequests: 0 });
        if (path === "/api/dashboard/summary") return respond({});
        if (path === "/api/sales/workboard") return respond({ items: [], availableAgents: [] });
        if (path === "/api/whatsapp/assistant/connection") return respond({ enabled: false, state: "Disabled", language: "en_US" });
        return respond([]);
      }
      if (request.method() === "POST" && path.endsWith("/generate-payslips")) {
        const body = request.postDataJSON(); mutations.push(body);
        if (staleNext) {
          staleNext = false;
          existingPreviewRevision++;
          return respond({ message: "Payroll changed after preview. Refresh and review again." }, 409);
        }
        const saved = body.selections.map(selection => makeSlip(selection.staffUserId, { version: (slips.find(slip => slip.staffUserId === selection.staffUserId)?.version ?? 0) + 1 }));
        for (const slip of saved) slips = [...slips.filter(item => item.id !== slip.id), slip];
        return respond(saved);
      }
      if (request.method() === "PUT" && path === "/api/hr/payslips/slip-new-a/statutory") {
        const input = request.postDataJSON();
        const existing = slips.find(slip => slip.id === "slip-new-a");
        expect(input.version).toBe(existing.version);
        const updated = { ...existing, ...Object.fromEntries(statutoryKeys.map(key => [key, input[key]])), statutoryReference: input.reference, netPay: 1800, version: existing.version + 1 };
        slips = slips.map(slip => slip.id === updated.id ? updated : slip);
        return respond(updated);
      }
      unexpectedMutations.push(`${request.method()} ${path}`);
      return respond({ message: "Unexpected synthetic mutation rejected." }, 422);
    });
    const dialog = () => page.getByRole("dialog").filter({ visible: true }).last();
    const row = name => page.locator(width < 768 ? ".mobileRecordCard" : ".ant-table-row").filter({ hasText: name }).filter({ visible: true }).first();
    const capture = async name => {
      expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(true);
      await page.screenshot({ path: testInfo.outputPath(`${name}-${width}.png`), animations: "disabled" });
    };
    await openPayrollTab(page, width);
    await row("Synthetic existing").scrollIntoViewIfNeeded();
    await capture("payroll-list");
    await page.getByRole("button", { name: "Prepare new payslips / 准备新薪资单", exact: true }).click();
    await expect(dialog().getByRole("button", { name: /Review selected/ })).toBeDisabled();
    await dialog().getByRole("checkbox", { name: "Synthetic new-a", exact: true }).check();
    await expect(dialog().getByRole("checkbox", { name: "Synthetic new-b", exact: true })).not.toBeChecked();
    await capture("payroll-selection");
    await dialog().getByRole("button", { name: /Review selected/ }).click();
    await expect(dialog().getByRole("heading", { name: "Synthetic new-a", exact: true })).toBeVisible();
    await expect(dialog().getByText("Synthetic new-b", { exact: true })).toHaveCount(0);
    await capture("payroll-review");
    await dialog().getByRole("button", { name: /Confirm & prepare drafts/ }).click();
    await expect.poll(() => mutations.length).toBe(1);
    expect(mutations[0]).toEqual({ selections: [{ staffUserId: "new-a", action: "Prepare", previewToken: "reviewed-new-a" }] });
    expect(slips.find(slip => slip.id === original.id)).toEqual(original);
    await row("Synthetic new-a").getByRole("button", { name: "Details / 详情", exact: true }).click();
    const drawer = page.locator(".businessDialog:visible");
    await expect(drawer.getByRole("button", { name: "Submit to Finance / 提交财务", exact: true })).toBeDisabled();
    await drawer.getByRole("button", { name: "Enter statutory amounts / 填写法定扣款", exact: true }).click();
    await expect(dialog().getByRole("spinbutton")).toHaveCount(7);
    for (const field of await dialog().getByRole("spinbutton").all()) await field.fill("100");
    await dialog().getByLabel("Calculation source, month and exemption reasons / 计算依据").fill("Synthetic reviewed assessment");
    await dialog().getByRole("button", { name: "Save for review / 保存待核对", exact: true }).click();
    await expect(drawer.getByText("Synthetic reviewed assessment", { exact: true })).toBeVisible();
    await expect(drawer.getByRole("button", { name: "Submit to Finance / 提交财务", exact: true })).toBeEnabled();
    await expect(drawer.getByText(/Net pay.*RM 1,800.00/)).toBeVisible();
    await capture("payroll-details");
    await drawer.getByRole("button", { name: "Close", exact: true }).click();
    await row("Synthetic existing").getByRole("button", { name: "Recalculate / 重新计算", exact: true }).click();
    await expect(dialog().getByText(/All seven statutory amounts/)).toBeVisible();
    await expect(dialog().getByRole("heading", { name: "Synthetic existing", exact: true })).toBeVisible();
    await capture("payroll-recalculate");
    staleNext = true;
    await dialog().getByRole("button", { name: /Confirm recalculation/ }).click();
    await expect(dialog().getByText(/Payroll changed after preview/)).toBeVisible();
    const grossComparison = dialog().getByText(/^Current \/ 当前: RM 2,200\.00$/).locator("..")
      .filter({ hasText: /Proposed \/ 建议: RM 2,300\.00/ });
    await expect(grossComparison).toBeVisible();
    expect(mutations).toHaveLength(2);
    expect(mutations[1]).toEqual({ selections: [{ staffUserId: "existing", action: "Recalculate", previewToken: "reviewed-existing-1" }] });
    expect(slips.find(slip => slip.id === original.id)).toEqual(original);
    const previewCountBeforeRetry = previewRequests;
    await dialog().getByRole("button", { name: /Confirm recalculation/ }).click();
    await expect.poll(() => mutations.length).toBe(3);
    expect(previewRequests).toBeGreaterThan(previewCountBeforeRetry);
    expect(mutations[2]).toEqual({ selections: [{ staffUserId: "existing", action: "Recalculate", previewToken: "reviewed-existing-2" }] });
    expect(slips.find(slip => slip.id === original.id).statutoryReference).toBeUndefined();
    expect(slips.find(slip => slip.id === original.id).netPay).toBe(2300);
    expect(slips.find(slip => slip.staffUserId === "new-a").netPay).toBe(1800);
    expect(slips.find(slip => slip.staffUserId === "new-b")).toBeUndefined();
    for (const nextRole of ["Finance", "Sales"]) {
      role = nextRole;
      const previewCount = previewRequests;
      await openPayrollTab(page, width);
      await expect(page.getByRole("button", { name: "Prepare new payslips / 准备新薪资单", exact: true })).toHaveCount(0);
      if (role === "Sales") await expect(row("Synthetic new-a")).toHaveCount(0);
      await row("Synthetic locked").getByRole("button", { name: "Details / 详情", exact: true }).click();
      await expect(page.locator(".businessDialog:visible").getByText("Published payslips are locked. / 已发布薪资单已锁定。", { exact: true })).toBeVisible();
      expect(previewRequests).toBe(previewCount);
      await page.locator(".businessDialog:visible").getByRole("button", { name: "Close", exact: true }).click();
    }
    expect(mutations).toHaveLength(3);
    expect(unexpectedMutations).toEqual([]);
    expect(pageErrors).toEqual([]);
  });
}
