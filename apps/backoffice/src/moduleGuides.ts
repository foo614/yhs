import { publicHolidaySettingsLabel } from "./modules/settings/PublicHolidaySettings";
import type { AppRoutePath } from "./access";

export type ModuleGuideStep = Readonly<{
  title: string;
  description: string;
}>;

export type ModuleGuideSection = Readonly<{
  key: string;
  label: string;
  kind: "tab" | "section" | "detail-tab";
  audience: string;
  purpose: string;
  actions: readonly string[];
  requiredItems: readonly string[];
  completeWhen: string;
  handoff?: string;
  warnings: readonly string[];
}>;

export type ModuleGuideDefinition = Readonly<{
  path: AppRoutePath;
  title: string;
  roleLabel: string;
  summary: string;
  quickSteps: readonly ModuleGuideStep[];
  sections: readonly ModuleGuideSection[];
  completionReminder: string;
}>;

export type ModuleGuideStorage = Pick<Storage, "getItem" | "setItem">;

export const MODULE_GUIDE_TOUR_VERSION = "v2";

const dashboardGuide: ModuleGuideDefinition = {
  path: "/dashboard",
  title: "Dashboard / 管理层分析",
  roleLabel: "Admin overview / 管理层总览",
  summary: "See operational workload, overdue items, trends, and AI document accuracy across the business.",
  quickSteps: [
    {
      title: "Choose the reporting period / 选择日期范围",
      description: "Start with All time or choose a shorter period when you need to investigate a recent change."
    },
    {
      title: "Open urgent work / 处理待办",
      description: "Use priority actions and warning counts to open the responsible module and source record."
    },
    {
      title: "Read trends with the source / 对照来源记录",
      description: "Use charts to identify a pattern, then verify the vehicle, customer, payment, or workflow record before acting."
    }
  ],
  sections: [
    {
      key: "overview",
      label: "Operations dashboard / 运营看板",
      kind: "section",
      audience: "Admin",
      purpose: "Review current stock, loans, collection, settlement, purchase cost, repair cost, profit, and aging from one management view.",
      actions: ["Start with All time for the complete picture.", "Use a shorter range only to investigate sales, profit, lead, or refurbishment activity.", "Open the relevant metric and verify its source record."],
      requiredItems: ["All time, This month, Last month, Year to date, or a valid custom date range"],
      completeWhen: "The underlying operational record has been checked and the responsible follow-up is clear.",
      handoff: "Open Vehicles, Loans, Repairs, Leads, or the relevant Finance tab.",
      warnings: ["Stock, loan, collection, settlement, and aging are live totals; the date range scopes only sales, profit, lead, and refurbishment analytics."]
    },
    {
      key: "ai-document-processing",
      label: "AI document processing / AI 文件处理",
      kind: "section",
      audience: "Admin",
      purpose: "Monitor OCR usage, corrected-versus-unchanged accuracy, failures, and quota.",
      actions: ["Review failed scans and category activity.", "Ask the owning department to open the original OCR-assisted workflow.", "Have staff compare the suggested values with the document, correct differences, and save.", "Use corrected and unchanged totals to assess extraction accuracy."],
      requiredItems: ["Owning module and source document"],
      completeWhen: "The source workflow has been checked and saved, allowing the aggregate reviewed/corrected metrics to update.",
      handoff: "Return the document to the staff member responsible for its Vehicle, Repair, Delivery, or Finance workflow.",
      warnings: ["There is no accept or reject step here.", "The dashboard does not expose document images, filenames, identity data, or extracted text."]
    },
    {
      key: "priority-actions",
      label: "Priority actions / 优先处理事项",
      kind: "section",
      audience: "Admin",
      purpose: "Work through overdue, due-today, and due-soon operational reminders alongside department actions.",
      actions: ["Check the oldest items first.", "Review items dated today and Daily Spend items due soon.", "Use Open action to enter the owning workflow.", "Use All workflow reminders to review the complete reminder inbox."],
      requiredItems: ["Responsible source record and accountable owner"],
      completeWhen: "The source record is updated and no longer meets the reminder rule.",
      handoff: "Loans, Delivery, Finance Payments, Settlements, Daily Spend, Debt, Vouchers, or HR.",
      warnings: ["A department action may show the date it was opened or requested.", "Update the source record to clear its reminder."]
    },
    {
      key: "executive-intelligence",
      label: "Executive intelligence / 决策图表",
      kind: "section",
      audience: "Admin",
      purpose: "Review refurbishment cost, confirmed sales, lead volume, monthly profit, and lead follow-up trends.",
      actions: ["Identify an outlier or trend.", "Open Repairs, Vehicles, or Leads from the related action.", "Verify the source records before changing price, spend, or staff follow-up."],
      requiredItems: ["A source-backed trend or exception"],
      completeWhen: "A decision or follow-up owner is recorded against verified source data.",
      handoff: "Repairs, Vehicles, or Leads.",
      warnings: ["Lead volume and a lead outcome of Sold are not confirmed vehicle sales."]
    },
    {
      key: "vehicle-aging",
      label: "Vehicle aging / 库存车龄",
      kind: "section",
      audience: "Admin",
      purpose: "Find aging stock that needs price, publication, or clearance review.",
      actions: ["Open the aging bucket.", "Inspect the vehicle record, readiness, and economics.", "Record the chosen stock action in Vehicles."],
      requiredItems: ["Vehicle record and cost/price context"],
      completeWhen: "An accountable stock action is recorded in Vehicles.",
      handoff: "Vehicles / 收车库存",
      warnings: ["The aging chart itself does not change vehicle status or publication."]
    }
  ],
  completionReminder: "Dashboard totals are indicators. Confirm important decisions against the underlying operational record."
};

const vehicleGuide: ModuleGuideDefinition = {
  path: "/vehicles",
  title: "Vehicles / 收车库存",
  roleLabel: "Broker vehicle intake / 经纪收车",
  summary: "Create and maintain the vehicle, customer or owner, purchase details, photos, and readiness handoff.",
  quickSteps: [
    {
      title: "Search before creating / 新增前先搜索",
      description: "Search the registration plate, model, year, and status first so the intended stock record is selected."
    },
    {
      title: "Complete the intake record / 完成收车资料",
      description: "Enter vehicle details, link the correct customer or owner, record TIN and purchase invoice details, and upload supporting files."
    },
    {
      title: "Send the correct handoff / 正确交接",
      description: "Review readiness, then start the loan or next operational step from the linked vehicle record."
    }
  ],
  sections: [
    {
      key: "inventory-list",
      label: "Vehicle Inventory / 车辆库存",
      kind: "section",
      audience: "Broker; Admin also approves",
      purpose: "Find stock, read readiness, and choose the correct next action.",
      actions: ["Search plate, model, year, or status.", "Review approval, website, invoice, buyer, UCD, leads, and cost indicators.", "Open Details.", "Admin approves when the record is correct.", "Use Publish, Link Buyer, Start Loan, or Open Loan only when that action matches the sale."],
      requiredItems: ["Correct plate and vehicle record"],
      completeWhen: "Identity, owner, buyer, approval, and website visibility are correct for the current stage.",
      handoff: "Public listing, Repair, or Loan.",
      warnings: ["Chassis is not searchable and is not a uniqueness gate.", "Vehicle status is owned by server workflow rules.", "Public stock must be Approved, Visible, and Available.", "Sold is derived from reconciled payment, not typed here."]
    },
    {
      key: "create-vehicle-identity",
      label: "Create Vehicle: Vehicle / 新增车辆：车辆",
      kind: "section",
      audience: "Broker",
      purpose: "Capture the vehicle's core identity.",
      actions: ["Enter registration plate.", "Add chassis and engine number when available.", "Choose make and model.", "Enter year and review spelling."],
      requiredItems: ["Unique registration plate", "Make", "Model", "Year"],
      completeWhen: "The vehicle identity has been checked against its source evidence.",
      handoff: "Create Vehicle: Stock & pricing.",
      warnings: ["Chassis and engine number are currently optional."]
    },
    {
      key: "create-vehicle-stock",
      label: "Create Vehicle: Stock & pricing / 新增车辆：库存与价格",
      kind: "section",
      audience: "Broker",
      purpose: "Capture real acquisition cost, internal adjusted cost, selling price, and pickup information.",
      actions: ["Enter the real purchase price and, when needed, an internal modified purchase price used for margin and profit.", "Review contra, additional payment, refurbishment, commission, and outstation allowance.", "Add pickup date and reference when applicable."],
      requiredItems: ["Selling price greater than zero", "Non-negative monetary values"],
      completeWhen: "Prices, adjustments, and pickup details are reviewed.",
      handoff: "Create Vehicle: Buyer & publication.",
      warnings: ["These values affect operational margin; verify source figures before continuing."]
    },
    {
      key: "create-vehicle-publication",
      label: "Create Vehicle: Buyer & publication / 新增车辆：买家与发布",
      kind: "section",
      audience: "Broker",
      purpose: "Link the previous owner, optionally confirm a buyer, and prepare public listing content.",
      actions: ["Select the confirmed buyer only when known.", "Select or register the previous owner.", "Add website description and publication details."],
      requiredItems: ["Previous owner"],
      completeWhen: "The owner is correct and buyer/public copy are either confirmed or intentionally left incomplete.",
      handoff: "Create Vehicle: Review.",
      warnings: ["A new vehicle starts Available but hidden.", "Broker cannot self-approve the vehicle."]
    },
    {
      key: "create-vehicle-review",
      label: "Create Vehicle: Review / 新增车辆：核对",
      kind: "section",
      audience: "Broker",
      purpose: "Confirm the intake before creating the stock record.",
      actions: ["Review identity and prices.", "Confirm the previous owner.", "Confirm the intended buyer or deliberately leave the vehicle unassigned.", "Create the vehicle."],
      requiredItems: ["Reviewed vehicle, price, owner, and buyer decision"],
      completeWhen: "The intended stock record is created once with the correct ownership context.",
      handoff: "Vehicle Inventory.",
      warnings: ["Creation does not approve or publish the vehicle."]
    },
    {
      key: "details-overview",
      label: "Details: Overview / 详情：总览",
      kind: "detail-tab",
      audience: "Broker; Admin also approves",
      purpose: "Review the vehicle summary and intake checklist.",
      actions: ["Inspect Vehicle Summary.", "Review owner, invoice, documents, photos, OCR, approval, UCD, pickup, and lead checklist items.", "Open the relevant detail tab for every attention item."],
      requiredItems: ["Correct vehicle record"],
      completeWhen: "Every relevant attention item has been resolved or assigned.",
      handoff: "Vehicle details, Linked people & leads, or Documents & photos.",
      warnings: ["Most checklist items are operational guidance and are not hard server gates."]
    },
    {
      key: "details-vehicle",
      label: "Details: Vehicle details / 详情：车辆资料",
      kind: "detail-tab",
      audience: "Broker; Admin controls approval",
      purpose: "Correct vehicle, price, pickup, and public-listing data.",
      actions: ["Verify website visibility.", "Correct identity, prices, pickup, and public copy.", "Save the vehicle record."],
      requiredItems: ["Valid intake values"],
      completeWhen: "The saved record matches the source documents and intended publication state.",
      handoff: "Approval and website publication.",
      warnings: ["Users without the Admin role cannot change approval.", "Unapproved vehicles are forced hidden.", "Buyer changes can be locked by an active loan or Finance V2 record."]
    },
    {
      key: "details-people",
      label: "Details: Linked people & leads / 详情：关联人员与询盘",
      kind: "detail-tab",
      audience: "Broker",
      purpose: "Verify the confirmed buyer, previous owner, and related enquiries.",
      actions: ["Verify the Buyer card and open Customer 360 or edit/create the customer when needed.", "Verify the Previous Owner and edit/create the owner when needed.", "Review linked leads and confirm the canonical buyer."],
      requiredItems: ["Canonical buyer matching any active loan", "Correct previous owner"],
      completeWhen: "The correct people are linked and lead history is understood.",
      handoff: "Loan, Delivery, or Finance.",
      warnings: ["Multiple leads may exist, but there is only one confirmed buyer.", "Vehicle Record has no existing-customer selector; choose an existing buyer during intake/Start Loan or create and auto-link here."]
    },
    {
      key: "details-assets",
      label: "Details: Documents & photos / 详情：文件与照片",
      kind: "detail-tab",
      audience: "Broker; document access follows role policy",
      purpose: "Store documents under the correct owner/category and maintain website photos.",
      actions: ["Choose Documents or Website photos.", "For documents, choose Seller, Buyer, or Vehicle ownership and the correct category.", "Confirm the linked person, upload or scan, edit OCR differences, and apply only confirmed values.", "Recheck upload history and ownership."],
      requiredItems: ["Seller: Purchase Invoice, VOC, IC, AP Document", "Buyer: IC, Loan Document, Delivery Document, Policy", "Vehicle: Status Receipt, Road Tax Receipt, Repair Invoice"],
      completeWhen: "Files appear under the correct vehicle, ownership, category, and history.",
      handoff: "Loan, Delivery, or Repair evidence workflow.",
      warnings: ["A person must already be linked to the vehicle before a person-owned upload is accepted.", "OCR is an editable draft, not approval.", "Documents are limited to 10 MB and website photos to 5 MB."]
    },
    {
      key: "purchase-invoice",
      label: "Purchase Invoice / 收车发票",
      kind: "section",
      audience: "Broker enters; Finance confirms accounting",
      purpose: "Create a vehicle-linked, supplier-backed acquisition invoice with classified cost lines.",
      actions: ["Enter manually or scan and review OCR.", "Select vehicle and active supplier.", "Enter invoice number, date, and optional purchase date/reference.", "Add each classification, description, amount, and capitalisation choice.", "Confirm line total equals invoice total, then save."],
      requiredItems: ["Active supplier", "Unique invoice number", "Invoice date", "Amount greater than zero", "At least one classified line", "Line total equal to invoice total"],
      completeWhen: "A reviewed Draft purchase invoice is saved.",
      handoff: "Finance accounting confirmation.",
      warnings: ["Finance-confirmed purchase invoices are immutable.", "Tax code is mapped separately by Finance."]
    },
    {
      key: "vehicle-approval-publication",
      label: "Approval & website publication / 审批与网站发布",
      kind: "section",
      audience: "Admin approves; Broker prepares",
      purpose: "Separate operational approval from public website visibility.",
      actions: ["Admin reviews price and readiness.", "Approve the vehicle; it remains hidden.", "Publish only when the listing is ready."],
      requiredItems: ["Accurate vehicle and price data", "Approved status", "Available status for public listing"],
      completeWhen: "The vehicle is Approved, Visible, and Available when it should be public.",
      handoff: "Public vehicle website.",
      warnings: ["Approval and publication are separate actions."]
    },
    {
      key: "vehicle-loan-handoff",
      label: "Start Loan / 开始贷款",
      kind: "section",
      audience: "Broker",
      purpose: "Open the linked financing workflow for the confirmed buyer.",
      actions: ["Confirm the buyer.", "Review vehicle, status, and website state.", "Select Confirm & Start Loan."],
      requiredItems: ["Linked existing customer as confirmed buyer"],
      completeWhen: "A Pending loan is created or the existing active loan opens.",
      handoff: "Loan / 贷款",
      warnings: ["The vehicle becomes Loan Processing and private.", "An existing active loan opens instead of creating another."]
    }
  ],
  completionReminder: "Check identity, ownership, price, classification, and uploaded evidence before treating the intake as complete."
};

