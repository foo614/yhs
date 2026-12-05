import { Alert, Button, Card, Form, Modal, Select, Space, Tag, Typography } from "antd";
import { useEffect, useState } from "react";
import { HrEntryDialog } from "./HrEntryDialog";
import {
  decideHrBrokerShiftSwap,
  getHrBrokerShiftSwapOptions,
  getHrBrokerShiftSwaps,
  humanizeApiError,
  requestHrBrokerShiftSwap,
  type HrBrokerSwapChoice,
  type HrBrokerSwapItem,
  type HrWorkSchedule,
} from "../../api";

export function BrokerShiftSwaps({ schedules, onChanged, formatTime }: {
  schedules: HrWorkSchedule[];
  onChanged: () => Promise<void>;
  formatTime: (value: string) => string;
}) {
  const [items, setItems] = useState<HrBrokerSwapItem[]>([]);
  const [shiftId, setShiftId] = useState<string>();
  const [choices, setChoices] = useState<HrBrokerSwapChoice[]>([]);
  const [peerShiftId, setPeerShiftId] = useState<string>();
  const [requestOpen, setRequestOpen] = useState(false);
  const [optionsError, setOptionsError] = useState("");
  const [optionsAttempt, setOptionsAttempt] = useState(0);
  const [loading, setLoading] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [decision, setDecision] = useState<{ item: HrBrokerSwapItem; accept: boolean }>();
  const future = schedules.filter(shift => new Date(shift.startAt) > new Date());
  const selectedShift = future.find(shift => shift.id === shiftId);

  useEffect(() => {
    let active = true;
    void getHrBrokerShiftSwaps().then(next => {
      if (active) setItems(next);
    }).catch(problem => {
      if (active) setError(humanizeApiError(problem));
    });
    return () => { active = false; };
  }, []);

  useEffect(() => {
    if (!requestOpen || !selectedShift?.id) return;
    let active = true;
    setLoading(true);
    setOptionsError("");
    void getHrBrokerShiftSwapOptions(selectedShift.id).then(next => {
      if (active) setChoices(next);
    }).catch(problem => {
      if (active) setOptionsError(humanizeApiError(problem));
    }).finally(() => {
      if (active) setLoading(false);
    });
    return () => { active = false; };
  }, [selectedShift?.id, requestOpen, optionsAttempt]);

  const refresh = async () => {
    const [next] = await Promise.all([getHrBrokerShiftSwaps(), onChanged()]);
    setItems(next);
  };

  const run = async (action: () => Promise<unknown>, complete: () => void) => {
    setError("");
    setBusy(true);
    try {
      await action();
      complete();
      await refresh();
    } catch (problem) {
      setError(humanizeApiError(problem));
    } finally {
      setBusy(false);
    }
  };

  const closeRequest = () => {
    setRequestOpen(false);
    setShiftId(undefined);
    setPeerShiftId(undefined);
    setChoices([]);
    setOptionsError("");
    setLoading(false);
  };

  return <Card size="small" title="Broker shift swaps / 经纪人换班">
    <Space direction="vertical" className="fullWidth" size={12}>
      {error && <Alert type="error" showIcon message={error} />}
      {future.length > 0
        ? <div className="hrEntryActions"><Button disabled={busy} onClick={() => setRequestOpen(true)}>Request swap / 申请换班</Button></div>
        : <Alert type="info" showIcon message="Liaise with HR or Boss Admin." />}
      {items.map(item => <Space key={item.id} direction="vertical" className="fullWidth">
        <Space wrap><strong>{item.peerName}</strong><Tag>{item.status}</Tag></Space>
        <Typography.Text>Your shift / 你的班次 {formatTime(item.ownStartAt)}</Typography.Text>
        <Typography.Text>Peer shift / 同事班次 {formatTime(item.peerStartAt)}</Typography.Text>
        {item.incoming && item.status === "Pending" && <Space wrap>
          <Button type="primary" disabled={busy} onClick={() => { setError(""); setDecision({ item, accept: true }); }}>Accept / 接受</Button>
          <Button disabled={busy} onClick={() => { setError(""); setDecision({ item, accept: false }); }}>Decline / 拒绝</Button>
        </Space>}
      </Space>)}
    </Space>
    {requestOpen && <HrEntryDialog name="broker-request-swap" title="Request shift swap / 申请换班" submitLabel="Request swap / 申请换班"
      submitDisabled={loading || !selectedShift || !peerShiftId} onClose={closeRequest} onFinish={async () => {
        if (!selectedShift || !peerShiftId) return;
        await requestHrBrokerShiftSwap(selectedShift.id, peerShiftId);
        setError("");
        await refresh().catch(problem => setError(humanizeApiError(problem, "The request was sent, but the list could not be refreshed.")));
      }}>
      <Form.Item label="Your shift / 你的班次" htmlFor="broker-swap-own-shift" required>
        <Select id="broker-swap-own-shift" value={selectedShift?.id} options={future.map(shift => ({
          value: shift.id, label: formatTime(shift.startAt),
        }))} onChange={id => {
          setShiftId(id);
          setChoices([]);
          setPeerShiftId(undefined);
          setOptionsError("");
          setLoading(true);
        }} />
      </Form.Item>
      {selectedShift && <Form.Item label="Peer shift / 同事班次" htmlFor="broker-swap-peer-shift" required>
        <Select id="broker-swap-peer-shift" loading={loading} disabled={loading || choices.length === 0}
          value={peerShiftId} onChange={setPeerShiftId} options={choices.map(choice => ({
            value: choice.shiftId, label: `${choice.staffName} · ${formatTime(choice.startAt)}`,
          }))} />
      </Form.Item>}
      {optionsError && <Alert type="error" showIcon message={optionsError} action={<Button size="small" onClick={() => setOptionsAttempt(attempt => attempt + 1)}>Retry / 重试</Button>} />}
      {selectedShift && !loading && choices.length === 0 && !optionsError && <Alert type="info" showIcon message="Liaise with HR or Boss Admin." />}
    </HrEntryDialog>}
    <Modal centered mask={{ closable: false }} open={Boolean(decision)} confirmLoading={busy}
      title={decision?.accept ? "Accept shift swap? / 接受换班？" : "Decline shift swap? / 拒绝换班？"}
      onCancel={() => setDecision(undefined)} onOk={() => {
        if (decision) void run(() => decideHrBrokerShiftSwap(decision.item.id, decision.accept), () => setDecision(undefined));
      }}>
      {decision?.accept && <Typography.Text>You will take the shift starting {formatTime(decision.item.peerStartAt)}.</Typography.Text>}
      {error && <Alert type="error" message={error} />}
    </Modal>
  </Card>;
}
