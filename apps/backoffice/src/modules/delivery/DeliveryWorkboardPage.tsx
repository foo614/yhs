import { FieldHelp } from "../shared/FieldHelp";
import { dialogWidths } from "../shared/dialogSizing";
import { BusinessDialog } from "../shared/BusinessDialog";
import { formatScheduledDateTime } from "../../dateDisplay";
import { insuranceCompanies } from "../../insuranceCompanies";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  CheckCircleOutlined,
  ClockCircleOutlined,
  EyeOutlined,
  ExportOutlined,
  MoreOutlined,
  UploadOutlined,
  UserOutlined
} from "@ant-design/icons";
import { ProCard } from "@ant-design/pro-components";
import dayjs, { type Dayjs } from "dayjs";
import { OperationsProTable, operationsKeywordFromFields } from "../shared/OperationsProTable";
import { compareRecordDates } from "../../recordDates";
import { DocumentPreviewDrawer, documentPreviewKind } from "../shared/DocumentPreviewDrawer";
import {
  Alert,
  AutoComplete,
  Button,
  Checkbox,
  Collapse,
  Descriptions,
  DatePicker,
  Dropdown,
  Empty,
  Form,
  Input,
  InputNumber,
  Modal,
  Pagination,
  Select,
  Skeleton,
  Space,
  Tag,
  TimePicker,
  Timeline,
  Typography,
  Upload,
  message
} from "antd";
import type { ColumnsType } from "antd/es/table";
import type { MenuProps } from "antd";
import {
  cancelDelivery,
  correctDeliveryBuyer,
  createDelivery,
  getDeliveryActivity,
  getDeliveryPicOptions,
  getDeliveryWorkboard,
  getVehicleDocumentContent,
  humanizeApiError,
  releaseDelivery,
  requestDeliveryInvoiceUpdate,
  updateDelivery,
  uploadVehicleDocument,
  vehicleDocumentContentUrl,
  type DeliveryActivity,
  type DeliveryEvidenceItem,
  type DeliveryPicOption,
  type DeliverySchedule,
  type DeliveryWorkboardItem,
  type DeliveryWorkboardStage,
  type DocumentCategory,
  type LoanApplication,
  type VehicleLookup
} from "../../api";

const stageOrder: DeliveryWorkboardStage[] = ["PlanDelivery", "ClearDocuments", "Handover"];

const stageMeta: Record<DeliveryWorkboardStage, { label: string; shortLabel: string; color: string }> = {
  PlanDelivery: { label: "Plan delivery / 安排交车", shortLabel: "Plan delivery", color: "blue" },
  PrepareCar: { label: "Prepare car / 准备车辆", shortLabel: "Prepare car", color: "gold" },
  ClearDocuments: { label: "Clear documents / 文件确认", shortLabel: "Clear documents", color: "purple" },
  Handover: { label: "Handover / 交车", shortLabel: "Handover", color: "cyan" },
  Completed: { label: "Done / 已交车", shortLabel: "Done", color: "green" },
  Cancelled: { label: "Cancelled / 已取消", shortLabel: "Cancelled", color: "default" }
};

const evidenceLabels: Partial<Record<DocumentCategory, string>> = {
  Voc: "New VOC / 新VOC",
  InspectionReport: "Inspection report / 检查报告",
  DeliveryDocument: "Delivery documents / 交车文件",
  Policy: "Policy / endorsement / credit note / 保单／批单／贷项通知",
  RoadTaxReceipt: "Road tax / 路税",
  HandoverPhoto: "Handover photo / 交车照片",
  SignedHandover: "Signed handover / 签署交车单"
};

export type DeliveryWorkboardFilters = {
  keyword?: string;
  stage?: DeliveryWorkboardStage | "All";
  picUserId?: string | "All";
};

export type DeliveryQueueFilter = "All" | "ThisWeek" | "NeedsAction" | "Ready" | "Outstation";

export function filterDeliveryWorkboard(items: readonly DeliveryWorkboardItem[], filters: DeliveryWorkboardFilters, today = singaporeDateString()) {
  const keyword = filters.keyword?.trim().toLowerCase();
  return items.filter((item) => {
    if (!keyword && (!filters.stage || filters.stage === "All") && item.status === "Released" && item.releasedAt && item.releasedAt.slice(0, 10) < addCalendarDays(today, -7)) return false;
    if (filters.stage && filters.stage !== "All" && item.stage !== filters.stage) return false;
    if (filters.picUserId && filters.picUserId !== "All" && item.picUserId !== filters.picUserId) return false;
    if (!keyword) return true;
    return [item.plateNumber, item.vehicleLabel, item.customerName, item.picName, item.nextAction]
      .some((value) => value?.toLowerCase().includes(keyword));
  });
}

export function filterDeliveryQueue(items: readonly DeliveryWorkboardItem[], queue: DeliveryQueueFilter, today: string) {
  const weekEndDate = addCalendarDays(today, 7);
  if (queue === "ThisWeek") return items.filter((item) => !item.terminal && item.scheduledDate >= today && item.scheduledDate <= weekEndDate);
  if (queue === "NeedsAction") return items.filter((item) => deliveryNeedsAction(item, today));
  if (queue === "Ready") return items.filter((item) => item.canRelease);
  if (queue === "Outstation") return items.filter((item) => !item.terminal && item.deliveryType === "Outstation");
  return [...items];
}

export function nearestDeliveryFirst(items: readonly DeliveryWorkboardItem[]) {
  return [...items].sort((left, right) => {
    const dateOrder = `${left.scheduledDate}T${left.scheduledTime || "00:00"}`.localeCompare(`${right.scheduledDate}T${right.scheduledTime || "00:00"}`);
    return dateOrder || left.id.localeCompare(right.id);
  });
}

export function eligibleDeliveryVehicles(vehicles: readonly VehicleLookup[], deliveries: readonly DeliveryWorkboardItem[], loans: readonly LoanApplication[]) {
  const unavailableVehicleIds = new Set(deliveries
    .filter((delivery) => !delivery.terminal || delivery.stage === "Completed" || delivery.status === "Released")
    .map((delivery) => delivery.vehicleId));
  return vehicles.filter((vehicle) => {
    if (!vehicle.customerId || vehicle.status === "Sold" || unavailableVehicleIds.has(vehicle.id)) return false;
    if (vehicle.deliveryEligible != null) return vehicle.deliveryEligible;
    const active = loans.filter((loan) => loan.vehicleId === vehicle.id && ["Draft", "Pending", "Submitted", "Approved", "Done"].includes(loan.status));
    return (active.length === 0 && vehicle.saleKind === "Cash") ||
      (active.length === 1 && vehicle.saleKind !== "Cash" && active[0].customerId === vehicle.customerId && active[0].status === "Done");
  });
}

export function deliveryStageLabel(stage: DeliveryWorkboardStage) {
  return stageMeta[stage].label;
}

export function completedDeliveryStages(stage: DeliveryWorkboardStage) {
  if (stage === "Completed") return stageOrder;
  const currentIndex = stageOrder.indexOf(stage);
  return currentIndex <= 0 ? [] : stageOrder.slice(0, currentIndex);
}

export function deliveryNeedsAction(item: DeliveryWorkboardItem, today: string) {
  if (item.terminal) return false;
  if (!item.picUserId || item.scheduledDate < today) return true;
  if (!item.blocker || /waiting|finance/i.test(item.blocker)) return false;
  return item.scheduledDate <= addCalendarDays(today, 7);
}

export function singaporeDateString(now = new Date()) {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Asia/Singapore",
    year: "numeric",
    month: "2-digit",
    day: "2-digit"
  }).formatToParts(now);
  const value = Object.fromEntries(parts.map((part) => [part.type, part.value]));
  return `${value.year}-${value.month}-${value.day}`;
}

function addCalendarDays(date: string, days: number) {
  const value = new Date(`${date}T00:00:00Z`);
  value.setUTCDate(value.getUTCDate() + days);
  return value.toISOString().slice(0, 10);
}

function deliveryTimeLabel(time?: string) {
  return time?.slice(0, 5);
}

function shortDestination(address?: string) {
  const destination = address?.trim().replace(/\s+/g, " ");
  if (!destination) return "Address needed";
  return destination.length > 34 ? `${destination.slice(0, 31)}...` : destination;
}