const repairGuide: ModuleGuideDefinition = {
  path: "/repairs",
  title: "Repair / 整备",
  roleLabel: "Repair operations / 整备作业",
  summary: "Control active suppliers, repair work, supplier invoices, supporting evidence, cost, and completion.",
  quickSteps: [
    {
      title: "Choose the supplier / 选择供应商",
      description: "Select the active supplier that issued the receipt. Use Supplier Master to add a missing supplier."
    },
    {
      title: "Attach the receipt / 上传收据",
      description: "Check the reference, date, registered plate and amount. Split the total across vehicles if the receipt covers more than one car."
    },
    {
      title: "Review the receipts / 核对收据",
      description: "Check the receipt totals and vehicle allocations before saving. Verify completed repair work separately in Repair Details."
    }
  ],
  sections: [
    {
      key: "supplier-master",
      label: "Supplier Master / 供应商资料",
      kind: "section",
      audience: "Repair operations",
      purpose: "Maintain a proper supplier identity before repair purchasing.",
      actions: ["Expand Suppliers & repair overview.", "Search before creating another supplier.", "Select New Supplier.", "Enter company, registration number, TIN, address, phone, contact, and optional AutoCount creditor code.", "Create the supplier; it is Active immediately."],
      requiredItems: ["Company", "Address", "Phone"],
      completeWhen: "The supplier is Active and available for new operational records.",
      handoff: "Set the supplier Inactive when it should no longer be selected; linked historical records remain available.",
      warnings: ["Only Active suppliers can be selected for new purchase, repair, supplier invoice, or delivery accounting records.", "Leave AutoCount creditor code blank when AutoCount should auto-create it."]
    },
    {
      key: "repair-list",
      label: "Supplier & Refurbishment / 供应商与整备",
      kind: "section",
      audience: "Repair; Admin also approves",
      purpose: "Review repair work, supplier invoices, checklist status, approval, and final cost.",
      actions: ["Review metrics and the repair list.", "Open Details for the correct task.", "Admin approves when the threshold requires it.", "Use Mark Done only after work, invoice, and final cost are verified."],
      requiredItems: ["Correct plate", "Repair task", "Actual cost"],
      completeWhen: "Checklist and evidence are complete and threshold approval is retained.",
      handoff: "Vehicle cost and Finance follow-up.",
      warnings: ["RM1,000 or more requires approval before checklist completion.", "Below RM1,000 is treated as final without Admin approval."]
    },
    {
      key: "create-repair-receipt",
      label: "New Repair / 新增整备",
      kind: "section",
      audience: "Repair",
      purpose: "Create repair allocations and supplier invoices from original receipts.",
      actions: ["Select the active supplier.", "Attach a PDF or photo.", "Check or enter the receipt number, receipt date, registered plate, and amount.", "Add a vehicle or receipt when needed.", "Review the batch total and save."],
      requiredItems: ["Active supplier", "Original receipt", "Receipt number and date", "Registered plates and allocated amounts"],
      completeWhen: "Each vehicle allocation is saved with its supplier invoice and a link to the original receipt.",
      handoff: "Repair Details.",
      warnings: ["Vehicle amounts must add up to the receipt total.", "Receipt references must be unique per supplier."]
    },
    {
      key: "repair-details-summary",
      label: "Repair Details / 整备详情",
      kind: "section",
      audience: "Repair; Admin also approves",
      purpose: "Verify the source task, amount, checklist, approval evidence, and instructions.",
      actions: ["Confirm plate, repair part, work description, and cost.", "Review checklist and approval actor/time.", "Admin approves when applicable."],
      requiredItems: ["Correct scope and final cost"],
      completeWhen: "The repair scope and cost are correct.",
      handoff: "Repair Record or Repair Documents.",
      warnings: ["Approval should follow review of the actual scope and amount."]
    },
    {
      key: "repair-record",
      label: "Repair Record / 整备资料",
      kind: "detail-tab",
      audience: "Repair",
      purpose: "Maintain the work record and completion checklist.",
      actions: ["Maintain vehicle, repair part, What To Do, cost, responsible person/workshop, start date, expected completion, and checklist.", "Save changes or confirm Mark Done when ready."],
      requiredItems: ["What To Do", "Non-negative cost", "Expected date not before start date"],
      completeWhen: "Actual work, cost, and checklist are complete.",
      handoff: "Repair receipts and completion.",
      warnings: ["Changing vehicle, part, work description, or cost resets approval."]
    },
    {
      key: "repair-documents",
      label: "Repair receipts / 维修收据",
      kind: "detail-tab",
      audience: "Repair",
      purpose: "Attach final supplier evidence, review OCR, and confirm receipt items.",
      actions: ["Upload the Repair Invoice.", "Review OCR plate, supplier, invoice, and amount.", "Correct every item description and amount.", "Apply confirmed values.", "Open the receipt to view the original, OCR history and amounts allocated to each plate."],
      requiredItems: ["Operationally final invoice", "Reviewed receipt-item descriptions and amounts"],
      completeWhen: "Final evidence and confirmed receipt items are retained against the repair.",
      handoff: "Vehicle final cost and Finance accounts-payable follow-up.",
      warnings: ["Missing Repair Invoice is not currently a server completion gate; staff must verify it manually before Mark Done."]
    },
    {
      key: "repair-approval-completion",
      label: "Approval & completion / 审批与完成",
      kind: "section",
      audience: "Admin approves; Repair completes",
      purpose: "Approve threshold repairs and close verified physical work.",
      actions: ["Admin reviews plate, scope, and cost.", "Approve the repair.", "Repair verifies physical work and final invoice.", "Select Mark Done and confirm."],
      requiredItems: ["Approval when cost is RM1,000 or more", "Completed work", "Final cost and invoice checked"],
      completeWhen: "The checklist is marked done with any required approval retained.",
      handoff: "Vehicle margin and Finance accounts payable.",
      warnings: ["Approver identity and time are server-derived.", "There is no visible Reject, Cancel, Reopen, or reversal workflow."]
    }
  ],
  completionReminder: "Do not complete a repair from an estimate alone; retain the final supplier evidence and actual amount."
};

