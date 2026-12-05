import { Alert, Button, Form, Space, type FormProps, type ModalProps } from "antd";
import { useRef, useState, type ReactNode } from "react";
import { humanizeApiError } from "../../api";
import { BusinessDialog } from "../shared/BusinessDialog";

type Props = Pick<FormProps, "form" | "initialValues" | "className"> & {
  children: ReactNode;
  onFinish: NonNullable<FormProps["onFinish"]>;
  name: string;
  title: string;
  width?: ModalProps["width"];
  submitLabel: string;
  submitDisabled?: boolean;
  onClose: () => void;
};

export function HrEntryDialog({ name, title, width, submitLabel, submitDisabled, onClose, onFinish, ...formProps }: Props) {
  const submitting = useRef(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  return <BusinessDialog open title={title} width={width} closable={!saving} keyboard={!saving}
    onClose={() => { if (!submitting.current) onClose(); }}
    footer={<Space wrap>
      <Button disabled={saving} onClick={onClose}>Cancel / 取消</Button>
      <Button type="primary" htmlType="submit" form={name} disabled={submitDisabled} loading={saving}>{submitLabel}</Button>
    </Space>}>
    {error && <Alert type="error" showIcon role="alert" message={error} />}
    <Form {...formProps} name={name} id={name} layout="vertical" disabled={saving} preserve={false} onKeyDown={event => {
      // Enter in a date picker commits the date. Keep the rest of the draft open.
      if (event.key === "Enter" && event.target instanceof HTMLInputElement && event.target.closest(".ant-picker")) {
        event.preventDefault();
      }
    }} onFinish={async values => {
      if (submitting.current || submitDisabled) return;
      submitting.current = true;
      setSaving(true);
      setError("");
      try {
        await onFinish(values);
        onClose();
      } catch (problem) {
        setError(humanizeApiError(problem));
      } finally {
        submitting.current = false;
        setSaving(false);
      }
    }} />
  </BusinessDialog>;
}
