import { Form, InputNumber, Select } from "antd";
import { customerSelectLabel, type Customer, type DebtRecoveryCase, type PaymentRecord, type VehicleLookup } from "../../api";
import { isDebtRecoveryReceivable } from "../../finance";
import { formatMoney, formatMoneyInput, parseMoneyInput } from "../../money";
import { fieldTooltip } from "../shared/FieldHelp";

export function DebtReceivableFields({ vehicles, customers, payments, debts, current }: {
  vehicles: VehicleLookup[];
  customers: Customer[];
  payments: PaymentRecord[];
  debts: DebtRecoveryCase[];
  current?: DebtRecoveryCase;
}) {
  const form = Form.useFormInstance();
  const vehicleId = Form.useWatch("vehicleId", form);
  const customerId = Form.useWatch("customerId", form);
  const paymentId = Form.useWatch("paymentRecordId", form);
  const linked = payments.find(item => item.id === paymentId);
  const options = payments.filter(item => isDebtRecoveryReceivable(item, { vehicleId, customerId })
    && !debts.some(debt => debt.id !== current?.id && debt.paymentRecordId === item.id))
    .map(item => ({ value: item.id, label: `${item.invoice!.invoiceNumber} · ${formatMoney(item.balanceAmount ?? item.nettPrice)}` }));
  if (current?.paymentRecordId && paymentId === current.paymentRecordId && !options.some(option => option.value === paymentId)) {
    options.push({ value: paymentId, label: linked?.invoice?.invoiceNumber || "Linked invoice / 已关联发票" });
  }
  return <>
    <Form.Item name="vehicleId" label="Car Plate / 车牌" rules={[{ required: true }]}>
      <Select disabled={Boolean(paymentId)} showSearch optionFilterProp="label" options={vehicles.map(item => ({ value: item.id, label: item.plateNumber }))} />
    </Form.Item>
    <Form.Item name="customerId" label="Customer / 客户" rules={[{ required: true }]}>
      <Select disabled={Boolean(paymentId)} showSearch optionFilterProp="label" options={customers.map(item => ({ value: item.id, label: customerSelectLabel(item) }))} />
    </Form.Item>
    <Form.Item name="paymentRecordId" label="Sales invoice / 销售发票"
      tooltip={fieldTooltip("Link the matching issued sales invoice and save the case to add payments. / 关联已开具的销售发票并保存案件后，即可添加收款。", "Debt payment guidance")}>
      <Select allowClear showSearch optionFilterProp="label" placeholder="Select matching invoice / 选择对应发票"
        options={options} onChange={id => {
          const payment = payments.find(item => item.id === id);
          form.setFieldValue("balanceAmount", payment ? payment.balanceAmount ?? payment.nettPrice : undefined);
        }} />
    </Form.Item>
    <Form.Item name="balanceAmount" label="Balance / 欠款" rules={[{ required: true }]}>
      <InputNumber disabled={Boolean(paymentId)} className="fullWidth" min={0} precision={2} formatter={formatMoneyInput} parser={parseMoneyInput} />
    </Form.Item>
  </>;
}