const loanGuide: ModuleGuideDefinition = {
  path: "/loans",
  title: "Loan / 贷款",
  roleLabel: "Loan processing / 贷款处理",
  summary: "Follow each linked customer and vehicle through the supported status, required documents, LOU, and completion workflow.",
  quickSteps: [
    {
      title: "Open the linked application / 打开关联申请",
      description: "Start from the vehicle handoff where possible and confirm the selected customer and car plate."
    },
    {
      title: "Maintain status and documents / 更新状态与文件",
      description: "Maintain the supported loan status and LOU fields, follow the 2-day reminder, and upload every required document."
    },
    {
      title: "Complete the LOU handoff / 完成 LOU 交接",
      description: "Update LOU approval and completion only when the supported status, LOU fields, and required document evidence support it."
    }
  ],
  sections: [
    {
      key: "loan-list",
      label: "Loan Workflow / 贷款流程",
      kind: "section",
      audience: "Loan and Admin",
      purpose: "Find an application and review status, LOU, documents, and follow-up reminders.",
      actions: ["Filter by plate, customer, phone, status, or document completeness.", "Review the created date and the 2-day follow-up indicator.", "Open Details.", "Take a pending case before processing it, then use the displayed next action only after checking evidence."],
      requiredItems: ["Correct vehicle", "Correct confirmed customer"],
      completeWhen: "The current status and document state are understood and the next action is owned.",
      handoff: "Loan Details.",
      warnings: ["The current loan record has no bank, loan amount, application reference, cancellation, or reopen fields."]
    },
    {
      key: "loan-status-flow",
      label: "Status & LOU workflow / 状态与 LOU 流程",
      kind: "section",
      audience: "Loan and Admin",
      purpose: "Move the loan through supported states without bypassing LOU or document checks.",
      actions: ["Submit Draft to Pending.", "From Pending, complete the bank/LOU workflow or record a rejection with the bank or decision reason.", "From Approved, select Mark Done, review the buyer and required documents, then confirm completion.", "Treat Rejected and Done as review-only terminal states in the current UI."],
      requiredItems: ["Submitted date for active states", "Rejection reason for Rejected", "LOU Approved for Approved or Done", "LOU Done and all documents for Done"],
      completeWhen: "Status is valid and Done only after the LOU and document requirements are satisfied.",
      handoff: "Delivery and Finance.",
      warnings: ["The same Loan user can currently approve and complete; there is no independent checker.", "There is no reopen or cancel action in the UI."]
    },
    {
      key: "loan-details",
      label: "Loan Details / 贷款详情",
      kind: "section",
      audience: "Loan and Admin",
      purpose: "Verify the canonical customer/vehicle, status, Submitted date, LOU state, and missing documents.",
      actions: ["Sales submits the case and records the selling price, deposit and other customer deal details.", "The loan processor takes the case and keeps each bank’s LOU versions with its application.", "Review the bank, amount, rate, tenure and terms on the file agreed with the customer.", "The assigned loan processor or Boss Admin confirms that exact LOU as final when the deal details and required documents are complete."],
      requiredItems: ["Existing vehicle and customer", "Loan customer matching the vehicle's confirmed buyer"],
      completeWhen: "The record contains no customer, vehicle, status, date, or LOU contradiction.",
      handoff: "Loan Documents.",
      warnings: ["A different customer cannot replace the confirmed buyer while active workflow locks apply."]
    },
    {
      key: "loan-documents",
      label: "Loan Documents / 贷款文件",
      kind: "section",
      audience: "Loan uploads Loan Document; Broker supplies shared vehicle files; Admin may upload all",
      purpose: "Confirm a valid LOU or previously accepted original Loan document for the current loan while keeping edited copies separate.",
      actions: ["Review missing items.", "Preview the file and its assigned version before confirming upload.", "Use the existing same-loan LOU when present; do not upload a duplicate original Loan document.", "Request or review a Broker-provided original Loan document only when no valid LOU or accepted original exists.", "Upload optional edited Loan documents when needed.", "Preview or download uploaded evidence when checking it.", "Mark Done only when the API reports the evidence complete."],
      requiredItems: ["Valid LOU or at least one accepted original Loan document", "Optional edited Loan documents", "Every file linked to the same loan, vehicle, and current buyer"],
      completeWhen: "The API reports the Loan evidence Complete from a same-loan LOU or accepted original Loan document.",
      handoff: "Status Done, then Delivery and Finance.",
      warnings: ["Broker supplies original Loan documents; Loan role uploads edited copies and LOU; Admin can upload all.", "Inline preview supports PDF, JPEG, PNG, and WebP; other allowed upload types remain download-only.", "A file for another loan, buyer, or vehicle never satisfies this loan."]
    },
    {
      key: "manual-loan",
      label: "Manual Loan Record / 手动贷款记录",
      kind: "section",
      audience: "Admin exception only",
      purpose: "Capture or correct an exceptional legacy loan record.",
      actions: ["Select the exact vehicle and confirmed customer.", "Choose Draft, Pending, Approved, or Rejected.", "Enter Submitted date for active states and a reason for Rejected.", "Set LOU fields consistently.", "Create the record."],
      requiredItems: ["Consistent customer, vehicle, state, date, LOU values, and rejection reason when applicable"],
      completeWhen: "The exception record appears in the list with a valid state.",
      handoff: "Loan Workflow list.",
      warnings: ["Normal sales start from Vehicle Details.", "The API does not enforce one active loan for the same vehicle/customer.", "Manual creation cannot bypass Done document validation."]
    },
    {
      key: "loan-completion-handoff",
      label: "Completion & handoff / 完成与交接",
      kind: "section",
      audience: "Loan and Admin",
      purpose: "Confirm a financed sale is ready for downstream delivery and finance work.",
      actions: ["Confirm canonical buyer.", "Confirm Submitted date.", "Confirm LOU Approved and LOU Done.", "Confirm a valid same-loan LOU or an accepted original Loan document and review optional edited files.", "Set Done and notify Delivery/Finance."],
      requiredItems: ["Canonical buyer", "Submitted date", "LOU Approved", "LOU Done", "Valid LOU or accepted original Loan document"],
      completeWhen: "The loan is Done with every gate satisfied.",
      handoff: "Financed sale to Delivery and Finance; cash sale may skip Loan.",
      warnings: ["Done remains an active loan state and the vehicle stays Loan Processing/private until payment reconciliation derives Sold.", "Rejected and Done have no reopen action."]
    }
  ],
  completionReminder: "A loan is not Done while a required document or LOU step is still missing."
};

const deliveryGuide: ModuleGuideDefinition = {
  path: "/delivery",
  title: "Delivery / 出车",
  roleLabel: "Vehicle delivery / 车辆交付",
  summary: "Prepare insurance and road-tax accounting, schedule the handover, finish evidence checks, notify the customer, and release safely.",
  quickSteps: [
    {
      title: "Add accounting details / 添加会计资料",
      description: "Record insurance or road-tax provider, amount, invoice date, and the correct classification before Finance reviews it."
    },
    {
      title: "Prepare the delivery / 准备出车",
      description: "Schedule the vehicle, assign the PIC, complete coverage and inspection details, and upload the required documents."
    },
    {
      title: "Notify, check, then release / 通知、核对、放车",
      description: "Notify the customer, finish the final checklist, and release only when the screen shows that all gates are ready."
    }
  ],
  sections: [
    {
      key: "delivery-accounting",
      label: "Insurance & Road-tax Accounting / 保险与路税资料",
      kind: "section",
      audience: "Delivery enters; Finance confirms",
      purpose: "Record insurance and road-tax details for Finance review and AutoCount classification 006.",
      actions: ["Select the delivery/plate.", "Choose Insurance or Road tax classification 006.", "Enter provider, invoice date, policy/receipt/invoice reference, amount, and paid-on-behalf flag.", "Save as Draft for Finance review."],
      requiredItems: ["Delivery", "Type", "Provider", "Invoice date", "Amount greater than zero"],
      completeWhen: "The correct Draft is saved and Finance later confirms it.",
      handoff: "Finance > Payment Voucher for accounting review.",
      warnings: ["Delivery records the source facts; Finance confirms the accounting treatment.", "Finance-confirmed charges are immutable."]
    },
    {
      key: "delivery-workflow",
      label: "Delivery Workflow / 出车流程",
      kind: "section",
      audience: "Delivery",
      purpose: "Schedule a confirmed-buyer vehicle and move it through inspection, preparation, release, or cancellation.",
      actions: ["Search or filter the correct delivery.", "Create only after the vehicle has a confirmed buyer.", "Assign PIC, schedule, delivery type/address/transport, and inspection references.", "Progress Booking Inspection, Scheduled, Inspection, Preparing Documents, Car Preparation, and Ready for Release in order.", "Use Release only after readiness is complete, or Cancel with a reason."],
      requiredItems: ["Confirmed buyer", "PIC", "Scheduled date", "Outstation address and transport when applicable", "Cancellation reason when cancelled"],
      completeWhen: "The record reaches Released with every gate satisfied, or Cancelled with a reason.",
      handoff: "Finance close after successful release.",
      warnings: ["Released and Cancelled are terminal in the current flow.", "Do not skip staged evidence and readiness checks."]
    },
    {
      key: "delivery-record",
      label: "Delivery Record / 出车记录",
      kind: "detail-tab",
      audience: "Delivery",
      purpose: "Maintain schedule, PIC, transport, inspection, coverage references, expiry dates, and preparation state.",
      actions: ["Open Details for the correct plate.", "Verify buyer, PIC, schedule, address, and transport.", "Maintain inspection booking/report, insurance and road tax references and expiry dates.", "Record reschedule or rework reason when relevant.", "Save the updated record."],
      requiredItems: ["PIC", "Schedule date", "Inspection report reference when inspection is done", "Coverage expiry dates current on delivery date"],
      completeWhen: "The saved record reflects the current physical and document-preparation state.",
      handoff: "Delivery Documents and Final Checklist.",
      warnings: ["A handled checkbox is not enough when the matching reference or current expiry is required."]
    },
    {
      key: "delivery-documents",
      label: "Delivery Documents / 出车文件",
      kind: "detail-tab",
      audience: "Delivery",
      purpose: "Attach all release evidence to the correct vehicle and buyer.",
      actions: ["Open Delivery Documents.", "Upload each document under the correct category.", "Review upload history and ownership.", "Replace or correct the source upload when evidence is wrong."],
      requiredItems: ["Delivery Document", "Handover Photo", "Signed Handover", "Policy", "Road Tax Receipt"],
      completeWhen: "All five categories are present for the current delivery vehicle and buyer.",
      handoff: "Final Checklist and release readiness.",
      warnings: ["Uploads may be added during preparation, but all five are required before release.", "Correct the source upload; Customer 360 is read-only."]
    },
    {
      key: "final-checklist",
      label: "Final Checklist / 最终检查",
      kind: "detail-tab",
      audience: "Delivery",
      purpose: "Confirm inspection, preparation, notification, coverage, expiry, and handover evidence before release.",
      actions: ["Complete inspection and its report reference.", "Confirm documents prepared, polish, tint, and wash.", "Confirm insurance and road tax coverage with current expiry dates.", "Send the 2-day notice and customer notification.", "Confirm handover photo, signed handover, customer acknowledgement, and final checklist.", "Mark Ready, then Release with confirmation."],
      requiredItems: ["Inspection and report", "Documents prepared", "Polish, tint, and wash", "Insurance and road tax handled with current expiry", "2-day notice", "All five release documents", "Handover/customer/final confirmations"],
      completeWhen: "The readiness panel shows no blocking reason and the delivery is Released.",
      handoff: "Finance final close and Customer 360 history.",
      warnings: ["Do not bypass a blocked release.", "Opening or saving the checklist is not completion until the readiness and document gates pass."]
    }
  ],
  completionReminder: "Do not bypass a blocked release. Fix missing, expired, or inconsistent evidence in the source record first."
};