function deliveryScheduleFromItem(item: DeliveryWorkboardItem, patch: Partial<DeliverySchedule> = {}): DeliverySchedule {
  return {
    id: item.id,
    vehicleId: item.vehicleId,
    customerId: item.customerId,
    picUserId: item.picUserId,
    pic: item.picName,
    status: item.status,
    deliveryType: item.deliveryType,
    scheduledDate: item.scheduledDate,
    scheduledTime: item.scheduledTime,
    deliveryAddress: item.deliveryAddress,
    transportMethod: item.transportMethod,
    rescheduleReason: item.rescheduleReason,
    cancellationReason: item.cancellationReason,
    polishDone: item.polishDone,
    tintedDone: item.tintedDone,
    washDone: item.washDone,
    documentsPrepared: item.documentsPrepared,
    inspectionDone: item.inspectionDone,
    inspectionBookingReference: item.inspectionBookingReference,
    inspectionReportReference: item.inspectionReportReference,
    notificationSent: item.notificationSent,
    twoDayNoticeSent: item.twoDayNoticeSent,
    insuranceHandled: item.insuranceHandled,
    insuranceCompany: item.insuranceCompany,
    insurancePrice: item.insurancePrice,
    insuranceSumInsured: item.insuranceSumInsured,
    insurancePolicyReference: item.insurancePolicyReference,
    insuranceExpiryDate: item.insuranceExpiryDate,
    roadTaxHandled: item.roadTaxHandled,
    roadTaxPaidViaEAuto: item.roadTaxPaidViaEAuto,
    roadTaxReceiptReference: item.roadTaxReceiptReference,
    roadTaxExpiryDate: item.roadTaxExpiryDate,
    windscreenInsuranceHandled: item.windscreenInsuranceHandled,
    windscreenPolicyReference: item.windscreenPolicyReference,
    windscreenInsuranceExpiryDate: item.windscreenInsuranceExpiryDate,
    handoverPhotoCaptured: item.handoverPhotoCaptured,
    signedHandoverReceived: item.signedHandoverReceived,
    customerAcknowledged: item.customerAcknowledged,
    finalChecklistConfirmed: item.finalChecklistConfirmed,
    ...patch
  };
}

type CreateDeliveryValues = {
  vehicleId: string;
  picUserId: string;
  scheduledDate: string;
  scheduledTime: string;
  deliveryType: "Standard" | "Outstation";
  deliveryAddress?: string;
  transportMethod?: string;
};

type SecondaryAction = "reschedule" | "cancel" | "invoice" | "buyer";

export function deliveryDatePickerValue(value?: string) { return value ? dayjs(value) : null; }
export function deliveryTimePickerValue(value?: string) { return value ? dayjs(`2000-01-01T${value}`) : null; }
export function deliveryDateString(value: Dayjs | null) { return value?.format("YYYY-MM-DD") ?? ""; }
export function deliveryTimeString(value: Dayjs | null) { return value?.format("HH:mm") ?? ""; }

const emptyGuid = "00000000-0000-0000-0000-000000000000";

export function hasLockedDeliveryBuyer(customerId?: string | null) {
  return Boolean(customerId && customerId !== emptyGuid);
}

export function canCorrectDeliveryBuyer(item: DeliveryWorkboardItem, vehicles: readonly VehicleLookup[], canCorrectBuyer: boolean) {
  return canCorrectBuyer && !item.terminal && !hasLockedDeliveryBuyer(item.customerId) && Boolean(vehicles.find((vehicle) => vehicle.id === item.vehicleId)?.customerId);
}

export function deliveryForExactDeepLink(items: readonly DeliveryWorkboardItem[], deliveryId?: string) {
  return deliveryId ? items.find((item) => item.id === deliveryId) : undefined;
}

export function initialDeliveryFocusResolution({
  items,
  initialDeliveryId,
  appliedDeliveryId,
  loading,
  loadError
}: {
  items: readonly DeliveryWorkboardItem[];
  initialDeliveryId?: string;
  appliedDeliveryId?: string;
  loading: boolean;
  loadError?: string;
}) {
  if (!initialDeliveryId) return { kind: "none" } as const;
  if (appliedDeliveryId === initialDeliveryId) return { kind: "applied" } as const;

  const delivery = deliveryForExactDeepLink(items, initialDeliveryId);
  if (delivery) return { kind: "open", delivery } as const;
  if (loading || loadError) return { kind: "waiting" } as const;
  return { kind: "unavailable" } as const;
}

