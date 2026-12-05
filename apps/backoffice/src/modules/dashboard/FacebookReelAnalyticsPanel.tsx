import { Alert, Button, Empty, Flex, Form, Input, List, Select, Spin, Tag, Typography } from "antd";
import { ProCard } from "@ant-design/pro-components";
import { useCallback, useEffect, useState } from "react";
import { getFacebookReelAnalytics, getFacebookReelMappingOptions, mapFacebookReel, type FacebookReelModel } from "../../api";
import { BusinessDialog } from "../shared/BusinessDialog";
import { FieldHelp } from "../shared/FieldHelp";

const number = new Intl.NumberFormat("en-MY");
const timestamp = new Intl.DateTimeFormat("en-MY", { dateStyle: "medium", timeStyle: "short", timeZone: "Asia/Kuala_Lumpur" });
const syncLabels: Record<string, string> = {
  Pending: "Awaiting first sync",
  Synced: "Synced",
  AuthorizationFailed: "Meta authorization failed",
  RateLimited: "Meta rate limit",
  ProviderUnavailable: "Meta temporarily unavailable",
  ReelUnavailable: "Reel unavailable from Meta",
  MetricUnavailable: "No play count returned",
  PageChanged: "Configured Facebook Page changed",
};

function errorMessage(error: unknown, fallback: string) {
  return error instanceof Error ? error.message : fallback;
}

