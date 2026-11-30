import { ProCard } from "@ant-design/pro-components";
import { Alert, Button, DatePicker, Descriptions, Empty, Form, InputNumber, Modal, Pagination, Select, Skeleton, Space, Tag, Typography, message } from "antd";
import type { ColumnsType } from "antd/es/table";
import dayjs, { type Dayjs } from "dayjs";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  createSalesCommissionClaim,
  getSalesCommissionClaimVehicles,
  getSalesCommissionClaims,
  getSalesCommissionMonthly,
  humanizeApiError,
  type CurrentUser,
  type CommissionMonthlySummary,
  type SalesCommissionClaim,
  type SalesCommissionClaimVehicle
} from "../../api";
import { formatMoneyInput, parseMoneyInput } from "../../money";
import { FieldHelp, fieldTooltip } from "../shared/FieldHelp";
import { dialogWidths } from "../shared/dialogSizing";
import { singaporeTodayIsoDate } from "../../dashboard";
import { OperationsProTable } from "../shared/OperationsProTable";
import {
  commissionClaimBlockReason,
  commissionClaimMonthlyTotals,
  commissionClaimStatusColor,
  commissionClaimStatusLabel
} from "./commissionClaims";

const formatMoney = (value: number | null | undefined) => value == null
  ? "—"
  : `RM ${value.toLocaleString("en-MY", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;

function vehicleName(vehicle: SalesCommissionClaimVehicle) {
  return `${vehicle.plateNumber} · ${vehicle.vehicleLabel}`;
}

function claimVehicleName(claim: SalesCommissionClaim) {
  return claim.plateNumber ? `${claim.plateNumber}${claim.vehicleLabel ? ` · ${claim.vehicleLabel}` : ""}` : claim.vehicleId;
}

function claimMonth(month: string) {
  return dayjs(`${month}-01`).format("MMM YYYY");
}

export function SalesCommissionClaimsPanel({ currentUser }: { currentUser: CurrentUser | null }) {
  const [claims, setClaims] = useState<SalesCommissionClaim[]>([]);
  const [vehicles, setVehicles] = useState<SalesCommissionClaimVehicle[]>([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string>();
  const [createOpen, setCreateOpen] = useState(false);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const [summaryMonth, setSummaryMonth] = useState<string>();
  const [salaryMonth, setSalaryMonth] = useState(singaporeTodayIsoDate().slice(0, 7));
  const [salarySummary, setSalarySummary] = useState<CommissionMonthlySummary | null>(null);
  const [salaryLoading, setSalaryLoading] = useState(false);
  const [salaryLoadError, setSalaryLoadError] = useState<string>();
  const [selectedVehicleId, setSelectedVehicleId] = useState<string>();
  const requestSequence = useRef(0);
  const [form] = Form.useForm<{ vehicleId: string; deliveryDate: Dayjs; amount: number }>();

  const isSales = currentUser?.roles.includes("Sales") ?? false;
  const actorId = currentUser?.id;
  const selectedVehicle = vehicles.find(vehicle => vehicle.vehicleId === selectedVehicleId);
  const monthlyTotals = useMemo(() => commissionClaimMonthlyTotals(claims), [claims]);
  const displayedMonthlyTotals = summaryMonth ? monthlyTotals.filter(total => total.month === summaryMonth) : monthlyTotals.slice(0, 3);
  const pageClaims = claims.slice((page - 1) * pageSize, page * pageSize);

  const selectVehicle = (vehicleId: string) => {
    setSelectedVehicleId(vehicleId);
    const estimate = vehicles.find(vehicle => vehicle.vehicleId === vehicleId)?.commissionEstimate;
    // A new vehicle must never inherit the previous car's requested amount. The estimate is
    // only a recommendation; the broker can clear or override it before submitting.
    form.setFieldsValue({ vehicleId, amount: estimate?.total ?? undefined });
  };

  const load = useCallback(async () => {
    const sequence = ++requestSequence.current;
    if (!isSales || !actorId) {
      setClaims([]);
      setVehicles([]);
      setLoading(false);
      return;
    }
    setLoading(true);
    try {
      const [claimRows, vehicleRows] = await Promise.all([getSalesCommissionClaims(), getSalesCommissionClaimVehicles()]);
      if (sequence !== requestSequence.current) return;
      setClaims(claimRows);
      setVehicles(vehicleRows);
      setError(undefined);
    } catch (failure) {
      if (sequence !== requestSequence.current) return;
      setError(humanizeApiError(failure, "My commission claims could not be loaded. / 无法读取我的佣金申报。"));
    } finally {
      if (sequence === requestSequence.current) setLoading(false);
    }
  }, [actorId, isSales]);

  useEffect(() => {
    setClaims([]);
    setVehicles([]);
    setPage(1);
    setSummaryMonth(undefined);
    setError(undefined);
    void load();
    return () => { requestSequence.current += 1; };
  }, [load]);

  useEffect(() => {
    if (!isSales || !actorId) {
      setSalarySummary(null);
      setSalaryLoadError(undefined);
      setSalaryLoading(false);
      return;
    }
    let active = true;
    setSalarySummary(null);
    setSalaryLoadError(undefined);
    setSalaryLoading(true);
    void getSalesCommissionMonthly(salaryMonth).then(summary => {
      if (active) { setSalarySummary(summary); setSalaryLoadError(undefined); }
    }).catch(error => {
      if (active) setSalaryLoadError(humanizeApiError(error, "Monthly salary summary could not be loaded. / 无法读取月度底薪摘要。"));
    }).finally(() => { if (active) setSalaryLoading(false); });
    return () => { active = false; };
  }, [actorId, isSales, salaryMonth]);

  const closeCreate = () => {
    if (saving) return;
    setCreateOpen(false);
    setSelectedVehicleId(undefined);
    form.resetFields();
  };

  const submit = async (values: { vehicleId: string; deliveryDate: Dayjs; amount: number }) => {
    const input = { vehicleId: values.vehicleId, deliveryDate: values.deliveryDate.format("YYYY-MM-DD"), amount: Number(values.amount) };
    const blockReason = commissionClaimBlockReason(input, vehicles);
    if (blockReason) {
      message.warning(blockReason);
      return;
    }
    Modal.confirm({
      centered: true,
      width: dialogWidths.compact,
      rootClassName: "financeOverlay",
      title: "Submit commission claim? / 提交佣金申报？",
      content: `${vehicleName(vehicles.find(vehicle => vehicle.vehicleId === values.vehicleId)!) } · ${input.deliveryDate} · ${formatMoney(input.amount)}`,
      okText: "Submit claim / 提交",
      cancelText: "Cancel / 取消",
      onOk: async () => {
        setSaving(true);
        try {
          await createSalesCommissionClaim(input);
          message.success("Commission claim submitted / 佣金申报已提交");
          closeCreate();
          await load();
        } catch (failure) {
          message.error(humanizeApiError(failure, "Commission claim could not be submitted. / 佣金申报提交失败。"));
        } finally {
          setSaving(false);
        }
      }
    });
  };

  if (!isSales) return null;

  const columns: ColumnsType<SalesCommissionClaim> = [
    { title: "Vehicle / 车辆", width: 240, render: (_, claim) => <Space direction="vertical" size={0}><Typography.Text strong>{claimVehicleName(claim)}</Typography.Text><Typography.Text type="secondary">Delivery: {claim.deliveryDate}</Typography.Text></Space> },
    { title: "Boss selling price / 老板售价", dataIndex: "bossSellingPrice", render: formatMoney },
    { title: "Actual deal price / 实际成交价", dataIndex: "actualDealPrice", render: formatMoney },
    { title: "Deal date / 成交日期", dataIndex: "dealDate", render: (value) => value || "Not recorded / 未记录" },
    { title: "Suggested total / 建议总额", render: (_, claim) => formatMoney(claim.commissionEstimate?.total) },
    { title: "Requested / 申请金额", dataIndex: "amount", render: formatMoney },
    { title: "Status / 状态", dataIndex: "status", render: status => <Tag color={commissionClaimStatusColor(status)}>{commissionClaimStatusLabel(status)}</Tag> }
  ];

  return (
    <ProCard
      title={<>My commissions / 我的佣金<FieldHelp label="Commission claim guidance / 佣金申报说明">Submit only your own assigned vehicle claim. The claim must be approved before Finance or Boss/Admin can record payment. / 只能申报分配给您的车辆；申报须先批准，财务或老板管理员才可记录付款。</FieldHelp></>}
      extra={<Button type="primary" onClick={() => setCreateOpen(true)} disabled={vehicles.length === 0}>New claim / 新增申报</Button>}
      className="salesCommissionClaimsPanel"
    >
      <Space direction="vertical" size={16} className="fullWidth">
        {error && <Alert type="error" showIcon message={error} action={<Button size="small" onClick={() => void load()}>Retry / 重试</Button>} />}
        {loading ? <Skeleton active paragraph={{ rows: 5 }} /> : <>
          {vehicles.length === 0 && <Alert type="info" showIcon message="No eligible assigned vehicles / 没有可申报的已分配车辆" description="Only vehicles assigned to your Sales account can be submitted." />}
          <div className="salesMyCarsStats" aria-label="Monthly requested commission totals">
            {monthlyTotals.length > 3 && <Select
              allowClear
              aria-label="Show an older commission month"
              placeholder="Older month / 较早月份"
              options={monthlyTotals.map(total => ({ value: total.month, label: claimMonth(total.month) }))}
              value={summaryMonth}
              onChange={setSummaryMonth}
            />}
            {monthlyTotals.length === 0 ? <span><strong>Requested / 申请: RM 0.00</strong>This month / 本月</span> : displayedMonthlyTotals.map(total => <span key={total.month}><strong>Requested / 申请: {formatMoney(total.amount)}</strong>{claimMonth(total.month)}</span>)}
          </div>
          <div className="salesMyCarsStats" aria-label="Monthly salary and bonus summary">
            <DatePicker
              aria-label="Select deal month for salary summary"
              picker="month"
              allowClear={false}
              value={dayjs(`${salaryMonth}-01`)}
              onChange={(value) => { if (value) setSalaryMonth(value.format("YYYY-MM")); }}
              format="MMM YYYY"
              placeholder="Deal month / 成交月份"
            />
            {salaryLoading ? <Typography.Text type="secondary">Loading salary summary… / 正在读取底薪摘要…</Typography.Text> : salaryLoadError ? <Typography.Text type="danger">{salaryLoadError}</Typography.Text> : salarySummary ? <>
              <span><strong>{salarySummary.soldCount}</strong>Sold cars / 已成交车辆</span>
              <span><strong>{formatMoney(salarySummary.basicSalary)}</strong>Basic salary / 底薪</span>
              <span><strong>{formatMoney(salarySummary.targetBonus)}</strong>Target bonus / 目标奖金</span>
              {salarySummary.restDayReviewStatus === "Confirmed" ? <><span><strong>{salarySummary.confirmedRestDays ?? 0}</strong>Confirmed rest days / 已确认休息日</span><span><strong>{formatMoney(salarySummary.restDayDeduction)}</strong>Rest-day deduction / 休息日扣减</span><span><strong>{formatMoney(salarySummary.netBasicSalary)}</strong>Net basic salary / 底薪净额</span></> : <Typography.Text type="warning">Rest-day review pending or incomplete; no deduction applied. / 休息日审核待完成或资料不完整，暂不扣减。</Typography.Text>}
              {salarySummary.restDayReviewStatus === "Confirmed" && <Typography.Text type="secondary">{salarySummary.restDayReviewMessage}</Typography.Text>}
            </> : <Typography.Text type="secondary">No salary summary for this month. / 本月没有底薪摘要。</Typography.Text>}
          </div>
          {salaryLoadError && <Typography.Text type="secondary">{salaryLoadError}</Typography.Text>}
          <div className="mobileRecordList">
            {claims.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No commission claims yet. / 暂无佣金申报。" />}
            {pageClaims.map(claim => <article className="mobileRecordCard" key={claim.id}>
              <div className="mobileRecordHeader"><div><Typography.Text className="mobileRecordEyebrow">Vehicle / 车辆</Typography.Text><Typography.Title level={5}>{claimVehicleName(claim)}</Typography.Title></div><Tag color={commissionClaimStatusColor(claim.status)}>{commissionClaimStatusLabel(claim.status)}</Tag></div>
              <Descriptions size="small" column={1} items={[
                { key: "date", label: "Delivery date / 交车日期", children: claim.deliveryDate },
                { key: "boss", label: "Boss selling price / 老板售价", children: formatMoney(claim.bossSellingPrice) },
                { key: "actual", label: "Actual deal price / 实际成交价", children: formatMoney(claim.actualDealPrice) },
                { key: "deal", label: "Deal date / 成交日期", children: claim.dealDate || "Not recorded / 未记录" },
                { key: "suggested", label: "Suggested total / 建议总额", children: formatMoney(claim.commissionEstimate?.total) },
                { key: "amount", label: "Requested / 申请金额", children: formatMoney(claim.amount) }
              ]} />
            </article>)}
            {claims.length > 0 && <Pagination current={page} pageSize={pageSize} total={claims.length} showTotal={(total, range) => `${range[0]}-${range[1]} of ${total} / 共 ${total} 条`} showSizeChanger pageSizeOptions={[10, 20, 30]} onChange={(nextPage, nextSize) => { setPage(nextSize === pageSize ? nextPage : 1); setPageSize(nextSize); }} />}
          </div>
          <OperationsProTable className="desktopDataTable nativeSearchDesktopOnly" rowKey="id" columns={columns} dataSource={claims} pagination={{ current: page, pageSize, total: claims.length, showSizeChanger: true, pageSizeOptions: [10, 20, 30], showTotal: (total, range) => `${range[0]}-${range[1]} of ${total} / 共 ${total} 条`, onChange: (nextPage, nextSize) => { setPage(nextSize === pageSize ? nextPage : 1); setPageSize(nextSize); } }} scroll={{ x: 900 }} locale={{ emptyText: "No commission claims yet. / 暂无佣金申报。" }} />
        </>}
      </Space>
      <Modal centered width={dialogWidths.form} mask={{ closable: false }} title="New commission claim / 新增佣金申报" open={createOpen} onCancel={closeCreate} footer={<Space><Button onClick={closeCreate} disabled={saving}>Cancel / 取消</Button><Button type="primary" form="salesCommissionClaimForm" htmlType="submit" loading={saving}>Submit claim / 提交申报</Button></Space>} destroyOnClose className="recordCreateModal">
        <Form id="salesCommissionClaimForm" form={form} layout="vertical" onFinish={submit} onValuesChange={(changed) => { if ("vehicleId" in changed) setSelectedVehicleId(changed.vehicleId); }}>
          <Form.Item name="vehicleId" label="Assigned vehicle / 已分配车辆" rules={[{ required: true, message: "Choose an assigned vehicle / 请选择已分配车辆" }]} tooltip={fieldTooltip("Only vehicles assigned to your Sales account are eligible. / 只有分配给您销售账号的车辆才可申报。", "Assigned vehicle guidance / 已分配车辆说明")}>
            <Select showSearch optionFilterProp="label" placeholder="Select your vehicle / 选择您的车辆" options={vehicles.map(vehicle => ({ value: vehicle.vehicleId, label: vehicleName(vehicle) }))} onChange={selectVehicle} />
          </Form.Item>
          {selectedVehicle && <Descriptions size="small" column={1} items={[
            { key: "boss", label: "Boss selling price / 老板售价", children: formatMoney(selectedVehicle.bossSellingPrice) },
            { key: "actual", label: "Actual deal price / 实际成交价", children: formatMoney(selectedVehicle.actualDealPrice) },
            { key: "grade", label: "Broker grade / 经纪等级", children: selectedVehicle.commissionEstimate?.grade ?? "Grade not set / 尚未设置等级" },
            { key: "base", label: "Base commission / 基础佣金", children: formatMoney(selectedVehicle.commissionEstimate?.baseCommission) },
            { key: "markupAmount", label: "Car markup / 车辆加价", children: formatMoney(selectedVehicle.commissionEstimate?.markupAmount) },
            { key: "markupCommission", label: "Grade markup commission / 等级加成佣金", children: formatMoney(selectedVehicle.commissionEstimate?.markupCommission) },
            { key: "suggested", label: "Suggested total / 建议总额", children: selectedVehicle.commissionEstimate?.total == null ? "Estimate unavailable / 暂无估算" : formatMoney(selectedVehicle.commissionEstimate.total) }
          ]} />}
          <Form.Item name="deliveryDate" label="Delivery date / 交车日期" rules={[{ required: true, message: "Choose the delivery date / 请选择交车日期" }]} tooltip={fieldTooltip("Use the date the vehicle was delivered. / 填写车辆实际交车日期。", "Delivery date guidance / 交车日期说明")}><DatePicker className="fullWidth" format="DD MMM YYYY" /></Form.Item>
          <Form.Item name="amount" label="Requested commission / 申请佣金" rules={[{ required: true, message: "Enter the requested amount / 请输入申请金额" }]} tooltip={fieldTooltip("The suggested amount is editable and does not include monthly bonus. Approval and payment are recorded separately. / 建议金额可以修改，也不包含月度奖金；审批和付款会分开记录。", "Requested commission guidance / 申请佣金说明")}><InputNumber className="fullWidth" min={0.01} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} /></Form.Item>
        </Form>
      </Modal>
    </ProCard>
  );
}
