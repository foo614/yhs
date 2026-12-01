import { Alert, Button, Checkbox, Empty, Form, Input, InputNumber, List, Modal, Select, Space, Tag, Typography } from "antd";
import { useCallback, useEffect, useRef, useState } from "react";
import { findLoanClaimCases, getLoanDocumentClaims, humanizeApiError, reviewLoanDocumentClaim, submitLoanDocumentClaim } from "../../api";
import { dialogWidths } from "../shared/dialogSizing";
import type { HrLoanClaim, HrLoanClaimCase, HrPayPeriod } from "../../api";

type Props = { canClaim: boolean; isBoss: boolean; periods: HrPayPeriod[] };

export function HrLoanClaims({ canClaim, isBoss, periods }: Props) {
  const [claims, setClaims] = useState<HrLoanClaim[]>([]);
  const [cases, setCases] = useState<HrLoanClaimCase[]>([]);
  const [plate, setPlate] = useState("");
  const [loanId, setLoanId] = useState<string>();
  const [period, setPeriod] = useState<string>();
  const [attested, setAttested] = useState(false);
  const [reviewOpen, setReviewOpen] = useState(false);
  const [reviewAmounts, setReviewAmounts] = useState<Record<string, number>>({});
  const [reviewExcluded, setReviewExcluded] = useState<Set<string>>(new Set());
  const [reviewBusy, setReviewBusy] = useState(false);
  const [reviewError, setReviewError] = useState("");
  const [searched, setSearched] = useState(false);
  const [decision, setDecision] = useState<{ claim: HrLoanClaim; approve: boolean }>();
  const [comment, setComment] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [loading, setLoading] = useState(true);
  const searchVersion = useRef(0);
  const refresh = useCallback(async () => setClaims(await getLoanDocumentClaims()), []);
  useEffect(() => { refresh().catch(e => setError(humanizeApiError(e, "Could not load claims."))).finally(() => setLoading(false)); }, [refresh]);
  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    try { await action(); }
    catch (e) { setError(humanizeApiError(e, "Unable to save or load the claim.")); }
    finally { setBusy(false); }
  }
  async function search() {
    const version = ++searchVersion.current;
    setCases([]); setLoanId(undefined); setSearched(false);
    const matches = await findLoanClaimCases(plate.trim());
    if (version !== searchVersion.current) return;
    setCases(matches); setSearched(true);
    if (matches.length === 1) setLoanId(matches[0].loanId);
  }
  const [selectedPeriod, setSelectedPeriod] = useState<string>();
  const visibleClaims = selectedPeriod ? claims.filter(claim => claim.payPeriodId === selectedPeriod) : claims;
  const approved = visibleClaims.filter(claim => claim.status === "Approved");
  return <Space direction="vertical" style={{ width: "100%" }}>
    {error && !decision && <Alert type="error" message={error} showIcon />}
    {canClaim && <Form layout="vertical" onFinish={() => run(async () => {
      if (!loanId || !period || !attested) return;
      await submitLoanDocumentClaim(loanId, period, true);
      setSearched(false); setPlate(""); setLoanId(undefined); setCases([]); setAttested(false);
      await refresh();
    })}>
      <Form.Item label="Vehicle plate / 车牌"><Space.Compact style={{ width: "100%" }}>
        <Input aria-label="Vehicle plate / 车牌" value={plate} maxLength={32} onChange={e => {
          searchVersion.current++; setPlate(e.target.value); setCases([]); setLoanId(undefined); setSearched(false);
        }} />
        <Button loading={busy} disabled={!plate.trim()} onClick={() => run(search)}>Find case / 查找个案</Button>
      </Space.Compact></Form.Item>
      {searched && (cases.length ? <Form.Item label="Completed loan / 已结案贷款">
        <Select aria-label="Completed loan" value={loanId} onChange={setLoanId} options={cases.map(item => ({
          value: item.loanId, label: [item.plate, item.completedAt && new Date(item.completedAt).toLocaleDateString("en-MY", { timeZone: "Asia/Kuala_Lumpur" }), item.loanId.slice(0, 8)].filter(Boolean).join(" · ")
        }))} /></Form.Item> : <Empty description="No matching completed loan and sale / 没有符合条件的已结案贷款与成交记录" />)}
      <Form.Item label="Pay period / 工资期间"><Select aria-label="Pay period" value={period} onChange={setPeriod}
        options={periods.map(item => ({ value: item.id, label: item.name }))} /></Form.Item>
      <Form.Item><Checkbox checked={attested} onChange={e => setAttested(e.target.checked)}>I prepared all documents for this case / 我负责此个案的全套贷款文件</Checkbox></Form.Item>
      <Button type="primary" htmlType="submit" loading={busy} disabled={!attested || !period || !loanId}>Submit RM100 claim / 提交 RM100 申领</Button>
    </Form>}
    {claims.length > 0 && <Space wrap>
      <Select aria-label="Filter claim period / 筛选申领期间" allowClear placeholder="All pay periods / 所有工资期间"
        value={selectedPeriod} onChange={setSelectedPeriod}
        options={periods.map(item => ({ value: item.id, label: item.name }))} />
      <Typography.Text>Approved / 已核准 · {approved.length} cases · RM {approved.reduce((sum, claim) => sum + claim.amount, 0)}</Typography.Text>
      {isBoss && <Button onClick={() => {
        setReviewAmounts(Object.fromEntries(visibleClaims.filter(claim => claim.isSpecialCase).map(claim => [claim.id, claim.amount])));
        setReviewExcluded(new Set());
        setReviewError("");
        setReviewOpen(true);
      }}>Review special cases before payslip / 出工资单前审核特殊个案</Button>}
    </Space>}
    <List loading={loading} dataSource={visibleClaims} pagination={{ pageSize: 10 }} locale={{ emptyText: "No claims / 暂无申领" }}
      renderItem={claim => <List.Item><Space direction="vertical">
        <Typography.Text strong>{claim.vehiclePlate} · {claim.staffName} · RM {claim.amount}</Typography.Text>
        <Space wrap>{claim.periodName}<Tag>{claim.status}</Tag>{claim.isSpecialCase && <Tag color="blue">Special case / 特殊个案</Tag>}{claim.reviewNote}</Space>
        {isBoss && claim.eligibilityChanged && <Button onClick={() => { setError(""); setComment(""); setDecision({ claim, approve: false }); }}>
          Review changed sale / 复核已变更的成交</Button>}
        {isBoss && claim.status === "Pending" && <Space wrap>{[true, false].map(approve =>
          <Button key={String(approve)} onClick={() => { setError(""); setComment(""); setDecision({ claim, approve }); }}>
            {approve ? "Approve / 核准" : "Reject / 拒绝"}</Button>)}</Space>}
      </Space></List.Item>} />
    <Modal centered width={dialogWidths.form} mask={{ closable: false }} keyboard={!busy} closable={!busy} okText="Confirm / 确认" cancelText="Cancel / 取消" open={!!decision} title={decision?.approve ? "Approve RM100 commission / 核准佣金" : "Reject claim / 拒绝申领"}
      okButtonProps={{ disabled: !comment.trim() }} confirmLoading={busy} onCancel={() => !busy && setDecision(undefined)}
      onOk={() => decision && run(async () => {
        await reviewLoanDocumentClaim(decision.claim.id, decision.approve, comment);
        setDecision(undefined); await refresh();
      })}>
      {error && <Alert type="error" message={error} />}
      <p>{decision?.claim.staffName} · {decision?.claim.vehiclePlate} · {decision?.claim.periodName}</p>
      <Form layout="vertical"><Form.Item label="Review comment / 审批备注" required>
        <Input.TextArea aria-label="Review comment" value={comment} maxLength={1000} onChange={e => setComment(e.target.value)} />
      </Form.Item></Form>
    </Modal>
    <Modal centered width={dialogWidths.data} mask={{ closable: false }} open={reviewOpen} onCancel={() => !reviewBusy && setReviewOpen(false)} okText="Confirm review / 确认审核" confirmLoading={reviewBusy} closable={!reviewBusy} onOk={async () => {
      setReviewBusy(true); setReviewError("");
      try {
        for (const claim of visibleClaims.filter(item => item.isSpecialCase)) {
          const excluded = reviewExcluded.has(claim.id);
          if (excluded || claim.status === "Pending") {
            await reviewLoanDocumentClaim(claim.id, !excluded, excluded ? "Excluded from this payslip review." : "Special-case loan commission reviewed before payslip generation.", excluded ? 0 : reviewAmounts[claim.id] ?? claim.amount);
          } else if (!excluded && (reviewAmounts[claim.id] ?? claim.amount) !== claim.amount) {
            await reviewLoanDocumentClaim(claim.id, true, "Approved amount updated during payslip review.", reviewAmounts[claim.id] ?? claim.amount);
          }
        }
        await refresh();
        setReviewOpen(false);
      } catch (cause) {
        setReviewError(humanizeApiError(cause, "The special-case review could not be saved."));
      } finally { setReviewBusy(false); }
    }} title="Special cases before payslip / 出工资单前特殊个案">
      <Space direction="vertical" style={{ width: "100%" }}>
        {reviewError && <Alert type="error" showIcon message={reviewError} />}
        <Typography.Text>Estimated confirmed amount / 预计确认金额: RM {visibleClaims.filter(claim => claim.isSpecialCase && claim.status === "Approved" && !reviewExcluded.has(claim.id)).reduce((sum, claim) => sum + (reviewAmounts[claim.id] ?? claim.amount), 0)}</Typography.Text>
        <List dataSource={visibleClaims.filter(claim => claim.isSpecialCase)} locale={{ emptyText: "No special cases / 没有特殊个案" }} renderItem={claim => <List.Item>
          <Space direction="vertical" style={{ width: "100%" }}>
            <Space wrap><Typography.Text strong>{claim.vehiclePlate} · {claim.staffName}</Typography.Text><Tag>{claim.status}</Tag></Space>
            <Space wrap>
              <Typography.Text>Amount / 金额</Typography.Text>
              <InputNumber min={0} precision={2} value={reviewAmounts[claim.id] ?? claim.amount} disabled={reviewExcluded.has(claim.id) || claim.status !== "Pending"} onChange={value => setReviewAmounts(current => ({ ...current, [claim.id]: Number(value ?? 0) }))} />
              <Checkbox disabled={claim.status !== "Pending"} checked={reviewExcluded.has(claim.id)} onChange={event => setReviewExcluded(current => { const next = new Set(current); if (event.target.checked) next.add(claim.id); else next.delete(claim.id); return next; })}>Exclude / 排除</Checkbox>
            </Space>
            {claim.documentRefs?.map((document, index) => <Typography.Text type="secondary" key={document.id ?? index}>Document / 文件: {document.fileName ?? document.reference ?? "Uploaded file"}{document.uploadedAt ? ` · ${new Date(document.uploadedAt).toLocaleString("en-MY", { timeZone: "Asia/Kuala_Lumpur" })}` : ""}</Typography.Text>)}
          </Space>
        </List.Item>} />
      </Space>
    </Modal>
  </Space>;
}