const inspectionGuide: ModuleGuideDefinition = {
  path: "/inspection",
  title: "Inspection / 验车",
  roleLabel: "Inspection operations / 验车作业",
  summary: "Book vehicle inspections, keep receipts and appointment confirmations with the correct plate, and close the record only after the completion report is uploaded.",
  quickSteps: [
    { title: "Create the booking / 开预约", description: "Select the vehicle and appointment details. Check Special inspection for YS Heng Auto and select its required type; leave unchecked for a regular Automotive booking without a type." },
    { title: "Upload the evidence / 上传文件", description: "After saving, use the file drawer's separate Upload buttons under Receipt and Appointment confirmation. Reopen it with View files on an existing booking; upload the completion report after the inspection." },
    { title: "Complete with expiry / 完成并跟到期日", description: "Mark the inspection completed only after its report is attached; the system keeps the four-month expiry for reminders." }
  ],
  sections: [
    {
      key: "inspection-booking",
      label: "Booking / 预约",
      kind: "section",
      audience: "Admin and Delivery",
      purpose: "Create one standalone inspection record with the exact plate, company, type, appointment, and receipt allocation.",
      actions: ["Select the correct plate.", "Check Special inspection for YS Heng Auto and choose 9001, 9002, 9003, 9004, or 9011.", "Leave Special inspection unchecked for YS Heng Automotive Sdn Bhd; no type is needed.", "Enter the appointment date and save; reference numbers may be added later in View files.", "In View files, enter the paperwork references, actual receipt date and amounts, and upload the receipt and appointment confirmation separately.", "For AutoCount PI export, select the company and month or date range; the period uses the actual receipt date. Undated records appear only as blocked review rows."],
      requiredItems: ["Vehicle", "Inspection type for Special inspection only", "Appointment date", "Paperwork references and valid amounts before PI paste"],
      completeWhen: "The booking is saved against the correct vehicle and its source receipt.",
      handoff: "Inspection documents / 验车文件.",
      warnings: ["Receipt references are retained per vehicle allocation and are not renumbered when rows are reordered."]
    },
    {
      key: "inspection-documents",
      label: "Inspection Documents / 验车文件",
      kind: "detail-tab",
      audience: "Admin and Delivery",
      purpose: "Keep the receipt, appointment confirmation, and completion report separate while preserving the inspection owner link.",
      actions: ["Open the inspection record.", "Upload the receipt and appointment confirmation before the appointment.", "Upload the completion report after the inspection.", "Review the file category and plate before leaving the record."],
      requiredItems: ["Receipt", "Appointment confirmation", "Completion report"],
      completeWhen: "All required files are linked to this inspection record.",
      handoff: "Inspection completion / 验车完成.",
      warnings: ["Do not upload inspection files under a delivery record; the inspection ID is the document owner."]
    },
    {
      key: "inspection-completion",
      label: "Completion and Validity / 完成与有效期",
      kind: "section",
      audience: "Admin and Delivery",
      purpose: "Prevent a booking from being marked complete before the completion report is present and show the four-month validity window.",
      actions: ["Confirm the inspection was physically completed.", "Check the completion report is uploaded.", "Mark the inspection Completed.", "Use the displayed report expiry date for follow-up planning."],
      requiredItems: ["Completion report", "Completed status", "Report expiry date"],
      completeWhen: "The record shows Completed and the report expiry is visible.",
      handoff: "Reminder follow-up / 到期跟进.",
      warnings: ["The API rejects Completed status when the completion report is missing."]
    },
    {
      key: "inspection-lorry-reminders",
      label: "Lorry Reminders / 罗里提醒",
      kind: "section",
      audience: "Admin and Delivery",
      purpose: "Plan lorry inspection follow-up with the agreed reminder windows.",
      actions: ["Review records whose report expires in two months.", "Book the next inspection before expiry.", "Check the WhatsApp reminder one day before the appointment.", "Use the appointment slip when preparing the lorry."],
      requiredItems: ["Report expiry", "Appointment date for lorry", "Appointment confirmation"],
      completeWhen: "The next booking is arranged before the current validity expires.",
      warnings: ["Reminder dates are calculated from the stored inspection date and must not be treated as proof of payment."]
    },
    {
      key: "inspection-companies",
      label: "Company and Invoice Allocation / 公司与发票分配",
      kind: "detail-tab",
      audience: "Admin",
      purpose: "Keep YSHeng Auto and YSHeng Automotive records separate and retain supplier invoice references for each vehicle.",
      actions: ["Choose the company on every booking.", "Review each vehicle allocation under the source receipt.", "Keep the generated suffix reference with the vehicle.", "Wait for the confirmed AutoCount template before exporting accounting files."],
      requiredItems: ["Company", "Source receipt number", "Vehicle allocation", "Supplier invoice reference"],
      completeWhen: "Every allocation retains its company and stable reference.",
      handoff: "Pending AutoCount mapping / 等待 AutoCount 格式.",
      warnings: ["Exact AutoCount export columns and template mapping remain pending client confirmation."]
    }
  ],
  completionReminder: "Keep the inspection documents attached to the standalone inspection record, and complete it only after the report is uploaded."
};

const financeManagementGuide: ModuleGuideDefinition = {
  path: "/finance",
  title: "Finance / 财务",
  roleLabel: "Finance control / 财务管控",
  summary: "Prepare invoices, record and reconcile collections, manage vouchers and costs, review handovers, and export an AutoCount review workbook.",
  quickSteps: [
    {
      title: "Prepare and issue invoices / 准备与开具发票",
      description: "Confirm the vehicle, customer, broker, item lines, paid-on-behalf amounts, and any price adjustment approval."
    },
    {
      title: "Record then reconcile / 记录后再对账",
      description: "Add the payment method, date, amount, reference, and evidence; Finance or Admin then confirms the funds and reconciles it."
    },
    {
      title: "Control payments and exports / 管理付款与导出",
      description: "Complete vouchers and cash handovers with evidence, then export the selected date range and review every row before manual AutoCount import."
    }
  ],
  sections: [
    {
      key: "payments",
      label: "Invoices & Collections / 发票与收款",
      kind: "tab",
      audience: "Finance and Admin",
      purpose: "Prepare the sale invoice, record non-cash collections, reconcile evidence, and export reviewed AutoCount workbooks.",
      actions: ["Confirm the vehicle's buyer and active broker.", "Prepare the invoice with vehicle, insurance, road tax, and other paid-on-behalf lines.", "When nett price differs from the calculated total, obtain approval from another Admin.", "Add each non-cash partial collection with method, amount, date, and reference.", "For bank financing, progress Pending to Approved to Disbursed.", "Attach evidence to the exact collection.", "Finance or Admin confirms the money reached the company account and reconciles it; the audit trail records who completed the action.", "Admin reverses only a genuine error.", "Choose a date range and export the AutoCount .xlsx.", "Before manual import, inspect every row's status and remarks, resolve review-only or draft rows, and keep TaxCode blank until Finance confirms the tax mapping."],
      requiredItems: ["Confirmed buyer", "Active broker", "Invoice line values", "Approval for price variance", "Collection method, amount, date, reference, and evidence", "Disbursed bank financing before reconciliation"],
      completeWhen: "The invoice is issued, all collections are reconciled with evidence and an audit record, and the receivable balance is Paid.",
      handoff: "Reviewed AutoCount workbook for manual import; customer history appears in Customer 360.",
      warnings: ["Cash is handled through Cash Handover, not added as a normal collection.", "There is one receivable per buyer-linked vehicle.", "A requester still cannot approve their own NCD or nett-price variance; collection reconciliation is restricted to Finance and Admin and remains audited.", "The workbook may include draft, pending, unpaid, or unconfirmed review-only rows with warning remarks; export does not make them posting-ready.", "AutoCount export is a mapping/import aid, not a direct integration, and TaxCode remains blank until Finance confirms the tax mapping."]
    },
    {
      key: "settlements",
      label: "Settlement / 结算",
      kind: "tab",
      audience: "Finance and Admin",
      purpose: "Track money owed to the previous owner and its payment deadline.",
      actions: ["Select the correct vehicle and owner settlement.", "Enter or verify amount and deadline.", "Follow up due and overdue items.", "Mark paid only after the actual settlement has occurred."],
      requiredItems: ["Vehicle", "Previous owner liability", "Amount", "Deadline"],
      completeWhen: "The settlement is marked paid with the amount and deadline correctly recorded.",
      handoff: "Vehicle economics and management dashboard.",
      warnings: ["The current settlement workflow does not enforce payment evidence; staff must verify it operationally."]
    },
    {
      key: "commissions",
      label: "Broker Commission / 经纪佣金",
      kind: "tab",
      audience: "Finance and Admin",
      purpose: "Review broker claims and record payment after approval.",
      actions: ["Brokers submit their vehicle, delivery date and requested amount in Leads → My commissions.", "At month end, Boss Admin checks the seller's asking price, actual deal price and requested amount, then approves the claim.", "Finance or Boss Admin records payment after the broker has been paid."],
      requiredItems: ["Assigned vehicle with a recorded deal price", "Delivery date", "Requested commission"],
      completeWhen: "The approved claim shows Paid after the payment is recorded.",
      handoff: "HR/Finance tax reporting and vehicle margin review.",
      warnings: ["Basic salary is RM1,700 once per broker per month from the third qualifying car. With zero, one or two cars, basic salary is RM0. Keep this monthly amount separate from individual vehicle claims.", "Existing commission entries retain their historical payment and CP58 information."]
    },
    {
      key: "debt",
      label: "Debt Recovery / 欠款追讨",
      kind: "tab",
      audience: "Finance and Admin",
      purpose: "Track an outstanding customer debt through Open, Followed Up, and Closed.",
      actions: ["Verify the canonical customer manually.", "Link the correct vehicle when applicable.", "Record amount, owner, and follow-up notes.", "Move Open to Followed Up after contact.", "Close only after the debt outcome is resolved."],
      requiredItems: ["Verified customer identity", "Amount", "Responsible follow-up owner"],
      completeWhen: "The case is Closed with the actual outcome reflected in the record.",
      handoff: "Customer 360 and management priority follow-up.",
      warnings: ["Customer matching is not a substitute for staff identity verification."]
    },
    {
      key: "vouchers",
      label: "Approvals & Vouchers / 审核与付款凭证",
      kind: "tab",
      audience: "Finance and Admin",
      purpose: "Use three nested workflows: confirm purchase-invoice accounting, confirm delivery accounting, and control outgoing payment vouchers.",
      actions: ["Supplier Master status: ask Repair or Admin to maintain supplier details or deactivate a supplier that should not be used for new records.", "Purchase Invoice accounting: review supplier, vehicle, invoice date/number, classified lines, capitalisation, and total before confirming; confirmation makes it immutable.", "Delivery accounting: review classification 006 insurance/road-tax provider, invoice date, reference, amount, and paid-on-behalf flag before confirming; confirmation makes it immutable.", "Outgoing voucher: maker enters payee, vehicle, purpose, amount, issued date, payment method, source account, reference, conditional cheque number, bank charge/account, and notes.", "A different approver approves the voucher.", "A different payer records Paid with payment evidence and paid date."],
      requiredItems: ["Active supplier for a new purchase or delivery record", "Purchase accounting: active supplier, reconciled classified lines, amount and invoice date", "Delivery accounting: classification 006, provider, invoice date, amount, and source reference", "Voucher: payee, purpose, amount, issued date, payment method and account", "Cheque number when payment method is cheque", "Bank-charge account when bank charge is entered", "Payment evidence for Paid"],
      completeWhen: "Each nested review is confirmed by the correct role and an outgoing voucher reaches Paid only after separate approval and payment evidence.",
      handoff: "Confirmed records are posting candidates and paid vouchers remain as disbursement evidence; the workbook may still include review-only rows that Finance must exclude or resolve.",
      warnings: ["Inactive suppliers remain visible on linked historical records but cannot be selected for a new record.", "Do not confirm accounting until source facts and totals match.", "Voucher maker, approver, and payer must be different users.", "Cheque and bank-charge fields are conditional and must match the payment method."]
    },
    {
      key: "daily",
      label: "Daily Spend / 日常支出",
      kind: "tab",
      audience: "Finance and Admin",
      purpose: "Track ordinary operational spending and due dates outside a vehicle-specific sale collection.",
      actions: ["Enter a clear description, amount, and due date.", "Review due-soon and overdue reminders.", "Mark paid only after confirming the actual payment."],
      requiredItems: ["Description", "Amount", "Due date"],
      completeWhen: "The spend record matches the actual payment state.",
      handoff: "Management dashboard due-spend follow-up.",
      warnings: ["The current Daily Spend workflow does not enforce supporting payment evidence."]
    },
    {
      key: "cash-custody",
      label: "Cash Handover / Official Receipts",
      kind: "tab",
      audience: "Broker records custody; Finance confirms",
      purpose: "Transfer physical customer cash from Broker custody to Finance and issue the official receipt.",
      actions: ["Broker records the cash received against the correct payment and requests handover.", "Finance counts the physical cash and records the handover.", "Finance accepts a match or rejects a mismatch with a useful reason.", "After acceptance, Finance issues the official receipt.", "Broker follows the register until Receipted or corrects a Rejected handover."],
      requiredItems: ["Correct payment", "Actual cash amount", "Custody note", "Physical cash confirmation"],
      completeWhen: "Finance accepts the physical handover and the official receipt is issued.",
      handoff: "Customer 360 official receipts and Finance collection record.",
      warnings: ["Cash custody is separate from accounting reconciliation.", "This flow is for supported legacy/cash records only and allows one handover per payment.", "The Broker recorder cannot issue their own official receipt."]
    }
  ],
  completionReminder: "Follow each workflow's approval rule. Never mark a collection, voucher, or cash handover complete without matching evidence and its required audit trail."
};

