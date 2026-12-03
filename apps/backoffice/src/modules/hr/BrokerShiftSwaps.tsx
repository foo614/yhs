import { Alert, Button, Card, Modal, Select, Space, Tag, Typography } from "antd";
import { useEffect, useState } from "react";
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
    if (!selectedShift?.id) return;
    let active = true;
    setLoading(true);
    void getHrBrokerShiftSwapOptions(selectedShift.id).then(next => {
      if (active) setChoices(next);
    }).catch(problem => {
      if (active) setError(humanizeApiError(problem));
    }).finally(() => {
      if (active) setLoading(false);
    });
    return () => { active = false; };
  }, [selectedShift?.id]);

  const run = async (action: () => Promise<unknown>, complete: () => void) => {
    setError("");
    setBusy(true);
    try {
      await action();
      complete();
      const [next] = await Promise.all([getHrBrokerShiftSwaps(), onChanged()]);
      setItems(next);
    } catch (problem) {
      setError(humanizeApiError(problem));
    } finally {
      setBusy(false);
    }
  };

  return <Card size="small" title="Broker shift swaps / 经纪人换班">
    <Space direction="vertical" className="fullWidth" size={12}>
      {error && <Alert type="error" showIcon message={error} />}
      {future.length > 0 && <Space direction="vertical" className="fullWidth">
        <label htmlFor="broker-swap-own-shift">Your shift / 你的班次</label>
        <Select id="broker-swap-own-shift" className="fullWidth" disabled={busy} value={selectedShift?.id} options={future.map(shift => ({
          value: shift.id, label: formatTime(shift.startAt),
        }))} onChange={id => {
          setShiftId(id);
          setChoices([]);
          setPeerShiftId(undefined);
          setError("");
        }} />
        {selectedShift && (loading || choices.length > 0) && <>
          <label htmlFor="broker-swap-peer-shift">Peer shift / 同事班次</label>
          <Select id="broker-swap-peer-shift" className="fullWidth" loading={loading} disabled={busy || loading}
            value={peerShiftId} onChange={setPeerShiftId} options={choices.map(choice => ({
              value: choice.shiftId, label: `${choice.staffName} · ${formatTime(choice.startAt)}`,
            }))} />
          <Button disabled={!peerShiftId} loading={busy} onClick={() => {
            if (!peerShiftId) return;
            void run(() => requestHrBrokerShiftSwap(selectedShift.id, peerShiftId), () => {
              setShiftId(undefined);
              setPeerShiftId(undefined);
              setChoices([]);
            });
          }}>Request swap / 申请换班</Button>
        </>}
      </Space>}
      {(future.length === 0 || (selectedShift && !loading && choices.length === 0 && !error))
        && <Alert type="info" showIcon message="Liaise with HR or Boss Admin." />}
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