export function FacebookReelAnalyticsPanel() {
  const [data, setData] = useState<Awaited<ReturnType<typeof getFacebookReelAnalytics>>>();
  const [selectedId, setSelectedId] = useState<string>();
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string>();
  const refresh = useCallback(async () => {
    setLoading(true);
    setError(undefined);
    try {
      setData(await getFacebookReelAnalytics());
    } catch (error) {
      setError(errorMessage(error, "Could not load Facebook Reel analytics."));
    } finally {
      setLoading(false);
    }
  }, []);
  useEffect(() => { void refresh(); }, [refresh]);

  const selected = data?.models.find(model => model.id === selectedId);
  const authorizationFailed = data?.models.some(model =>
    model.reels.some(reel => reel.syncStatus === "AuthorizationFailed"));
  const freshnessCutoff = Date.now() - 7 * 60 * 60 * 1000;
  const stale = data?.models.some(model => model.reels.some(reel =>
    reel.lastSuccessAt && (reel.syncStatus !== "Synced" || Date.parse(reel.lastSuccessAt) < freshnessCutoff)));
  const latest = data?.models.flatMap(model => model.reels).reduce<string | null>((last, reel) =>
    reel.lastSuccessAt && (!last || Date.parse(reel.lastSuccessAt) > Date.parse(last)) ? reel.lastSuccessAt : last, null);

  return <ProCard
    title="Facebook Reel rankings / 短视频排名"
    className="dashboardAnalysisCard"
    extra={<Button loading={loading} onClick={() => void refresh()}>Reload</Button>}
  >
    <Flex vertical gap="small">
      <Flex gap="small" wrap align="center"><FacebookReelMappingAction onMapped={() => void refresh()} /></Flex>
      <Typography.Text type="secondary">Lifetime plays include replays and use the latest successful Meta counts.</Typography.Text>
      {latest && <Typography.Text type="secondary">Latest successful sync {timestamp.format(new Date(latest))}</Typography.Text>}
      {error && <Alert type="error" showIcon title={error} />}
      {data && !data.configured && <Alert type="warning" showIcon title="Facebook Reel sync is not configured." />}
      {data?.configured && authorizationFailed && <Alert type="warning" showIcon title="Meta rejected the Facebook Page credentials. Contact your administrator." />}
      {stale && <Alert type="warning" showIcon title="Some Reel counts are older than the expected refresh window or the last refresh failed." />}
      {data && data.models.length > 0 ? <List
        dataSource={data.models}
        rowKey="id"
        pagination={data.models.length > 6 ? { pageSize: 6, size: "small", showSizeChanger: false } : false}
        renderItem={(model: FacebookReelModel) => <List.Item>
          <Flex vertical gap={4} style={{ width: "100%" }}>
            <Button type="link" onClick={() => setSelectedId(model.id)}
              style={{ alignSelf: "flex-start", paddingInline: 0, height: "auto", whiteSpace: "normal", textAlign: "start" }}>
              {model.make} {model.model}
            </Button>
            <Typography.Text strong>{model.lifetimePlays === null ? "Play count unavailable" : number.format(model.lifetimePlays) + " plays"}</Typography.Text>
            <Typography.Text type="secondary">{model.reelCount} {model.reelCount === 1 ? "Reel" : "Reels"} · {model.reportedCount} with counts</Typography.Text>
          </Flex>
        </List.Item>}
      /> : data ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No Facebook Reels mapped yet." /> : loading ? <Spin /> : null}
    </Flex>
    <BusinessDialog open={Boolean(selected)} title={selected ? selected.make + " " + selected.model : "Facebook Reels"}
      onClose={() => setSelectedId(undefined)}>
      <List dataSource={selected?.reels ?? []} rowKey="videoId"
        pagination={(selected?.reels.length ?? 0) > 8 ? { pageSize: 8, size: "small", showSizeChanger: false } : false}
        renderItem={reel => <List.Item>
          <Flex vertical gap={4}>
            <Typography.Link href={"https://www.facebook.com/reel/" + reel.videoId} target="_blank" rel="noopener noreferrer">Reel {reel.videoId}</Typography.Link>
            <Typography.Text strong>{reel.lifetimePlays === null ? "Play count unavailable" : number.format(reel.lifetimePlays) + " lifetime plays"}</Typography.Text>
            <div><Tag color={reel.syncStatus === "Synced" ? "green" : reel.syncStatus === "Pending" ? "default" : "orange"}>
              {syncLabels[reel.syncStatus] ?? "Sync unavailable"}
            </Tag></div>
            {reel.lastSuccessAt && <Typography.Text type="secondary">Last synced {timestamp.format(new Date(reel.lastSuccessAt))}</Typography.Text>}
            {reel.lastAttemptAt && reel.syncStatus !== "Synced" && <Typography.Text type="secondary">Last attempted {timestamp.format(new Date(reel.lastAttemptAt))}</Typography.Text>}
          </Flex>
        </List.Item>}
      />
    </BusinessDialog>
  </ProCard>;
}

export function FacebookReelMappingAction({ onMapped }: { onMapped?: () => void }) {
  const [form] = Form.useForm<{ reel: string; modelId: string }>();
  const [open, setOpen] = useState(false);
  const [options, setOptions] = useState<Awaited<ReturnType<typeof getFacebookReelMappingOptions>>>();
  const [loading, setLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [saved, setSaved] = useState(false);
  const [error, setError] = useState<string>();

  async function loadOptions() {
    setLoading(true);
    setError(undefined);
    try {
      setOptions(await getFacebookReelMappingOptions());
    } catch (error) {
      setError(errorMessage(error, "Could not load vehicle models."));
    } finally {
      setLoading(false);
    }
  }

  return <>
    <Button onClick={() => {
      setOpen(true);
      setSaved(false);
      void loadOptions();
    }}>Map Facebook Reel / 关联短视频</Button>
    <BusinessDialog
      open={open}
      title="Map Facebook Reel / 关联短视频"
      onClose={() => { if (!saving) setOpen(false); }}
      closable={!saving}
      keyboard={!saving}
      footer={saved ? <Button onClick={() => setOpen(false)}>Close</Button> :
        <Flex gap="small" justify="end" wrap>
          <Button disabled={saving} onClick={() => setOpen(false)}>Cancel</Button>
          <Button type="primary" loading={saving} disabled={loading || !options?.configured} onClick={() => form.submit()}>Save mapping</Button>
        </Flex>}
    >
      {saved ? <Alert type="success" showIcon title="Reel mapped. The play count will appear after the first successful sync." /> :
        <Flex vertical gap="small">
          {error && <Alert type="error" showIcon title={error} />}
          {options && !options.configured && <Alert type="warning" showIcon title="Facebook Reel sync is not configured." />}
          <Form form={form} layout="vertical" disabled={saving || loading || !options?.configured}
            onFinish={async values => {
              setSaving(true);
              setError(undefined);
              try {
                await mapFacebookReel(values);
                form.resetFields();
                setSaved(true);
                onMapped?.();
              } catch (error) {
                setError(errorMessage(error, "Could not map the Facebook Reel."));
              } finally {
                setSaving(false);
              }
            }}>
            <Form.Item name="reel" label={<>Facebook Reel / 短视频<FieldHelp label="Facebook Reel link guidance">Use the public numeric Reel ID or its direct facebook.com/reel/ link.</FieldHelp></>}
              rules={[{ required: true, whitespace: true }]}>
              <Input maxLength={512} />
            </Form.Item>
            <Form.Item name="modelId" label="Make and model / 品牌与车型" rules={[{ required: true }]}>
              <Select showSearch optionFilterProp="label" loading={loading}
                options={options?.models.map(model => ({ value: model.id, label: model.make + " " + model.model }))} />
            </Form.Item>
          </Form>
        </Flex>}
    </BusinessDialog>
  </>;
}