const financeSalesGuide: ModuleGuideDefinition = {
  path: "/finance",
  title: "Cash Custody / 现金交接",
  roleLabel: "Broker cash custody / 经纪现金保管",
  summary: "Record cash received from a customer and hand physical custody to Finance without performing accounting reconciliation.",
  quickSteps: [
    {
      title: "Record cash received / 记录现金收款",
      description: "Choose the correct payment, enter the actual cash amount, and add a useful note while the receipt is fresh."
    },
    {
      title: "Request handover / 请求交接",
      description: "Keep the cash secure and request handover so Finance can confirm the physical amount."
    },
    {
      title: "Track the custody result / 跟进交接结果",
      description: "Follow the register until Finance accepts the handover and issues the official receipt, or correct a rejected mismatch."
    }
  ],
  sections: [
    {
      key: "cash-custody",
      label: "Cash Handover / Official Receipts",
      kind: "tab",
      audience: "Broker cash custody",
      purpose: "Record physical cash received and request its handover to Finance without performing accounting reconciliation.",
      actions: ["Select the correct payment.", "Enter the actual cash amount and a useful note.", "Keep the cash secure and request handover.", "Track the register until Finance accepts and issues the official receipt, or correct a rejected mismatch."],
      requiredItems: ["Correct payment", "Actual cash amount", "Custody note", "Physical cash ready for Finance"],
      completeWhen: "Finance has accepted the physical handover and issued the official receipt.",
      handoff: "Finance confirms, receipts, and performs any separate accounting work.",
      warnings: ["Broker cannot access the other six Finance tabs.", "This is physical custody, not reconciliation.", "Only one handover is allowed per payment, and Broker cannot issue its own official receipt."]
    }
  ],
  completionReminder: "Broker records custody only. Finance must confirm the physical handover before an official receipt is issued."
};

const customerGuide: ModuleGuideDefinition = {
  path: "/customer-360",
  title: "Customer 360 / 客户全景",
  roleLabel: "Authorized customer view / 授权客户视图",
  summary: "Review one customer’s linked identity, vehicle, enquiry, loan, delivery, finance, and document history according to your access.",
  quickSteps: [
    {
      title: "Choose the customer / 选择客户",
      description: "Use the customer selector and stable ID to avoid opening another person with a similar name."
    },
    {
      title: "Review linked history / 查看关联记录",
      description: "Check only the sections visible to your role and note any missing document reminders."
    },
    {
      title: "Correct the source record / 返回来源修改",
      description: "Use the source link to update the responsible module; Customer 360 itself is a consolidated read-only view."
    }
  ],
  sections: [
    {
      key: "customer-selector",
      label: "Customer selector / 选择客户",
      kind: "section",
      audience: "Authorized staff according to role",
      purpose: "Open the correct live customer profile without copying or merging source records.",
      actions: ["Search by the available customer option label.", "Choose the intended customer.", "Confirm the stable Customer ID before reviewing private details."],
      requiredItems: ["Correct customer selection and Customer ID"],
      completeWhen: "The intended live profile is loaded.",
      handoff: "Review only the role-visible sections below.",
      warnings: ["Similar names can belong to different people.", "Customer 360 is contextual and read-only."]
    },
    {
      key: "contact-identity",
      label: "Contact and identity / 联系与身份",
      kind: "section",
      audience: "Authorized CustomerRead roles",
      purpose: "Review canonical contact, identity, TIN, address, and notes.",
      actions: ["Check Customer ID, name, and phone.", "Review IC, TIN, email, address, and notes only as required for the job.", "Open the responsible customer source flow to correct an error."],
      requiredItems: ["Correct customer identity"],
      completeWhen: "The identity needed for the current workflow has been verified.",
      handoff: "Vehicles/Customers source record for corrections.",
      warnings: ["Do not edit or copy private identity data from this consolidated view."]
    },
    {
      key: "vehicles-purchase",
      label: "Vehicles and purchase history / 车辆与购车历史",
      kind: "section",
      audience: "Authorized vehicle/customer roles",
      purpose: "Review vehicles linked to the customer and their purchase/sale context.",
      actions: ["Confirm the plate and relationship.", "Review the shown vehicle status and purchase history.", "Use the source link to open the vehicle record."],
      requiredItems: ["Correct customer-vehicle link"],
      completeWhen: "The intended vehicle relationship is confirmed.",
      handoff: "Vehicles / 收车库存",
      warnings: ["Correct ownership, buyer, or price in Vehicles, not here."]
    },
    {
      key: "loans",
      label: "Loans / 贷款",
      kind: "section",
      audience: "Visible only to roles with Loan access",
      purpose: "Review the customer's linked loan status, LOU, and document state.",
      actions: ["Confirm the linked plate and current loan status.", "Review LOU and document completeness.", "Open the Loan record for any action or correction."],
      requiredItems: ["Role permission and matching customer/vehicle loan"],
      completeWhen: "The current loan state and next owner are understood.",
      handoff: "Loan / 贷款",
      warnings: ["This section is hidden when the signed-in role cannot view loans."]
    },
    {
      key: "delivery-coverage",
      label: "Delivery and coverage / 交车与保障",
      kind: "section",
      audience: "Visible only to roles with Delivery access",
      purpose: "Review linked delivery schedule, release, and coverage information.",
      actions: ["Confirm the delivery and vehicle.", "Review status, schedule, insurance, road tax, and coverage references shown.", "Open Delivery to correct or progress the record."],
      requiredItems: ["Role permission and matching delivery"],
      completeWhen: "The delivery/coverage state has been verified against its source.",
      handoff: "Delivery / 出车",
      warnings: ["This section is role-redacted and cannot be edited here."]
    },
    {
      key: "payments-invoices-receipts",
      label: "Payments, invoices, and receipts / 收款、发票与收据",
      kind: "section",
      audience: "Visible only to Finance-authorized roles",
      purpose: "Review linked collection status, protected invoices, and official receipts.",
      actions: ["Review Payments and balance state.", "Review invoice number, date, amount, and protected PDF.", "Review official receipt number, amount, issue time, and protected PDF.", "Open Finance for any correction or workflow action."],
      requiredItems: ["Finance permission and matching customer receivable"],
      completeWhen: "The displayed finance history agrees with the source record and evidence.",
      handoff: "Finance / 财务",
      warnings: ["Downloads are protected.", "This section is hidden from roles without Finance access."]
    },
    {
      key: "authorized-uploads",
      label: "Authorized uploads / 已授权文件",
      kind: "section",
      audience: "Visible only when the role may view the linked documents",
      purpose: "Review role-authorized customer/vehicle documents and protected downloads.",
      actions: ["Confirm category, file, uploader, and upload time.", "Download only when needed for the current job.", "Return to the owning Vehicle, Loan, Delivery, or Repair workflow to correct an upload."],
      requiredItems: ["Role permission and correct linked document"],
      completeWhen: "The relevant evidence is verified against the source workflow.",
      handoff: "Owning document workflow.",
      warnings: ["Documents are role-redacted and private.", "Do not upload or relabel files from Customer 360."]
    },
    {
      key: "public-enquiries",
      label: "Public enquiries / 公开询问",
      kind: "section",
      audience: "Visible only to roles with Leads access",
      purpose: "Review public enquiry status, message, source, and received time linked to this customer.",
      actions: ["Review status and source.", "Confirm the enquiry belongs to this customer.", "Open the Lead record for ownership, contact, or closure."],
      requiredItems: ["Leads permission and matching enquiry"],
      completeWhen: "The enquiry has the correct owner and next/final outcome in Leads.",
      handoff: "Leads / 客户询问",
      warnings: ["A lead outcome of Sold is not proof that vehicle sale, payment, or delivery is complete."]
    },
    {
      key: "missing-documents",
      label: "Missing linked documents / 缺少关联文件",
      kind: "section",
      audience: "Authorized staff; contents follow role visibility",
      purpose: "Identify role-visible evidence still missing from linked workflows.",
      actions: ["Read each missing category and linked vehicle.", "Open the owning module.", "Upload the document under the correct vehicle, person, and category.", "Return and refresh the profile."],
      requiredItems: ["Correct source module, vehicle, owner, and document category"],
      completeWhen: "The reminder reports all role-visible document requirements present.",
      handoff: "Vehicle, Loan, Delivery, or Repair documents.",
      warnings: ["A hidden role-restricted section is not proof that no document exists or is missing."]
    }
  ],
  completionReminder: "Treat customer information as private and open only the record required for the current job."
};

