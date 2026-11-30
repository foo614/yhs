import { Alert, Button, Checkbox, Empty, Form, Input, List, Modal, Select, Space, Tag, Typography } from "antd";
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
      await submitLoanDocumentClaim(loanId, period);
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
    </Space>}
    <List loading={loading} dataSource={visibleClaims} pagination={{ pageSize: 10 }} locale={{ emptyText: "No claims / 暂无申领" }}
      renderItem={claim => <List.Item><Space direction="vertical">
        <Typography.Text strong>{claim.vehiclePlate} · {claim.staffName} · RM {claim.amount}</Typography.Text>
        <Space wrap>{claim.periodName}<Tag>{claim.status}</Tag>{claim.reviewNote}</Space>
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
  </Space>;
}