export function DeliveryWorkboardPage({
  vehicles,
  loans = [],
  dashboardFocus,
  onClearDashboardFocus,
  onOpenCustomer,
  canCorrectBuyer = false,
  initialDeliveryId,
  initialItems = [],
  initialPicOptions = [],
  autoLoad = true
}: {
  vehicles: VehicleLookup[];
  loans?: LoanApplication[];
  dashboardFocus?: { vehicleId?: string };
  onClearDashboardFocus: () => void;
  onOpenCustomer: (customerId: string) => void;
  canCorrectBuyer?: boolean;
  initialDeliveryId?: string;
  initialItems?: DeliveryWorkboardItem[];
  initialPicOptions?: DeliveryPicOption[];
  autoLoad?: boolean;
}) {
  const [items, setItems] = useState<DeliveryWorkboardItem[]>(initialItems);
  const [picOptions, setPicOptions] = useState<DeliveryPicOption[]>(initialPicOptions);
  const [loading, setLoading] = useState(autoLoad);
  const [loadError, setLoadError] = useState<string>();
  const [keyword, setKeyword] = useState("");
  const [stageFilter, setStageFilter] = useState<DeliveryWorkboardStage | "All">("All");
  const [picFilter, setPicFilter] = useState<string | "All">("All");
  const [queueFilter, setQueueFilter] = useState<DeliveryQueueFilter>("All");
  const [mobilePage, setMobilePage] = useState(1);
  const [desktopPage, setDesktopPage] = useState(1);
  const [pageSize, setPageSize] = useState(10);
  const [selectedId, setSelectedId] = useState<string>();
  const [createOpen, setCreateOpen] = useState(false);
  const [activity, setActivity] = useState<DeliveryActivity[]>([]);
  const [activityLoading, setActivityLoading] = useState(false);
  const [saving, setSaving] = useState(false);
  const [secondaryAction, setSecondaryAction] = useState<SecondaryAction>();
  const [actionReason, setActionReason] = useState("");
  const [rescheduleDate, setRescheduleDate] = useState("");
  const [rescheduleTime, setRescheduleTime] = useState("");
  const [rescheduleType, setRescheduleType] = useState<"Standard" | "Outstation">("Standard");
  const [rescheduleAddress, setRescheduleAddress] = useState("");
  const [rescheduleTransport, setRescheduleTransport] = useState("");
  const [requestedDeliveryUnavailable, setRequestedDeliveryUnavailable] = useState(false);
  const appliedDeliveryIdRef = useRef<string | undefined>(undefined);
  const [createForm] = Form.useForm<CreateDeliveryValues>();
  const createDeliveryType = Form.useWatch("deliveryType", createForm);
  const selected = items.find((item) => item.id === selectedId);

  const reload = useCallback(async () => {
    setLoading(true);
    try {
      const [nextItems, nextPicOptions] = await Promise.all([getDeliveryWorkboard(), getDeliveryPicOptions()]);
      setItems(nextItems);
      setPicOptions(nextPicOptions);
      setLoadError(undefined);
    } catch (error) {
      setLoadError(humanizeApiError(error, "Delivery workboard could not be loaded."));
    } finally {
      setLoading(false);
    }
  }, []);

  const loadActivity = useCallback(async (deliveryId: string) => {
    setActivityLoading(true);
    try {
      setActivity(await getDeliveryActivity(deliveryId));
    } catch (error) {
      message.error(humanizeApiError(error, "Delivery history could not be loaded."));
      setActivity([]);
    } finally {
      setActivityLoading(false);
    }
  }, []);

  useEffect(() => {
    if (autoLoad) void reload();
  }, [autoLoad, reload]);

  useEffect(() => {
    if (initialDeliveryId) return;
    if (!dashboardFocus?.vehicleId) return;
    const focused = items.find((item) => item.vehicleId === dashboardFocus.vehicleId);
    if (focused) setSelectedId(focused.id);
  }, [dashboardFocus?.vehicleId, initialDeliveryId, items]);

  useEffect(() => {
    if (!initialDeliveryId) {
      appliedDeliveryIdRef.current = undefined;
      setRequestedDeliveryUnavailable(false);
      return;
    }

    const resolution = initialDeliveryFocusResolution({
      items,
      initialDeliveryId,
      appliedDeliveryId: appliedDeliveryIdRef.current,
      loading,
      loadError
    });
    if (resolution.kind === "applied" || resolution.kind === "waiting") return;

    appliedDeliveryIdRef.current = initialDeliveryId;
    if (resolution.kind === "unavailable") {
      setSelectedId(undefined);
      setActivity([]);
      setRequestedDeliveryUnavailable(true);
      return;
    }

    const delivery = resolution.kind === "open" ? resolution.delivery : undefined;
    if (!delivery) return;
    setRequestedDeliveryUnavailable(false);
    setSelectedId(delivery.id);
    setActivity([]);
    void loadActivity(delivery.id);
  }, [initialDeliveryId, items, loadError, loading, loadActivity]);

  const eligibleVehicles = useMemo(() => eligibleDeliveryVehicles(vehicles, items, loans), [vehicles, items, loans]);
  const today = singaporeDateString();
  const weekEndDate = addCalendarDays(today, 7);
  const filteredItems = useMemo(() => nearestDeliveryFirst(filterDeliveryQueue(filterDeliveryWorkboard(items, {
    keyword,
    stage: stageFilter,
    picUserId: picFilter
  }), queueFilter, today)), [items, keyword, stageFilter, picFilter, queueFilter, today]);
  const thisWeekCount = items.filter((item) => !item.terminal && item.scheduledDate >= today && item.scheduledDate <= weekEndDate).length;
  const needsActionCount = items.filter((item) => deliveryNeedsAction(item, today)).length;
  const readyCount = items.filter((item) => item.canRelease).length;
  const outstationCount = items.filter((item) => !item.terminal && item.deliveryType === "Outstation").length;
  const clampedMobilePage = Math.min(mobilePage, Math.max(1, Math.ceil(filteredItems.length / pageSize)));
  const mobileItems = filteredItems.slice((clampedMobilePage - 1) * pageSize, clampedMobilePage * pageSize);

  useEffect(() => {
    setMobilePage(1);
    setDesktopPage(1);
  }, [keyword, stageFilter, picFilter, queueFilter]);

  const toggleQueueFilter = (filter: Exclude<DeliveryQueueFilter, "All">) => {
    setQueueFilter((current) => current === filter ? "All" : filter);
  };

  const openDetails = (item: DeliveryWorkboardItem) => {
    setSelectedId(item.id);
    setActivity([]);
    void loadActivity(item.id);
  };

  const refreshSelected = async (deliveryId: string) => {
    await reload();
    await loadActivity(deliveryId);
  };

  const saveProgress = async (item: DeliveryWorkboardItem, patch: Partial<DeliverySchedule>, successMessage = "Delivery progress saved") => {
    setSaving(true);
    try {
      await updateDelivery(deliveryScheduleFromItem(item, patch));
      message.success(successMessage);
      await refreshSelected(item.id);
    } catch (error) {
      message.error(humanizeApiError(error, "Delivery progress could not be saved."));
    } finally {
      setSaving(false);
    }
  };

  const uploadEvidence = async (item: DeliveryWorkboardItem, file: File, category: DocumentCategory) => {
    if (!hasLockedDeliveryBuyer(item.customerId)) {
      message.warning("Ask an Admin to lock the confirmed buyer before uploading delivery evidence.");
      return;
    }
    setSaving(true);
    try {
      await uploadVehicleDocument(item.vehicleId, file, category, {
        ownershipType: "Buyer",
        customerId: item.customerId,
        deliveryScheduleId: item.id
      });
      message.success(`${evidenceLabels[category] ?? "Evidence"} uploaded`);
      await refreshSelected(item.id);
    } catch (error) {
      message.error(humanizeApiError(error, "Evidence could not be uploaded."));
    } finally {
      setSaving(false);
    }
  };

  const confirmRelease = (item: DeliveryWorkboardItem) => {
    Modal.confirm({ centered: true, width: dialogWidths.compact,
      title: "Confirm vehicle release?",
      content: `${item.plateNumber} will be marked as handed over. This delivery becomes read-only after release.`,
      okText: "Confirm release",
      cancelText: "Keep working",
      onOk: async () => {
        setSaving(true);
        try {
          await releaseDelivery(item.id);
          message.success("Vehicle released");
          await refreshSelected(item.id);
        } catch (error) {
          message.error(humanizeApiError(error, "Vehicle could not be released."));
          throw error;
        } finally {
          setSaving(false);
        }
      }
    });
  };

  const openSecondaryAction = (action: SecondaryAction, item: DeliveryWorkboardItem) => {
    setSelectedId(item.id);
    setSecondaryAction(action);
    setActionReason(action === "invoice" ? item.invoiceUpdateRequestReason ?? "" : "");
    setRescheduleDate(item.scheduledDate);
    setRescheduleTime(deliveryTimeLabel(item.scheduledTime) ?? "");
    setRescheduleType(item.deliveryType ?? "Standard");
    setRescheduleAddress(item.deliveryAddress ?? "");
    setRescheduleTransport(item.transportMethod ?? "");
  };

  const runSecondaryAction = async () => {
    if (!selected || !secondaryAction) return;
    if (!actionReason.trim()) {
      message.warning("Add a reason before continuing.");
      return;
    }
    setSaving(true);
    try {
      if (secondaryAction === "cancel") {
        await cancelDelivery(selected.id, actionReason.trim());
        message.success("Delivery cancelled");
      } else if (secondaryAction === "invoice") {
        await requestDeliveryInvoiceUpdate(selected.id, actionReason.trim());
        message.success("Sales Invoice update requested from Finance");
      } else if (secondaryAction === "buyer") {
        const canonicalCustomerId = vehicles.find((vehicle) => vehicle.id === selected.vehicleId)?.customerId;
        if (!canonicalCustomerId) {
          message.warning("Confirm the buyer on the vehicle record first.");
          return;
        }
        await correctDeliveryBuyer(selected.id, canonicalCustomerId, actionReason.trim());
        message.success("Delivery locked to the confirmed vehicle buyer");
      } else {
        if (!rescheduleDate) {
          message.warning("Choose a new delivery date.");
          return;
        }
        if (rescheduleType === "Outstation" && (!rescheduleAddress.trim() || !rescheduleTransport.trim())) {
          message.warning("Add the outstation address and transport arrangement.");
          return;
        }
        await updateDelivery(deliveryScheduleFromItem(selected, {
          scheduledDate: rescheduleDate,
          scheduledTime: rescheduleTime || undefined,
          deliveryType: rescheduleType,
          deliveryAddress: rescheduleType === "Outstation" ? rescheduleAddress.trim() : undefined,
          transportMethod: rescheduleType === "Outstation" ? rescheduleTransport.trim() : undefined,
          rescheduleReason: actionReason.trim()
        }));
        message.success("Delivery rescheduled. Review the updated delivery plan before release.");
      }
      setSecondaryAction(undefined);
      await refreshSelected(selected.id);
    } catch (error) {
      message.error(humanizeApiError(error, "The delivery action could not be completed."));
    } finally {
      setSaving(false);
    }
  };

  const menuItems = (item: DeliveryWorkboardItem): MenuProps["items"] => item.terminal ? [] : [
    { key: "reschedule", label: "Reschedule / 更改日期", onClick: () => openSecondaryAction("reschedule", item) },
    { type: "divider" as const },
    { key: "cancel", danger: true, label: "Cancel delivery / 取消交车", onClick: () => openSecondaryAction("cancel", item) }
  ];

  const columns: ColumnsType<DeliveryWorkboardItem> = [
    {
      title: "Car / 车辆",
      width: 190,
      render: (_, item) => (
        <Space direction="vertical" size={0}>
          <Typography.Text strong>{item.plateNumber}</Typography.Text>
          <Typography.Text type="secondary">{item.vehicleLabel}</Typography.Text>
        </Space>
      )
    },
    {
      title: "Customer / PIC",
      width: 220,
      render: (_, item) => (
        <Space direction="vertical" size={0}>
          <Typography.Text>{item.customerName}</Typography.Text>
          <Typography.Text type="secondary">PIC: {item.picName || "Not assigned"}</Typography.Text>
        </Space>
      )
    },
    {
      title: "Final selling price / 最终成交价",
      width: 170,
      render: (_, item) => item.finalSellingPrice == null
        ? <Typography.Text type="secondary">Loan not recorded / 未记录</Typography.Text>
        : <Typography.Text>RM {item.finalSellingPrice.toLocaleString(undefined, { minimumFractionDigits: 2 })}</Typography.Text>
    },
    {
      title: "Delivery / 交车",
      dataIndex: "scheduledDate",
      sorter: (a, b, order) => compareRecordDates(`${a.scheduledDate}T${a.scheduledTime || "00:00"}`, `${b.scheduledDate}T${b.scheduledTime || "00:00"}`, order ?? "ascend"),
      width: 190,
      render: (_, item) => (
        <Space direction="vertical" size={0}>
          <Typography.Text>{formatScheduledDateTime(item.scheduledDate, item.scheduledTime)}</Typography.Text>
          <Typography.Text type="secondary" title={item.deliveryAddress}>{item.deliveryType === "Outstation" ? `Outstation · ${shortDestination(item.deliveryAddress)}` : "Showroom / 展厅"}</Typography.Text>
        </Space>
      )
    },
    {
      title: "Stage / 阶段",
      width: 165,
      render: (_, item) => <Tag color={stageMeta[item.stage].color}>{stageMeta[item.stage].shortLabel}</Tag>
    },
    {
      title: "Next action / 下一步",
      fixed: "right",
      width: 260,
      render: (_, item) => (
        <Space direction="vertical" size={4} className="deliveryWorkboardAction">
          {item.blocker
            ? <Typography.Text type="danger">{item.blocker}</Typography.Text>
            : <Typography.Text>{item.nextAction}</Typography.Text>}
          <Space size={6} wrap>
            <Button size="small" type="primary" onClick={() => openDetails(item)}>{item.terminal ? "View" : "Continue"}</Button>
            {!item.terminal && <Dropdown menu={{ items: menuItems(item) }} trigger={["click"]}>
              <Button size="small" aria-label={`More actions for ${item.plateNumber}`} icon={<MoreOutlined />} />
            </Dropdown>}
          </Space>
        </Space>
      )
    }
  ];

  return (
    <Space direction="vertical" size={16} className="fullWidth deliveryWorkboardPage">
      <ProCard
        title="Delivery Workboard / 交车工作台"
        extra={<Button type="primary" disabled={eligibleVehicles.length === 0 || picOptions.length === 0} onClick={() => {
          createForm.resetFields();
          createForm.setFieldsValue({
            vehicleId: eligibleVehicles.length === 1 ? eligibleVehicles[0].id : undefined,
            picUserId: picOptions.length === 1 ? picOptions[0].id : undefined,
            deliveryType: "Standard"
          } as CreateDeliveryValues);
          setCreateOpen(true);
        }}>New delivery / 新交车</Button>}
      >
        <Typography.Paragraph type="secondary" className="deliveryWorkboardIntro">
          See every car, customer, PIC, stage, and next action in one place. Open a car only when you need to do the next step.
        </Typography.Paragraph>

        <div className="deliveryWorkboardStats" aria-label="Delivery queue filters">
          <button type="button" className={queueFilter === "ThisWeek" ? "isActive" : undefined} aria-pressed={queueFilter === "ThisWeek"} onClick={() => toggleQueueFilter("ThisWeek")}><strong>{thisWeekCount}</strong>This week</button>
          <button type="button" className={queueFilter === "NeedsAction" ? "isActive" : undefined} aria-pressed={queueFilter === "NeedsAction"} onClick={() => toggleQueueFilter("NeedsAction")}><strong>{needsActionCount}</strong>Needs action</button>
          <button type="button" className={queueFilter === "Ready" ? "isActive" : undefined} aria-pressed={queueFilter === "Ready"} onClick={() => toggleQueueFilter("Ready")}><strong>{readyCount}</strong>Ready</button>
          <button type="button" className={queueFilter === "Outstation" ? "isActive" : undefined} aria-pressed={queueFilter === "Outstation"} onClick={() => toggleQueueFilter("Outstation")}><strong>{outstationCount}</strong>Outstation</button>
        </div>

        {dashboardFocus?.vehicleId && <Alert
          type="info"
          showIcon
          message="Showing the delivery selected from Dashboard"
          action={<Button size="small" onClick={onClearDashboardFocus}>Clear focus</Button>}
        />}
        {requestedDeliveryUnavailable && <Alert
          type="info"
          showIcon
          message="Delivery record not found"
          description="This exact delivery link is no longer available. Choose a record from the current workboard."
        />}
        {loadError && <Alert type="error" showIcon message={loadError} action={<Button size="small" onClick={() => void reload()}>Try again</Button>} />}
        {eligibleVehicles.length === 0 && !loading && <Alert type="info" showIcon message="No cash sale or completed loan is ready for a new delivery." />}
        {picOptions.length === 0 && !loading && <Alert type="warning" showIcon message="No active Delivery PIC is available. Ask Admin to assign Delivery access." />}

        <div className="deliveryWorkboardToolbar pageFilterMobileOnly">
          <Input.Search
            allowClear
            value={keyword}
            placeholder="Search plate, customer or PIC"
            onChange={(event) => setKeyword(event.target.value)}
          />
          <Select<DeliveryWorkboardStage | "All">
            value={stageFilter}
            onChange={setStageFilter}
            options={[
              { value: "All", label: "All stages" },
              ...stageOrder.map((value) => ({ value, label: stageMeta[value].shortLabel }))
            ]}
          />
          <Select<string | "All">
            showSearch
            optionFilterProp="label"
            value={picFilter}
            onChange={setPicFilter}
            options={[{ value: "All", label: "All PICs" }, ...picOptions.map((pic) => ({ value: pic.id, label: pic.displayName }))]}
          />
        </div>

        {loading ? <Skeleton active paragraph={{ rows: 6 }} /> : <>
          <div className="deliveryWorkboardMobileList">
            {filteredItems.length === 0 && <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No deliveries match these filters." />}
            {mobileItems.map((item) => (
              <article className="deliveryWorkboardMobileCard" key={item.id}>
                <div className="deliveryWorkboardMobileHeader">
                  <div>
                    <Typography.Title level={5}>{item.plateNumber}</Typography.Title>
                    <Typography.Text type="secondary">{item.vehicleLabel}</Typography.Text>
                  </div>
                  <Tag color={stageMeta[item.stage].color}>{stageMeta[item.stage].shortLabel}</Tag>
                </div>
                <dl>
                  <div><dt>Customer</dt><dd>{item.customerName}</dd></div>
                  <div><dt>PIC</dt><dd>{item.picName || "Not assigned"}</dd></div>
                  <div><dt>Final price</dt><dd>{item.finalSellingPrice == null ? "Loan not recorded" : `RM ${item.finalSellingPrice.toLocaleString(undefined, { minimumFractionDigits: 2 })}`}</dd></div>
                  <div><dt>Delivery</dt><dd>{formatScheduledDateTime(item.scheduledDate, item.scheduledTime)}</dd></div>
                  <div><dt>Type</dt><dd>{item.deliveryType === "Outstation" ? `Outstation · ${shortDestination(item.deliveryAddress)}` : "Showroom"}</dd></div>
                </dl>
                <div className="deliveryWorkboardMobileNext">
                  {item.blocker
                    ? <Typography.Text type="danger">{item.blocker}</Typography.Text>
                    : <Typography.Text>{item.nextAction}</Typography.Text>}
                  <Space size={6}>
                    <Button type="primary" onClick={() => openDetails(item)}>{item.terminal ? "View" : "Continue"}</Button>
                    {!item.terminal && <Dropdown menu={{ items: menuItems(item) }} trigger={["click"]}><Button aria-label="More actions" icon={<MoreOutlined />} /></Dropdown>}
                  </Space>
                </div>
              </article>
            ))}
            {filteredItems.length > 0 && <Pagination
              current={clampedMobilePage}
              pageSize={pageSize}
              total={filteredItems.length}
              showSizeChanger
              pageSizeOptions={[10, 20, 30]}
              onChange={(nextPage, nextPageSize) => {
                setMobilePage(nextPageSize === pageSize ? nextPage : 1);
                setDesktopPage(1);
                setPageSize(nextPageSize);
              }}
            />}
          </div>
          <OperationsProTable
            className="deliveryWorkboardTable nativeSearchDesktopOnly"
            rowKey="id"
            size="small"
            columns={columns}
            dataSource={filteredItems}
            nativeSearch={{
              fields: [
                { name: "plate", label: "Plate" },
                { name: "customer", label: "Customer" },
                { name: "pic", label: "PIC", options: picOptions.map((pic) => ({ value: pic.id, label: pic.displayName })) },
                { name: "schedule", label: "Schedule" },
                { name: "stage", label: "Stage", options: Object.entries(stageMeta).map(([value, meta]) => ({ value, label: meta.shortLabel })) }
              ],
              values: {
                pic: picFilter === "All" ? undefined : picFilter,
                stage: stageFilter === "All" ? undefined : stageFilter
              },
              onSubmit: (values) => {
                setKeyword(operationsKeywordFromFields(values, ["plate", "customer", "schedule"]));
                setPicFilter((values.pic as string | undefined) ?? "All");
                setStageFilter((values.stage as DeliveryWorkboardStage | undefined) ?? "All");
                setMobilePage(1);
              },
              onReset: () => {
                setKeyword("");
                setPicFilter("All");
                setStageFilter("All");
                setMobilePage(1);
              }
            }}
            pagination={{
              current: desktopPage,
              pageSize,
              showSizeChanger: true,
              pageSizeOptions: [10, 20, 30],
              onChange: (nextPage, nextPageSize) => {
                setDesktopPage(nextPageSize === pageSize ? nextPage : 1);
                setMobilePage(1);
                setPageSize(nextPageSize);
              },
              onShowSizeChange: (_, nextPageSize) => {
                setDesktopPage(1);
                setMobilePage(1);
                setPageSize(nextPageSize);
              }
            }}
            scroll={{ x: 1040 }}
            locale={{ emptyText: "No deliveries match these filters." }}
          />
        </>}
      </ProCard>

      <CreateDeliveryModal
        open={createOpen}
        form={createForm}
        deliveryType={createDeliveryType}
        vehicles={eligibleVehicles}
        picOptions={picOptions}
        saving={saving}
        onCancel={() => setCreateOpen(false)}
        onCreate={async (values) => {
          const vehicle = eligibleVehicles.find((item) => item.id === values.vehicleId);
          const pic = picOptions.find((item) => item.id === values.picUserId);
          if (!vehicle?.customerId || !pic) {
            message.warning("Choose a buyer-confirmed car and an active delivery PIC.");
            return;
          }
          const id = globalThis.crypto?.randomUUID?.() ?? `delivery-${Date.now()}`;
          const delivery: DeliverySchedule = {
            id,
            vehicleId: vehicle.id,
            customerId: vehicle.customerId,
            picUserId: pic.id,
            pic: pic.displayName,
            status: "BookingInspection",
            deliveryType: values.deliveryType,
            scheduledDate: values.scheduledDate,
            scheduledTime: values.scheduledTime,
            deliveryAddress: values.deliveryAddress?.trim() || undefined,
            transportMethod: values.transportMethod?.trim() || undefined,
            polishDone: false,
            tintedDone: false,
            washDone: false,
            documentsPrepared: false,
            inspectionDone: false,
            notificationSent: false,
            twoDayNoticeSent: false,
            insuranceHandled: false,
            insuranceCompany: undefined,
            insurancePrice: undefined,
            insuranceSumInsured: undefined,
            roadTaxHandled: false,
            roadTaxPaidViaEAuto: undefined,
            windscreenInsuranceHandled: false,
            handoverPhotoCaptured: false,
            signedHandoverReceived: false,
            customerAcknowledged: false,
            finalChecklistConfirmed: false
          };
          setSaving(true);
          try {
            await createDelivery(delivery);
            message.success("Delivery scheduled");
            setCreateOpen(false);
            await reload();
          } catch (error) {
            message.error(humanizeApiError(error, "Delivery could not be scheduled."));
          } finally {
            setSaving(false);
          }
        }}
      />

      <BusinessDialog mask={{ closable: false }}
        rootClassName="deliveryWorkboardDrawer"
        width={dialogWidths.formWide}
        open={Boolean(selected)}
        onClose={() => setSelectedId(undefined)}
        title={selected ? `${selected.plateNumber} · ${stageMeta[selected.stage].label}` : "Delivery"}
        extra={selected && <Space>
          <Button icon={<UserOutlined />} disabled={!hasLockedDeliveryBuyer(selected.customerId)} onClick={() => hasLockedDeliveryBuyer(selected.customerId) && onOpenCustomer(selected.customerId!)}>Customer</Button>
          {!selected.terminal && <Dropdown menu={{ items: menuItems(selected) }} trigger={["click"]}><Button icon={<MoreOutlined />}>More</Button></Dropdown>}
        </Space>}
      >
        {selected && <DeliveryDrawerContent
          item={selected}
          picOptions={picOptions}
          activity={activity}
          activityLoading={activityLoading}
          saving={saving}
          buyerCorrectionAvailable={canCorrectDeliveryBuyer(selected, vehicles, canCorrectBuyer)}
          onSave={(patch, successMessage) => saveProgress(selected, patch, successMessage)}
          onUpload={(file, category) => uploadEvidence(selected, file, category)}
          onRelease={() => confirmRelease(selected)}
          onRequestInvoice={() => openSecondaryAction("invoice", selected)}
          onCorrectBuyer={() => openSecondaryAction("buyer", selected)}
        />}
      </BusinessDialog>

      <Modal width={dialogWidths.form} centered mask={{ closable: false }}
        open={Boolean(secondaryAction)}
        title={secondaryAction === "cancel" ? "Cancel delivery?" : secondaryAction === "invoice" ? "Request Sales Invoice Update" : secondaryAction === "buyer" ? "Lock confirmed buyer?" : "Reschedule delivery"}
        okText={secondaryAction === "cancel" ? "Cancel delivery" : secondaryAction === "invoice" ? "Send to Finance" : secondaryAction === "buyer" ? "Confirm buyer lock" : "Save new schedule"}
        okButtonProps={{ danger: secondaryAction === "cancel", loading: saving }}
        onCancel={() => setSecondaryAction(undefined)}
        onOk={() => void runSecondaryAction()}
      >
        {secondaryAction === "cancel" && <Alert type="warning" showIcon message="This closes the delivery record. Start a new delivery if the sale continues later." />}
        {secondaryAction === "invoice" && <Alert type="info" showIcon message="Finance will update the existing Sales Invoice" description="Tell Finance what must change. Delivery staff cannot edit invoice details or create a separate invoice." />}
        {secondaryAction === "buyer" && <Alert type="warning" showIcon message="This locks delivery to the confirmed buyer already linked on the vehicle. It does not change or select a different customer." />}
        {secondaryAction === "reschedule" && <div className="deliveryActionDateGrid">
          <label><span>New date</span><DatePicker format="YYYY-MM-DD" value={deliveryDatePickerValue(rescheduleDate)} onChange={(value) => setRescheduleDate(deliveryDateString(value))} /></label>
          <label><span>Time</span><TimePicker format="HH:mm" value={deliveryTimePickerValue(rescheduleTime)} onChange={(value) => setRescheduleTime(deliveryTimeString(value))} /></label>
          <label><span>Location</span><Select value={rescheduleType} onChange={setRescheduleType} options={[{ value: "Standard", label: "Showroom / 展厅" }, { value: "Outstation", label: "Outstation / 外坡" }]} /></label>
          {rescheduleType === "Outstation" && <>
            <label><span>Delivery address</span><Input value={rescheduleAddress} onChange={(event) => setRescheduleAddress(event.target.value)} /></label>
            <label><span>Transport</span><Input value={rescheduleTransport} onChange={(event) => setRescheduleTransport(event.target.value)} /></label>
          </>}
        </div>}
        <label className="deliveryActionReason">
          <span>{secondaryAction === "invoice" ? "Sales Invoice update reason" : secondaryAction === "buyer" ? "Why is this correction needed?" : "Reason"}</span>
          <Input.TextArea rows={3} value={actionReason} onChange={(event) => setActionReason(event.target.value)} placeholder="Add a short, clear reason" />
        </label>
      </Modal>
    </Space>
  );
}

function CreateDeliveryModal({
  open,
  form,
  deliveryType,
  vehicles,
  picOptions,
  saving,
  onCancel,
  onCreate
}: {
  open: boolean;
  form: ReturnType<typeof Form.useForm<CreateDeliveryValues>>[0];
  deliveryType?: CreateDeliveryValues["deliveryType"];
  vehicles: VehicleLookup[];
  picOptions: DeliveryPicOption[];
  saving: boolean;
  onCancel: () => void;
  onCreate: (values: CreateDeliveryValues) => Promise<void>;
}) {
  return (
    <Modal width={dialogWidths.form} centered mask={{ closable: false }}
      open={open}
      title={<>New delivery / 新交车<FieldHelp label="Delivery planning guidance">Start with the people, time, and place. The workboard will guide the remaining steps.</FieldHelp></>}
      okText="Schedule delivery"
      okButtonProps={{ loading: saving }}
      onCancel={onCancel}
      onOk={() => form.submit()}
    >

      <Form form={form} layout="vertical" onFinish={(values) => void onCreate(values)}>
        <Form.Item name="vehicleId" label="Car / 车辆" rules={[{ required: true, message: "Choose a car." }]}>
          <Select showSearch optionFilterProp="label" options={vehicles.map((vehicle) => ({ value: vehicle.id, label: `${vehicle.plateNumber} · ${vehicle.make} ${vehicle.model}` }))} />
        </Form.Item>
        <Form.Item name="picUserId" label="PIC / 负责人" rules={[{ required: true, message: "Choose a delivery PIC." }]}>
          <Select showSearch optionFilterProp="label" options={picOptions.map((pic) => ({ value: pic.id, label: pic.displayName }))} />
        </Form.Item>
        <div className="deliveryCreateGrid">
          <Form.Item name="scheduledDate" label="Delivery date / 交车日期" rules={[{ required: true, message: "Choose a date." }]} getValueProps={(value?: string) => ({ value: deliveryDatePickerValue(value) })} normalize={deliveryDateString}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
          <Form.Item name="scheduledTime" label="Time / 时间" rules={[{ required: true, message: "Choose a time." }]} getValueProps={(value?: string) => ({ value: deliveryTimePickerValue(value) })} normalize={deliveryTimeString}><TimePicker className="fullWidth" format="HH:mm" /></Form.Item>
        </div>
        <Form.Item name="deliveryType" label="Location / 地点" rules={[{ required: true }]}>
          <Select options={[{ value: "Standard", label: "Showroom / 展厅" }, { value: "Outstation", label: "Outstation / 外坡" }]} />
        </Form.Item>
        {deliveryType === "Outstation" && <>
          <Form.Item name="deliveryAddress" label="Delivery address / 地址" rules={[{ required: true, message: "Add the outstation address." }]}><Input /></Form.Item>
          <Form.Item name="transportMethod" label="Transport / 运输" rules={[{ required: true, message: "Add the transport arrangement." }]}><Input placeholder="Driver, runner or transporter" /></Form.Item>
        </>}
      </Form>
    </Modal>
  );
}

function loanMoney(amount?: number | null) {
  return amount == null ? "Not recorded / 未记录" : `RM ${amount.toLocaleString("en-MY", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
}

export function DeliveryDrawerContent({
  item,
  picOptions,
  activity,
  activityLoading,
  saving,
  buyerCorrectionAvailable = false,
  onSave,
  onUpload,
  onRelease,
  onRequestInvoice,
  onCorrectBuyer
}: {
  item: DeliveryWorkboardItem;
  picOptions: DeliveryPicOption[];
  activity: DeliveryActivity[];
  activityLoading: boolean;
  saving: boolean;
  buyerCorrectionAvailable?: boolean;
  onSave: (patch: Partial<DeliverySchedule>, successMessage?: string) => Promise<void>;
  onUpload: (file: File, category: DocumentCategory) => Promise<void>;
  onRelease: () => void;
  onRequestInvoice: () => void;
  onCorrectBuyer?: () => void;
}) {
  const completed = completedDeliveryStages(item.stage);
  const completedItems = completed.map((stage) => ({
    key: stage,
    label: <Space><CheckCircleOutlined className="deliveryStageCompleteIcon" />{stageMeta[stage].label}</Space>,
    children: item.terminal || stage === "ClearDocuments" ? <Space direction="vertical" className="fullWidth">
      {stage === "ClearDocuments" ? <DocumentChecksSavedSummary item={item} /> : <StageSummary item={item} stage={stage} />}
      {!item.terminal && stage === "ClearDocuments" && <Collapse ghost items={[{ key: "edit-document-checks", label: "Edit document checks / 编辑文件确认", children: <CurrentStageForm item={{ ...item, stage }} picOptions={picOptions} saving={saving} onSave={onSave} onUpload={onUpload} onRelease={onRelease} onRequestInvoice={onRequestInvoice} /> }]} />}
    </Space> : (
      <CurrentStageForm
        item={{ ...item, stage }}
        picOptions={picOptions}
        saving={saving}
        onSave={onSave}
        onUpload={onUpload}
        onRelease={onRelease}
        onRequestInvoice={onRequestInvoice}
      />
    )
  }));

  return (
    <Space direction="vertical" size={16} className="fullWidth">
      <Descriptions size="small" column={{ xs: 1, sm: 2 }} bordered>
        <Descriptions.Item label="Car / 车辆">{item.plateNumber} · {item.vehicleLabel}</Descriptions.Item>
        <Descriptions.Item label="Customer / 客户">{item.customerName}</Descriptions.Item>
        <Descriptions.Item label="Final selling price / 最终成交价">{loanMoney(item.finalSellingPrice)}</Descriptions.Item>
        <Descriptions.Item label="Final loan amount / 最终贷款额">{loanMoney(item.loanAmount)}</Descriptions.Item>
        <Descriptions.Item label="Deposit / 定金">{loanMoney(item.depositAmount)}</Descriptions.Item>
        <Descriptions.Item label="Trade-in allowance / 旧车抵扣金额">{loanMoney(item.contraAmount)}</Descriptions.Item>
        <Descriptions.Item label="Trade-in plate / 旧车车牌">{item.tradeInPlateNumber || "Not recorded / 未记录"}</Descriptions.Item>
        <Descriptions.Item label="PIC / 负责人">{item.picName || "Not assigned"}</Descriptions.Item>
        <Descriptions.Item label="Delivery / 交车">{formatScheduledDateTime(item.scheduledDate, item.scheduledTime)}</Descriptions.Item>
        <Descriptions.Item label="Location / 地点">{item.deliveryType === "Outstation" ? "Outstation / 外坡" : "Showroom / 展厅"}</Descriptions.Item>
        {item.deliveryType === "Outstation" && <Descriptions.Item label="Address / 地址">{item.deliveryAddress || "Not provided"}</Descriptions.Item>}
        {item.deliveryType === "Outstation" && <Descriptions.Item label="Transport / 运输">{item.transportMethod || "Not provided"}</Descriptions.Item>}
      </Descriptions>

      {item.blocker && !item.terminal && <Alert
        type="warning"
        showIcon
        message="What is blocking release"
        description={item.blocker}
        action={buyerCorrectionAvailable && onCorrectBuyer ? <Button size="small" onClick={onCorrectBuyer}>Lock confirmed buyer</Button> : undefined}
      />}
      {completedItems.length > 0 && <Collapse ghost items={completedItems} />}

      {item.terminal ? <Alert
        type={item.stage === "Completed" ? "success" : "info"}
        showIcon
        message={stageMeta[item.stage].label}
        description={item.stage === "Completed"
          ? "This vehicle has been handed over. The delivery record is read-only."
          : `This delivery was cancelled${item.cancellationReason ? `: ${item.cancellationReason}` : ""}. The record is read-only.`}
      /> : <section className="deliveryCurrentStage" aria-label={`Current stage: ${stageMeta[item.stage].label}`}>
        <div className="deliveryCurrentStageHeader">
          <div>
            <Typography.Text className="moduleEyebrow">Current stage / 当前阶段</Typography.Text>
            <Typography.Title level={4}>{stageMeta[item.stage].label}</Typography.Title>
          </div>
        </div>
        <CurrentStageForm item={item} picOptions={picOptions} saving={saving} onSave={onSave} onUpload={onUpload} onRelease={onRelease} onRequestInvoice={onRequestInvoice} />
      </section>}

      <section className="deliveryActivityPanel">
        <Typography.Title level={5}>Activity / 记录</Typography.Title>
        {activityLoading ? <Skeleton active paragraph={{ rows: 3 }} /> : activity.length === 0 ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No activity recorded yet." /> : <Timeline
          items={activity.map((entry) => ({
            dot: <ClockCircleOutlined />,
            children: <div><Typography.Text strong>{entry.summary}</Typography.Text><br /><Typography.Text type="secondary">{entry.actorName} · {String(entry.createdAt).replace("T", " ").slice(0, 16)}</Typography.Text></div>
          }))}
        />}
      </section>
    </Space>
  );
}

export function CurrentStageForm({
  item,
  picOptions,
  saving,
  onSave,
  onUpload,
  onRelease,
  onRequestInvoice
}: {
  item: DeliveryWorkboardItem;
  picOptions: DeliveryPicOption[];
  saving: boolean;
  onSave: (patch: Partial<DeliverySchedule>, successMessage?: string) => Promise<void>;
  onUpload: (file: File, category: DocumentCategory) => Promise<void>;
  onRelease: () => void;
  onRequestInvoice: () => void;
}) {
  const roadTaxExpiryEditing = useRef({ deliveryId: item.id, manual: Boolean(item.roadTaxExpiryDate && item.roadTaxExpiryDate !== item.insuranceExpiryDate) });
  if (roadTaxExpiryEditing.current.deliveryId !== item.id) {
    roadTaxExpiryEditing.current = { deliveryId: item.id, manual: Boolean(item.roadTaxExpiryDate && item.roadTaxExpiryDate !== item.insuranceExpiryDate) };
  }
  if (item.stage === "PlanDelivery") {
    return <Form
      key={`${item.id}-plan`}
      layout="vertical"
      initialValues={item}
      onFinish={(values) => void onSave(values, "Delivery plan saved")}
    >
      <Form.Item name="picUserId" label="PIC / 负责人" rules={[{ required: true, message: "Choose a delivery PIC." }]}>
        <Select showSearch optionFilterProp="label" options={picOptions.map((pic) => ({ value: pic.id, label: pic.displayName }))} />
      </Form.Item>
      <div className="deliveryCreateGrid">
        <Form.Item name="scheduledDate" label="Delivery date / 交车日期" rules={[{ required: true, message: "Choose a date." }]} getValueProps={(value?: string) => ({ value: deliveryDatePickerValue(value) })} normalize={deliveryDateString}><DatePicker className="fullWidth" format="YYYY-MM-DD" /></Form.Item>
        <Form.Item name="scheduledTime" label="Time / 时间" rules={[{ required: true, message: "Choose a time." }]} getValueProps={(value?: string) => ({ value: deliveryTimePickerValue(value) })} normalize={deliveryTimeString}><TimePicker className="fullWidth" format="HH:mm" /></Form.Item>
      </div>
      <Form.Item name="deliveryType" label="Location / 地点" rules={[{ required: true }]}>
        <Select options={[{ value: "Standard", label: "Showroom / 展厅" }, { value: "Outstation", label: "Outstation / 外坡" }]} />
      </Form.Item>
      <Form.Item name="deliveryAddress" label="Delivery address / 地址"><Input /></Form.Item>
      <Form.Item name="transportMethod" label="Transport / 运输"><Input placeholder="Driver, runner or transporter" /></Form.Item>
      <Button type="primary" htmlType="submit" loading={saving}>Save delivery plan / 保存交车安排</Button>
    </Form>;
  }

  if (item.stage === "PrepareCar") {
    return <Form
      key={`${item.id}-prepare`}
      layout="vertical"
      initialValues={item}
      onFinish={(values) => void onSave(values, "Delivery document checks saved")}
    >
      <Typography.Text strong>Vehicle preparation / 车辆准备<FieldHelp label="Inspection and preparation guidance">Inspection and vehicle preparation are managed outside Delivery / 验车及车辆准备由其他模块负责<br />Open Inspection for inspection records and files. Delivery no longer duplicates those uploads or checklist steps.</FieldHelp></Typography.Text>
      <Button type="primary" htmlType="submit" loading={saving}>Save delivery document checks / 保存交车文件确认</Button>
    </Form>;
  }

  if (item.stage === "ClearDocuments") {
    return <Form
      key={`${item.id}-documents`}
      layout="vertical"
      initialValues={{ ...item, roadTaxPaidViaEAuto: item.roadTaxPaidViaEAuto === true }}
      onFinish={(values) => void onSave(values, "Document checks saved")}
    >
      <div className="deliveryEvidenceGrid">
        {(["Voc", "DeliveryDocument", "Policy"] as DocumentCategory[]).map((category) => (
          <EvidenceUpload
            key={category}
            item={item}
            category={category}
            saving={saving}
            onUpload={onUpload}
            allowAdditional={category === "Policy"}
          />
        ))}
      </div>
      <div className="deliveryStageFormGrid">
        <Form.Item name="insuranceCompany" label="Insurance company / 保险公司"><AutoComplete options={insuranceCompanies.map(value => ({ value }))} filterOption={(input, option) => String(option?.value).toLowerCase().includes(input.toLowerCase())} placeholder="Select or enter insurer / 选择或填写保险公司" /></Form.Item>
        <Form.Item name="insurancePrice" label="Insurance price / 保费"><InputNumber className="fullWidth" min={0} precision={2} /></Form.Item>
        <Form.Item name="insuranceSumInsured" label="Sum insured / 投保金额"><InputNumber className="fullWidth" min={0} precision={2} /></Form.Item>
        <Form.Item name="insurancePolicyReference" label="Policy reference / 保单编号"><Input placeholder="Policy required; endorsement or credit note optional." /></Form.Item>
        <Form.Item noStyle shouldUpdate>
          {({ setFieldValue }) => <Form.Item name="insuranceExpiryDate" label="Insurance expiry / 保险到期日" getValueProps={(value?: string) => ({ value: deliveryDatePickerValue(value) })} normalize={deliveryDateString}><DatePicker className="fullWidth" format="YYYY-MM-DD" onChange={(value) => {
            if (value?.isValid() && !roadTaxExpiryEditing.current.manual) setFieldValue("roadTaxExpiryDate", deliveryDateString(value));
          }} /></Form.Item>}
        </Form.Item>
      </div>
      <section className="deliveryRoadTaxSection" aria-label="Road tax / 路税">
        <Typography.Title level={5}>Road tax / 路税</Typography.Title>
        <div className="deliveryCreateGrid">
          <Form.Item name="roadTaxPaidViaEAuto" label="Renewal method / 办理方式" tooltip={{ title: "eAuto renewal exempts only the JPJ receipt. For JPJ, upload a receipt for this delivery before confirming road tax. Existing files are kept when switching. / eAuto仅豁免JPJ收据；选择JPJ时须上传本次交车收据后确认路税。切换方式保留已有附件。", trigger: ["hover", "focus", "click"] }}>
            <Select options={[{ value: true, label: "eAuto / eAuto 更新" }, { value: false, label: "JPJ / JPJ 办理" }]} />
          </Form.Item>
          <Form.Item name="roadTaxExpiryDate" label="Road tax expiry / 路税到期日" tooltip={{ title: "Follows insurance expiry until manually changed. Existing different dates are kept. / 默认跟随保险到期日；手动修改后保留，旧案不同日期不覆盖。", trigger: ["hover", "focus", "click"] }} getValueProps={(value?: string) => ({ value: deliveryDatePickerValue(value) })} normalize={deliveryDateString}><DatePicker className="fullWidth" format="YYYY-MM-DD" onChange={() => { roadTaxExpiryEditing.current.manual = true; }} /></Form.Item>
        </div>
        <Form.Item noStyle shouldUpdate={(before, after) => before.roadTaxPaidViaEAuto !== after.roadTaxPaidViaEAuto}>
          {({ getFieldValue }) => <EvidenceUpload item={{ ...item, roadTaxPaidViaEAuto: getFieldValue("roadTaxPaidViaEAuto") === true }} category="RoadTaxReceipt" saving={saving} onUpload={onUpload} allowAdditional={false} label="JPJ receipt / JPJ 收据" />}
        </Form.Item>
      </section>
      <div className="deliveryEvidenceReviewIntro">
        <Typography.Text strong>Evidence reviewed and confirmed / 证据已审核确认<FieldHelp label="Evidence review guidance">Received means a file is on record. Open each file and confirm it is correct before checking the matching item below.</FieldHelp></Typography.Text>

      </div>
      <div className="deliveryCheckGrid">
        <Form.Item name="documentsPrepared" valuePropName="checked"><Checkbox>Delivery documents reviewed and confirmed / 交车文件已审核确认</Checkbox></Form.Item>
        <Form.Item name="insuranceHandled" valuePropName="checked"><Checkbox>Insurance evidence reviewed and confirmed / 保险文件已审核确认</Checkbox></Form.Item>
        <Form.Item name="roadTaxHandled" valuePropName="checked"><Checkbox>Road tax evidence reviewed and confirmed / 路税文件已审核确认</Checkbox></Form.Item>
      </div>
      <div className="deliveryFinanceGate">
        <Alert
          type={item.financeCleared ? "success" : "warning"}
          showIcon
          message={<>{item.financeCleared ? "Finance cleared / 财务已确认" : "Waiting for Finance / 等待财务"}<FieldHelp label="Finance clearance guidance">Delivery can see clearance only. Invoice amounts and payment details stay with Finance.</FieldHelp></>}
        />
        <Alert
          type={item.invoiceUpdateRequested ? "info" : "success"}
          showIcon
          message={<>{item.invoiceUpdateRequested ? "Sales Invoice update pending with Finance / 销售发票更新处理中" : "Sales Invoice is owned by Finance / 销售发票由财务负责"}{!item.invoiceUpdateRequested && <FieldHelp label="Sales Invoice update guidance">Delivery uses the existing Sales Invoice. Request an update only when its details need correction.</FieldHelp>}</>}
          description={item.invoiceUpdateRequested ? "Finance has received the request. Another request cannot be sent until Finance resolves it." : undefined}
          action={<Button disabled={item.invoiceUpdateRequested} onClick={onRequestInvoice}>{item.invoiceUpdateRequested ? "Request pending / 请求处理中" : "Request Sales Invoice Update / 要求更新销售发票"}</Button>}
        />
      </div>
      <Button type="primary" htmlType="submit" loading={saving}>Save document checks / 保存文件确认</Button>
    </Form>;
  }

  return <Form
    key={`${item.id}-handover`}
    layout="vertical"
    initialValues={item}
    onFinish={(values) => void onSave(values, "Handover checks saved")}
  >
    <div className="deliveryEvidenceGrid">
      <EvidenceUpload item={item} category="HandoverPhoto" saving={saving} onUpload={onUpload} />
      <EvidenceUpload item={item} category="SignedHandover" saving={saving} onUpload={onUpload} />
    </div>
    <div className="deliveryCheckGrid">
      <Form.Item name="customerAcknowledged" valuePropName="checked"><Checkbox>Customer acknowledged handover / 客户已确认交车</Checkbox></Form.Item>
      <Form.Item name="finalChecklistConfirmed" valuePropName="checked"><Checkbox>Final handover confirmation / 最终交车确认</Checkbox></Form.Item>
    </div>
    <div className="deliveryHandoverActions">
      <Alert
        type={item.financeCleared ? "success" : "warning"}
        showIcon
        message={item.financeCleared ? "Finance cleared / 财务已确认" : "Release blocked: waiting for Finance / 等待财务，暂不能交车"}
      />
      {item.canRelease ? <Button type="primary" onClick={onRelease} loading={saving}>Confirm vehicle release / 确认交车</Button> : <Button type="primary" htmlType="submit" loading={saving}>Save handover checks / 保存交车确认</Button>}
    </div>
  </Form>;
}

function EvidenceUpload({
  item,
  category,
  saving,
  onUpload,
  allowAdditional = true,
  label
}: {
  item: DeliveryWorkboardItem;
  category: DocumentCategory;
  saving: boolean;
  onUpload: (file: File, category: DocumentCategory) => Promise<void>;
  allowAdditional?: boolean;
  label?: string;
}) {
  const evidences = item.evidence.filter((entry) => entry.category === category && entry.isPresent);
  const roadTaxReceiptNotRequired = category === "RoadTaxReceipt" && item.roadTaxPaidViaEAuto === true;
  const [previewOpen, setPreviewOpen] = useState(false);
  const [previewEvidence, setPreviewEvidence] = useState<DeliveryEvidenceItem>();
  const [previewUrl, setPreviewUrl] = useState("");
  const [previewLoading, setPreviewLoading] = useState(false);
  const [previewError, setPreviewError] = useState("");
  useEffect(() => () => { if (previewUrl) URL.revokeObjectURL(previewUrl); }, [previewUrl]);
  const openPreview = async (entry: DeliveryEvidenceItem) => {
    if (!entry.documentId) return;
    setPreviewEvidence(entry);
    setPreviewOpen(true);
    setPreviewError("");
    if (documentPreviewKind(entry.mimeType ?? "") === "unsupported") return;
    setPreviewLoading(true);
    try {
      const nextUrl = URL.createObjectURL(await getVehicleDocumentContent(item.vehicleId, entry.documentId));
      setPreviewUrl((current) => { if (current) URL.revokeObjectURL(current); return nextUrl; });
    } catch (error) {
      setPreviewError(humanizeApiError(error, "Unable to load this document preview."));
    } finally {
      setPreviewLoading(false);
    }
  };
  const accept = category === "HandoverPhoto" ? "image/jpeg,image/png,image/webp" : "application/pdf,image/jpeg,image/png";
  return (
    <div className="deliveryEvidenceItem">
      <div>
        <Typography.Text strong>{label ?? evidenceLabels[category] ?? category}</Typography.Text>
        {roadTaxReceiptNotRequired && <Typography.Text type="secondary">eAuto: JPJ receipt not required / eAuto：无需 JPJ 收据</Typography.Text>}
        {evidences.length === 0 ? (!roadTaxReceiptNotRequired && <Typography.Text type="secondary">Not uploaded yet / 尚未上传</Typography.Text>) : evidences.map((entry, index) => <Space key={entry.documentId ?? `${category}-${index}`} direction="vertical" size={2} className="fullWidth">
          <Typography.Text type="secondary">{entry.fileName ?? "Document"}</Typography.Text>
          {entry.uploadedBy && <Typography.Text type="secondary">{entry.uploadedBy} · {String(entry.uploadedAt ?? "").replace("T", " ").slice(0, 16)}</Typography.Text>}
          <Space wrap>
            {entry.documentId && <><Button size="small" type="primary" icon={<EyeOutlined />} onClick={() => void openPreview(entry)}>Preview</Button><Button size="small" icon={<ExportOutlined />} href={vehicleDocumentContentUrl(item.vehicleId, entry.documentId)} target="_blank" rel="noreferrer">Download</Button></>}
          </Space>
        </Space>)}
      </div>
      <Space>
        <Tag color={evidences.length > 0 ? "green" : roadTaxReceiptNotRequired ? "default" : "orange"}>{evidences.length > 0 ? `${evidences.length} received` : roadTaxReceiptNotRequired ? "JPJ receipt exempt / JPJ 收据豁免" : "Needed"}</Tag>
        {(evidences.length === 0 || allowAdditional) && <Upload
          accept={accept}
          showUploadList={false}
          disabled={saving || item.terminal || roadTaxReceiptNotRequired}
          beforeUpload={(file) => {
            void onUpload(file as File, category);
            return Upload.LIST_IGNORE;
          }}
        >
          {!roadTaxReceiptNotRequired && <Button size="small" icon={<UploadOutlined />}>{evidences.length > 0 ? "Upload more" : "Upload"}</Button>}
        </Upload>}
      </Space>
      <DocumentPreviewDrawer open={previewOpen} title={`${evidenceLabels[category] ?? category} preview`} source={previewEvidence ? { fileName: previewEvidence.fileName ?? "Document", mimeType: previewEvidence.mimeType ?? "", url: previewUrl } : undefined} loading={previewLoading} error={previewError} onClose={() => setPreviewOpen(false)} footer={previewEvidence?.documentId ? <Button icon={<ExportOutlined />} href={vehicleDocumentContentUrl(item.vehicleId, previewEvidence.documentId)} target="_blank">Download original</Button> : undefined} />
    </div>
  );
}

function StageSummary({ item, stage }: { item: DeliveryWorkboardItem; stage: DeliveryWorkboardStage }) {
  if (stage === "PlanDelivery") {
    return <Typography.Text type="secondary">{formatScheduledDateTime(item.scheduledDate, item.scheduledTime)} · {item.deliveryType === "Outstation" ? "Outstation" : "Showroom"}</Typography.Text>;
  }
  if (stage === "PrepareCar") {
    return <Typography.Text type="secondary">Legacy preparation record retained for history; current Inspection and preparation work is managed in its own module.</Typography.Text>;
  }
  if (stage === "ClearDocuments") {
    return <Typography.Text type="secondary">Delivery documents, coverage, and Finance clearance checked.</Typography.Text>;
  }
  return <Typography.Text type="secondary">Handover evidence and final confirmation recorded.</Typography.Text>;
}

function DocumentChecksSavedSummary({ item }: { item: DeliveryWorkboardItem }) {
  const checks = [
    ["Delivery documents", item.documentsPrepared],
    ["Insurance evidence", item.insuranceHandled],
    ["Road tax evidence", item.roadTaxHandled]
  ] as const;
  return <Space direction="vertical" className="fullWidth">
    <Alert type="success" showIcon message="Document checks saved / 文件确认已保存" description={item.financeCleared ? "Finance clearance is complete. Continue with the current delivery step." : "Next: waiting for Finance clearance before vehicle release."} />
    <Descriptions size="small" column={{ xs: 1, sm: 2 }} bordered items={checks.map(([label, checked]) => ({ key: label, label, children: <Tag color={checked ? "green" : "orange"}>{checked ? "Confirmed" : "Not confirmed"}</Tag> }))} />
  </Space>;
}