const customerDeliveryGuide: ModuleGuideDefinition = {
  ...customerGuide,
  roleLabel: "Delivery customer view / 出车客户查看",
  summary: "Review the customer name, phone, vehicle, delivery, and role-authorized evidence needed for handover; private identity fields remain redacted.",
  sections: customerGuide.sections.map((section) => section.key === "contact-identity"
    ? {
        ...section,
        audience: "Delivery: name and phone only",
        purpose: "Confirm the customer name and phone needed for the delivery handover.",
        actions: ["Check Customer ID, name, and phone.", "Use Delivery to correct delivery-specific contact or handover details.", "Ask an authorized CustomerRead role to verify any identity field required outside Delivery."],
        requiredItems: ["Correct customer name, phone, and Customer ID"],
        completeWhen: "The name and phone required for the delivery handover have been verified.",
        handoff: "Delivery / 出车, or an authorized CustomerRead role for private identity verification.",
        warnings: ["Delivery cannot see IC, TIN, email, address, or notes in Customer 360.", "Do not ask staff to copy private identity data into delivery notes."]
      }
    : section)
};

const leadsGuide: ModuleGuideDefinition = {
  path: "/leads",
  title: "Leads / 客户询问",
  roleLabel: "Broker follow-up / 经纪跟进",
  summary: "Prioritize customer enquiries, take ownership, contact the customer, and close each case with a clear outcome.",
  quickSteps: [
    {
      title: "Find urgent demand / 找出优先询问",
      description: "Use status, customer-link, and Close ASAP sorting to identify new or competing leads for available cars."
    },
    {
      title: "Take and contact the lead / 接手并联系客户",
      description: "Take ownership, create or link the customer record when needed, and update the lead after first contact."
    },
    {
      title: "Close with an outcome / 记录结果并结案",
      description: "Choose Sold, Lost, or Invalid with a useful reason, or release the lead if another broker should continue."
    }
  ],
  sections: [
    {
      key: "close-asap",
      label: "Hot-car demand / 热门车辆需求",
      kind: "section",
      audience: "Broker and Admin",
      purpose: "Prioritize open demand for available public vehicles, especially cars with multiple active leads.",
      actions: ["Review Hot cars, Open leads, and Multi-lead cars.", "Keep Close ASAP first for daily triage.", "Switch to Newest first when reviewing recent arrivals."],
      requiredItems: ["Public vehicle enquiry: customer name, phone, and approved public Available vehicle", "General contact enquiry: customer name, phone, and message"],
      completeWhen: "Every urgent lead has an owner and next action.",
      handoff: "Lead ownership and contact workflow.",
      warnings: ["Demand indicators prioritize work; they do not reserve or sell a vehicle."]
    },
    {
      key: "filters-and-groups",
      label: "Filters and grouped vehicle demand / 筛选与车辆询问分组",
      kind: "section",
      audience: "Broker and Admin",
      purpose: "Find New, Contacted, Closed, linked, or unlinked leads and review demand by vehicle.",
      actions: ["Filter by Status.", "Use Needs Customer for unlinked enquiries.", "Expand a vehicle group to inspect customer, phone, message, source, owner, and status.", "Reset stale filters before a different investigation."],
      requiredItems: ["Intended status/link filter and vehicle group"],
      completeWhen: "No relevant lead is hidden by stale filters.",
      handoff: "Take, release, contact, or close the selected lead.",
      warnings: ["Several active leads may legitimately exist for one vehicle."]
    },
    {
      key: "ownership",
      label: "Take or release a lead / 接手或释放询问",
      kind: "section",
      audience: "Broker and Admin",
      purpose: "Give one broker ownership of status changes and link/create the customer.",
      actions: ["Select Take Lead.", "Review the customer matched by normalized phone or the new basic customer created from name, phone, and enquiry notes.", "Confirm the lead becomes Contacted and shows the current owner.", "Use Release Lead only when another broker should continue."],
      requiredItems: ["Authenticated staff", "Verified customer name and phone"],
      completeWhen: "The lead is Contacted and shows the correct Taken by owner, or has been deliberately released.",
      handoff: "Complete missing customer IC, TIN, and address before Loan, Delivery, or Finance.",
      warnings: ["Another broker cannot change an assigned lead's status.", "Phone matching is the current reuse rule; confirm the matched customer is truly the same person."]
    },
    {
      key: "close-case",
      label: "Close with real outcome / 按真实结果结案",
      kind: "section",
      audience: "Assigned Broker owner",
      purpose: "Close a contacted enquiry with an accurate outcome.",
      actions: ["Contact the customer first.", "For Sold, confirm the lead customer matches the vehicle's confirmed buyer in Vehicle Details.", "Choose Sold, Lost, or Invalid.", "Review the buyer context and save Close Case."],
      requiredItems: ["Assigned lead", "Actual closure outcome", "Matching confirmed vehicle buyer for Sold"],
      completeWhen: "Status is Closed and the closure outcome is saved.",
      handoff: "A genuine sale continues through confirmed buyer, Vehicle, Delivery, and Finance workflows.",
      warnings: ["Sold closes the enquiry only; it does not sell the vehicle or prove delivery/payment completion."]
    },
    {
      key: "cars-handling",
      label: "Cars I’m Handling / 我负责的车辆",
      kind: "section",
      audience: "Broker and Admin",
      purpose: "Review each car's current handoff and record the actual deal price without changing the stock or public asking price.",
      actions: ["Open Cars I’m Handling.", "Confirm the correct vehicle and current Broker assignment.", "Enter the actual deal price and select Save."],
      requiredItems: ["Correct vehicle", "Positive actual deal price"],
      completeWhen: "The saved actual deal price reflects the confirmed sale amount.",
      handoff: "Continue the vehicle's current Loan, Delivery, or Finance process.",
      warnings: ["Broker can update only a car currently assigned to their account; Admin can update any listed car, including unassigned cars.", "The server rechecks current assignment when saving, so a reassigned car may require a refresh."]
    },
    {
      key: "my-commissions",
      label: "My commissions / 我的佣金",
      kind: "tab",
      audience: "Broker",
      purpose: "Claim commission for a vehicle assigned to you and check the payment status.",
      actions: ["Record the actual deal date and price in Cars I’m Handling. A deal closed in November counts in November even if delivery is in December.", "Open My commissions, choose the vehicle and review the prices and commission estimate.", "Enter the delivery date and requested amount, then confirm submission."],
      requiredItems: ["Assigned vehicle", "Actual deal price", "Delivery date", "Requested amount"],
      completeWhen: "Your claim appears as Submitted. Check the same list for approval and payment.",
      handoff: "Boss Admin reviews the claim. Finance or Boss Admin records payment after approval.",
      warnings: ["A vehicle with an existing commission cannot be claimed again. Ask Finance to check the existing entry.", "Monthly basic salary is RM1,700 for three or more qualifying cars, counted once. Enter only the vehicle commission in this claim."]
    }
  ],
  completionReminder: "Do not leave contacted leads without an owner, follow-up, release, or final outcome."
};

const auditGuide: ModuleGuideDefinition = {
  path: "/audit-log",
  title: "Audit Log / 操作记录",
  roleLabel: "Admin trace / 管理层追踪",
  summary: "Trace who changed an operational record, what event occurred, and when it happened.",
  quickSteps: [
    {
      title: "Narrow the search / 缩小搜索范围",
      description: "Filter by Actor, Action, and Entity so unrelated activity does not hide the event you need."
    },
    {
      title: "Read the event context / 查看事件内容",
      description: "Confirm the time, actor, action, entity, and entity ID against the operational record."
    },
    {
      title: "Follow up in the source / 返回来源处理",
      description: "Use the log as evidence, then correct or investigate the responsible module rather than editing audit history."
    }
  ],
  sections: [
    {
      key: "search",
      label: "Narrow the event search / 缩小事件搜索",
      kind: "section",
      audience: "Admin",
      purpose: "Reduce the event list to the actor, action, or entity being investigated.",
      actions: ["Filter by Actor when investigating a person.", "Filter by Action for an event such as vehicle.updated.", "Filter by Entity for a record type such as Vehicle.", "Reset before beginning another investigation."],
      requiredItems: ["Known actor, action, or entity clue"],
      completeWhen: "The list is narrow enough to identify the relevant event.",
      handoff: "Read the event and open its source module.",
      warnings: ["There is currently no date filter."]
    },
    {
      key: "records",
      label: "Read the event / 查看事件",
      kind: "section",
      audience: "Admin",
      purpose: "Confirm event time, actor, action, entity, and entity ID.",
      actions: ["Match Entity ID to the source record.", "Verify the current record and supporting evidence.", "Escalate or correct the issue in the source module."],
      requiredItems: ["Matching entity ID and source record"],
      completeWhen: "The source record and responsible actor/action have been reconciled.",
      handoff: "The operational module that owns the record.",
      warnings: ["Audit history is read-only.", "It does not expose before/after values.", "The API returns only the newest 200 matching events."]
    }
  ],
  completionReminder: "Audit records explain activity; they do not replace checking the current source record and supporting evidence."
};

const hrSelfServiceSections: readonly ModuleGuideSection[] = [
  {
    key: "today-attendance",
    label: "Today Attendance / 今日打卡",
    kind: "section",
    audience: "All staff",
    purpose: "Record your own shift from the first card on the attendance page.",
    actions: ["On a phone, tap Attendance / 打卡 in the top bar from any module.", "Scan the office QR with your phone camera, then confirm check-in or check-out.", "If QR is unavailable, use the displayed Manual Check In or Manual Check Out action.", "Use the HR section menu on phones or tabs on larger screens to open records, corrections, leave, or outstation requests."],
    requiredItems: ["Authenticated staff identity", "Valid office QR or an approved office network for manual attendance"],
    completeWhen: "Your attendance row shows the intended timestamps and verification method.",
    handoff: "Corrections / 打卡更正 for a missing or wrong entry.",
    warnings: ["Duplicate check-in, checkout without an open session, and off-network attendance are server-rejected."]
  },
  {
    key: "attendance",
    label: "Attendance / 打卡记录",
    kind: "tab",
    audience: "Staff self-service: own records only",
    purpose: "Review personal attendance history and identify differences.",
    actions: ["Filter your own records by date or status.", "Compare the shown times with your workday. Open Notifications for correction and swap updates.", "For a wrong or missing entry, choose Corrections, then Request correction. Enter actual times and a reason for HR approval."],
    requiredItems: ["Your own attendance date and record"],
    completeWhen: "Your attendance history is understood or a precise correction request has been raised.",
    handoff: "HR/Payroll for manual correction.",
    warnings: ["Ordinary staff cannot edit attendance records directly."]
  },
  {
    key: "leave",
    label: "Leave / MC",
    kind: "tab",
    audience: "Staff self-service: own requests",
    purpose: "Submit leave and view the decision on personal requests.",
    actions: ["Choose leave type, dates, and AM/PM sessions.", "Verify the automatically calculated weekdays.", "Add a reason when useful.", "For Medical Leave, optionally upload a PDF/image MC now or later, maximum 10 MB.", "Submit and track Pending, Approved, or Rejected."],
    requiredItems: ["Leave type", "Start/end dates", "AM/PM sessions", "Positive calculated days"],
    completeWhen: "The request is submitted with a visible status and the MC is attached when operationally expected.",
    handoff: "HR or Admin decides; approved leave updates the balance.",
    warnings: ["Reason and MC are currently optional at submission.", "The current UI has no Cancel action.", "Johor public holidays use official records maintained by Boss Admin in Settings."]
  },
  {
    key: "balances",
    label: "AL/MC Control",
    kind: "tab",
    audience: "Staff self-service: own balances and history",
    purpose: "Review personal annual-leave and medical-leave balances and adjustment history.",
    actions: ["Review current AL and MC totals.", "Check approved leave deductions and manual adjustments.", "Raise a difference with HR using the exact transaction."],
    requiredItems: ["Your own balance and adjustment history"],
    completeWhen: "The displayed balance is understood or a specific discrepancy has been reported.",
    handoff: "HR/Payroll for a reasoned adjustment.",
    warnings: ["Staff cannot change balances directly."]
  },
  {
    key: "payroll",
    label: "Pay Slip / 薪资单",
    kind: "tab",
    audience: "Staff self-service: own payslips",
    purpose: "Review personal generated payslips and pay components.",
    actions: ["Choose the relevant pay period.", "Review gross pay, allowances, deductions, overtime inputs, and net pay.", "Report a difference to HR before relying on the figure."],
    requiredItems: ["Correct staff identity and pay period"],
    completeWhen: "The generated payslip amounts have been reviewed.",
    handoff: "HR/Payroll for correction or regeneration.",
    warnings: ["There is no separate payslip approval or publish stage."]
  }
];

