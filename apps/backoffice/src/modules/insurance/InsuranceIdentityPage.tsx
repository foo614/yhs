import { useEffect, useState } from "react";
import { Alert, Button, Card, Empty, Form, Grid, Input, Modal, Space, Typography, message } from "antd";
import { getInsuranceIdentityCases, updateInsuranceIdentity, type InsuranceIdentityCase } from "../../api";
import { formatDisplayDate } from "../../dateDisplay";
import { OperationsProTable } from "../shared/OperationsProTable";
import "./insurance.css";

export function InsuranceIdentityPage() {
  const screens = Grid.useBreakpoint();
  const [records, setRecords] = useState<InsuranceIdentityCase[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [query, setQuery] = useState("");
  const [selected, setSelected] = useState<InsuranceIdentityCase>();
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState("");
  const [form] = Form.useForm<{ identityNumber: string }>();

  async function reload() {
    setLoading(true);
    try {
      setRecords(await getInsuranceIdentityCases());
      setError("");
    } catch (e) {
      setError(e instanceof Error ? e.message : "Unable to load insurance cases.");
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => { void reload(); }, []);

  function edit(record: InsuranceIdentityCase) {
    setSelected(record);
    setSaveError("");
    form.setFieldsValue({ identityNumber: record.identityNumber ?? "" });
  }

  async function save(values: { identityNumber?: string }) {
    if (!selected || saving) return;
    setSaving(true);
    setSaveError("");
    try {
      const updated = await updateInsuranceIdentity(selected.id, {
        identityNumber: values.identityNumber?.trim() || null,
        version: selected.version
      });
      setRecords(current => current.map(item => item.id === updated.id ? updated : item));
      setSelected(undefined);
      message.success("Identity number updated / 身份证号码已更新");
    } catch (e) {
      setSaveError(e instanceof Error ? e.message : "Unable to update identity number.");
    } finally {
      setSaving(false);
    }
  }

  const search = query.trim().toLocaleLowerCase();
  const filtered = records.filter(item =>
    item.plateNumber.toLocaleLowerCase().includes(search) || item.customerName.toLocaleLowerCase().includes(search)
  );

  return <div className="insurancePage">
    {error && <Alert type="error" showIcon title="Insurance cases unavailable" description={error} action={<Button onClick={() => void reload()}>Retry / 重试</Button>} />}
    <Card title="Insurance identity numbers / 保险身份证号码" extra={<Button onClick={() => void reload()} loading={loading}>Refresh / 刷新</Button>}>
      <Input.Search aria-label="Search plate or customer" placeholder="Search plate or customer / 搜索车牌或客户" value={query} onChange={event => setQuery(event.target.value)} className="insuranceToolbar" allowClear />
      {!screens.md ? <div className="insuranceMobileRecords">
        {loading ? <Typography.Text>Loading cases…</Typography.Text> : filtered.length ? filtered.map(item =>
          <article className="mobileRecordCard" key={item.id}>
            <Typography.Text strong>{item.plateNumber} · {item.customerName}</Typography.Text>
            <span>Expiry / 到期日: {formatDisplayDate(item.expiryDate)}</span>
            <span>IC / company number: {item.identityNumber ? "On file / 已填写" : "—"}</span>
            <div className="mobileRecordCardActions"><Button disabled={loading || Boolean(error)} onClick={() => edit(item)}>Edit / 编辑</Button></div>
          </article>
        ) : <Empty description="No matching cases / 没有符合的个案" />}
      </div> : <OperationsProTable<InsuranceIdentityCase>
        search={false}
        rowKey="id"
        loading={loading}
        dataSource={filtered}
        pagination={{ pageSize: 10, showSizeChanger: true }}
        columns={[
          { title: "Plate / 车牌", dataIndex: "plateNumber" },
          { title: "Customer / 客户", dataIndex: "customerName" },
          { title: "Expiry / 到期日", dataIndex: "expiryDate", render: (value: string) => formatDisplayDate(value) },
          { title: "IC / company number", dataIndex: "identityNumber", render: (value: string | null) => value ? "On file / 已填写" : "—" },
          { title: "Action / 操作", key: "action", render: (_, item) => <Button disabled={loading || Boolean(error)} onClick={() => edit(item)}>Edit / 编辑</Button> }
        ]}
      />}
    </Card>
    <Modal title="Edit identity number / 编辑身份证号码" open={Boolean(selected)} onCancel={() => !saving && setSelected(undefined)} footer={null} destroyOnHidden>
      {selected && <Form form={form} layout="vertical" onFinish={values => void save(values)}>
        <Typography.Paragraph strong>{selected.plateNumber} · {selected.customerName}</Typography.Paragraph>
        {saveError && <Space direction="vertical" className="fullWidth"><Alert type="error" showIcon title="Update failed" description={saveError} /><Button onClick={() => { setSelected(undefined); void reload(); }}>Refresh case list / 刷新名单</Button></Space>}
        <Form.Item name="identityNumber" label="IC / company number / 身份证或公司号码" rules={[
          { max: 50, message: "Maximum 50 characters." },
          { validator: (_, value: string | undefined) => value && /[\x00-\x1f\x7f]/.test(value) ? Promise.reject(new Error("Remove control characters.")) : Promise.resolve() }
        ]}><Input maxLength={50} /></Form.Item>
        <Space><Button onClick={() => setSelected(undefined)} disabled={saving}>Cancel / 取消</Button><Button type="primary" htmlType="submit" loading={saving}>Save / 保存</Button></Space>
      </Form>}
    </Modal>
  </div>;
}
