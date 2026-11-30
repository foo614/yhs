import { Alert, Button, DatePicker, Divider, Input, List, Select, Space, Tag, Typography } from "antd";
import dayjs, { Dayjs } from "dayjs";
import { useEffect, useState } from "react";
import { confirmBrokerRestDayReview, getBrokerRestDayReview, humanizeApiError, reviewBrokerRestDays } from "../../api";
import { malaysiaDate } from "./HrAttendanceWorkflow";
import type { BrokerMonthlyRestDayReview, CurrentUser, StaffUser } from "../../api";

type Props = { currentUser: CurrentUser | null; staffUsers: StaffUser[] };

export function BrokerRestDayReviewPanel({ currentUser, staffUsers }: Props) {
  const canSee = Boolean(currentUser?.roles.some((role) => role === "HrSalary" || role === "BossAdmin"));
  const canReview = Boolean(currentUser?.roles.includes("HrSalary"));
  const canConfirm = Boolean(currentUser?.roles.includes("BossAdmin"));
  const brokers = staffUsers.filter((staff) => staff.roles.includes("Sales"));
  const [month, setMonth] = useState(() => dayjs(malaysiaDate(new Date())).subtract(1, "month"));
  const [coverageRange, setCoverageRange] = useState<[Dayjs, Dayjs] | null>(null);
  const [brokerUserId, setBrokerUserId] = useState(brokers[0]?.id ?? "");
  const [review, setReview] = useState<BrokerMonthlyRestDayReview | null>(null);
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const monthText = month.format("YYYY-MM");
  const isClosedMonth = month.isBefore(dayjs(malaysiaDate(new Date())).startOf("month"), "month");

  useEffect(() => { if (!brokerUserId && brokers[0]) setBrokerUserId(brokers[0].id); }, [brokerUserId, brokers]);
  useEffect(() => {
    if (!canSee || !brokerUserId) return;
    let active = true;
    setReview(null); setBusy(true); setError("");
    const selectedCoverageRange = coverageRange && { start: coverageRange[0].format("YYYY-MM-DD"), end: coverageRange[1].format("YYYY-MM-DD") };
    void getBrokerRestDayReview(brokerUserId, monthText, selectedCoverageRange ?? undefined)
      .then((value) => { if (!active) return; setReview(value); setNotes(value.reviewNotes ?? ""); })
      .catch((cause) => { if (!active) return; setReview(null); setError(humanizeApiError(cause, "Broker rest-day review could not be loaded.")); })
      .finally(() => { if (active) setBusy(false); });
    return () => { active = false; };
  }, [brokerUserId, canSee, monthText, coverageRange]);

  if (!canSee) return null;
  const isConfirmed = review?.status === "Confirmed";
  const saveReview = async () => {
    if (!review || busy || isConfirmed || review.brokerUserId !== brokerUserId || review.month !== monthText) return;
    setBusy(true); setError("");
    try {
      const updated = await reviewBrokerRestDays(brokerUserId, monthText, { reviewNotes: notes.trim() || undefined, version: review.version, ...(coverageRange ? { coverageStartDate: coverageRange[0].format("YYYY-MM-DD"), coverageEndDate: coverageRange[1].format("YYYY-MM-DD") } : {}) });
      setReview(updated);
    } catch (cause) { setError(humanizeApiError(cause, "Broker rest-day review could not be saved.")); }
    finally { setBusy(false); }
  };
  const confirmReview = async () => {
    if (!review || busy || !isClosedMonth || !canConfirm || review.brokerUserId !== brokerUserId || review.month !== monthText || review.status !== "HrReviewed") return;
    setBusy(true); setError("");
    try { setReview(await confirmBrokerRestDayReview(review.id, review.version)); }
    catch (cause) { setError(humanizeApiError(cause, "Broker rest-day review could not be confirmed.")); }
    finally { setBusy(false); }
  };

  return <section className="hrAttendanceDayPanel" aria-labelledby="broker-rest-day-review-heading">
    <Space direction="vertical" size="middle" style={{ width: "100%" }}>
      <div className="hrAttendanceSectionHeading"><div><Typography.Title level={5} id="broker-rest-day-review-heading">Broker monthly rest-day review / 经纪每月休息日审核</Typography.Title><Typography.Text type="secondary">The default is the full elapsed calendar month, including weekends. Narrow the in-employment coverage range for a joiner or leaver; BossAdmin confirms the final deduction.</Typography.Text></div></div>
      <Space wrap>
        <DatePicker picker="month" value={month} onChange={(value: Dayjs | null) => { if (value) { setMonth(value); setCoverageRange(null); } }} />
        <Select aria-label="Broker" value={brokerUserId || undefined} onChange={(value) => { setBrokerUserId(value); setCoverageRange(null); }} options={brokers.map((broker) => ({ value: broker.id, label: broker.displayName || broker.email }))} style={{ minWidth: 220 }} />
        {review && <Tag color={isConfirmed ? "green" : review.dataQuality === "ReadyForReview" ? "gold" : "red"}>{review.status} · {review.dataQuality}</Tag>}
      </Space>
      {error && <Alert type="error" showIcon message={error} />}
      {review && <>
        <Alert type={review.dataQuality === "ReadyForReview" ? "info" : "warning"} showIcon message={review.reviewMessage} />
        <Space wrap><Tag>Deals: {review.basicSalary > 0 ? "3+" : "Below 3"}</Tag><Tag>Candidate rest days: {review.candidateRestDays ?? "—"}</Tag>{!isConfirmed && review.proposedDeduction != null && <Tag>Proposed deduction / 预计扣款: RM {review.proposedDeduction.toFixed(2)}</Tag>}{isConfirmed && <><Tag>Deduction: RM {review.restDayDeduction?.toFixed(2)}</Tag><Tag>Net basic: RM {review.netBasicSalary?.toFixed(2)}</Tag></>}</Space>
        {canReview && <><Typography.Text strong>Employment coverage range / 在职覆盖范围</Typography.Text><Typography.Text type="secondary">Leave this empty for the full elapsed calendar month. Narrow it only for a joiner or leaver; attendance, rota, approved leave/trips/corrections, and office video days are classified automatically across the range.</Typography.Text><DatePicker.RangePicker value={coverageRange} onChange={(value) => setCoverageRange(value && value[0] && value[1] ? [value[0], value[1]] : null)} disabled={isConfirmed || busy || !isClosedMonth} picker="date" /><Input.TextArea value={notes} onChange={(event) => setNotes(event.target.value)} disabled={isConfirmed || busy || !isClosedMonth} placeholder="Explain a narrowed employment range or unresolved evidence" rows={2} /><Button type="primary" onClick={saveReview} loading={busy} disabled={isConfirmed || !isClosedMonth}>Save HR review</Button></>}
        {canConfirm && <Button onClick={confirmReview} loading={busy} disabled={isConfirmed || review.status !== "HrReviewed"}>Confirm final deduction</Button>}
        <Divider>Date explanation / 日期说明</Divider>
        <List size="small" dataSource={review.dayDetails} locale={{ emptyText: "No reliable expected work dates recorded." }} renderItem={(item) => <List.Item><Space><Typography.Text>{item.date}</Typography.Text><Tag color={item.classification === "CandidateRestDay" ? "orange" : item.excluded ? "blue" : "green"}>{item.classification}</Tag><Typography.Text type="secondary">{item.explanation}</Typography.Text></Space></List.Item>} />
      </>}
      {!review && !busy && <Typography.Text type="secondary">Select a Sales broker to begin a review.</Typography.Text>}
    </Space>
  </section>;
}
