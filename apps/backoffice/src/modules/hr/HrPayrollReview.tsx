import { FieldHelp } from "../shared/FieldHelp";
import { dialogWidths } from "../shared/dialogSizing";
import { BusinessDialog } from "../shared/BusinessDialog";
import { useEffect, useRef, useState } from "react";
import { Alert, Button, Checkbox, Descriptions, Form, Input, InputNumber, Modal, Space, Tag, Typography } from "antd";
import { decideHrPayroll, getHrStatutoryPreview, hrPayslipPdfUrl, humanizeApiError, saveHrBonus, saveHrStatutory } from "../../api";
import type { CurrentUser, HrPayPeriod, HrPayrollAction, HrPayslip, HrStatutoryInput, HrStatutoryPreview } from "../../api";
import { formatMoneyInput, parseMoneyInput } from "../../money";
import { DocumentPreviewButton } from "../shared/DocumentPreviewButton";
import { malaysiaDate } from "./HrAttendanceWorkflow";

export const statutoryFields = [
  ["employeeEpf", "Employee EPF"], ["employeeSocso", "Employee SOCSO"], ["employeeEis", "Employee EIS"], ["pcb", "PCB"],
  ["employerEpf", "Employer EPF"], ["employerSocso", "Employer SOCSO"], ["employerEis", "Employer EIS"]
] as const;
const amount = (value?: number | null) => value == null ? "Not entered / 未填写" : `RM ${value.toLocaleString("en-MY", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
export const hasCompleteStatutory = (slip: HrPayslip) => statutoryFields.every(([key]) => slip[key] != null);
export const payrollAmountLabel = (slip: HrPayslip) => hasCompleteStatutory(slip) ? "Net pay / 实发薪资" : "Provisional pay / 暂算薪资";
export function statutoryPreviewValues(preview: HrStatutoryPreview) {
  return { employeeEpf: preview.employeeEpf, employerEpf: preview.employerEpf, employeeSocso: preview.employeeSocso, employerSocso: preview.employerSocso, employeeEis: preview.employeeEis, employerEis: preview.employerEis, reference: preview.reference };
}
export function payrollActions(slip: HrPayslip, user: CurrentUser | null): HrPayrollAction[] {
  if (!user) return [];
  const hr = user.roles.some(role => role === "HrSalary" || role === "BossAdmin");
  if (slip.status === "Draft" && hr) return ["Submit"];
  if (slip.status === "PendingBoss" && user.roles.includes("BossAdmin")) return user.id !== slip.preparedBy && user.id !== slip.submittedBy && user.id !== slip.financeApprovedBy && user.id !== slip.staffUserId ? ["BossApprove", "Return"] : ["Return"];
  return [];
}
const actionLabels: Record<HrPayrollAction, string> = { Submit: "Submit for Approval / 提交审批", BossApprove: "Confirm Payslip / 确认薪资单", Return: "Return to HR / 退回人事" };
const statusLabels: Record<HrPayslip["status"], string> = { Draft: "Draft / 草稿", Generated: "Legacy / 旧薪资单", PendingFinance: "Pending transfer / 等待转换", PendingBoss: "Pending Approval / 待审批", Published: "Confirmed / 已确认" };

export function payslipStatusLabel(status: HrPayslip["status"]) {
  return statusLabels[status];
}

export function PayslipStatusTag({ status }: { status: HrPayslip["status"] }) {
  const color = status === "Published" ? "green" : status === "PendingBoss" ? "orange" : "default";
  return <Tag color={color}>{payslipStatusLabel(status)}</Tag>;
}

function HrEarningsSummary({ slip }: { slip: HrPayslip }) {
  return <Descriptions className="payslipDetailsGrid" size="small" layout="vertical" column={{ xs: 1, sm: 2, md: 2, lg: 2, xl: 2, xxl: 2 }} items={[
    { key: "type", label: "Employment / 雇用类型", children: slip.employmentType === "Hourly" ? "Hourly / 时薪" : "Monthly / 月薪" },
    { key: "method", label: "Calculation / 计算方式", children: slip.monthlyPayrollMethod === "Worker26" ? "Worker 26-day / 工人26天" : slip.monthlyPayrollMethod === "ClericalCalendar" ? "Clerical calendar days / 文职日历天" : "Existing method / 原方式" },
    { key: "days", label: "Salary divisor / 计算天数", children: slip.workingDays },
    ...(slip.monthlyPayrollMethod === "Worker26" ? [
      { key: "credited", label: "Reviewed credited days / 已核对计薪天数", children: slip.reviewedCreditedDays ?? "–" },
      { key: "extra", label: "Extra credited-day pay / 额外计薪天数", children: amount(slip.workerExtraDayPay) },
      { key: "deficit", label: "Credited-day deduction / 计薪天数扣款", children: amount(slip.workerDayDeduction) },
      { key: "review", label: "Day review / 天数核对", children: slip.dayReviewNotes || "–" }
    ] : []),
    { key: "rate", label: slip.employmentType === "Hourly" ? "Hourly rate / 时薪" : "Daily salary / 日薪", children: amount(slip.employmentType === "Hourly" ? slip.hourlyRate : slip.dailySalary) },
    { key: "base", label: slip.employmentType === "Hourly" ? `Attendance (${slip.workedHours} hours)` : "Base salary", children: amount(slip.employmentType === "Hourly" ? slip.attendancePay : slip.baseSalary) },
    { key: "ot", label: "Overtime", children: amount(slip.overtimePay) },
    { key: "bonus", label: "Bonus / 奖金", children: amount(slip.bonus ?? 0) },
    { key: "allowance", label: "Allowances", children: amount(slip.allowances) },
    ...((slip.adminLoanCommission ?? 0) > 0 ? [{ key: "adminCommission", label: `Admin loan document commission (${slip.adminLoanClaimCount ?? 0}) / 行政贷款文件佣金`, children: amount(slip.adminLoanCommission) }] : []),
    { key: "unpaidDays", label: "Unpaid leave days / 无薪假天数", children: slip.unpaidLeaveDays },
    { key: "unpaid", label: slip.monthlyPayrollMethod === "Worker26" ? "Unpaid leave included in day review / 无薪假已计入天数核对" : "Unpaid leave deduction / 无薪假扣款", children: amount(slip.unpaidLeaveDeduction) },
    { key: "manual", label: "Other deductions", children: amount(slip.manualDeductions) },
    { key: "gross", label: "Gross pay", children: amount(slip.grossPay) }
  ]} />;
}
export function HrStatutorySummary({ slip }: { slip: HrPayslip }) {
  return <Descriptions className="payslipDetailsGrid" size="small" layout="vertical" column={{ xs: 1, sm: 2, md: 2, lg: 2, xl: 2, xxl: 2 }} items={statutoryFields.map(([key, label]) => ({ key, label, children: amount(slip[key]) }))} />;
}
export function HrPayrollReview({ currentUser, slip, period, onClose, onChanged, onLoadPayslip, onDownloadPayslip }: {
  currentUser: CurrentUser | null;
  slip?: HrPayslip;
  period?: HrPayPeriod;
  onClose: () => void;
  onChanged?: () => Promise<void>;
  onLoadPayslip?: (slip: HrPayslip) => Promise<Blob>;
  onDownloadPayslip?: (slip: HrPayslip) => Promise<void>;
}) {
  const reference = slip?.statutoryReference?.trim();
  const calculationReference = reference === "0" ? undefined : reference;
  const isHr = Boolean(currentUser?.roles.some(role => role === "HrSalary" || role === "BossAdmin"));
  const [editing, setEditing] = useState(false);
  const [preview, setPreview] = useState<HrStatutoryPreview>();
  const [previewError, setPreviewError] = useState("");
  const [previewLoading, setPreviewLoading] = useState(false);
  const [manual, setManual] = useState(true);
  const contributionEdited = useRef(false);
  const [review, setReview] = useState<HrPayrollAction>();
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [form] = Form.useForm();
  const [reviewForm] = Form.useForm();
  useEffect(() => { setEditing(false); setReview(undefined); setError(""); }, [slip?.id, slip?.version]);
  useEffect(() => {
    if (!editing || !slip) return;
    let active = true;
    setPreview(undefined); setPreviewError(""); setPreviewLoading(true); setManual(true);
    const fields = statutoryFields.map(([key]) => key).filter(key => key !== "pcb");
    const hasSavedAmounts = fields.some(key => slip[key] != null);
    void getHrStatutoryPreview(slip.id).then(result => {
      if (!active) return;
      setPreview(result);
      const matchesSaved = slip.statutoryReference === result.reference && fields.every(key => slip[key] === result[key]);
      if ((!hasSavedAmounts || matchesSaved) && !contributionEdited.current) {
        form.setFieldsValue(statutoryPreviewValues(result)); setManual(false);
      }
    }).catch(e => { if (active) setPreviewError(humanizeApiError(e)); })
      .finally(() => { if (active) setPreviewLoading(false); });
    return () => { active = false; };
  }, [editing, slip?.id, slip?.version, form]);
  const run = async (action: () => Promise<unknown>) => {
    setBusy(true); setError("");
    try { await action(); setEditing(false); setReview(undefined); await onChanged?.(); }
    catch (e) { setError(humanizeApiError(e)); }
    finally { setBusy(false); }
  };
  const complete = slip ? hasCompleteStatutory(slip) : false;
  const submitBlock = slip?.status === "Draft" && (!complete || !slip.statutoryReference?.trim())
    ? "Enter all statutory amounts and the calculation reference before submitting. / 提交前请填写所有法定金额及计算依据。"
    : slip?.status === "Draft" && (!period || period.endDate >= malaysiaDate(new Date()))
      ? "Submit after the pay period ends. / 薪资月份结束后方可提交。" : undefined;
  const actions = slip ? payrollActions(slip, currentUser) : [];
  const context = `${slip?.staffName || "Employee / 员工"} · ${period?.name || "Pay period / 薪资月份"}`;
  return <>
    <BusinessDialog title={`Payslip details / 薪资单详情 · ${context}`} open={Boolean(slip)} onClose={onClose} closable={!busy} maskClosable={!busy} keyboard={!busy} width={dialogWidths.formWide}>
      {slip && <Space direction="vertical" align="stretch" size={16} className="fullWidth">
        <Space wrap><PayslipStatusTag status={slip.status} /><Typography.Text strong>{payrollAmountLabel(slip)}: {amount(slip.netPay)}</Typography.Text></Space>
        {!complete && <Alert type="warning" showIcon message="Not final net pay / 非最终实发薪资" description="Statutory amounts are incomplete. Employer contributions must be recorded separately and do not reduce employee net pay. / 法定金额尚未填齐，雇主供款须另行记录，不从员工薪资扣除。" />}
        {slip.status !== "Generated" && slip.status !== "Published" && <Typography.Text type="secondary">Draft or under review — not approved for payment. / 草稿或审批中，尚未批准支付。</Typography.Text>}
        {period && <Typography.Text type="secondary">{period.startDate} – {period.endDate}</Typography.Text>}
        <HrEarningsSummary slip={slip} />
        {isHr && slip.status === "Draft" && <Form key={`${slip.id}-${slip.version}`} layout="inline" initialValues={{ bonus: slip.bonus ?? 0 }}
          onFinish={({ bonus }) => void run(() => saveHrBonus(slip.id, slip.version ?? 0, bonus))}>
          <Form.Item name="bonus" label="Monthly bonus (RM) / 本月奖金" rules={[{ required: true }]}><InputNumber min={0} precision={2} /></Form.Item>
          <Button htmlType="submit" loading={busy}>Save bonus / 保存奖金</Button>
        </Form>}
        <Typography.Text strong>Statutory amounts / 法定金额</Typography.Text>
        <HrStatutorySummary slip={slip} />
        {calculationReference && <Typography.Paragraph type="secondary">Calculation reference / 计算依据<br />{calculationReference}</Typography.Paragraph>}
        {slip.reviewNotes && <Alert type="warning" message={slip.reviewNotes} />}
        {submitBlock && isHr && <Alert type="info" message={submitBlock} />}
        {error && <Alert type="error" showIcon message={error} action={onChanged ? <Button disabled={busy} onClick={() => void onChanged().catch(e => setError(humanizeApiError(e)))}>Refresh / 刷新</Button> : undefined} />}
        <Space wrap className="tableActionGroup">
          {isHr && slip.status === "Draft" && <Button size="large" disabled={busy} onClick={() => { setError(""); contributionEdited.current = false; form.resetFields(); form.setFieldsValue({ ...slip, reference: slip.statutoryReference }); setEditing(true); }}>Enter statutory amounts / 填写法定扣款</Button>}
          {actions.map(action => <Button key={action} size="large" disabled={busy || action === "Submit" && Boolean(submitBlock)} type={action === "Return" ? "default" : "primary"} onClick={() => { setError(""); reviewForm.resetFields(); setReview(action); }}>{actionLabels[action]}</Button>)}
        </Space>
        {slip.status === "PendingBoss" && !actions.includes("BossApprove") && <Typography.Text type="secondary">Waiting for a separate Boss Admin reviewer. / 等待另一位老板审批。</Typography.Text>}
        {slip.status === "Published" && <Typography.Text type="secondary">Confirmed payslips are locked. / 已确认的薪资单已锁定。</Typography.Text>}
        {onLoadPayslip ? <DocumentPreviewButton buttonSize="large" fileName={`payslip-${slip.id}.pdf`} mimeType="application/pdf" downloadUrl={hrPayslipPdfUrl(slip.id)} loadContent={() => onLoadPayslip(slip)} previewLabel="Preview PDF / 预览" downloadLabel="Download PDF / 下载" /> : onDownloadPayslip && <Button size="large" onClick={() => void onDownloadPayslip(slip)}>Download PDF / 下载</Button>}
      </Space>}
    </BusinessDialog>
    <Modal centered title={<>Monthly statutory amounts / 每月法定扣款<FieldHelp label="Statutory amounts guidance">Use the official employee-specific assessment for this month. Enter zero explicitly when not applicable and explain the exemption. Do not include these amounts again in manual deductions. / 按此员工本月的正式计算填写；不适用时请填写零并说明，勿重复计入手动扣款。</FieldHelp></>} open={editing && Boolean(slip)} confirmLoading={busy} okButtonProps={{ disabled: previewLoading }} width={dialogWidths.form} closable={!busy} mask={{ closable: false }} keyboard={!busy} cancelButtonProps={{ disabled: busy }} onCancel={() => setEditing(false)} onOk={() => form.submit()} okText="Save for review / 保存待核对">
      {error && <Alert type="error" message={error} />}
      <Typography.Paragraph strong>{context}</Typography.Paragraph>
      {previewLoading && <Typography.Paragraph>Calculating contributions… / 正在计算供款…</Typography.Paragraph>}
      {previewError && <Alert type="info" showIcon message="Automatic calculation unavailable / 暂无法自动计算" description={`${previewError} You can enter the amounts manually. / 仍可手动填写。`} />}
      {preview && <Alert type="info" showIcon message="Review calculated contributions / 请核对计算结果" description={<Space direction="vertical"><span>EPF wages / 公积金工资: {amount(preview.epfWages)} · SOCSO wages / 社险工资: {amount(preview.socsoWages)}</span><span>Confirm eligibility each month, especially when the employee turns 60. PCB must be entered manually. / 每月确认员工资格，尤其年满60岁时。PCB 须手动填写。</span>{manual ? <Button onClick={() => { form.setFieldsValue(statutoryPreviewValues(preview)); setManual(false); }}>Apply calculated amounts / 使用计算金额</Button> : <Button onClick={() => { form.setFieldsValue({ reference: "" }); setManual(true); }}>Enter manually / 手动填写</Button>}</Space>} />}

      <Form form={form} layout="vertical" className="formGrid" onValuesChange={changed => { if (Object.keys(changed).some(key => key !== "pcb")) contributionEdited.current = true; }} onFinish={values => {
        if (!slip || busy || previewLoading) return;
        const { manualReason, ...input } = values;
        if (manual && input.reference.trim().startsWith("MY-AUTO:")) { setError("Use a manual calculation reference. / 请填写手动计算依据。"); return; }
        const reference = manual && preview ? `${input.reference}\nManual adjustment reason: ${manualReason}` : input.reference;
        if (reference.length > 1000) { setError("Calculation reference and manual reason must total at most 1,000 characters. / 计算依据和手动调整原因总共不可超过 1,000 字。"); return; }
        void run(() => saveHrStatutory(slip.id, { ...input, reference, version: slip.version ?? 0 } as HrStatutoryInput));
      }}>
        {statutoryFields.map(([key, label]) => <Form.Item key={key} name={key} label={`${label} (MYR)`} rules={[{ required: true }]}><InputNumber className="fullWidth" min={0} precision={2} disabled={!manual && key !== "pcb"} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>)}
        <Form.Item name="reference" label="Calculation source, month and exemption reasons / 计算依据" rules={[{ required: true, whitespace: true }]}><Input.TextArea maxLength={1000} readOnly={!manual} /></Form.Item>
        {!manual && <Form.Item name="eligibilityConfirmed" valuePropName="checked" preserve={false}
          rules={[{ validator: (_, checked) => checked ? Promise.resolve() : Promise.reject(new Error("Confirm eligibility for this month. / 请确认本月资格。")) }]}>
          <Checkbox>Eligible this month — Malaysian citizen under 60, standard EPF, SOCSO I with LINDUNG 24, EIS and contributable allowances / 本月符合资格（未满60岁马来西亚公民、标准公积金、第一类社险含全天保障、就业保险及应缴津贴）</Checkbox>
        </Form.Item>}
        {manual && preview && <Form.Item name="manualReason" label="Reason for manual calculation / 手动计算原因" rules={[{ required: true, whitespace: true }]}><Input.TextArea maxLength={500} /></Form.Item>}
      </Form>
    </Modal>
    <Modal centered title={review ? actionLabels[review] : "Review payroll"} open={Boolean(review && slip)} confirmLoading={busy} width={dialogWidths.form} closable={!busy} mask={{ closable: false }} keyboard={!busy} cancelButtonProps={{ disabled: busy }} onCancel={() => setReview(undefined)} onOk={() => reviewForm.submit()} okText="Confirm / 确认">
      {error && <Alert type="error" message={error} />}
      {slip && <><Typography.Paragraph strong>{context} · {payrollAmountLabel(slip)}: {amount(slip.netPay)}</Typography.Paragraph><HrEarningsSummary slip={slip} /><HrStatutorySummary slip={slip} />{calculationReference && <Typography.Paragraph>{calculationReference}</Typography.Paragraph>}</>}
      {review === "BossApprove" && <Alert type="warning" message="Once confirmed, the employee can view and download this payslip. Amounts will be locked. / 确认后，员工可查看及下载薪资单，金额将锁定。" />}
      <Form form={reviewForm} layout="vertical" onFinish={values => { if (review && slip && !busy) void run(() => decideHrPayroll(slip.id, slip.version ?? 0, review, values.notes)); }}><Form.Item name="notes" label="Review note / 审批说明" rules={[{ required: review === "Return", whitespace: true }]}><Input.TextArea maxLength={1000} /></Form.Item></Form>
    </Modal>
  </>;
}