const hrManagementSections: readonly ModuleGuideSection[] = [
  {
    key: "today-attendance",
    label: "Today Attendance / 今日打卡",
    kind: "section",
    audience: "HR Payroll and Admin",
    purpose: "Record your own check-in or check-out; team monitoring is in Attendance Dashboard.",
    actions: ["Use the top-bar Attendance shortcut on phones.", "Scan the office QR with your phone camera and confirm, or use manual attendance when QR is unavailable.", "Choose Attendance Dashboard for team counts, Attendance for records, Corrections for correction requests, or Staff Calendar for schedules."],
    requiredItems: ["Your authenticated staff identity", "Valid office QR or approved office network"],
    completeWhen: "Your own shift is recorded and team exceptions have been reviewed in the relevant section.",
    handoff: "Attendance and Corrections.",
    warnings: ["Today Attendance records your own shift, not another staff member's attendance."]
  },
  {
    key: "attendance",
    label: "Attendance / 打卡记录",
    kind: "tab",
    audience: "HR Payroll and Admin",
    purpose: "Review staff attendance history and identify records needing correction.",
    actions: ["Find the exact staff/date record.", "Open Corrections to request or review corrected times.", "Review the actual times and reason before approving another staff member's correction."],
    requiredItems: ["Exact staff/date record", "Actual check-in and check-out times", "Correction reason"],
    completeWhen: "The approved correction is reflected in the attendance record.",
    handoff: "Payroll period review.",
    warnings: ["A request does not change hours until approved. Self-approval is not allowed."]
  },
  {
    key: "leave",
    label: "Leave / MC",
    kind: "tab",
    audience: "HR Payroll and Admin",
    purpose: "Submit for staff when needed, review evidence, and decide another staff member's request.",
    actions: ["Verify leave type, dates, sessions, and calculated weekdays.", "Review the reason and any optional MC.", "Approve or reject consistently.", "Confirm approved leave updates balance."],
    requiredItems: ["Leave type", "Start/end dates", "AM/PM sessions", "Positive calculated days", "A request belonging to another staff member when deciding"],
    completeWhen: "The request is Pending, Approved, or Rejected and the resulting balance is correct.",
    handoff: "AL/MC Control and Admin Staff Calendar where applicable.",
    warnings: ["A manager cannot approve their own request.", "MC is optional at creation and may be uploaded later.", "The current UI has no Cancel action.", "Check official Johor holiday dates in Settings."]
  },
  {
    key: "balances",
    label: "AL/MC Control",
    kind: "tab",
    audience: "HR Payroll and Admin",
    purpose: "Maintain role policies, apply default balances, and record transparent manual adjustments.",
    actions: ["Maintain role leave policies.", "Apply a default role balance to the correct staff member.", "Choose increase or decrease and enter at least 0.5 day.", "Record a mandatory reason.", "Verify the resulting AL/MC total and history."],
    requiredItems: ["Staff", "Leave type", "Increase/decrease", "At least 0.5 day", "Reason"],
    completeWhen: "The new balance and immutable adjustment history agree.",
    handoff: "Leave decision and payroll review.",
    warnings: ["Do not overwrite a balance to hide a prior error; use a reasoned adjustment."]
  },
  {
    key: "payroll",
    label: "Pay Slip / 薪资单",
    kind: "tab",
    audience: "HR Payroll and Admin",
    purpose: "Maintain payroll profiles and periods, generate payslips, and review amounts.",
    actions: ["Maintain payroll profiles and create the pay period under Payroll setup.", "Select one pay month in the payslip list.", "Preview the eligible staff, select only the new drafts to prepare, and review proposed values before confirming.", "Use Recalculate on one existing draft only after reviewing current versus proposed components and the statutory reset warning.", "Enter statutory amounts for the named employee and month, then submit to Finance and Admin for approval."],
    requiredItems: ["Payroll profile", "Pay period month/start/end", "Reviewed working days", "Attendance", "Approved unpaid leave"],
    completeWhen: "The selected staff have reviewed Draft payslips for the selected month, statutory amounts are recorded, and the approval handoff is complete.",
    handoff: "Staff self-service payslip view.",
    warnings: ["Only explicitly selected staff are prepared; locked or blocked staff remain unchanged.", "Recalculate is a separate per-record action and clears statutory amounts for rechecking.", "Break and overtime adjustments are not derived automatically from attendance."]
  }
];

const hrBossSections: readonly ModuleGuideSection[] = [
  hrManagementSections[0],
  {
    key: "staff-calendar",
    label: "Staff Calendar / 员工日历",
    kind: "tab",
    audience: "Admin only",
    purpose: "Review fixed rest days, Broker shifts and approved leave.",
    actions: ["Select a date to see shifts and approved leave.", "Set a fixed Saturday or Sunday off, or assign a Broker shift.", "Review weekly shifts by employee, generate the Broker roster, or swap future shifts."],
    requiredItems: ["Selected date", "Broker on rotation for the 09:30–18:00 shift"],
    completeWhen: "Operational coverage is planned for affected dates.",
    handoff: "Department staffing plan.",
    warnings: ["The leave agenda shows approved availability only."]
  },
  {
    key: "office-network",
    label: "Office Network / 办公室网络",
    kind: "tab",
    audience: "Admin only",
    purpose: "Maintain the CIDR ranges allowed for attendance check-in/out.",
    actions: ["Enter a verified office label and CIDR.", "Activate the network.", "Verify staff can check in from that network.", "Disable obsolete ranges."],
    requiredItems: ["Verified office label", "Correct CIDR"],
    completeWhen: "Only current office networks remain active and attendance works from them.",
    handoff: "Today Attendance.",
    warnings: ["An incorrect CIDR can block legitimate attendance or permit an unintended network."]
  },
  ...hrManagementSections.slice(1)
];

const hrSelfServiceGuide: ModuleGuideDefinition = {
  path: "/hr-salary",
  title: "My Attendance / Leave / 我的考勤与请假",
  roleLabel: "Staff self-service / 员工自助",
  summary: "Record your attendance, submit leave and medical evidence, and view your own balance and payslips.",
  quickSteps: [
    {
      title: "Record attendance / 记录考勤",
      description: "Tap Attendance / 打卡 in the phone header. Scan the office QR with your phone camera and confirm, or use manual attendance when QR is unavailable."
    },
    {
      title: "Submit leave correctly / 正确提交请假",
      description: "Choose the leave type, dates, and sessions; add a reason and optionally attach an MC now or later."
    },
    {
      title: "Check your records / 查看个人记录",
      description: "Open Staff Calendar for your shifts. Review your leave balance, request status, and available payslips in their own tabs."
    }
  ],
  sections: hrSelfServiceSections,
  completionReminder: "This view is for your own employment records. Contact HR for corrections you cannot make yourself."
};

const hrManagementGuide: ModuleGuideDefinition = {
  path: "/hr-salary",
  title: "HR Payroll / 人事薪资",
  roleLabel: "HR management / 人事管理",
  summary: "Manage attendance, leave, balances, policies, payroll profiles, pay periods, and staff payslips.",
  quickSteps: [
    {
      title: "Review attendance / 核对考勤",
      description: "Use Attendance Dashboard for team counts and Attendance for records. Review correction requests in Corrections and manage shifts in Staff Calendar."
    },
    {
      title: "Process leave and balances / 处理请假与余额",
      description: "Review evidence and dates, decide requests consistently, and use adjustments with a clear reason."
    },
    {
      title: "Prepare payroll / 准备薪资",
      description: "Verify payroll profiles, working days, attendance, and unpaid leave before generating the pay-period payslips."
    }
  ],
  sections: hrManagementSections,
  completionReminder: "Attendance and salary data are sensitive. Verify the staff member and pay period before saving or generating."
};

const hrBossGuide: ModuleGuideDefinition = {
  path: "/hr-salary",
  title: "HR Payroll / 人事薪资",
  roleLabel: "Admin HR management / 管理层人事管理",
  summary: "Manage attendance, leave, balances, payroll, staff availability, and approved office networks.",
  quickSteps: [
    {
      title: "Review staffing and attendance / 查看人员与考勤",
      description: "Today Attendance records your own shift. Use Attendance Dashboard and Staff Calendar for coverage, then Corrections to review corrections."
    },
    {
      title: "Control leave and access / 管理请假与网络",
      description: "Decide other staff requests, maintain transparent balances, and keep only verified office networks active."
    },
    {
      title: "Generate checked payslips / 生成已核对薪资单",
      description: "Verify profiles, periods, working days, attendance, and unpaid leave before generating payslips."
    }
  ],
  sections: hrBossSections,
  completionReminder: "HR data and office-network rules are sensitive. Verify the staff member, period, and CIDR before saving."
};

const hrSettingsGuide: ModuleGuideDefinition = {
  path: "/admin",
  title: "Settings / 系统设置",
  roleLabel: "HR holiday reference / 人事假期参考",
  summary: "Check the official Johor dates and source notices used in the shared calendar and new leave calculations.",
  quickSteps: [
    { title: "Review dates / 核对日期", description: "Check the holiday date and any replacement day in Holiday Calendar." },
    { title: "Verify the source / 核实来源", description: "Open the official notice linked under the holiday." },
    { title: "Report a difference / 报告差异", description: "Give Boss Admin the date and source notice for review." }
  ],
  sections: [{
    key: "public-holidays",
    label: publicHolidaySettingsLabel,
    kind: "section",
    audience: "HR Payroll",
    purpose: "Reference the official Johor holiday dates before reviewing a leave request.",
    actions: ["Check the displayed holiday and replacement dates.", "Open the source notice for any date that needs confirmation."],
    requiredItems: ["Holiday date and source notice"],
    completeWhen: "The date has been checked against the official notice.",
    warnings: ["Existing leave requests retain their recorded day counts."]
  }],
  completionReminder: "Use the holiday date and official source when raising a correction with Boss Admin."
};

const adminGuide: ModuleGuideDefinition = {
  path: "/admin",
  title: "Settings / 系统设置",
  roleLabel: "Admin configuration / 管理层设置",
  summary: "Use the system flow reference and maintain staff access, AI limits, showroom QR, vehicle catalogue, and role visibility.",
  quickSteps: [
    {
      title: "Review the system flow / 查看系统流程",
      description: "Use the standard department handoff map before changing users, roles, or operational ownership."
    },
    {
      title: "Maintain controlled access / 管理权限",
      description: "Create or disable staff accounts and assign only the department roles needed for their work."
    },
    {
      title: "Configure shared references / 设置共用资料",
      description: "Manage AI limits, QR enquiry, make and model values, and the Johor Holiday Calendar."
    }
  ],
  sections: [
    {
      key: "flow",
      label: "System Flow / 系统流程",
      kind: "tab",
      audience: "Admin",
      purpose: "Use the six-stage department map as a reference before assigning operational ownership.",
      actions: ["Review Lead, Vehicle Intake, Refurbishment, Loan, Delivery, and Finance Close.", "Compare the displayed ownership with the staff member's actual duties.", "Change roles in Staff Users when needed."],
      requiredItems: ["Known department responsibilities"],
      completeWhen: "Each staff role matches the work they are responsible for.",
      handoff: "Staff Users / 员工账号.",
      warnings: ["System Flow is a reference and does not itself enforce workflow gates."]
    },
    {
      key: "users",
      label: "Staff Users / 员工账号",
      kind: "tab",
      audience: "Admin",
      purpose: "Create, correct, disable, and assign least-necessary access to staff accounts.",
      actions: ["Search and filter existing staff.", "Create a user with display name, unique email, initial password, and role.", "Open Details to correct display name or roles.", "Confirm role changes.", "Reset a password only for an authorized support case.", "Disable departed or inactive staff."],
      requiredItems: ["Display name", "Unique email", "Initial password of at least eight characters", "At least one valid department role"],
      completeWhen: "Account status and role tags match intended access.",
      handoff: "Staff signs in and verifies only their assigned modules/data are visible.",
      warnings: ["Role changes and password resets take effect immediately.", "At least one role is mandatory.", "The current admin cannot disable their own active session."]
    },
    {
      key: "ai-usage",
      label: "AI Usage / AI 使用量",
      kind: "tab",
      audience: "Admin",
      purpose: "Enable or disable OCR and set monthly and per-staff daily quota.",
      actions: ["Review used, remaining, last updated, and updated by.", "Confirm the supported OCR use cases.", "Set enable state and both limits.", "Save and verify the refreshed snapshot."],
      requiredItems: ["Intended enable state", "Monthly quota", "Per-staff daily quota"],
      completeWhen: "Saved limits match the operational budget and staff volume.",
      handoff: "Staff OCR-assisted source workflows.",
      warnings: ["Zero limits effectively block OCR.", "Limits reset by UTC day/month.", "One unit is reserved before provider processing.", "OCR output remains an editable draft requiring staff review."]
    },
    {
      key: "showroom-enquiry",
      label: "QR Enquiry / 二维码询问",
      kind: "tab",
      audience: "Admin",
      purpose: "Publish and verify the no-login showroom enquiry QR.",
      actions: ["Confirm the configured public front-office origin.", "Open and test the public enquiry page.", "Download or print the QR.", "Place it in the showroom.", "Confirm a test submission appears in Leads as In-store QR enquiry."],
      requiredItems: ["Correct production front-office origin", "Printed QR test"],
      completeWhen: "The printed QR opens the correct production page and its test enquiry reaches Leads.",
      handoff: "Leads / 客户询问.",
      warnings: ["The local default is http://localhost:3000/showroom-enquiry; production requires the configured front-office origin."]
    },
    {
      key: "vehicle-catalog",
      label: "Make & Model / 品牌车型",
      kind: "tab",
      audience: "Admin",
      purpose: "Maintain public website make/model filter options without rewriting vehicle history.",
      actions: ["Search for the option first.", "Add or edit make and model.", "Set website-visible status.", "Hide an obsolete option instead of changing historical vehicle records."],
      requiredItems: ["Make", "Model", "Website-visible status"],
      completeWhen: "An active option appears in public filters and a hidden option does not.",
      handoff: "Public vehicle inventory filters.",
      warnings: ["Case-insensitive duplicate make/model pairs are rejected.", "Make and model are limited to 80 characters.", "Hiding an option does not change existing vehicles."]
    },
    {
      key: "roles",
      label: "RBAC Listing / 角色权限",
      kind: "tab",
      audience: "Admin",
      purpose: "Review the explained module, data scope, and admin powers for each role before assignment.",
      actions: ["Find the intended role.", "Review module and data scope.", "Return to Staff Users to assign only required roles."],
      requiredItems: ["Actual staff responsibility and minimum required access"],
      completeWhen: "Assigned roles correspond to required work without unrelated access.",
      handoff: "Staff Users / 员工账号.",
      warnings: ["The listing is explanatory; server API policy remains authoritative."]
    },
    {
      key: "public-holidays",
      label: publicHolidaySettingsLabel,
      kind: "tab",
      audience: "Boss Admin",
      purpose: "Review official Johor holidays and maintain supplemental dates with a source.",
      actions: ["Check the automatic sync status and official notice.", "Add or edit a holiday with the correct date, name, and source."],
      requiredItems: ["Holiday date, name, and source URL"],
      completeWhen: "The holiday appears with the intended date and official source.",
      warnings: ["Existing leave requests retain their recorded day counts."]
    },
    {
      key: "audit",
      label: "Audit Log / 操作记录",
      kind: "tab",
      audience: "Admin",
      purpose: "Trace settings, staff, catalog, and OCR-limit events using actor, action, entity, and entity ID.",
      actions: ["Filter by Actor, Action, or Entity.", "Match Entity ID to the changed source record.", "Verify the current settings or user record."],
      requiredItems: ["Actor/action/entity clue and matching source record"],
      completeWhen: "The settings change is reconciled with its source audit event.",
      handoff: "The relevant Settings tab or standalone Audit Log.",
      warnings: ["There is no date filter or before/after value view.", "Only the newest 200 matching events are returned."]
    }
  ],
  completionReminder: "Settings affect multiple staff. Confirm the intended user, role, and operational impact before saving."
};

const guidesByPath: Record<AppRoutePath, ModuleGuideDefinition> = {
  "/dashboard": dashboardGuide,
  "/vehicles": vehicleGuide,
  "/repairs": repairGuide,
  "/loans": loanGuide,
  "/delivery": deliveryGuide,
  "/inspection": inspectionGuide,
  "/insurance": {
    path: "/insurance", title: "Insurance & Road Tax / 保险路税", roleLabel: "Boss/Admin / 老板管理", summary: "Manage standalone cover, renewals, evidence and collections.",
    quickSteps: [{ title: "Create or import a case / 新增或导入", description: "Enter the plate and customer directly. Review imported listing rows before confirming." }, { title: "Record cover and evidence / 记录保障文件", description: "Keep policy dates, JPJ receipt and windscreen photos together. Prepare renewal values one month before expiry." }, { title: "Verify money separately / 核实收付款", description: "Confirm customer receipts only after checking actual funds. Record actual insurer payments independently." }],
    sections: [{ key: "cases", label: "Cases / 个案", kind: "section", audience: "Boss/Admin", purpose: "Keep each cover period and its documents traceable.", actions: ["Review renewal and outstanding alerts.", "Upload evidence before confirming a receipt.", "Review AutoCount rows before copying."], requiredItems: ["Plate, customer name and expiry date"], completeWhen: "Cover, documents and verified receipts are current.", warnings: ["Quotation sending is on hold pending the client sample.", "Declining a renewal stops future renewal reminders.", "AutoCount invoice knock-off remains manual."] }], completionReminder: "Verify the case, invoice and amount before confirming actual funds."
  },
  "/finance": financeManagementGuide,
  "/customer-360": customerGuide,
  "/leads": leadsGuide,
  "/audit-log": auditGuide,
  "/hr-salary": hrSelfServiceGuide,
  "/admin": adminGuide
};

export function moduleGuideForPath(path: AppRoutePath, roles: readonly string[]): ModuleGuideDefinition {
  if (path === "/insurance" && !roles.includes("BossAdmin")) {
    return {
      path: "/insurance", title: "Insurance & Road Tax / 保险路税", roleLabel: "Office Admin / 文员",
      summary: "Find insurance cases and update identity numbers.",
      quickSteps: [
        { title: "Find a case / 查找个案", description: "Search by plate or customer name." },
        { title: "Update identity / 更新号码", description: "Open Edit, enter the IC or company number and save. The field can be left blank." }
      ],
      sections: [{ key: "identity", label: "Identity numbers / 身份证号码", kind: "section", audience: "Office Admin", purpose: "Keep the case identity number current.", actions: ["Find the case and edit the number."], requiredItems: [], completeWhen: "The verified number is saved.", warnings: [] }],
      completionReminder: "Check the selected plate before saving."
    };
  }

  if (path === "/finance") {
    const canManageFinance = roles.includes("BossAdmin") || roles.includes("Finance");
    return canManageFinance ? financeManagementGuide : financeSalesGuide;
  }

  if (path === "/hr-salary") {
    if (roles.includes("BossAdmin")) return hrBossGuide;
    if (roles.includes("HrSalary")) return hrManagementGuide;
    return hrSelfServiceGuide;
  }

  if (path === "/admin" && roles.includes("HrSalary") && !roles.includes("BossAdmin")) return hrSettingsGuide;

  if (path === "/customer-360") {
    const canViewIdentity = roles.some((role) => ["BossAdmin", "Sales", "Loan", "Finance"].includes(role));
    return roles.includes("Delivery") && !canViewIdentity ? customerDeliveryGuide : customerGuide;
  }

  return guidesByPath[path];
}

export function moduleGuideTourStorageKey(path: AppRoutePath, userId?: string): string {
  const viewer = userId?.trim() || "anonymous";
  return `ysheng:module-guide:${MODULE_GUIDE_TOUR_VERSION}:${encodeURIComponent(viewer)}:${encodeURIComponent(path)}`;
}

export function shouldShowModuleGuideTour(storage: ModuleGuideStorage | null | undefined, path: AppRoutePath, userId?: string): boolean {
  if (!storage) return true;

  try {
    return storage.getItem(moduleGuideTourStorageKey(path, userId)) !== "seen";
  } catch {
    return true;
  }
}

export function markModuleGuideTourSeen(storage: ModuleGuideStorage | null | undefined, path: AppRoutePath, userId?: string): void {
  if (!storage) return;

  try {
    storage.setItem(moduleGuideTourStorageKey(path, userId), "seen");
  } catch {
    // Help remains available from the module button when browser storage is unavailable.
  }
}
