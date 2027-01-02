# YS Heng API Reference

The backend is a .NET 10 minimal API served from `services/api/src/YSHeng.Api`. JSON enum values are serialized as strings.

Base local URL:

```text
http://localhost:5000
```

## Health

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/health` | Public | Lightweight service health. |
| `GET` | `/health/ready` | Public | Readiness check including PostgreSQL connectivity. |

## Facebook Reel analytics

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| GET | /api/dashboard/facebook-reels | BackOffice + BossAdmin | Lifetime play totals sorted by vehicle model, Reel coverage, and per-Reel sync state. |
| GET | /api/facebook-reels/mapping-options | BackOffice + Sales or BossAdmin | Configuration presence and active make/model options. |
| POST | /api/facebook-reels/mappings | BackOffice + Sales or BossAdmin | Map an official Page Reel once. Send reel (numeric ID or direct HTTPS Facebook Reel link) and modelId (vehicle catalogue UUID). |

A null count means Meta has not returned a numeric lifetime play value. A failed refresh retains the last successful count and records its failure status. Model totals sum available counts and show how many mapped Reels contributed.

## WhatsApp notifications

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/whatsapp/queue` | BackOffice + BossAdmin | Masked paged queue; reports capture and validated sending readiness. Defaults disabled. |
| `POST` | `/api/whatsapp/consent` | BackOffice + BossAdmin | Record explicit consent/withdrawal and BM/English preference with evidence and staff audit. |
| `POST` | `/api/whatsapp/queue/{id}/retry` | BackOffice + BossAdmin | Requeue eligible known non-acceptance within remaining attempts, expiry, consent and approval gates; never unknown outcomes. |
| `POST` | `/api/whatsapp/queue/{id}/suppress` | BackOffice + BossAdmin | Suppress held/queued/retry-scheduled work; cannot recall submitted messages. |
| `GET` | `/api/whatsapp/webhook` | Verified callback token | Meta callback challenge; inactive by default. |
| `POST` | `/api/whatsapp/webhook` | Raw-body HMAC + configured WABA/sender | Apply opt-outs and monotonic statuses for known provider IDs; body limit 256 KiB. |
| `GET` | `/api/whatsapp/assistant/connection?staffUserId=...` | BackOffice + current account/roles | Read one's masked staff connection state. Only current BossAdmin may select another staff account. No-store response. |
| `POST` | `/api/whatsapp/assistant/connection` | BackOffice + current account/roles | Confirm phone and consent for English staff WhatsApp; issue a ten-minute single-use `link <code>`. Optional `manualLink: true` requests manual verification only when the English invitation template is unavailable and `manualLinkAvailable` is true in connection status. Manual setup returns `invitationState: NotRequested`, queues no invitation, and requires the configured business display number. Same-number inbound verification remains mandatory; staff roles and passwords do not change. |
| `POST` | `/api/whatsapp/assistant/disconnect` | BackOffice + current account/roles | Confirm disconnect for self or, for BossAdmin, selected staff. Revoke binding/pending challenge and suppress queued queries. |
| `GET` | `/api/whatsapp/assistant/webhook` | Separate verified callback token | Staff assistant challenge, independently disabled by default. |
| `POST` | `/api/whatsapp/assistant/webhook` | Raw-body HMAC + configured WABA/sender + verified staff | One-time linking, staff queries and commands, staff STOP and delivery receipts for both assistant replies and staff notifications. Receipts must match the configured sender, recipient and provider message ID. Customer consent remains separate. |
| `GET` | `/api/whatsapp/staff/connections` | BackOffice + BossAdmin | No-store batch connection summaries for Staff Users: `staffUserId`, authoritative `state`, optional masked number and `verifiedAt`. Rechecks current database admin access; contains no full number, verification command/hash, credential or message content. Expired challenges are Disconnected; a stale binding is RelinkRequired. |
| `GET` | `/api/whatsapp/staff/policies` | BackOffice + BossAdmin | List disabled-by-default staff categories, Singapore local schedule minute, lead days, threshold and separate sender/template/category readiness. `senderIssues` contains fixed, secret-free configuration reasons; `templateReadiness` gives `language`, `ready`, and `issues` for each required English template. These are local configuration checks, not live Meta validation. |
| `PUT` | `/api/whatsapp/staff/policies/{category}` | BackOffice + BossAdmin | Audit a validated category setting change. Body: `enabled`, `localMinuteOfDay`, `leadDays`, `thresholdPercent`; recipient role rules are server-owned. |
| `GET` | `/api/whatsapp/staff/history` | BackOffice + BossAdmin | Paged staff-only delivery history; filters: `from`, `to`, `staffUserId`, `category`, `status`, `page`. Pending records include a current `waitingReason` for schedule/retry, configuration/template, connection/role, daily attempt limit or expiry gates. Reads never dispatch, allocate attempts or change queue state. Submitted content remains separate from queued drafts. |
| `GET` | `/api/whatsapp/staff/diagnostics` | BackOffice + BossAdmin | No-store counts for missing due dates, unassigned deliveries, undated commissions, eligible/connected staff and unroutable workflow events. |
| `GET` / `PUT` | `/api/settings/debt-recovery-reminder-schedule` | BackOffice + BossAdmin | Read or set the monthly reminder day (1–31) and minutes after midnight in Malaysia (0–1439). The default is day 25 at 09:00. For a short month the reminder falls on the last day. |
| `GET` / `PUT` | `/api/whatsapp/staff/stock-listing` | BackOffice + BossAdmin | Read or save weekly Stock Listing preferences. Weekday uses Sunday=0 through Saturday=6. Send time uses minutes since midnight MYT. Eligible recipients are active Boss/Admin staff with verified WhatsApp connections. Delivery reports `XlsxTemplateUnsupported`. |
| `GET` | `/api/whatsapp/staff/limits` | BackOffice + BossAdmin | No-store `dailyAttemptLimit`, `dailyAttempts`, `dailyRemainingAttempts`, `adminConfigured`, `updatedAt`, and `blockedReason`. Saved admin limits take precedence over server defaults. |
| `PUT` | `/api/whatsapp/staff/limits` | BackOffice + BossAdmin | Persist and audit a positive integer `dailyAttemptLimit`, shared by staff, invitations and customer notifications. Daily usage is retained; lowering the cap may block subsequent attempts. The cap resets at Malaysia midnight. Attempts include retries and allocated submissions; they are not billed-message counts or provider charges. |

Capture, callback hosting and sending require separate explicit configuration. Approved templates and sender evidence remain required. A positive effective daily cap is required before dispatch; saved cap changes apply without restarting the worker. Receipt notices send a safe reference only, not a document or public download URL. Legacy drafts without a dedicated template reference stay held. See [dispatch configuration and activation boundary](plans/2026-09-27-foo-40-dispatch.md). No production switch is enabled by deployment.

The former private staff budget endpoint is retired and replaced by `/api/whatsapp/staff/limits`; the portal and API must be updated together. Legacy `WhatsAppDispatchBudgetSettings` names and its `MonthlyBudgetSen` / `MaximumCostPerAttemptSen` columns remain in storage unchanged. Existing monthly usage rows and `ReservedCostSen` values are preserved and no longer incremented or used as dispatch gates. Configuration keys `WhatsApp:BudgetOwner`, `MonthlyBudgetSen`, `MaximumCostPerAttemptSen`, and `CostCeilingConfirmed` remain bindable for compatibility but are inert. None are exposed as active settings, spending, remaining budget, or billing evidence. No schema migration is required.

Staff capture and sending have independent `WhatsApp:StaffCaptureEnabled` and `WhatsApp:StaffSendingEnabled` switches; neither enables customer sending. Staff dispatch also requires a verified active binding, the exact role used to compose the message, an enabled category, an approved template for the message and a current business-facts validator. Due, OCR, HR and workflow validators are integrated; category settings alone still cannot bypass sender, template or recipient readiness. Enrollment invitations use a separate `Enrollment` outbox audience, enabled only by `WhatsApp:InvitationEnabled` and an approved `staff_invite_v1` template; this does not enable customer or connected-staff notices. The approved invitation has one fixed generic body parameter and no command, hash, link secret, or customer content. Its accepted/sent/delivered/read/failure evidence appears as `StaffInvitation` in BossAdmin message history, separately from reminder settings. Invitation delivery is not verification.

A new leave submission can queue `ysheng_leave_approval_v1` for verified Boss/Admin and HR/Salary approvers under the Leave approvals policy. The sender rechecks the triggering request is still actionable, puts it first, and includes the eligible pending count and up to three names and date ranges. Unused request fields say `None`. A submission notification expires one hour after creation. The scheduled pending-leave summary uses its own template and timing.

The day-before inspection appointment notice uses `ysheng_inspection_appointment_v1` with the linked appointment confirmation PDF and an English sentence giving the vehicle and appointment date. It includes the stored local appointment time when available. Report expiry and rebooking reminders use the general staff notice template.

Workflow mutations now capture immutable `WhatsAppWorkflowEvents` source intents in the same database transaction: vehicle intake, explicit listing-approval request (`POST /api/vehicles/{id}/request-publication-approval`), actual delivery release, delivery invoice-update request, and Finance receipt/reference/evidence/reconciliation changes. The approval-request endpoint is available to authenticated `Vehicles` staff only for an available, private, unapproved vehicle; it does not approve or publish it, and repeats conflict while open. Sales receipt intents use the canonical vehicle assignee at capture and suppress after reassignment or role loss; content is fixed EN/BM status wording without amounts, receipt number, buyer or customer details. These source intents are not sent by themselves. FOO-200 connects their outbox staging and current-facts dispatch validation. A listing request may be explicitly renewed after its 24-hour expiry; it is never automatically resent.

The history response is `{ items, page, total }`, with at most 25 items per page. `from` and `to` are inclusive `YYYY-MM-DD` dates in Asia/Singapore; lifecycle timestamps are UTC Unix seconds. Each item includes staff name, masked number, category, state, immutable scheduled time, available acceptance/sent/delivered/read/failure/suppression times, failure reason and `canRetry` (currently false). `submittedBody` is null before an attempted send, then stores the exact text parameter submitted to the approved template alongside `submittedTemplateName` and `submittedLanguage`; it is not regenerated from current facts or a claim about Meta's fixed template wording. Verification commands are excluded from this path. An accepted provider request is `Accepted`; only signed callback evidence advances it to `Sent`, `Delivered` or `Read`. Unknown outcomes remain unretried for reconciliation.

## Staff WhatsApp sales commands

These commands use the verified staff assistant callback and current account checks, independently of customer notifications. They do not grant access to the full vehicle, loan or delivery workboards. English command words work with English or Bahasa Malaysia replies.

| Command | Read-only answer |
| --- | --- |
| `help` / `menu` | Full grouped text guide / native interactive service list with text-guide fallback if the provider rejects the list. |
| `stock toyota vios under 50000 page 1` | Public available stock matching every search word, asking price at or below RM50,000, five results per page. Budget and page are optional; unset prices are excluded when a budget is provided. |
| `vehicle ABC1234` | Internal vehicle status, asking price and stock location. |
| `share ABC1234` | Customer-safe text for a management-approved, public, available listing; returns to the employee for manual forwarding. |
| `loan ABC1234` | Current confirmed buyer's loan stage, required document categories and next team action. Historical buyers are excluded and ambiguous applications require Loan-team clarification. |
| `delivery ABC1234` | Planned/scheduled or actual handover date plus preparation blockers. Preparation completeness is not release authorization. |
| `deliveries today` / `deliveries tomorrow` / `deliveries next 7 page 2` | Paged scheduled handovers, Malaysia dates and times, excluding preliminary/cancelled/released schedules. |
| `due page 1` / `due page 2` | Role-scoped current due digest, seven items per page including overdue items. Sales sees only deliveries assigned to their canonical vehicle Sales user; BossAdmin sees the full finance and delivery digest. Each page supplies the next exact command. |
| `language en` / `language ms` | Legacy commands confirm staff WhatsApp uses English. |
| `test` / `stop` | Check staff connection / disconnect it. Reconnection requires a new verified link. |

Pages are explicit and stateless; send the continuation command shown in the reply. Results reflect the current records at each query, so changes to stock or schedules can change later pages.

The guide counts the supported enquiries available to the employee: six for ordinary staff, eight for Finance, and ten for BossAdmin; combined roles do not duplicate them. The list groups Vehicles, Loans and delivery, Finance, and Management within ten service rows. Selecting a row returns syntax and a copyable example, then the employee sends that complete command. Menu IDs are fixed allowlisted names, contain no record data, and are checked against current roles again at dispatch. Unknown IDs receive generic guidance. Utilities (`help`, `menu`, `language`, `test`, `stop`) are separate from enquiry counts. The text-only `due` utility appears only for BossAdmin and Sales, keeping the native list within Meta's ten-row limit. An overflowing daily digest points to `due page 1`, from which every remaining current item is reachable. The verified-link welcome uses the same text catalogue.

### Staff WhatsApp finance commands

Finance commands require a verified, active staff connection and current database roles. Help lists only commands allowed for the employee. Authorization is checked before retrieval and again before sending; self-onboarding never grants a role.

| Command | Role | Read-only answer |
| --- | --- | --- |
| `collections ABC1234` | Finance or BossAdmin | Current receivable, reconciled collections, pending collections separately, and outstanding balance. Uses canonical buyer/invoice authority; missing or conflicting data requires Back Office review. Legacy records do not imply reconciled amounts. |
| `settlement ABC1234` | Finance or BossAdmin | Seller settlement direction, recorded amount, deadline and marked completion status. Supplier invoices and bank-loan payment evidence are not included. |
| `profit` / `profit month` / `profit today` | BossAdmin | Period sales and sold-vehicle margin on the dashboard calculation basis, not accounting or cash profit. |
| `profit 2026-08` / `profit 2026-08-01 2026-08-31` | BossAdmin | Named-month or inclusive date-range sales and margin. |
| `dashboard` with the same periods | BossAdmin | Selected-period sales/margin, separated from current operational balances. |

Bare `profit`/`dashboard` defaults to month-to-date; `pastmonth` or `past month` selects the previous calendar month. Dates use Malaysia UTC+08; the reply echoes the resolved period. Current-month queries end today. Invalid/reversed ranges, future periods and custom ranges over 366 days are rejected. A historical period does not create historical outstanding-balance snapshots. Sold-vehicle margin uses recorded costs and can change when those costs change; it does not measure cash received.

Only reconciled collections reduce balances. Pending and reversed collections, receipts, and cash handovers are not counted again as separate cash. A loan approval is not a bank disbursement; a reversal is not proof of a refund. Replies omit customer identity, bank references, private record IDs, notes and documents. No financial writes, approvals or exports are supported.

Boss Admin can record money received from a financing bank in one private WhatsApp message. From the number linked in **My WhatsApp**, attach the bank slip as a PDF or photo. Use the exact sales invoice number, amount received in RM, bank transaction reference and payment date in the caption.

```text
disburse YSH-INV-2026-000123 | 12500.00 | BANK-REF-123 | 2026-12-06
```

Send the message once the money is in the company account. The command links the proof, reconciles the collection and issues the official receipt together. The reply gives the receipt number, amount received and outstanding invoice balance. Resending the same slip and details returns the existing receipt. To correct a posting, Boss Admin opens **Finance → Sales Invoices & Collections**, selects the collection and uses **Reverse** with a reason. This voids the receipt and restores the balance.


Ambiguous plate-level finance records return review guidance. Dashboard balances identify validated V2 receivables and seller settlement records; if legacy, mismatched or ambiguous records are excluded, replies label the amounts as partial subtotals with review counts rather than complete balances. Internal offsets never imply a seller cash transfer.

`WhatsAppAssistant:PublicSiteUrl` is an optional HTTPS public website origin used for listing links. Invalid or absent configuration yields no guessed URL. This value is not a webhook or API URL. Existing sender/identity configuration and enable switches remain unchanged.
`WhatsAppAssistant:BusinessDisplayNumber` is the international digits-only public WhatsApp business number used solely for the portal's prefilled `wa.me` verification link. It is distinct from Meta's numeric `PhoneNumberId`; invalid or absent configuration removes the link and leaves a copy-command fallback. A new challenge is valid for ten minutes and is stored only as a hash. Creating it atomically stages an enrollment invitation when the independently approved invitation sender is ready; otherwise the API returns a conflict without issuing a command. The portal status reports the invitation's provider/callback state separately from `AwaitingVerification` or `Connected` and polls only while the challenge is live.

Bounded invalid text from verified staff receives command guidance at most once per employee per minute, within existing daily quotas. Only an allowlisted command name is retained for recovery; raw unrecognised text is not persisted or echoed. Unbound senders receive no business replies. At the daily quota, further replies remain suppressed.

Loan and delivery summaries omit customer identity, private reasons, document names/references and financial amounts. Delivery preparation uses the existing document-ownership and expiry rules; the Delivery team must still verify all release gates, assignment and authorization in its protected workboard.

## Authentication

ASP.NET Identity cookie authentication is mounted under `/api/auth`.

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| `POST` | `/api/auth/login?useCookies=true` | Public | Staff login through Identity cookie auth. |
| `POST` | `/api/auth/logout` | Authenticated | Sign out current staff session. |
| `GET` | `/api/auth/me` | Authenticated | Return current staff identity and roles. |

## Public Website

Public endpoints are unauthenticated and must not expose purchase price, refurbishment, commission, audit, or internal workflow data.

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/public/vehicles` | List public `Available` vehicles. |
| `GET` | `/api/public/vehicle-catalog/models` | List active, admin-maintained make/model options for public vehicle filters. |
| `GET` | `/api/public/vehicles/{id}` | Fetch one public available vehicle. |
| `GET` | `/api/public/vehicles/{id}/photo` | Return the latest public thumbnail/photo for a public available vehicle. |
| `GET` | `/api/public/vehicles/{id}/photos` | List public gallery photo metadata for a public available vehicle. |
| `GET` | `/api/public/vehicles/{id}/photos/{photoId}` | Return one full public gallery photo for a public available vehicle. |
| `POST` | `/api/public/leads` | Create a public lead for a visible available vehicle. |
| `POST` | `/api/public/contact-enquiries` | Create a general website contact enquiry for Sales triage. |
| `POST` | `/api/public/budget-searches` | Check approved, publicly available stock against an estimated vehicle budget. |
| `POST` | `/api/public/showroom-enquiries` | Create a no-login in-store QR showroom enquiry. The API records the server-owned `in-store-qr` source and stores vehicle preferences in the lead message for Sales triage. |

`GET /api/public/vehicles` returns the compact inventory DTO. `GET /api/public/vehicles/{id}` additionally returns optional `descriptionMarkdown`, the staff-authored public listing description. It is returned only after the existing visible-and-available vehicle filter; it must contain marketing copy only and never internal vehicle, customer, finance, repair, audit, or workflow information.

Public lead payload:

```json
{
  "vehicleId": "guid",
  "customerName": "Buyer name",
  "phone": "012-3456789",
  "message": "Optional enquiry",
  "sourcePage": "/vehicles/guid?utm_source=facebook",
  "sourceReferrer": "https://facebook.com/",
  "sourceCampaign": "utm_source=facebook&utm_campaign=vios"
}
```

`sourcePage`, `sourceReferrer`, and `sourceCampaign` are optional public enquiry attribution fields. The API trims them, stores at most 500 characters each, and keeps them on the lead record for Sales triage. They must not contain internal back-office URLs or private workflow data.

Public contact-enquiry payload:

```json
{
  "customerName": "Buyer name",
  "phone": "012-3456789",
  "message": "I would like help choosing a vehicle.",
  "sourcePage": "/contact?utm_source=facebook",
  "sourceReferrer": "https://facebook.com/",
  "sourceCampaign": "utm_source=facebook&utm_campaign=showroom"
}
```

`customerName`, `phone`, and `message` are required. `message` is limited to 2,000 characters. General contact enquiries use no vehicle link and appear in the Sales lead queue as `Website contact enquiry`; the public response returns only the new enquiry ID.

The FAQ calculator sends a whole-ringgit `vehicleBudget` between RM1 and RM2,000,000 to `POST /api/public/budget-searches`. It keeps take-home pay in the browser. The response contains `hasMatch` and a `searchId` for zero-match results. Search records retain the RM10,000 budget band, search time, match outcome, and any resulting enquiry ID. The endpoint allows 30 searches per minute per client IP.

A no-match enquiry sends `budgetSearchId` and the customer-confirmed `vehicleBudget` with the usual contact fields. The API accepts the search ID for 24 hours and records the lead as `faq-budget-no-match`. Repeating a successful submission with the same search ID returns the same enquiry ID.

Showroom QR enquiry payload:

```json
{
  "vehicleType": "SUV",
  "preferredBrand": "Toyota",
  "preferredModel": "Harrier",
  "budgetRange": "RM50k–RM80k",
  "customerName": "Buyer name",
  "phone": "012-3456789",
  "email": "buyer@example.com"
}
```

`vehicleType`, `budgetRange`, `customerName`, and `phone` are required. The email is optional. This endpoint does not accept an arbitrary source value: it writes the stable `/showroom-enquiry` page and `in-store-qr` source for Sales triage, and its response returns only the new enquiry ID.

## Back-Office Role Policies

All `/api/*` back-office routes require the broad `BackOffice` role policy first. Module policies then narrow access:

| Policy | Roles |
| --- | --- |
| `BossAdmin` | `BossAdmin` |
| `Dashboard` | `BossAdmin` |
| `Vehicles` | `BossAdmin`, `Sales` |
| `VehicleRead` | `BossAdmin`, `Sales`, `Loan`, `Delivery`, `Finance`, `Repair` |
| `CustomerRead` | `BossAdmin`, `Sales`, `Loan`, `Finance` |
| `CustomerProfile` | `BossAdmin`, `Sales`, `Loan`, `Delivery`, `Finance` |
| `OwnerRead` | `BossAdmin`, `Sales`, `Finance` |
| `Sales` | `BossAdmin`, `Sales` |
| `Repairs` | `BossAdmin`, `Repair` |
| `Loans` | `BossAdmin`, `Loan` |
| `Deliveries` | `BossAdmin`, `Delivery` |
| `Finance` | `BossAdmin`, `Finance` |
| `CashCustody` | `BossAdmin`, `Sales`, `Finance` |
| `HrSalary` | `BossAdmin`, `HrSalary` |

## Vehicle Intake And Contacts

| Method | Path | Policy | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/vehicles` | `Vehicles` | Full vehicle records for Boss/Admin and Sales, returned newest intake first using `intakeAt` (falling back to `intakeDate`), including `purchasePrice` (real acquisition price), optional `modifiedPurchasePrice` (internal adjusted cost used for margin/profit), and read-only `repairCost`: final repair-job cost when present, otherwise the intake refurbishment total. |
| `GET` | `/api/vehicles/stock-export?source=all\|MY\|CAR\|YS\|KLG&includeSold=false` | `BossAdmin` | Slide 18 stock list. Excel is the default. `format=pdf` returns a paginated PDF with the same filters and fields. The customer layout orders the columns as row number, intake date, vehicle number, model, year, purchase source, blank, bank loan and spare key. A and F–H have blank headers. Defaults to current stock. TIN, costs and owner/customer details are excluded. |
| `GET` | `/api/vehicle-catalog/models` | `Vehicles` | List active and inactive make/model catalogue entries. |
| `POST` | `/api/vehicle-catalog/models` | `Vehicles` | Add a make/model option for public filters. |
| `PUT` | `/api/vehicle-catalog/models/{id}` | `Vehicles` | Edit or deactivate a make/model option without changing existing vehicle records. |
| `POST` | `/api/vehicles` | `Vehicles` | Create an available vehicle intake with required non-blank `chassisNumber` and `engineNumber`, and an optional `intakeAt` timestamp. When the timestamp is omitted, the server records the current UTC time; `intakeDate` is kept in sync with the Singapore calendar date. Missing identifiers return `chassis_number_required` or `engine_number_required`. Sales-created vehicles remain pending and private; only Boss/Admin can submit approval. |
| `POST` | `/api/vehicle-intakes` | `Vehicles` | Multipart intake with `request` JSON (including required non-blank `vehicle.chassisNumber` and `vehicle.engineNumber`, plus optional `intakeAt` timestamp), the reviewed seller NRIC image in `identityCard`, and optional reviewed VOC PDF/image in `voc`. Validates both files before writes, then atomically creates the available vehicle, seller-owned documents, optional confirmed new previous owner, and optional unpaid seller-settlement reminder. A new owner must match the vehicle owner ID and have a confirmed IC number; including the settlement requires Finance or Boss/Admin access. For a positive trailer fee, parking fee, late charge or discount on dealer intake, Boss/Admin supplies its purchase document in the same request. Several fees can reference one uploaded document. |
| `POST` | `/api/owner-intakes/identity-card-preview` | `Vehicles` | Analyze an in-memory seller NRIC image, return editable OCR values, and return an exact existing-owner match when the normalized IC number is already recorded. The preview image is not persisted by this endpoint. |
| `POST` | `/api/vehicle-intakes/voc-preview` | `Vehicles` | Analyze a multipart `file` VOC/car-card PDF or image before vehicle creation and return `{ result }`. Uses the configured OCR provider, quota and content validation. Does not create a vehicle, Owner, document or OCR job; quota and preview audit records remain. |
| `PUT` | `/api/vehicles/{id}` | `Vehicles` | Update vehicle intake, chassis/engine identifiers, internal adjusted purchase cost, and public status without changing its workflow-owned status. A new or changed positive trailer fee, parking fee, late charge or discount requires a linked purchase document belonging to that vehicle. A previously recorded fee without evidence can remain untouched during an unrelated edit. Sales may correct price while an intake is unapproved, but only Boss/Admin may reprice approved stock. Changing the selling price always revokes management approval and public visibility in that request; Boss/Admin must approve the unchanged new price in a later action. Once any Finance receivable exists, the selling price is immutable, while unrelated vehicle details remain editable. Other approval changes require Boss/Admin, and unapproved vehicles are always private. |
| `GET` | `/api/vehicle-lookup` | `VehicleRead` | Plate/year/make/model/status and linked customer ID lookup for authorized workflow selectors and customer-profile hand-off. |
| `GET` | `/api/vehicles/{id}/stock-movements` | `VehicleRead` | List stock owner, status, location, selling-price, approval, and visibility movement history with actor, timestamp, previous value, new value, and reason. |
| `GET` | `/api/customers` | `CustomerRead` | Customer lookup/list. |
| `GET` | `/api/customers/profile-options` | `CustomerProfile` | Canonical customer ID, name and phone choices for the Customer 360 selector. Delivery-only users receive only customers with a linked delivery schedule. |
| `GET` | `/api/customers/{id}/profile` | `CustomerProfile` | Read-only Customer 360 aggregate over linked source records. Identity, loan, delivery, finance, enquiries, and document metadata are returned only for sections the caller's role is already allowed to access. Delivery-only users receive a `404` unless the customer has a linked delivery schedule. Delivery evidence must match both a delivery shown in the profile and that customer. Finance payments include canonical `collectedAmount`, `balanceAmount`, and `receivableStatus`; receipts include nullable `cashHandoverId`/`collectionTransactionId`, `isVoided`, and nullable `collectionStatus`. Missing documents retain `sourceModule`, `sourceRecordId`, and `isActiveBlocker`; terminal workflow and general history gaps are historical exceptions. Document and receipt content remains on its existing protected download URL. |
| `POST` | `/api/customers` | `Vehicles` | Create customer. |
| `PUT` | `/api/customers/{id}` | `Vehicles` | Update customer. |
| `GET` | `/api/owners` | `OwnerRead` | Previous-owner lookup/list. |
| `POST` | `/api/owners` | `Vehicles` | Create previous owner. Normalized phone and non-empty IC numbers must be unique. |
| `PUT` | `/api/owners/{id}` | `Vehicles` | Update previous owner while preserving normalized phone and IC uniqueness. |
| `GET` | `/api/purchase-invoices` | `PurchaseAccountingRead` | List purchase invoices with current classified lines. Owner-acquisition invoices additionally include source type, Owner ID, current revision number and the current revision snapshot; PDF bytes are excluded from JSON. |
| `POST` | `/api/purchase-invoices` | `Vehicles` | Retained legacy supplier-record route. Requires an active supplier and staff-provided number/dates; classified lines must equal the total. Does not generate a PDF or accept owner-acquisition or revision metadata. New Owner-based invoices use the generate route. |
| `PUT` | `/api/purchase-invoices/{id}` | `Vehicles` | Update a legacy draft purchase invoice and replace its classified lines. Finance-confirmed legacy invoices remain immutable. Generated Owner invoices must use the revision route. |
| `POST` | `/api/vehicles/{vehicleId}/purchase-invoice/generate` | `Vehicles` + `BossAdmin` | Generate one formal purchase invoice per vehicle intake; retries return the existing invoice. Uses `modifiedPurchasePrice` when present, otherwise legacy `purchasePrice`, and checks `expectedPurchasePrice` against that value. Private acquisitions require `expectedOwnerId`; dealer sources require an active `expectedSupplierId` and use the company seller snapshot. Both require a Boss-confirmed intake and matching `expectedIntakeDate`. KSA vehicles must be Sold. Supplier invoice number/date and discount reference are optional. The reviewed dealer fee/discount snapshot and expected net invoice total can be supplied; mismatches return a stale-source conflict before issuance. |
| `POST` | `/api/purchase-invoices/{id}/revisions` | `Vehicles` | Correct a generated invoice using `expectedRevision`, a mandatory `reason`, dates, seller display details and classified lines. Creates the next full snapshot and PDF, retains previous versions, and resets current Finance confirmation. Source vehicle/Owner IDs and official number stay fixed; master records are not changed. |
| `GET` | `/api/purchase-invoices/{id}/revisions` | `PurchaseAccountingRead` | List version snapshots and classified lines with author, timestamp, correction reason and version-specific Finance review evidence. PDF bytes are excluded. |
| `GET` | `/api/purchase-invoices/{id}/revisions/{revisionNumber}/content` | `PurchaseAccountingRead` | Download the exact retained PDF revision. Access is authenticated and audited; later corrections do not replace these bytes. |
| `POST` | `/api/purchase-invoices/{id}/confirm-accounting` | `Finance` | Confirm the reviewed current invoice and lines for accounting review/export. Generated invoices require the query parameter `expectedRevision`; stale confirmation is rejected. Legacy calls may omit it. Confirmation evidence stays associated with the reviewed revision. |

New Vehicle intake VOC scanning is optional and appears before the required vehicle fields in the first step. It accepts English PDF, JPG, PNG or WebP within the existing 10 MB document limit. A PDF must have consistent MIME/extension, parse successfully, be unencrypted and contain 1-15 pages; rejected PDFs return `voc_pdf_malformed`, `voc_pdf_encrypted`, `voc_pdf_page_count_invalid`, `voc_pdf_page_limit_exceeded`, `voc_mime_mismatch` or `voc_extension_mismatch` as applicable. Image validation retains existing `ocr_image_*` errors. The seller NRIC preview remains image-only.

The preview fills only blank draft fields after staff explicitly apply the reviewed values. A different existing value requires an explicit per-field replacement choice. Registered Owner text is reference-only. Nothing is saved or approved by preview/apply; the final intake persists the selected original evidence. Empty manual-entry fallback is not a successful OCR result, and preview/intake does not fabricate a persistent OCR review job from client-supplied extraction data.

VOC extraction recognizes JPJ Malay field headings and paired label/value columns, including observed OCR variants with omitted slashes, leading colons and watermark text. Plate candidates must be complete values; certificate serials and attached ambiguous suffixes are not truncated into plates. Manufacture year is read from the body/year row, including a slash misread as `1` or `I`, and stays separate from the registration date. The Google layout mapper warns about unusual chassis length or ambiguous VIN characters without correcting identifiers automatically.

Slashless make/model values require a known catalog make. In New Vehicle intake, a recognized active Make can fill empty Make/Model selectors even when the model is unknown. A unique one-letter model near-match is displayed only as a suggestion; staff must check the original and select the model. Manual entries remain unchanged. Unsupported or ambiguous fields remain available for manual entry. These rules do not remove the staff review step or guarantee every VOC layout.

IC address extraction excludes standalone card-number lines, including IC/NRIC/NO labels and MyKad or Kad Pengenalan headings. Real street numbers remain intact. A no-house-number locality address requires a recognized locality marker, five-digit postcode and supported Malaysian state; incomplete or unsupported locality forms remain available for manual entry rather than being inferred.

Generated Purchase Invoices use `OwnerAcquisition`; existing supplier records remain `LegacySupplier` without automatic conversion or historical PDF backfill. A correction keeps the official number and increments the visible revision. The invoice total is derived from positive classified lines, and seller corrections affect only that invoice snapshot. Issuance and correction do not approve, pay, settle or reconcile anything. The AutoCount workbook remains a manual review artifact: Acquisition rows distinguish Private and Company sellers and retain the issued seller snapshot. Creditor mapping must be confirmed rather than guessed. Exporting does not mark an invoice as keyed into AutoCount.

For classified purchase lines, `Amount` is the persisted net line total. `DiscountAmount` is a non-negative native AutoCount discount amount and defaults to zero for existing rows; it is not added to the invoice total. AutoCount export writes `UnitPrice = Amount + DiscountAmount`, `Discount = DiscountAmount`, and therefore preserves `UnitPrice - Discount = Amount` without changing historical issued totals or snapshots.

System numbering skips normalized existing legacy numbers and reserves the `YSH-PINV-YYYY-NNNNNN` format against new legacy writes. A previously used legacy number may remain unchanged. Stale expected Owner/price/intake inputs return HTTP 409 when canonical source data is otherwise valid; missing or invalid source data returns HTTP 400.

Owner-invoice revision requests allow at most 100 classified lines, each with a recognized `PurchaseInvoiceLineType`, a description up to 500 characters, a positive net amount up to RM10 million and an optional non-negative `DiscountAmount` up to RM10 million. Canonical issue prices, discount amounts and revision line amounts must have at most two decimal places; fractional cents return structured precision errors without issuing or silently rounding a PDF. The reason is at most 500 characters; seller fields and payment reference are at most 200, and seller address at most 1,000. Validation is performed before creating a revision. Version metadata includes readable `createdBy` and `accountingConfirmedBy` labels, their timestamps and separate staff user-ID fields for audit correlation. Historical PDFs and prior-version confirmation evidence are retained.

## Stored Document Review Resume

| Method | Path | Policy | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/dashboard/document-reviews` | `BackOffice` + `Dashboard` (Boss/Admin) | Return `{ items }` for stored OCR jobs that remain resumable through their linked module workflow. Retained for compatibility; the Dashboard does not render a pending-review tile or count. |
| `GET` | `/api/dashboard/document-reviews/{jobId}` | `BackOffice` + `Dashboard` (Boss/Admin) | Revalidate one stored review before module resume and before first application; return HTTP 409 when it is no longer resumable. |

Rows contain metadata needed to reopen the original Loan LOU or Repair receipt workflow without reuploading or rerunning OCR. They do not contain extracted identity values, raw OCR text, or original file bytes. Existing module permissions, target validation, manual correction, partial-save retry behavior, and protected document endpoints remain in force.

## Shared Operations Calendar

| Method | Path | Policy | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/operations-calendar?from=YYYY-MM-DD&to=YYYY-MM-DD` | `BackOffice` | Shared Dashboard calendar with delivery dates, booked inspection appointments, assigned tasks and staff availability. Non-Boss users see only their assigned tasks; inspection events exclude costs and documents. The inclusive date range must be ordered and contain at most 93 days. |
| `POST` | `/api/operations-calendar/tasks` | `BackOffice` + Boss/Admin | Create an assigned task with `title`, optional `description`, `assignedToUserId`, `startDate`, `endDate` and optional paired `startTime` / `endTime`. |

Task dates use `YYYY-MM-DD`; times use `HH:mm:ss` in Malaysia local time (MYT), without UTC conversion. Both times must be supplied together and the end datetime must be later than the start. Existing date-only tasks remain supported. Calendar task events return their original date range and optional `startTime` / `endTime` as `HH:mm`. Task clock times do not change the Boss/Admin-configured reminder sending schedule.

Each event contains `id`, `kind`, `title`, `startDate`, `endDate`, `time`, `status`, `customerName`, `customerContact`, and `customerAccess`. Delivery events use the delivery ID, plate number, scheduled date/time, and delivery status; cancelled deliveries are excluded. Staff with `CustomerRead` receive the linked customer's name and contact. Other authenticated staff receive only `Customer linked` with no contact, while deliveries without a linked customer return `No customer linked`. Approved leave and business trips remain staff availability (`Busy`), with `availabilityKind` set to `Leave` or `BusinessTrip` for the Day Agenda labels On Leave / 休假 and Business Trip / 出差. Other event kinds return null. Older Busy entries without this field keep the generic Busy label. Detailed leave types, reasons, medical information, trip details, customer, and Finance details are excluded. Busy events have null time and status, and null customer fields.

The portal shows a selected-day agenda beside the calendar on desktop and in a bottom drawer after selecting a date on mobile. Only Boss/Admin and Delivery users receive an Open delivery action. It opens the exact delivery record; Delivery API authorization is unchanged. A calendar read does not grant access to the management dashboard or private delivery details.

## Uploads

Vehicle photos and documents are stored in PostgreSQL blobs with metadata, checksum, uploader, MIME type, and linked vehicle. Repair invoices, payment evidence, and delivery evidence may also be linked to their exact workflow record. Vehicle photos generate cached thumbnails. ASP.NET multipart parsing has a small overhead allowance above the 10 MB document payload ceiling, then endpoint-specific validation enforces the 10 MB document and stricter 5 MB photo limits.

| Method | Path | Policy | Purpose |
| --- | --- | --- | --- |
| `POST` | `/api/vehicles/{id}/photos` | `Vehicles` | Upload vehicle photo, max 5 MB. |
| `DELETE` | `/api/vehicles/{id}/photos/{photoId}` | `Vehicles` | Permanently delete a saved vehicle photo and its thumbnail. |
| `GET` | `/api/vehicles/{id}/photos` | `BackOffice` | List photo metadata. |
| `PUT` | `/api/vehicles/{id}/photos/order` | `Vehicles` | Save the complete display order for the vehicle's website photos. |
| `GET` | `/api/vehicles/{id}/photos/{photoId}/content` | `BackOffice` | Download original photo content. |
| `POST` | `/api/vehicles/{id}/documents?category={FileCategory}&repairJobId={id}&paymentRecordId={id}&collectionTransactionId={id}&deliveryScheduleId={id}&inspectionId={id}` | Category-specific role | Upload document, max 10 MB. Repair, delivery and inspection workflow links are exclusive. Collection evidence requires both `paymentRecordId` and `collectionTransactionId`; delivery categories require `deliveryScheduleId`; a new VOC may be linked to a delivery schedule for Delivery-role upload/view; inspection receipt, appointment-confirmation and report categories require `inspectionId`. The server verifies each linked record and route vehicle before storing the evidence. |
| `GET` | `/api/vehicles/{id}/documents` | Category-specific role | List document metadata visible to the signed-in department. |
| `DELETE` | `/api/vehicles/{id}/loan-documents/{documentId}` | Category-specific role | Remove a document from the selected vehicle's Loan checklist. The server rejects cross-vehicle and non-Loan categories, removes linked OCR jobs, and records an audit entry. |
| `POST` | `/api/loans/{id}/agreement-signing-date` | BossAdmin | Backfill a missing signing date on a Done loan with `{ "agreementSignedAt": "YYYY-MM-DD", "reason": "..." }`. The date cannot be future and the reason is required (maximum 500 characters). The action records the actor, date and reason and cannot overwrite an existing signing date; an exact retry by the same actor is idempotent. No customer notification is sent. |
| `GET` | `/api/vehicles/{id}/documents/{documentId}/content` | Category-specific role | Download document content visible to the signed-in department. |
| `POST` | `/api/documents/{documentId}/ocr-jobs` | Category-specific role | Start Google Document AI analysis for the authorized uploaded document category, including IC, VOC, invoice, and receipt review. |
| `GET` | `/api/ocr-jobs/{jobId}` | Category-specific role | Read OCR job status, progress, original extracted draft fields, saved reviewed values, field-level changes, and reviewer audit data. |
| `PUT` | `/api/ocr-jobs/{jobId}/review` | Category-specific role | Save staff-reviewed OCR fields and line items. The server preserves every original-versus-reviewed difference, reviewer identity, timestamp, and field-accuracy counts before values are applied to operational records. |
| `GET` | `/api/vehicles/{id}/ocr-jobs` | Category-specific role | List captured OCR data for uploaded vehicle documents visible to the signed-in department. |

OCR runtime:

- IC extraction returns customer name, IC number, and address. VOC extraction returns registration, chassis, engine, make, model, year, and registered-owner suggestions. Invoice and receipt extraction retains the existing finance and supplier fields. Repair-invoice extraction also proposes repair-part and repair-detail values from recognized line items so the reviewer can populate the Repair task form.
- The back-office review drawer shows field confidence and pre-fills a current master value when it conflicts with AI output. Staff edit the final value directly and save one review; there is no accept/reject choice. The server keeps the original output, reviewed result, and every field/line-item difference. OCR field accuracy is calculated from all non-empty extracted or reviewed values: unchanged values are correct; changed, added, and removed values are corrections.

- Google Document AI is the only runtime OCR provider. Configure `Ocr__GoogleDocumentAi__ProjectId`, `Location`, and `DefaultProcessorId`; the deployment environment uses the equivalent `GOOGLE_DOCUMENT_AI_*` values.
- Configure `InvoiceProcessorId` for purchase, repair, and payment invoices and `ExpenseProcessorId` for payment receipts. When either specialized processor is absent, OCR falls back to `DefaultProcessorId` and adds a review warning.
- Authentication uses Google Application Default Credentials and the `cloud-platform` OAuth scope. The production container reads a least-privilege credential from `/run/secrets/google-document-ai.json`; never store credential JSON in source control or an environment-file value.
- The backend sends validated image bytes to Google Document AI. VOC accepts JPG, PNG, WebP and validated English PDFs in both intake preview and existing-vehicle document review; PDFs are sent as the original `application/pdf` raw document, not converted to images. The existing-vehicle picker supports direct evidence upload without OCR; the optional OCR review remains available only where an extraction workflow is explicitly chosen. The picker enforces the existing 10 MB document limit and the 1-15 readable, unencrypted page VOC contract. IC remains image-only. OCR review stays explicit because valid extraction can still be semantically wrong; uploading evidence does not itself apply or approve master data. Empty extraction is not presented as ready. Partial review/target-save failures retain the reviewed values and expose a retry of the remaining step.
- Local and production OCR both require Google Document AI configuration and Application Default Credentials; there is no local/mock runtime fallback.
- Before OCR calls an external provider, the API reserves one usage unit against the server-side OCR limits. Exhausted or disabled limits return `429` with a structured `message`; a provider-attempted request remains counted even if the provider later fails.

Document upload ownership:

| Category | Uploader roles |
| --- | --- |
| `PurchaseInvoice` | `BossAdmin` |
| `Voc`, `IdentityCard`, `ApDocument`, `StatusReceipt` | `BossAdmin`, `Sales` |
| `LoanOriginalDocument` | `BossAdmin`, `Sales` (first or replacement original when the case has no original evidence) |
| `LoanEditedDocument`, `LoanDocument` (LOU) | `BossAdmin`, `Loan` (multiple edited/LOU files; a valid same-loan LOU satisfies completion, while edited copies remain optional) |
| `DeliveryDocument`, `HandoverPhoto`, `SignedHandover`, `Policy`, `RoadTaxReceipt`, `InspectionReceipt`, `InspectionAppointmentConfirmation`, `InspectionReport`, `WindscreenPolicy` | `BossAdmin`, `Delivery` |
| `RepairInvoice` | `BossAdmin`, `Repair` |
| `PaymentReceipt`, `PaymentInvoice` | `BossAdmin`, `Finance` |
| `MedicalCertificate` | `BossAdmin`, `HrSalary` |
| `SettlementEvidence`, `BankSettlementPayment` | `BossAdmin` |

`VehiclePhoto` is rejected on the document endpoint and must use the photo endpoint.

When supplied, `repairJobId` must reference a repair for the route vehicle and the category must be `RepairInvoice`. `paymentRecordId` must reference a payment record for the route vehicle and the category must be `PaymentReceipt` or `PaymentInvoice`. Every delivery evidence upload must supply `deliveryScheduleId`; it must reference the same route vehicle and the delivery's locked customer. Delivery evidence accepts detected PDF, JPEG, or PNG content, while `HandoverPhoto` also accepts WebP. The server stores the detected MIME type instead of trusting the multipart declaration.

## Workflow Modules

| Method | Path | Policy | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/loans` | `LoanRead` (`BossAdmin`, `Loan`, `Sales`) | List loan applications; `createdBy` and `createdAt` come from recorded `loan.created` or `loan.buyerIntakeCreated` audit events and remain null when unavailable. `approvedBanks` contains recorded Approved bank IDs, names and selection flags, selected first; it follows the same case-access rules as LOU/deal terms. Takeover uses `takenByName`/`takenAt`; bank submission dates come from each bank option. LOU/deal amounts and terms are returned only for the taken case owner, assigned Broker, or Boss/Admin. The portal hides Rejected records from the default list after one Malaysia calendar month from `decisionAt`; unknown rejection dates stay visible, and the explicit Rejected filter includes history. Records and documents are retained. |
| `POST` | `/api/loans` | `LoanCreate` (`BossAdmin`, `Loan`, `Sales`) | Create a loan workflow record from a Broker/Loan intake. The server assigns the created date when omitted, verifies the vehicle's canonical customer, and keeps decision actor/time server-owned. Manual `Rejected` records require a rejection reason. |
| `POST` | `/api/loans/{id}/take` | `Loans` | Take a pending loan case for the signed-in Loan processor; ownership actor/time are persisted and another processor cannot take it. |
| `GET` | `/api/loans/intake/eligible-vehicles` | `LoanCreate` | Return only non-sold vehicles without an active `Pending`, `Submitted`, `Approved`, or `Done` loan. Boss/Admin sees every eligible vehicle; Sales sees only vehicles assigned to the signed-in Broker. The response contains only id, plate, year, make, and model. |
| `POST` | `/api/loans/intake` | `LoanCreate` | Multipart `input` JSON plus `identityCard` image/PDF, or an existing buyer-owned `identityCardDocumentId`. Boss/Admin or the vehicle's assigned Broker may atomically register/select a buyer, verify IC evidence, and confirm the canonical vehicle buyer. Financed buyers require a positive final selling price and create one Pending loan; cash buyers create no loan. Returns `{customer, loan}` with `loan: null` for cash. A stable `newLoanId` makes equivalent financed retries safe; conflicting or duplicate active cases return 409. |
| `GET` | `/api/loans/{id}/banks` | `LoanRead` | List bank options for the taken Loan processor, assigned canonical-buyer Broker, or Boss/Admin. |
| `POST` | `/api/loans/{id}/banks` | `Loans` | The taken processor or Boss/Admin adds a Pending bank option; selection and submission fields are server-owned. |
| `POST` | `/api/loans/{id}/banks/from-document/{documentId}` | `Loans` | Confirm a file's reviewed terms against an explicit `bankOptionId`. Bank-name guessing is rejected. The taken processor or Boss/Admin may save on an active case; `useAsFinal=true` is rejected. Review never selects a bank, changes canonical selected terms or completes the loan. |
| `GET` | `/api/loans/{id}/banks/{bankId}/lous` | `LoanRead` | List every file explicitly linked to this bank, with metadata, reviewed terms and `reviewedAt`, `isFinal` and `isLegacy`. Legacy original/edited pointers prove association but do not prove reviewed terms or the final file. Unassociated files are not guessed from their names. |
| `POST` | `/api/loans/{id}/banks/{bankId}/lous/{documentId}/review` | `Loans` | The taken processor or Boss/Admin saves the exact file's bank name, positive amount, rate, tenure and terms. Returns the file snapshot with a fresh `reviewedAt`. Reviewing a revision of an already-selected active bank leaves its canonical terms unchanged. |
| `POST` | `/api/loans/{id}/banks/{bankId}/lous/{documentId}/finalize` | `Loans` | Confirm `{expectedReviewedAt}` to select this exact reviewed file and complete the loan atomically. Enforces the existing identity, reference, deal, document and completion gates. A stale review or a different file after completion returns 409; retrying the same completed choice returns 200. |
| `PUT` | `/api/loans/{id}/banks/{bankId}` | `Loans` | The taken processor or Boss/Admin updates an unselected bank's terms. Editing a Submitted bank does not approve it. Selected terms and terminal loan cases are locked. |
| `POST` | `/api/loans/{id}/banks/{bankId}/submit` | `Loans` | The taken processor or Boss/Admin records a Pending bank as Submitted with a server timestamp. |
| `POST` | `/api/loans/{id}/banks/{bankId}/approve` | `Loans` | The taken processor or Boss/Admin explicitly approves a Submitted bank with complete positive terms and its existing original bank LOU. No second upload or edited LOU is required. Final selection remains separate. |
| `POST` | `/api/loans/{id}/banks/{bankId}/reject` | `Loans` | The taken processor or Boss/Admin rejects a Submitted bank with `rejectionReason` of 1 to 500 characters. Other bank options remain available. |
| `POST` | `/api/loans/{id}/banks/{bankId}/select-final` | `Loans` | The assigned loan processor or Boss Admin may select an approved bank with complete terms and a linked LOU for a historical case without active versioned or reviewed files. Other cases require confirmation of the exact reviewed file through the finalize endpoint. Rejected banks do not affect eligibility. |
| `POST` | `/api/loans/{id}/decision` | `Loans` | The taken processor or Boss/Admin can reject a `Pending` or `Submitted` loan with a reason of 1 to 500 characters. The case becomes review-only and retains its bank records and documents. The server records the decision actor and time and clears the LOU approval and completion flags. Record approvals in the bank workflow. |
| `PUT` | `/api/loans/{id}` | `LoanRead` (`BossAdmin`, `Loan`, `Sales`) | Update non-decision loan fields. Brokers may update only their owned deal fields; terminal `Rejected`/`Done` records are review-only. `Done` requires the selected Approved bank LOU, complete handoff fields, and either a valid same-loan LOU or previously accepted original Loan document as completion evidence. Edited copies are optional. Vehicle locks serialize updates and preserve server-owned decisions and canonical bank terms. |
| `GET` | `/api/loans/{id}/document-check` | `LoanRead` | Check that a valid LOU associated with the same loan or at least one previously accepted original Loan application/customer document is present. Legacy VOC/AP/status-receipt files remain visible for compatibility but are not individual gates; edited copies remain optional. |
| `GET` | `/api/deliveries` | `Deliveries` | List delivery schedules. |
| `GET` | `/api/deliveries/workboard` | `Deliveries` | Return delivery rows with their server-derived stage, next action, blocker, Finance clearance, locked customer/PIC, and delivery-owned evidence. Final selling price, loan principal, deposit, trade-in allowance and plate come from the same completed loan for the locked vehicle and buyer. Missing amounts remain null. |
| `GET` | `/api/inspections` | `Deliveries` | List standalone inspection bookings, their four-month report expiry, stable supplier-invoice allocation reference and linked receipt, appointment-confirmation and completion-report metadata. |
| `GET` | `/api/inspections/{id}` | `Deliveries` | Read one standalone inspection booking and its protected document metadata. |
| `GET` | `/api/inspections/export-autocount?company=YSHengAuto` or `company=YSHengAutomotive` | `BossAdmin` | Download a read-only, company-isolated inspection workbook with one vehicle per native Purchase Invoice review sheet. Optional paired `from=YYYY-MM-DD&to=YYYY-MM-DD` filters inclusively by actual `receiptDate` (inspection service date); partial, reversed and invalid ranges are rejected. Undated same-company records remain visible only as blocked audit/guide rows, without native PI sheets. No appointment, invoice or upload date is substituted or backfilled for Receipt Date. Native PI InvoiceDate retains its existing appointment-date mapping. Preserve original receipt and manual Supplier Invoice No/D/O No; Auto uses its selected type header and Automotive leaves it blank. Incomplete paperwork remains blocked; no automatic invoice number or suffix is generated. |
| `POST` | `/api/inspections` | `Deliveries` | Create an inspection booking before paperwork is available: confirmation reference, source receipt and supplier invoice may be blank, with zero amounts and nullable `receiptDate`. Receipt Date is the actual inspection service date, entered separately when known and never inferred. Special inspection maps to `YSHengAuto` and requires type `9001`, `9002`, `9003`, `9004` or `9011`; regular inspection maps to `YSHengAutomotive` and accepts null/omitted type, rejecting a supplied special type. Entered invoice references remain manually confirmed and globally unique; allocation totals are validated without generating suffixes. Four-month expiry is unchanged; appointment messages wait for confirmation reference and valid appointment PDF. |
| `PUT` | `/api/inspections/{id}/paperwork` | `Deliveries` | Save confirmation reference, supplier invoice reference, nullable actual `receiptDate`, receipt total and per-vehicle allocated amount later. Empty numbers remain allowed. Derives original receipt from the invoice's final spaced numeric suffix and existing receipt grouping, preserves global invoice uniqueness and receipt allocation totals, audits the change, and rejects cancelled bookings. Missing receipt date or incomplete paperwork remains blocked from native PI sheets. |
| `PUT` | `/api/inspections/{id}` | `Deliveries` | Update booking details or mark an inspection completed/cancelled. Special inspection requires a supported type; regular records accept null and may retain their same historical type without rewriting history. The completion report must already be linked before `Completed` is accepted; completed records retain uploaded evidence and audit actor. |
| `GET` | `/api/deliveries/pic-options` | `Deliveries` | Return active Delivery or Boss/Admin staff choices for PIC assignment. |
| `POST` | `/api/deliveries` | `Deliveries` | Create one active delivery plan for a vehicle with an existing canonical buyer and a valid staff PIC. A matching financed buyer must have a `Done` loan; a buyer registered for a cash sale can schedule directly without a Loan. An unclassified deal or a conflicting active loan requires review. The server locks the buyer and starts the internal status at `BookingInspection`. |
| `PUT` | `/api/deliveries/{id}` | `Deliveries` | Update an active delivery plan. Vehicle, buyer, and internal status are server-owned; schedule changes require a reschedule reason. |
| `POST` | `/api/deliveries/{id}/correct-buyer` | `BossAdmin` | Correct the vehicle and active delivery buyer with a required reason. Once a Finance V2 receivable exists, only a safe repair to that receivable customer is allowed; the server also rejects evidence already owned by someone else. |
| `GET` | `/api/deliveries/{id}/activity` | `Deliveries` | List append-only delivery activity with the staff actor and server timestamp. |
| `GET` | `/api/deliveries/{id}/release-readiness` | `Deliveries` | Check the exact delivery checklist, required delivery-owned documents, and release evidence metadata. |
| `POST` | `/api/deliveries/{id}/request-invoice-update` | `Deliveries` | Record a reasoned pre-issuance request for Finance; it does not edit invoice or payment data and is rejected after the immutable Finance V2 invoice exists. |
| `GET` | `/api/deliveries/invoice-update-requests` | `Finance` | List open Delivery invoice-update requests with the vehicle, locked customer, reason, and request time for Finance follow-up. |
| `POST` | `/api/deliveries/{id}/release` | `Deliveries` | Release a ready vehicle after exact evidence and reconciled Finance clearance pass server validation. In the same transaction, one open canonical-buyer lead closes Sold, preferring the vehicle's existing sales attribution and then the latest assigned enquiry; every other open lead for that vehicle closes Lost. Already-closed and unrelated leads remain unchanged, and Delivery PIC remains separate from sales ownership. |
| `POST` | `/api/deliveries/{id}/cancel` | `Deliveries` | Cancel an active delivery plan with a required reason. |
| `POST` | `/api/repairs/receipt-batch/ocr` | `Repairs` | Preview an original PDF or receipt photo using the existing OCR provider and quota. Returns editable fields and items. A successful scan can also return an opaque `ocrPreviewToken`. The client sends that token with the same original when saving the batch so each vehicle allocation can show the saved OCR alongside the reviewed amounts. |
| `GET` | `/api/repairs/receipt-batch/availability` | `Repairs` | Check the supplier's original invoice number and optional split references before saving. |
| `POST` | `/api/repairs/receipt-batch` | `Repairs` | Submit one supplier's reviewed receipts as a multipart `batch` JSON field and one ordered `files` part per original. Each receipt has a number, date, total and vehicle allocations. An optional `dueDate` applies to every allocation on that receipt. All allocations and original attachments save in one transaction. Duplicate references return 409. |
| `GET` | `/api/repair-review` | `Repairs` | Receipt review rows with invoice date, amount, plate and Submitted/Approved/Paid/Rejected state. Unambiguous existing receipt links avoid counting repair cost twice. `needsReview` blocks payment when links or totals cannot be reconciled. |
| `POST` | `/api/repairs/{id}/reject` | `BossAdmin` | Retain a repair and its files in terminal Rejected state. Paid repairs cannot be rejected. Record authenticated actor and time. |
| `POST` | `/api/repair-review/{id}/paid` | `BossAdmin` | Record a completed payment against the supplier invoice using `paidAt` and `expectedAmount`. Requires an approved, unambiguously linked repair and reconciled receipt total. Vehicle locking and existing paid date prevent duplicate confirmation. This does not initiate a bank transfer. |
| `GET` | `/api/repairs` | `Repairs` | List repair jobs. |
| `POST` | `/api/repairs` | `Repairs` | Create repair job. |
| `POST` | `/api/repairs/from-receipt` | `Repairs` | Accept nested `repair`, `invoice` and `receipt` commands after OCR review. Atomically create a repair job, supplier invoice, linked repair receipt and its confirmed receipt items from an unlinked vehicle repair-invoice upload. Vehicle/document locks serialize creation. An equivalent retry returns the existing records (200); changed confirmed details conflict (409). A new command returns 201. High-cost approval remains server-owned. |
| `PUT` | `/api/repairs/{id}` | `Repairs` | Update repair job. Rejected and paid repairs cannot be edited. |
| `POST` | `/api/repairs/{id}/approval` | `BossAdmin` | Approve a repair with the authenticated Boss/Admin actor and server timestamp. Optional `expectedCost` rejects a stale amount. Rejected repairs cannot be approved. Repair CRUD cannot supply an approval; material repair changes reset it. |
| `GET` | `/api/repairs/{id}/receipt-list` | `Repairs` | List originals linked to this repair, including uploads awaiting review. A shared supplier receipt includes its original total, per-vehicle allocations and recorded OCR attempts. |
| `GET` | `/api/repairs/{id}/receipts` | `Repairs` | List confirmed repair receipts and their child items. |
| `POST` | `/api/repairs/{id}/receipts/confirm` | `Repairs` | Confirm one uploaded repair receipt and its reviewed child items for an existing repair job. Equivalent retries return the saved receipt/items without repeated writes or audits; changed confirmed values conflict. |
| `GET` | `/api/suppliers` | `Repairs` | Derived supplier master summary from supplier invoices. |
| `GET` | `/api/supplier-master` | `SupplierRead` | List supplier master records with address, phone, TIN, AutoCount creditor code, and Active/Inactive operational status. |
| `POST` / `PUT` | `/api/supplier-master` | `Repairs` | Create an immediately usable `Active` supplier, or edit an existing supplier and set `Active`/`Inactive` status. Activation and deactivation are audited. Historical approval metadata is preserved. Only Active suppliers may be newly selected; historical records retain inactive supplier references. Repair high-cost and Finance payment approval are unchanged. |
| `GET` | `/api/supplier-invoices` | `Repairs` | List supplier invoices. |
| `GET` | `/api/supplier-invoices/aging` | `Repairs` | Supplier invoice aging view for unmatched, due-soon, overdue, and paid states. |
| `POST` | `/api/supplier-invoices` | `Repairs` | Create supplier invoice. Amount must be positive with no more than two decimal places; when supplied, due and paid dates cannot precede the invoice date. |
| `PUT` | `/api/supplier-invoices/{id}` | `Repairs` | Update supplier invoice with the same amount and date validation. Legacy records may retain no invoice date. |
| `GET` | `/api/leads` | `Sales` | List public and back-office leads. |
| `PUT` | `/api/leads/{id}` | `Sales` | Update lead/customer link/status. |
| `POST` | `/api/leads/{id}/vehicle/{vehicleId}` | `Sales` | Link an available public vehicle once to a contacted FAQ budget enquiry. The lead owner or a BossAdmin can link it. |
| `GET` | `/api/sales/workboard?agentUserId={id}` | `Sales` | Return `Sold this month` and assigned cars for the `Cars I’m Handling` view, with the current process and combined current handoff (responsible department plus next action). Sales is server-scoped to the signed-in agent; Boss/Admin may select an agent. |
| `PUT` | `/api/sales/workboard/{vehicleId}/actual-selling-price` | `Sales` | Save the actual price and optional actual deal date. The amount must be positive and at most RM10,000,000. Boss Admin can edit any listed vehicle. Brokers can edit their assigned vehicles. A later price-only update preserves the recorded deal date and seller. |

Lead ownership: the first staff member who moves a lead out of `New` is recorded as the taker. After that, only the same staff member may mutate the lead; Boss/Admin retains the management override.

The delivery workboard presents three active stages: `Plan delivery`, `Clear documents`, and `Handover`. `Prepare car` remains a legacy stage label for historical rows only; current Inspection and vehicle-preparation work is managed by the Inspection module. `Completed` and `Cancelled` are terminal views. The stage, one next action, and blocker are derived by the server from the saved checklist, exact delivery evidence, expiry dates, and Finance clearance. Clients do not set the workboard stage directly.

Delivery release-readiness responses include:

- `isReady`: true only when the release checklist, exact delivery-owned documents, and reconciled Finance clearance are all complete.
- `financeCleared`: read-only Boolean showing whether the vehicle has cleared Finance. V2 requires an invoice, approved NCD/price adjustments, and fully reconciled collections; legacy records retain their reconciled-status rule. No Finance amounts or references are returned.
- `missingCategories`: required release document categories still missing.
- `missingEvidence`: required handover-photo or signed-handover uploads still missing.
- `expiredDocuments`: delivery-critical expiry blockers for insurance and road tax. Windscreen expiry is not release-critical.
- `evidence`: the latest item plus preserved history for each Delivery document category (`Voc`, `DeliveryDocument`, `HandoverPhoto`, `SignedHandover`, `Policy`, and `RoadTaxReceipt`), with `category`, `isPresent`, and uploaded document metadata: `documentId`, `fileName`, `mimeType`, `checksum`, `uploadedBy`, and `uploadedAt`. Inspection evidence remains in the Inspection module; `WindscreenPolicy` is retained in storage for compatibility and is excluded from Delivery evidence and release requirements.

For delivery release, upload every required file against the exact delivery schedule. Evidence linked only to the vehicle, another buyer, or an older delivery does not satisfy readiness. The files retain checksum, uploader, detected MIME type, timestamp, and protected download behavior; vehicle inventory photos remain separate media.

Road tax renewed via eAuto (`roadTaxPaidViaEAuto: true`) does not require a JPJ receipt. False and legacy null values require a `RoadTaxReceipt` upload linked to the delivery, vehicle, and buyer; a receipt number does not count as evidence. Ordinary updates reject a new road-tax confirmation, or removal of the eAuto exemption while retaining confirmation, without that file (`delivery_road_tax_receipt_required`). Unconfirmed drafts remain saveable. Existing confirmations can retain legacy history, but document clearance and release still check the actual linked file. The portal groups the eAuto/JPJ method, JPJ receipt and road-tax expiry together. Changing the method retains saved files. Editing insurance expiry fills the road-tax date until staff manually override it; saved differing dates remain unchanged when reopening. Both dates retain the date-only save contract. Delivery and Insurance New case share one insurer suggestion list while accepting custom names and existing values.

In Clear documents, only Policy supports adding more files after an upload. Other cards offer Upload when empty and retain preview/download access to all saved files when populated. There is no replacement or deletion action in this flow; Save document checks saves the form fields separately from uploads.

Only one active delivery plan is allowed per vehicle. A delivery locks the vehicle's canonical buyer when it is created and uses an active staff account for its PIC; ordinary updates cannot reassign the vehicle, buyer, or internal status. Once a non-cancelled delivery exists, ordinary vehicle edits also cannot replace that canonical buyer. Historical rows without a locked buyer are not silently backfilled: Customer 360 may show a conservative read-only association, while the Delivery workboard shows `Buyer not locked` and ordinary update, evidence upload, and release remain blocked. Boss/Admin may lock the vehicle's current canonical buyer through the reasoned correction action while the record is active and no evidence belongs to another buyer. An outstation delivery additionally records its destination address and transport method. Released and cancelled plans reject further changes, and a Sold vehicle or a vehicle with released delivery history cannot start another plan. Invoice updates remain a Finance responsibility, so Delivery can request a change with a reason but cannot edit Finance records. Finance sees open requests in a dedicated queue and explicitly marks each request resolved; unrelated payment edits do not close it. An open invoice-update request keeps the delivery in `Clear documents` and blocks release until Finance resolves it.

Workflow integrity:

- Vehicle intake create/update cannot set `LoanProcessing` or `Sold`; loan and payment workflow updates derive those states on the server.
- Bank submission records `Submitted` and `bankSubmittedAt`. Explicit manual approval or reviewed OCR confirmation makes a bank `Approved` only with its original LOU and complete positive amount, interest and tenure; the loan is Approved when any bank qualifies. Rejecting every bank makes the loan Rejected. Other banks, their terms, rejection reasons and documents remain preserved. Rejection preserves the buyer and evidence and returns the vehicle to private `Available` when no other workflow owns its state.
- For per-bank upload-first review, send `category=LoanDocument`, the active `loanApplicationId`, `loanBankOptionId` and `louPreview=true`. Upload persists the file-to-bank association before OCR or cancellation, without approving, selecting or completing anything. Pending applications and selected banks on active cases may receive versions; Draft and terminal cases may not. Every version is retained. The older loan-scoped preview remains readable, but assigning an unbound file through review requires an explicit bank option. No association is inferred from bank names. An existing bank submission date is preserved; absent bank submission dates remain unknown.
- Upload bank LOU through the vehicle document endpoint with `category=LoanDocument`, `loanApplicationId` and `loanBankOptionId`. The bank must belong to the same case and be Submitted or Approved, unselected, and part of an active loan. A direct original upload stores `louDocumentId` and leaves the bank Submitted until staff approve; it does not overwrite an existing original. Send `louEdited=true` for an optional edited LOU after the original exists; this stores `editedLouDocumentId` while retaining the original and existing decision. Subsequent OCR-confirmed LOU versions for the same bank also retain the original and link the edited version. Only the taken processor or Boss/Admin may upload; neither linked version can be deleted. Bank LOU originals are separate from case checklist `LoanOriginalDocument` evidence. A final selection copies bank name, amount, interest, tenure and exact terms into canonical loan fields; general loan updates cannot replace them.
- Loan deal fields include `finalSellingPrice`, `depositAmount`, `contraAmount`, `tradeInPlateNumber`, NCD amount/percentage/vehicle/insurer, `windscreenCovered`, `windscreenCover`, `warrantyInsuranceSelected` and `agreementSignedAt`. Warranty selection is a Yes/No value; agreementSignedAt is optional and does not block completion. `lastUpdatedAt` is server-owned; `submittedAt` is the created date and `bankSubmittedAt` is the bank submission timestamp.
- A loan can become `Done` only with its selected Approved bank and linked LOU, complete handoff deal fields, and completion evidence from either a valid same-loan `LoanDocument` LOU or an accepted `LoanOriginalDocument` for its exact vehicle and canonical buyer. Legacy `StatusReceipt`, `Voc`, and `ApDocument` rows remain preserved evidence for compatibility but no longer form three separate gates. Edited files remain optional and do not satisfy completion. Missing evidence returns `loan_documents_incomplete`.
- Specific-file final confirmation stores `finalLouDocumentId`, copies that file's reviewed terms, selects only its bank and marks `Done` in one transaction. Upload, review and bank approval never do this. The existing owning-Sales bank-selection and general `PUT` completion paths remain available under their existing gates. Old null final-file references remain unknown; they are not backfilled from the latest upload or bank terms.
- Legacy documents uploaded before buyer ownership was recorded remain available for reference but intentionally do not satisfy loan completion. Staff must re-upload the required documents from the loan checklist after the canonical buyer is linked; the system does not guess or backfill document ownership.
- Delivery creation/update and payment reconciliation require that the vehicle has a `CustomerId` pointing to an existing canonical customer. Cash sales remain supported and do not require a loan.
- Vehicle `Sold` state requires both Finance clearance and a released delivery. V2 clearance requires an invoice, approved NCD/price adjustments, and fully reconciled collections; legacy records retain their reconciled-status rule. Reconciliation alone leaves the car in its private in-progress state; a later Finance correction that removes clearance recalculates that state on the server. A physically released car remains assigned to Finance in Cars I’m Handling until clearance is restored, even when its stored vehicle status still says `Sold`.
- Loan and payment records keep their vehicle identity after creation. Their workflow changes, Delivery release, and vehicle buyer edits share the same vehicle-scoped serialization so one department cannot overwrite a newer cross-department state.
- Closing a vehicle lead as `Sold` requires its linked customer to match the vehicle's confirmed buyer; otherwise the API returns `lead_buyer_mismatch` before changing sales attribution. The responsible Sales agent is recorded on the vehicle. `GET /api/sales/workboard` uses that server-owned assignment for the agent's monthly sold count and Cars I’m Handling current-process list.

## Finance

Finance V2 uses one receivable per vehicle, one immutable YS Heng invoice snapshot, and multiple partial collection rows. Creating the receivable locks the buyer identity, requires a Boss/Admin-approved vehicle, and copies the locked vehicle selling price instead of trusting the submitted amount. A stale or different submitted sales price is rejected. Manual nett-price variances and every positive NCD remain pending until maker-checker approval. An active Delivery invoice-update request must be resolved or cancelled before the immutable invoice is issued, and no new request can be opened or closed after issuance. All finance endpoints require the `Finance` policy except the Boss/Admin-only legacy management review, nett-price/NCD approval, and collection reversal actions.

First-deploy assumptions: no pre-existing Finance V2 invoice can already have an open Delivery invoice-update request. Historical positive-NCD records without a recorded reason, requester, and request time remain blocked from approval and collection until explicitly reviewed and remediated; the API does not infer a maker for them. An invoiced V2 record with an unapproved adjustment shows `AttentionNeeded` and cannot clear Delivery or appear completed in Cars I’m Handling, even if older collections were reconciled. Review affected historical records with Finance before operational use; this release does not fabricate approval metadata or rewrite stored transactions. If invalid data is imported later, the API rejects invoice issuance and request resolution instead of claiming that an immutable PDF was changed.

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/finance/vehicle-options` | Return Boss/Admin-approved Finance-only car plate choices with canonical customer, selling price, and additional charges used to prefill invoice preparation. Purchase and refurbishment values are excluded. |
| `GET` | `/api/payments` | List legacy and V2 payment records. Each row includes the linked invoice, collection history, collected amount, balance, amount still available to allocate, and plain-language receivable status. Available funds exclude pending collections and unlinked deposits. Both cash and financed invoices with a zero balance leave the default Portal list seven Malaysia calendar days after the final effective reconciliation. Plate search recalls them. |
| `POST` | `/api/payments` | Create a legacy payment record for compatibility and Cash Custody. The vehicle must be approved, the nett total must exactly equal its approved selling price, all charge/NCD/paid-on-behalf components must be zero, and the server snapshots the vehicle selling price. New sales with any price component or controlled adjustment should use `/api/payments/finance-sale`. |
| `GET` / `POST` | `/api/booking-deposits` | Register a pre-invoice deposit against the vehicle, buyer and receiving company. Bank transfers require transaction proof and a reference. The multipart request includes a stable retry ID. Sales can record assigned vehicles and view their own entries. Physical cash follows Cash Custody. |
| `POST` | `/api/booking-deposits/{id}/confirm` | An independent Boss Admin reconciles a bank deposit and issues its official receipt. Cash issues its receipt at final custody acceptance. |
| `GET` | `/api/booking-deposits/{id}/receipt/content`, `/api/booking-deposits/{id}/evidence/content` | Download the protected receipt or supporting evidence with record-level access. |
| `POST` | `/api/booking-deposits/{id}/link` | Apply the full confirmed deposit to the issued sales invoice for the same buyer, vehicle and company. The original receipt stays attached. Repeating the link has no further effect on the balance. |
| `GET` / `POST` | `/api/loan-booking-deposits/{loanId}`, `/api/loan-booking-deposits/{loanId}/{id}/link` | View matched deposits and issued invoices for an authorized Loan case, then link the selected credit with its accounting company. |
| `GET` / `POST` | `/api/vehicle-booking-deposits/{vehicleId}`, `/api/vehicle-booking-deposits/{vehicleId}/{id}/link` | Boss Admin or the assigned Broker links a cash buyer's deposit under Vehicle Overview. |
| `POST` | `/api/booking-deposits/{id}/cancel` | Boss Admin records the refund or forfeiture and whether it was posted to AutoCount. The receipt and disposition history remain traceable. |
| `POST` | `/api/booking-deposits/{id}/reverse` | Boss Admin records a reversal with its reason. A reversal does not establish a customer refund. |
| `GET` | `/api/bank-invoices`, `/api/bank-invoices/eligible-loans` | Finance register and approved loans eligible for a bank invoice. |
| `GET` | `/api/bank-invoices/sales-status` | Returns bank, loan amount and source per Finance V2 sale. Issued bank invoices supply posting and disbursement status. A matched loan can supply approved terms, and a sales invoice can supply its recorded lender alone. Missing or ambiguous matches may have null values. |
| `GET` / `POST` | `/api/bank-invoices/defaults?loanId={id}` (GET), `/api/bank-invoices` (POST) | Prepare and edit a bank copy from the selected loan. Saving uses the current version. The buyer’s sales receivable is maintained separately. |
| `POST` / `GET` | `/api/bank-invoices/{id}/issue` (POST), `/api/bank-invoices/{id}/content` (GET) | Issue the bank invoice and retain its printable PDF. Saved drafts can be previewed before issue. |
| `POST` | `/api/bank-invoices/{id}/post` | Register the actual bank-document dispatch date and calculate the Boss Admin follow-up after three working days. Qualifying disbursements clear the reminder. |
| `POST` | `/api/vehicles/{id}/cash-sale` | Boss Admin or the assigned Broker registers a full-payment sale for the current buyer before invoicing or scheduling Delivery. |
| `POST` | `/api/payments/finance-sale` | Create a Finance V2 sale from the locked, approved vehicle selling price. The submitted sales price must match exactly. A financed buyer needs a signed agreement, including when there was no booking deposit. The server calculates nett price and issues the invoice immediately only when neither an NCD nor a manual nett-price variance needs approval. |
| `GET` | `/api/payments/export` | Export payment CSV after Finance/Admin authorization and audit logging. |
| `GET` | `/api/payments/export-autocount?from=YYYY-MM-DD&to=YYYY-MM-DD` | Finance/Admin-only audited AutoCount Excel review workbook with period-scoped invoices and collections, invoice snapshots, item/quantity/UOM/unit-price fields, creditor references and total-difference warnings. Appends PurchaseInvoices, StockItems and RepairReceiptReview after the original 12 sheets. A collection keeps its invoice number even when issued before the selected period. This remains a manual mapping aid, not a verified direct-import template. |
| `PUT` | `/api/payments/{id}` | Update a legacy payment workflow or references while preserving Cash Custody compatibility. V2 rows reject this general route, and legacy financial terms are immutable after creation; requests also cannot alter server-owned customer, formula, variance, approval, or workflow-version fields. |
| `POST` | `/api/payments/{id}/management-review` | Boss/Admin marks a legacy payment as management-reviewed. Payment CRUD cannot self-assert this review, and material legacy edits reset it. |
| `POST` | `/api/payments/{id}/nett-price-override/approve` | Boss/Admin approves a V2 positive NCD or manual nett-price variance and atomically issues the invoice. The requester cannot approve their own adjustment. |
| `POST` | `/api/payments/{id}/invoice` | Idempotently issue or recover an eligible V2 invoice after any active Delivery invoice-update request is resolved or cancelled. |
| `GET` | `/api/payments/{id}/trade-in-options` | Finance lists old vehicles with a confirmed private-owner purchase invoice matching the buyer’s verified identity. Each option includes the purchase invoice, remaining seller payable, available credit and previously confirmed invoice books. |
| `POST` | `/api/payments/{id}/collections` | Add one non-cash partial collection without exceeding the unallocated invoice balance. Any NCD or nett-price variance must already have maker-checker approval, including on historical invoice rows. New clients supply an `idempotencyKey`; an exact retry returns the existing aggregate, while reuse with different details is rejected. Every allowed method requires a traceable reference. |
| `POST` | `/api/collection-transactions/{id}/financing-status` | Record the external bank progression from `Pending` to `Approved` to `Disbursed`. A bank-disbursement collection always starts at `Pending`. |
| `POST` | `/api/collection-transactions/{id}/reconcile` | Finance or Boss/Admin reconciles a collection after confirming the funds. The same eligible user may record the collection, attach its evidence, and reconcile it; the server audit records the reconciliation actor and time. Evidence must be linked to that exact collection, any NCD or nett-price variance must retain its separate maker-checker approval, and only reconciled collections reduce balance. Successful non-cash reconciliation atomically and idempotently issues one protected official Customer Receipt PDF for that collection. |
| `POST` | `/api/collection-transactions/{id}/reverse` | Boss/Admin reverses a collection with a required reason; no collection row is deleted. Any linked Customer Receipt is retained and marked void with the same actor, time, and reason. |
| `GET` | `/api/collection-transactions/{id}/official-receipt/content` | Download the Finance-protected official Customer Receipt PDF issued for a reconciled collection. |
| `POST` | `/api/deliveries/{id}/resolve-invoice-update` | Finance closes a legacy pre-issuance Delivery invoice-update request after handling it; this records the Finance actor and server timestamp. Resolution is rejected after an immutable Finance V2 invoice exists. |
| `GET` | `/api/finance-invoices/{invoiceId}/content` | Download the protected YS Heng sales-invoice PDF and record the authenticated Finance actor in the audit log before content is returned. |
| `GET` / `POST` | `/api/settlement-reminders` | BossAdmin-only history listing. Legacy POST returns 409; create new bank payments through `/api/bank-settlements`. |
| `GET` | `/api/settlement-drafts` | Return Finance-only previous-owner and purchase-price intake values used to prefill settlement review. |
| `PUT` | `/api/settlement-reminders/{id}` | BossAdmin-only historical open seller record adjustment, using the existing purchase snapshot and expected-state guard. Bank, superseded and completed records cannot be changed here. |
| `POST` | `/api/settlement-reminders/{id}/status` | BossAdmin-only completion of open historical seller records, with expected-state guard. Completed history cannot be reopened; bank payments use their evidence-based completion endpoint. No funds are transferred or posted to AutoCount. |
| `GET` / `POST` | `/api/daily-spends` | List/create daily spend rows. |
| `PUT` | `/api/daily-spends/{id}` | Update daily spend row. |
| `GET` | `/api/sales/commission-claims/vehicles` | List the signed-in broker's eligible vehicles with their asking and recorded deal prices. |
| `GET` | `/api/sales/commission-claims/monthly?month=YYYY-MM` | Return the signed-in broker's deal count, basic salary and gross target bonus for the month. |
| `GET` | `/api/broker-commissions/monthly?brokerUserId=…&month=YYYY-MM` | Finance and Boss Admin can review the same monthly figures for one broker. |
| `GET` / `POST` | `/api/sales/commission-claims` | List the signed-in broker's claims or submit a claim for an assigned vehicle with its delivery date and requested amount. The server records the broker identity and snapshots the two prices. |
| `GET` | `/api/broker-commissions` | Finance and Boss Admin can review the register. New entries originate in the broker claim workflow. |
| `POST` | `/api/broker-commissions/{id}/approve` | Boss Admin approves a submitted claim. Approval makes the amount effective in financial totals. |
| `POST` | `/api/broker-commissions/{id}/pay` | Finance or Boss Admin records payment after approval. A repeated payment action records a single payment transition. |
| `PUT` | `/api/broker-commissions/{id}/metadata` | Finance or Boss Admin maintains the due date and CP58 flags separately from the claimed amount and approval or payment decision. |
| `PUT` | `/api/broker-commissions/{id}` | Maintain existing legacy commission records. Historical rows retain their recorded paid state and have no inferred broker login or approval. |
| `GET` / `POST` | `/api/debt-recoveries` | List or create debt recovery cases. An optional `paymentRecordId` links one case to its invoiced Finance V2 receivable and returns the calculated outstanding amount in `balanceAmount`. |
| `PUT` | `/api/debt-recoveries/{id}` | Update the case. Omitting `paymentRecordId` keeps the existing link. To remove a mistaken link, send `?unlinkPaymentRecord=true`, omit `paymentRecordId`, and provide the reviewed manual balance. |
| `GET` | `/api/debt-recoveries/monthly-reminders?month=YYYY-MM` | Loan, Finance and Boss Admin can read the monthly agenda as `{ availability, reminderDate, localMinuteOfDay, reminders }`. |
| `GET` / `POST` | `/api/payment-vouchers` | List/create payment vouchers. |
| `PUT` | `/api/payment-vouchers/{id}` | Update payment voucher. |
| `GET` | `/api/payment-vouchers/{id}/pdf` | Download the finance-controlled standard Payment Voucher PDF. Pending vouchers are marked draft; every download is audited. |

For a new `TradeInCredit`, send `tradeInVehicleId`, `salesAccountingBook` and `purchaseAccountingBook` with the amount, received date and agreement reference. The two books use `YSHengAuto` or `YSHengAutomotive` and may differ. Pending credit reserves the available amount. Reconciliation with attached evidence updates both balances and issues one official receipt. Boss Admin can cancel a pending credit or reverse a posted one in the Portal. Older credits keep their original collection history. On payment vouchers, `paysVehicleSeller=true` identifies a payment to the seller or nominee, and `false` identifies a separate expense. Unclassified vouchers reserve available trade-in credit until Finance can establish their purpose. A confirmed unrelated expense leaves the seller payable available. For an unclassified approved or paid voucher, Boss Admin can record its purpose once via `POST /api/payment-vouchers/{id}/classify-seller-payment` with `paysVehicleSeller` and a reason. The original payment amount, date and status are preserved.

Trade-in credits in the Finance export appear on the **TradeInContra** sheet when reconciled. The sheet uses the issued sales invoice, the old vehicle's purchase invoice revision, plates, official receipt and agreement reference. For each reference and event, Finance can match the customer and creditor to their AutoCount invoices. A same-book posting debits seller A/P and credits buyer A/R. Across books, the purchase book credits the intercompany payable and the sales book debits the corresponding intercompany receivable. Match the account roles to the company's chart of accounts. Finance can enter a same-book offset using [A/R and A/P Contra Entry](https://member.autocountsoft.com/products/ac_accounting/helpfile/a_r_and_a_p_contra_entry.htm). The review workbook does not submit transactions to AutoCount. Reversal uses the original reference and opposite amounts in the reversal period (Malaysia time). The Collections sheet identifies trade-in credits as non-cash so they are not counted again as bank receipts.


Finance and Boss Admin can manage debt cases. Loan staff can read the monthly reminder agenda. An explicit link is valid when the issued invoice and its Finance V2 receivable both identify the case's vehicle and customer, their amounts agree, and the receivable is unused by another case. The server calculates linked balances from the invoice and eligible reconciled collections. Editing the case leaves the invoice and its collections untouched.

The monthly agenda is `Available` on the configured reminder date in Malaysia. It returns an empty agenda with `NotYetAvailable` before that date or `Unavailable` after it. A reminder contains `debtRecoveryId`, `vehicleId`, `vehiclePlate`, `dueDate`, `monthlyRepaidAmount`, and `outstandingAmount`. It lists open cases with a positive outstanding amount. The monthly figure includes reconciled collections posted this Malaysia calendar month, using reconciliation time. Pending and reversed collections are excluded. A collection that remains reconciled still counts when its receipt is void. Existing manual cases report their recorded balance and `monthlyRepaidAmount: null` until a receivable is linked. Monthly snapshots are unavailable for past dates.

Broker commission estimates use the vehicle's boss-set price and the broker grade saved on submission. Price thresholds are inclusive.

| Boss-set price (RM) | Senior base (RM) | Junior base (RM) | Super Junior base (RM) |
| --- | ---: | ---: | ---: |
| Below 30,000 | 400 | 400 | 400 |
| 30,000 to below 40,000 | 600 | 500 | 400 |
| 40,000 to below 50,000 | 800 | 600 | 400 |
| 50,000 or more | 1,000 | 600 | 400 |

The per-car estimate adds a share of positive markup over the boss-set price. Senior and Junior receive 50% of that markup and Super Junior receives 30%. Monthly review counts each broker's vehicles by actual deal date. Three or more earn one RM1,700 basic salary. The gross target bonus is RM500 at five to seven sales and RM1,000 at eight or more.

AutoCount workbook review:

- SalesInvoices uses issued buyer/vehicle snapshots. PurchaseInvoices uses issued Owner snapshots where available; supplier contact fields without historical snapshots remain blank. CurrentSupplier fields are current master references only.
- Purchases contains purchase/refurbishment lines. PurchaseInvoices contains reference totals, and RepairReceiptReview is reference-only. Never post header totals or receipt-review rows as additional invoices.
- Debt recovery cases appear in Expenses for operational review. Linked cases show the current receivable balance, and sales invoices and collections retain their own source rows.
- Repair receipt matching requires exactly one supplier invoice and one receipt for the same vehicle, normalized supplier name and invoice reference. Normalization follows repair whitespace/case rules. Linked supplier invoice totals must equal the operational repair cost before that cost is excluded from Expenses; partial or inconsistent totals remain ReviewOnly with a stated difference.
- Difference is invoice Amount minus exported LineTotal. TotalsMismatch requires source review; the workbook does not invent a balancing entry for an approved nett-price variance.
- Blank master/creditor/tax/DO fields require Finance review. Supplier delivery-order references are not persisted, and no invoice number is copied into that field. Editing the workbook does not update YS Heng.
- Supplier invoice dates drive invoice periods where persisted. Undated historical records retain the documented paid/due/intake fallback for review only; InvoiceDate stays blank with a warning. Unmatched operational repair review uses repair start/creation dates.
- The mapping version is `native-paste-2026-12-06.2`. Existing review sheets are preserved; PasteGuide indexes one PI/RI/SI native clipboard sheet per consistent dated invoice and gives its exact CopyRange. Missing dates or inconsistent invoice/quantity/price/discount totals block its paste sheet. Staff map client master/tax codes in Excel, open an empty Purchase Invoice or Sales > Invoice draft, and use Edit > Paste Whole Document once. Repeated paste appends lines; retry by discarding the unsaved draft and opening New. Choose No on an Auto Price Rule prompt to preserve exported prices. Finance invoice sheets use the native Description header for Car Plate No. Car purchase and sales clipboard sheets use C.O.D. as their credit term. Car purchase Other Info uses the issued vehicle description, with current vehicle make, model and year as the legacy fallback. Sales Other Info uses the lender saved when the invoice was issued. Legacy sales use an issued bank invoice only when the payment, vehicle, buyer and issue time match. An approval reference by itself leaves Other Info blank. New sales invoices retain the sales agent from the payment or the assigned vehicle agent on the confirmed deal. Confirm that the exported value matches an AutoCount agent code. AutoCount matches the vehicle Item Code by plate and carries the stock item’s classification onto the sales line. If the plate item is missing or its classification is blank, staff create or open the item in Stock Item Maintenance, set 025 (Motor vehicle) once, save, and reselect it on the invoice. PasteGuide.VehicleClassification shows the expected sales value. PasteGuide.SalesClassificationRange points to the invoice-specific classification cells on SalesLines in detail order. Use them to check or fill each remaining sales line in AutoCount. After the whole-document paste, copy purchase supplier invoice and D/O numbers from the corresponding PasteGuide cells into their AutoCount fields. Split repairs use the allocation invoice number in SupplierInvoiceNumber and keep the original supplier receipt number in Remark4. DocNo remains <<New>>. The source invoice number is retained in Remark1/Remark2 (40 characters each) and the plate in Remark3. StockItems remains suggested setup. Synthetic clipboard acceptance in DEMO does not verify final posting, client master/tax configuration, payments/collections, or File > Import From Excel under FOO-36.

Finance V2 nett price is calculated to two decimal places:

```text
calculatedNettPrice = salesPrice + interestAdditionalCharges + windscreenCharges - ncdAmount
nettPriceVariance = agreedNettPrice - calculatedNettPrice
```

The agreed nett price may differ from the calculation only with a reason and approval from a different Boss/Admin user. A positive NCD is also a total-reducing component, so it requires the same reason and different-user approval even when the agreed nett price exactly matches the calculated amount. Invoice issuance rechecks that the vehicle remains approved and its current selling price still matches the receivable snapshot. After any receivable exists, its vehicle selling price cannot be changed; after a V2 receivable exists, the confirmed buyer also cannot be reassigned through ordinary vehicle or legacy-payment updates. Collection creation and reconciliation recheck that the vehicle, receivable, and immutable invoice snapshot still identify the same buyer and that every controlled price adjustment is approved. A V2 receivable is finance-settled only after an invoice exists and reconciled, non-reversed collections reduce the balance to zero. Pending allocations reserve available balance but do not count as collected. A vehicle becomes `Sold` only when that Finance clearance and a released delivery are both present.

Collection requests are serialized per receivable. Active collection references are normalized and unique per payment method across sales, and the database enforces this invariant for concurrent requests. Upload `PaymentReceipt` or `PaymentInvoice` evidence with both `paymentRecordId` and `collectionTransactionId`; the collection must belong to that payment and vehicle. Collection-linked evidence is accepted only while the locked collection is `Pending`. Uploads serialize with reconciliation and reversal using the vehicle advisory lock, then collection and payment row locks. A terminal-state upload returns HTTP 409 with `collection_document_not_pending`, without inserting a document or upload audit. Previously uploaded evidence remains readable under its existing permissions. Evidence MIME type and filename extension must match the detected content; PDFs are parsed strictly with PdfPig, while images are decoded and dimension-bounded before storage. Invoice issuance and collection mutations are audit logged.

`PaymentRecord.OutstationDeliveryDate` is a compatibility field derived from the active outstation delivery schedule during legacy payment create/update. Client-supplied Finance values do not override the Delivery-owned schedule date. Finance V2 partial cash collections are created through Cash Custody with a retry key and a one-to-one collection link; a pending custody allocation reserves the available balance without counting as collected.

Finance and Boss/Admin can open existing legacy payments from **Sales Invoices & Collections → Legacy payment records**. The portal shows the vehicle, amount, and reference before management-review approval or reconciliation is confirmed. Existing role permissions and server validation remain authoritative; legacy records are not converted to Finance V2.

## Cash Custody And Official Receipts

Cash custody has its own `CashCustody` policy. Sales can see and act on only their own handovers; Finance and BossAdmin can monitor all handovers. Sales records cash received and requests the handover. Finance records physical receipt, then a different Finance or BossAdmin checker accepts or rejects it. The collector cannot receive, accept, or reject their own handover, and the Finance receiver cannot decide their own handover. The server derives and rechecks the payment, collection, vehicle, customer, actors, timestamps, and amount links rather than trusting client-supplied values.

| Method | Path | Policy | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/cash-handovers` | `CashCustody` | List custody records; Sales receives only their own rows. |
| `GET` | `/api/cash-handovers/payment-lookup` | `CashCustody` | Minimal payment, customer, and vehicle lookup for recording a cash handover. |
| `POST` | `/api/cash-handovers` | `Sales` | Record cash received. Legacy cash must match the full nett price; Finance V2 accepts a positive partial amount up to the available invoice balance and requires an idempotency key. |
| `POST` | `/api/cash-handovers/{id}/request-handover` | `Sales` | Recorded collector marks cash as pending handover. |
| `POST` | `/api/cash-handovers/{id}/hand-over` | `Finance` | Finance records physical receipt from the salesperson. |
| `POST` | `/api/cash-handovers/{id}/accept` | `Finance` | Independent checker accepts custody, generates one idempotent official receipt PDF, and atomically reconciles a linked Finance V2 collection. |
| `POST` | `/api/cash-handovers/{id}/reject` | `Finance` | Independent checker rejects custody with a required reason and atomically reverses a linked Finance V2 allocation. |
| `GET` | `/api/cash-handovers/{id}/official-receipt/content` | `CashCustody` | Download the official receipt for Finance/BossAdmin or the recorded salesperson. |

Only one handover may exist per legacy payment, each Finance V2 cash collection may have only one handover, and each handover may have only one official receipt. Multiple partial Finance V2 cash handovers may be recorded while an invoice has available balance. Generic collection reconcile, reverse, and evidence actions reject Cash so the custody workflow cannot be bypassed. Legacy receipt creation remains separate from legacy payment reconciliation. Authorized staff download the protected receipt and attach it to a customer email; WhatsApp dispatch is intentionally deferred to the notification engine in FOO-40.

## HR And Salary

All HR endpoints require authenticated back-office access. Staff can access their own attendance, leave, MC, balance, payroll profile, pay-period, and payslip records. HR/Salary and Admin users can review and manage all staff HR records. Boss/Admin alone can view the HR-specific `/api/hr/boss-calendar` and manage office attendance-network ranges. The separate shared operations calendar is available to all authenticated staff and exposes availability only, without leave reasons or medical details.

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/hr/staff` | HR/Admin list of existing staff users for HR selectors. |
| `GET` | `/api/hr/attendance` | List attendance records scoped to the current staff user, or all staff for HR/Admin. |
| `GET` | `/api/hr/boss-calendar?from=YYYY-MM-DD&to=YYYY-MM-DD` | Boss/Admin only. Approved leave days as staff-name `Unavailable` entries; excludes leave reason, MC, and medical details. |
| `GET` | `/api/hr/attendance-networks` | Boss/Admin only. List the office CIDR allow-list. |
| `POST` | `/api/hr/attendance-networks` | Boss/Admin only. Add an office CIDR range with label and active status. |
| `PUT` | `/api/hr/attendance-networks/{id}` | Boss/Admin only. Update or disable an office CIDR range. |
| `POST` | `/api/hr/attendance/check-in` | Create or update today's check-in for the current staff user. |
| `POST` | `/api/hr/attendance/check-out` | Create or update today's check-out for the current staff user. |
| `GET` | `/api/hr/dashboard?from=YYYY-MM-DD&to=YYYY-MM-DD` | Role-scoped Malaysia-day attendance analytics (maximum 93 days): unique checked-in people, approved full-day leave, approved outstation duty, due schedules needing check-in review, and privacy-safe person detail. Missing schedules are not treated as absence. |
| `GET` | `/api/hr/availability-calendar` | Returns approved leave and outstation dates. With `requestDecisions=true`, returns the actual decision and omits private details. HR/Admin can also see rejected requests, and employees can see their own rejections. |
| `GET` | `/api/hr/reminder-policies` | Read attendance reminder switches and lead-hour settings. |
| `PUT` | `/api/hr/reminder-policies/{type}` | HR/Admin update an attendance reminder policy. |
| `GET` | `/api/hr/reminders` | Role-scoped active reminders for pending approvals, upcoming outstation duty, and missing check-out. |
| `POST` | `/api/hr/attendance/qr/challenges` | HR/Admin create a five-minute rotating office QR challenge; the raw token is returned only for display and only its hash is stored. |
| `POST` | `/api/hr/attendance/qr/redeem` | Authenticated staff redeem the office QR for one Check In or Check Out action; each staff member can use a challenge once per action. |
| `POST` | `/api/hr/attendance/outstation/start` | Reserved for the future outstation workflow; currently refuses attendance bypass. |
| `POST` | `/api/hr/attendance/outstation/end` | Reserved for the future outstation workflow; currently refuses attendance bypass. |
| `PUT` | `/api/hr/attendance/{id}` | Retired direct correction path; HR/Admin receive 409 and must submit a correction request. |
| `GET` | `/api/hr/business-trips` | List business trip and urgent outstation requests scoped to self, or all staff for HR/Admin. |
| `POST` | `/api/hr/business-trips` | Submit a business trip or urgent outstation exception request; it remains pending until HR/Admin approval. |
| `PUT` | `/api/hr/business-trips/{id}/decision` | HR/Admin approve or reject a pending business trip request. Approved trips do not consume leave balance. |
| `POST` | `/api/hr/business-trips/{id}/cancel` | Staff cancel their own pending/approved request, or HR/Admin cancel any request, while the request end date is today or later in Malaysia. Ended, rejected, and already cancelled requests return structured validation errors. |
| `GET` | `/api/hr/leave-requests` | List leave and MC requests scoped to the current staff user, or all staff for HR/Admin. |
| `POST` | `/api/hr/leave-requests` | Submit a leave request. Preview and submission return HTTP 409 when the same employee already has pending or approved leave or MC for an overlapping date and session. Separate AM and PM requests are allowed. |
| `PUT` | `/api/hr/leave-requests/{id}/decision` | HR/Admin approve or reject a leave request. A staff member cannot approve their own request. Approval returns HTTP 409 if another approved request already covers the session. |
| `PUT` | `/api/hr/leave-requests/{id}/cancel` | Staff cancel their own pending leave request; HR/Admin can cancel any pending staff leave request. |
| `POST` | `/api/hr/leave-requests/{id}/mc` | Upload a medical certificate document for the leave request, max 10 MB. |
| `GET` | `/api/hr/leave-requests/{id}/mc/content` | Download the medical certificate for the owner or HR/Admin. |
| `GET` | `/api/hr/leave-balances` | List AL/MC balances scoped to self, or all staff for HR/Admin. |
| `PUT` | `/api/hr/leave-balances/{staffUserId}` | HR/Admin apply/reset a staff AL/MC balance, usually from a role policy. |
| `GET` | `/api/hr/leave-policies` | HR/Admin list default AL/MC entitlements by role. |
| `PUT` | `/api/hr/leave-policies/{role}` | HR/Admin create or update default AL/MC entitlement for a role. |
| `GET` | `/api/hr/leave-adjustments` | List leave adjustment history scoped to self, or all staff for HR/Admin. |
| `POST` | `/api/hr/leave-adjustments` | HR/Admin increase or decrease one staff member's AL/MC balance with a reason and audit log. |
| `GET` | `/api/hr/payroll-profiles` | List payroll profiles scoped to self, or all staff for HR/Admin. |
| `PUT` | `/api/hr/payroll-profiles/{staffUserId}` | HR/Admin manage salary, allowances, deductions and optional `standardMalaysianContributions` (defaults to false, preserved if omitted). Hourly profiles are read-only. Nonzero hourly rates are rejected. |
| `GET` | `/api/hr/broker-rest-day-reviews?brokerUserId=…&month=YYYY-MM` | HR Payroll and Boss Admin inspect individual dates and the proposed deduction. Defaults to the elapsed Malaysia calendar month, including office video days. An optional employment date range covers joiners or leavers. |
| `PUT` | `/api/hr/broker-rest-day-reviews/{brokerUserId}/{month}` | HR Payroll reviews a closed month. A single punch or pending attendance exception requires resolution before confirmation. |
| `POST` | `/api/hr/broker-rest-day-reviews/{id}/confirm` | Boss Admin confirms the reviewed deduction. Changed attendance or deal counts require a fresh HR review. Confirmed months preserve the reviewed amounts. |
| `PUT` | `/api/hr/pay-periods/{id}/day-reviews/{staffUserId}` | HR/Admin record reviewed credited days and their basis for a Worker26 employee. |
| `PUT` | `/api/hr/loan-document-claims/cases/{loanId}/special-case` | Boss Admin marks or clears the loan-level special-case flag. |
| `GET` | `/api/hr/loan-document-claims/review-candidates?payPeriodId=...` | Boss Admin reviews monthly upload evidence, default estimates and prior decisions by loan. |
| `POST` | `/api/hr/loan-document-claims/review-candidates/{loanId}` | Boss Admin confirms the pay period, employee, decision and optional adjusted commission before payroll generation. |
| `GET` | `/api/hr/loan-document-claims` | Staff see their own special document claims. Boss Admin sees all claims. |
| `GET` | `/api/hr/loan-document-claims/cases?plate=…` | Clerical payroll staff look up an exact plate for a completed loan and a matching sale. |
| `POST` | `/api/hr/loan-document-claims` | Clerical staff submit one RM100 claim for preparing the full set of documents on a successful loan and deal. |
| `PUT` | `/api/hr/loan-document-claims/{id}/decision` | Boss Admin approves or rejects the claim and records a comment before payroll preparation. |
| `GET` | `/api/hr/pay-periods` | List pay periods and configured working days. |
| `POST` | `/api/hr/pay-periods` | HR/Admin create a working-day pay period. |
| `GET` | `/api/hr/payslips` | HR/Admin/Finance list payroll for review; other staff see only their own published or legacy slips. |
| `GET` | `/api/hr/payslips/{id}/pdf` | HR/Admin/Finance download payroll PDFs; other staff may download their own published or legacy slip. Download is audited. |
| `POST` | `/api/hr/pay-periods/{id}/generate-payslips` | HR/Admin prepare explicitly selected new payslips or explicitly recalculate editable ones from a current preview. Requires `selections`; never defaults to all staff. |
| `GET` | `/api/hr/attendance/check-out-preview` | Own open session and scheduled finish; early-checkout indicator. |
| `GET/PUT` | `/api/hr/work-schedules` | Staff see own dated schedules; HR/Admin set future shifts before attendance starts. Timestamps are UTC, attendance date is Malaysian. |
| `POST` | `/api/hr/work-schedules/generate` | HR/Admin generate Broker shifts for up to one calendar year, including both selected dates. A range starting on 29 February can run through the following 28 February. Existing shifts are preserved. Every selected day targets at least three Brokers. Only a fully selected Monday–Sunday week also targets two shifts per Broker. Returns dates with insufficient coverage in `uncoveredDates`. |
| `POST` | `/api/hr/work-schedules/swap` | HR/Admin exchange two future shifts after schedule, attendance, and leave checks. |
| `GET/POST` | `/api/hr/work-schedules/swaps` | Brokers see their sent and received requests. Submit `ownShiftId` and `peerShiftId` to request an exchange. |
| `GET` | `/api/hr/work-schedules/swaps/options/{shiftId}` | Brokers see eligible peer shifts for their own future shift. |
| `PUT` | `/api/hr/work-schedules/swaps/{id}/{accept}` | The receiving Broker accepts or declines using `true` or `false`. Acceptance revalidates the shifts and exchanges them atomically. Boss Admin receives an HR notification after acceptance. |
| `GET/POST` | `/api/hr/attendance-corrections` | Self-scoped requests; HR/Admin may submit for staff. Check-in and reason are required; check-out may be omitted and is closed by the Malaysia 23:59 worker. Original times are snapshotted. |
| `PUT` | `/api/hr/attendance-corrections/{id}/decision` | Separate HR/Admin approves or rejects; rejection requires notes. Approval updates attendance atomically and refuses overlaps, stale originals and payroll locks. |
| `GET` | `/api/hr/notifications` | Current staff member's attendance correction and Broker shift swap notifications from the last 30 days. |
| `PUT` | `/api/hr/notifications/{id}/read` | Mark an owned HR attendance notification as read. |
| `GET` | `/api/hr/pay-periods/{id}/preview` | HR/Admin read-only per-staff candidates with existing payslip, proposed draft, permitted action, blocking reason and preview token. |
| `PUT` | `/api/hr/payslips/{id}/bonus` | HR/Admin replace the monthly bonus on a version-matched draft. Changed bonuses require reconfirming the statutory calculation reference. |
| `GET` | `/api/hr/payslips/{id}/statutory-preview` | HR/Admin preview employee and employer EPF, SOCSO and EIS, wage bases and calculation reference for an eligible draft. No PCB or writes. Ineligible cases return 400 with a reason. |
| `PUT` | `/api/hr/payslips/{id}/statutory` | HR/Admin enter all seven monthly employee/employer EPF/SOCSO/EIS and PCB amounts, calculation reference and current version. Null is not zero. Drafts only. |
| `PUT` | `/api/hr/payslips/{id}/decision` | Versioned `Submit`, `BossApprove`, `Return`. HR submits directly to a separate Boss Admin for approval and publication. Return requires a reason and clears approval. |

FOO-177 payroll access: HR/Admin and Finance may read payroll slips/PDFs for review. Finance gains no general attendance, leave, MC or payroll-profile management access. Ordinary staff see only their own published or legacy (`Generated`) slips. New PDFs are marked draft until publication. Legacy slips are retained without inventing statutory amounts. Published slips use snapshotted staff names and cannot be regenerated or returned through this workflow.

FOO-203 preview returns `{ staffUserId, staffName, existingPayslip, draft, action, blockingReason, previewToken }[]`. `action` is `Prepare` for a staff member without a payslip in the period or `Recalculate` for an editable existing one. Blocked candidates have null draft/action/token and do not prevent other eligible staff from being selected. Generation requires `{ selections: [{ staffUserId, action, previewToken }] }`; missing/empty selections, duplicate staff, unknown staff, mismatched actions and stale previews are rejected. The server validates the entire selection against current inputs before any save; a conflict requires a fresh preview and confirmation, not automatic resubmission. Unselected payslips remain unchanged. Recalculation replaces the selected editable record and clears its statutory amounts/reference for rechecking; it is not a new revision of a published slip. Existing approval and legacy locks remain enforced.

Staff employment category is independent of permissions. OfficeAdmin and Broker work 09:30–18:30 and GeneralWorker works 09:00–18:00 Malaysia time. The first daily arrival counts whole late minutes with no grace. Beyond 30 minutes a reason is required. Brokers are exempt from lateness and OT. Check-out over 15 minutes early requires confirmation and a reason.

GET /api/hr/attendance-minutes?month=YYYY-MM returns the employee's category-snapshotted sessions and separate late, approved OT and pending OT minutes. Boss Admin also receives other employees' pending decisions across months. POST /api/hr/attendance-minutes/{attendanceId} takes action and version. StartBreak and EndBreak record server times. ManualBreak requires UTC times and reason. Both IP and QR checkout require completed break times or NoBreak with a reason on new sessions. Breaks over 75 minutes require a reason. Boss Admin can ApproveBreak to count all excess over 60, WaiveBreak or RejectBreak. ClaimOt requires a reason and whole minutes from scheduled finish through actual checkout. ApproveOt and RejectOt require a different Boss Admin from the claimant. These records do not adjust pay. Check-out finds open sessions across midnight. Reasons are retained in the attendance record. Approved time corrections derive early-checkout notes from corrected times. Pending corrections do not affect hourly pay. Payroll submission is allowed only after the period ends and rejects unresolved corrections, pending leave, incomplete hourly attendance and stale calculation inputs. Attendance edits and leave decisions cannot change a period under review or locked. New pay periods cannot overlap.

For full salary months June 2026 through May 2028, HR can enable automatic contributions for Malaysian citizens under 60 on EPF Part A, SOCSO category one with LINDUNG 24 Jam phase one and EIS. Verify eligibility and contributable allowances before enabling and when circumstances change. Bonus and extra-day pay require manual classification. The preview subtracts unpaid wages and worker day reductions from gross earnings, excluding OT only for EPF. Manual deductions do not lower the wage bases. HR supplies PCB separately. Automatic saves require `eligibilityConfirmed: true` for this salary month. References beginning with `MY-AUTO:` are recalculated at save, submission and approval. Manual assessments require a separate reference.
 Employee EPF/SOCSO/EIS/PCB reduce net pay; employer EPF/SOCSO/EIS are displayed separately and never reduce net pay. Explicit zero requires supporting context in the calculation reference. Automatic PCB assessment, remittance/file submission, published-payroll amendments and employee tax profiles are not implemented. An approved unpaid-leave request crossing periods blocks preparation rather than deducting its full day total twice; per-period day allocation remains a follow-up.

Until all seven statutory amounts are recorded, the PDF labels its calculated amount as provisional pay, not final net salary, and deductions as recorded deductions. Missing values remain `Not recorded`, never an invented zero.

Payslip formula:

```text
dailySalary = monthlyBaseSalary / workingDays
unpaidLeaveDeduction = dailySalary * approvedUnpaidLeaveDays
grossPay = monthlyBaseSalary + allowances + workerExtraDayPay
netPay = grossPay - unpaidLeaveDeduction - manualDeductions

hourlyWorkedHours = completed Present, Late, and HalfDay check-out minus check-in within the pay period
hourlyGrossPay = (hourlyWorkedHours * hourlyRate) + allowances
hourlyNetPay = hourlyGrossPay - manualDeductions
```

Attendance dates and payroll-period boundaries use `Asia/Kuala_Lumpur`. Check-in and check-out require the client address supplied by the trusted Caddy proxy to match an active office CIDR range; raw IP history is not stored. Remote and outstation exceptions are not available in this release.

Statutory EPF, SOCSO, EIS, and PCB calculations are excluded from this MVP.

## Dashboard, Audit, And Admin

The portal labels sales as vehicle counts and calculated vehicle margin separately from cash received or accounting profit. Current balances and stock are independent of the analytics period. All-time monthly series show the latest six months and identify their displayed window; the enquiry total includes every case in the selected period. Summary, action queue and calendar report separate successful-update times and failures. Outstanding Collection opens the existing payment-balance and open-debt categories.

Collection ageing uses the same balances as the headline. It includes legacy non-reconciled payment NettPrice, V2 balances after reconciled collections, and open manual debt balances. When a case points to a V2 receivable already in the totals, the receivable contributes once. Manual debt cases remain separate even when they share a vehicle or customer. These sources have no contractual collection due date, so the five-bucket result reports their balances as `UnknownDueDate`. The Finance drill-down at `?tab=collection-ageing&collectionBucket=UnknownDueDate` includes legacy receivables.

| Method | Path | Policy | Purpose |
| --- | --- | --- | --- |
| `GET` | `/api/dashboard/updates` | `BackOffice` | Operational news (latest 60 from 30 days) and pending work scoped to saved broker/delivery/task ownership; Boss/Admin sees all pending work. No costs, customer identities or finance metrics. LOU links retain existing document permissions. |
| `GET` | `/api/dashboard/summary?from=YYYY-MM-DD&to=YYYY-MM-DD` | `Dashboard` | Boss/Admin operational metrics. `from` and `to` are optional but must be supplied together as an inclusive analytics period. Live stock, loan, collection, settlement, purchase cost, repair cost, and aging metrics remain current; the period scopes sales, actual profit, lead, refurbishment, and aggregate OCR activity analysis. The response preserves `totalProfit` and `estimatedProfit`, and adds `purchaseCost`, `totalSales`, `actualProfit`, `outstandingCollection`, `settlementDueAmount`, `refurbishment`, and `aiDocumentProcessing`. OCR reporting contains aggregate category counts, reviewed outcomes, low-confidence and failed counts, the live pending-review backlog, and current quota capacity only; it never returns document IDs, file names, images, identity data, raw OCR text, or extracted values. |
| `GET` | `/api/dashboard/reminders?type={type}&due={All\|Overdue\|DueToday\|DueSoon\|Upcoming}` | `Dashboard` | Reminder inbox, optionally filtered. `DueSoon` applies only to unpaid Daily Spend due from tomorrow through the next 10 calendar days. |
| `GET` | `/api/dashboard/collection-ageing` | `Dashboard` | Current outstanding-collection amount/count in five buckets: `NotYetDue` (includes today), `Overdue1To7`, `Overdue8To30`, `OverdueOver30`, `UnknownDueDate`. Returns `asOfDate` in `Asia/Singapore`, totals and aggregate buckets only. Independent of the analytics period. |
| `GET` | `/api/finance/collection-ageing?bucket={bucket}` | `Finance` | Exact current matching balance records (`sourceType`, `sourceId`, `vehicleId`, `amount`, nullable `dueDate`) plus bucket total and business `asOfDate`. Unknown/missing buckets return structured 400; unauthorized reads retain existing 401/403 behavior. |
| `GET` | `/api/priority-actions` | `BackOffice` | Role-scoped operational queue. Returns only items the signed-in user's roles may action: Sales leads, Repair work, Loan follow-up, Delivery preparation, Finance follow-up, and HR leave approvals. Boss/Admin receives the combined management queue. |
| `GET` | `/api/audit-log?actor=&action=&entityName=` | `BossAdmin` | Filterable audit history. |
| `GET` | `/api/admin/ai-limits/ocr` | `BossAdmin` | Read the OCR enabled state, monthly and per-staff daily limits, and current-month usage. |
| `PUT` | `/api/admin/ai-limits/ocr` | `BossAdmin` | Update the server-enforced OCR enabled state, monthly request limit, and per-staff daily request limit. |
| `GET` | `/api/admin/users` | `BossAdmin` | List staff users and roles. |
| `POST` | `/api/admin/users` | `BossAdmin` | Create staff user. |
| `PUT` | `/api/admin/users/{id}` | `BossAdmin` | Update staff display name. |
| `PUT` | `/api/admin/users/{id}/broker-grade` | `BossAdmin` | Set or clear a Sales user's commission grade. Each new claim records the grade used for its per-car estimate. |
| `PUT` | `/api/admin/users/{id}/password` | `BossAdmin` | Reset staff password. |
| `PUT` | `/api/admin/users/{id}/status` | `BossAdmin` | Enable/disable staff user. |
| `PUT` | `/api/admin/users/{id}/roles` | `BossAdmin` | Replace staff role assignments. |

Reminder and priority-action items include additive `sourceType` and `sourceId` fields identifying the originating record; priority actions also include a nullable `vehicleId`. The portal merges a reminder and department action only when action `type`, `sourceType`, and `sourceId` match. Different follow-up kinds on one record remain separate. Legacy items without a complete, nonzero identity remain separate rather than being matched by title, subject, vehicle, or date. The merged row retains the more specific destination. Loan and Delivery actions open their exact `loanId` or `deliveryId`; older responses fall back to vehicle or module routes. Finance invoice-update actions retain their Finance destination. Role filtering and reminder eligibility are unchanged; identity fields add no staff names or leave reasons.

`budgetSearchAnalytics` counts FAQ searches, no matches, and enquiries by Singapore search date. Zero-match budget bands help track demand gaps.

## Enum Values

- `StockOwner`: `YSHeng`, `KS`
- `VehiclePurchaseSource`: `Carsome`, `Carro`, `KSA`, `YSHeng`
- `VehicleStatus`: `Available`, `LoanProcessing`, `Sold`
- `LeadStatus`: `New`, `Contacted`, `Closed`
- `LeadClosureOutcome`: `Sold`, `Lost`, `Invalid`
- `LoanStatus`: `Draft`, `Pending`, `Approved`, `Rejected`, `Done`, `Submitted`
- `LoanBankOptionStatus`: `Pending`, `Submitted`, `Approved`, `Rejected`
- `DeliveryStatus`: `BookingInspection`, `Scheduled`, `Inspection`, `PreparingDocuments`, `CarPreparation`, `ReadyForRelease`, `Released`, `Cancelled`
- `DeliveryType`: `Standard`, `Outstation`
- `DeliveryStage`: `PlanDelivery`, `PrepareCar`, `ClearDocuments`, `Handover`, `Completed`, `Cancelled`
- `PaymentStatus`: `Pending`, `Approved`, `Disbursed`, `Reconciled`
- `CollectionStatus`: `Pending`, `Reconciled`, `Reversed`
- `CollectionMethod`: `BookingDeposit`, `DownPayment`, `BankTransfer`, `BankDisbursement`, `Cheque`, `Card`, `TradeInCredit`, `Other`, `Cash`
- `FinancingStatus`: `NotApplicable`, `Pending`, `Approved`, `Disbursed`
- `ReceivableStatus`: `Draft`, `WaitingForApproval`, `ReadyToCollect`, `PartiallyPaid`, `Paid`, `AttentionNeeded`
- `PaymentVoucherStatus`: `Pending`, `Approved`, `Paid`
- `CashHandoverStatus`: `ReceivedBySales`, `PendingHandover`, `HandedOver`, `Rejected`, `Receipted`
- `DebtRecoveryStatus`: `Open`, `FollowedUp`, `Closed`
- `SettlementDirection`: `LegacyPaySeller`, `PaySeller`, `CollectFromSeller`, `InternalOffset`, `PayBank`
- `SupplierStatus`: `Active`, `Inactive`
- `RepairApprovalStatus`: `Pending`, `Approved`, `Rejected`
- `SupplierInvoiceAgingStatus`: `Unmatched`, `DueSoon`, `Overdue`, `Paid`
- `HrAttendanceStatus`: `Present`, `Late`, `HalfDay`, `Absent`
- `HrLeaveType`: `AnnualLeave`, `MedicalLeave`, `EmergencyLeave`, `UnpaidLeave`
- `HrLeaveStatus`: `Pending`, `Approved`, `Rejected`, `Cancelled`
- `HrPayslipStatus`: `Draft`, `Generated` (legacy), `PendingFinance` (legacy, routed to `PendingBoss` on startup), `PendingBoss`, `Published`
- `HrEmploymentType`: `Monthly`, `Hourly`
- `HrAttendanceVerificationMethod`: `Manual`, `OfficeQr`, `Outstation`, `ManualException`, `OfficeIp`
- `FileCategory`: `VehiclePhoto`, `PurchaseInvoice`, `Voc`, `IdentityCard`, `ApDocument`, `StatusReceipt`, `LoanDocument` (LOU), `DeliveryDocument`, `HandoverPhoto`, `SignedHandover`, `Policy`, `RoadTaxReceipt`, `RepairInvoice`, `PaymentReceipt`, `PaymentInvoice`, `MedicalCertificate`, `InspectionReport`, `WindscreenPolicy`, `SettlementEvidence`, `BankSettlementPayment`, `InspectionReceipt`, `InspectionAppointmentConfirmation`, `LoanOriginalDocument`, `LoanEditedDocument`
- `OcrJobStatus`: `Queued`, `Analyzing`, `NeedsReview`, `Failed`, `Reviewed`
- `OcrReviewDecision`: `Pending`, `Accepted`, `Rejected`, `Reviewed`
- `AiService`: `Ocr`
- `AiUsageStatus`: `Reserved`, `Succeeded`, `Failed`

## Error Shape

Validation failures usually return one of these shapes:

```json
{
  "errors": [
    { "code": "plate_required", "message": "Car plate is required." }
  ]
}
```

```json
{
  "message": "Route vehicle id does not match body id."
}
```

Back-office mutations write audit records with the authenticated staff email. Public lead creation writes a public actor audit record.


## Standalone Insurance and Road Tax

All `/api/insurance` routes require BackOffice and BossAdmin. Receipt and insurer-payment mutations also require the existing Finance policy (which includes BossAdmin). These records do not link into Vehicle, Customer, Delivery or Finance ledgers. See [source mappings and operational notes](INSURANCE_ROAD_TAX.md).

- `GET /api/insurance`, `GET /api/insurance/{id}` return cases, attachment metadata, separate customer receipts/insurer settlement, totals and reminder flags. `POST /api/insurance` creates; `PUT /api/insurance/{id}` requires matching body ID and current version. Case edits preserve legacy `invoiceNumber` and `intercompanyInvoiceNumber` when omitted/null. These references are managed manually in AutoCount; ordinary receipts, confirmed A/R rows and normal Automotive A/P do not require them. Bank-arranged creditor/invoice guards remain.

- `POST /api/insurance/{id}/renew` accepts `{version, confirmed:true}`. It creates one new annual draft with a fresh ledger and stops the source policy's renewal reminders. Repeating the request returns the existing successor.
- `GET /api/insurance/jpj-list` returns unfinished JPJ cases with plate, IC and six/twelve-month term. JPJ completion requires linked receipt evidence; eAuto carries no runner fee.
- `POST /api/insurance/{id}/attachments` accepts multipart `file` and `kind` (Policy, RoadTaxReceipt, Windscreen, PaymentEvidence, Other). Existing 10 MB content validation applies; windscreen evidence requires an image. `GET /api/insurance/{id}/attachments/{attachmentId}` checks case ownership and returns private content with no-store/nosniff headers.
- `POST /api/insurance/{id}/receipts/preview` accepts idempotencyKey, amount, original paymentType, actual depositAccount, receivedDate, optional invoiceNumber and optional evidenceAttachmentId. Omitted/blank invoice references use the saved case reference or an empty snapshot; nonempty references must match any saved case reference. It creates a pending receipt only. `POST /api/insurance/{id}/receipts/{receiptId}/confirm` accepts `{confirmed:true}` and verifies current outstanding/invoice/evidence and staff authority before applying funds once.
- `POST /api/insurance/{id}/insurer-payments` accepts idempotencyKey, amount, paidDate and reference for the final actual insurer settlement. This ledger is independent of customer receipts; bank-arranged cover cannot record an Auto insurer payment.
- `GET /api/insurance/charge-items` supplies the canonical item/description catalog used by both forms and AutoCount. New or changed charge selections persist canonical descriptions. Unchanged legacy item/description pairs retain their saved text, including when only the amount changes.
- `POST /api/insurance/import/preview` accepts header-mapped string rows. Preferred order places `CUSTOMER PHONE NUMBER` immediately after `IC NO.`; prior phone-last and no-phone layouts remain supported. Header matching ignores case and surrounding spaces; duplicate, unknown or missing required headers and mismatched row widths are rejected. `/import/confirm` accepts the same data plus idempotencyKey and saves all rows atomically. Invalid mappings reject the import; `R (MOTOR)` source notes are retained.
- `GET /api/insurance/{id}/autocount?kind=...&receiptId=...` supports PurchaseInsurance, PurchaseRoadTax, PurchaseOther, CustomerSales, AutomotiveAP and Receipt. `GET /api/insurance/autocount-monthly?month=YYYY-MM` retains per-vehicle intercompany lines. Both return book, columns, rows, clipboard, blockers, headers, notes and a canonical fingerprint. Blocked clipboard content is empty. `GET /api/insurance/autocount-monthly.xlsx?month=YYYY-MM&expectedFingerprint=...` reuses the same authorized monthly rows and returns a single-sheet XLSX with exact column/blank-cell order. Missing or malformed month/fingerprint returns 400; empty, blocked or changed rows return 409, requiring a refreshed preview.
- `POST /api/insurance/{id}/attachments/{attachmentId}/policy-preview` reads a saved policy attachment under the existing insurance access policy. The response contains labelled policy fields and warnings. Opening the preview consumes an OCR allowance and records an audit event. Existing case values and charges change only through their regular edit workflows.
- `POST /api/insurance/{id}/send-documents` accepts `{caseVersion, customerPhone, attachmentIds}` matching the reviewed latest files. It queues policy/applicable JPJ receipt through approved templates, existing consent and outbox controls; it does not assert provider delivery. Quotation sending remains on hold.

## Bank settlement transition (slides 9 and 15)

- `POST /api/bank-settlements` requires Finance and BossAdmin policies. Input: vehicleId, positive bankDebtAmount, deadline, bankName, bankAccountNumber, optional replacesSettlementId and confirmUnrecordedBankDebt. The payable is the bank debt, independent of purchase price.
- Replacement locks the vehicle, verifies the unpaid source snapshot, creates the bank record and sets the source SupersededById atomically. Paid history is not rewritten. For an open seller record with null or zero bank debt, Boss Admin can supply a bank-confirmed positive amount with confirmUnrecordedBankDebt set to true. The source retains its original seller amount and debt fields. The linked bank settlement starts unpaid. Internal offsets are ineligible for this correction. When a positive debt was already recorded, replacement must match that amount. Duplicate active bank payments or repeat replacement are rejected.
- `PUT /api/bank-settlements/{id}` requires Finance and BossAdmin. Only outstanding bank records may change; input includes bankDebtAmount, deadline, bankName and bankAccountNumber plus expectedBankDebtAmount, expectedDeadline, expectedBankName and expectedBankAccountNumber for stale-state protection. Original superseded seller records remain unchanged.
- `POST /api/bank-settlements/{id}/complete` requires Finance and BossAdmin. Input: paymentDocumentId, paidOn, expectedBankDebtAmount, expectedDeadline, expectedBankName, expectedBankAccountNumber. Evidence must be a BossAdmin-only BankSettlementPayment document uploaded with bankSettlementId for this exact settlement and vehicle. Uploads reject paid, replaced, unrelated or cross-workflow records; PDF/JPEG/PNG content validation and the existing 10 MB limit apply.
- Generic seller update/status endpoints reject bank or superseded records. Superseded records remain readable as history but are excluded from new reminder generation and settlement export.
- Vehicle intake settlement input now supports hasDebt, bankName, bankAccountNumber. Debt creates a bank settlement without requiring a purchase price. No debt creates no payable, records HasBankDebt=false and requires multipart settlementEvidence (PDF/JPEG/PNG, maximum 10 MB). SettlementEvidence is BossAdmin-only. Intake files and decision are saved atomically.
- The business meaning of No debt covers original cash purchases and already-settled loans. It does not itself assert a new bank payment.
- No live database migration or production release has been performed by this change. Existing queued notification payloads and end-to-end WhatsApp mutations require separate integration verification.


### Boss WhatsApp vehicle intake

`create-vehicle` returns a multiline template with `plate`, `chassis`, `engine`, `make`, `model`, `year`, `source`, `price`, `seller`, `phone`, `tin`, and `ic`. Fill these using existing intake data; both chassis and engine numbers are required, and `source` is YSHeng/Carsome/Carro/KSA. A draft lasts 30 minutes. VOC is required; IC is optional only for dealer sources.

Send images/documents with caption `VOC <draft-id>` or `IC <draft-id>`. Then send `create-vehicle preview <draft-id>` and the returned `create-vehicle confirm <token>` within five minutes. File replacement invalidates the old token. Only the same currently verified Boss/Admin binding can attach or confirm. Confirmation calls the shared HTTP intake validation and atomically saves owner/vehicle/documents/audit. Repeated confirmation returns the existing completion status. No public file URL is created.

The additive assistant schema includes `WhatsAppVehicleIntakeDrafts`; enable it through the existing assistant schema setup gate. Actual provider delivery and PostgreSQL rollout must be verified separately from synthetic local tests.

## Weekly schedules in Staff Calendar

Staff Users accepts a separate `workSchedule` on create and update. `SaturdayOff` and `SundayOff` set recurring rest days. Only Sales (Broker) staff can use `BrokerRotation`. Unconfigured Brokers rotate and other staff default to Sunday off. Work schedules grant no permissions.

GET `/api/hr/weekly-schedules` returns active schedules to HR managers and only the caller's own schedule to staff. PUT `/api/hr/weekly-schedules/{id}` accepts a fixed `workSchedule` from HR managers for staff outside rotation. The former Sunday duty endpoint retains read access for history and rejects mutations. Fixed leave calculations exclude the weekly rest day and Johor public holidays.

Shift hours follow employment category. Periods ending on or after 15 December 2026 ignore legacy overtime profile fields. Earlier periods retain their original calculation. For a period spanning the change, retain OT already recorded on a slip when recalculating. Rest-day changes apply from their Malaysia business date. Existing submitted leave keeps its recorded days. Late arrival and early departure carry no penalty. Hourly workers continue to be paid for actual recorded hours.

## Johor public holidays

HR Payroll and Boss Admin can view the Johor Holiday Calendar in Settings. Boss Admin can also add or edit dates and review the automatic sync status there.

Authenticated back-office users can read `GET /api/hr/public-holidays?year=2026`. BossAdmin can create and update holidays using `POST /api/hr/public-holidays` and `PUT /api/hr/public-holidays/{id}`. Write fields are `date`, `name`, `isSubstitute`, `sourceTitle`, `sourceUrl`, and optional `notes`. Writes retain actor audit metadata.

BossAdmin can read `GET /api/hr/public-holidays/import-status?year=2026` for source, last attempt/success, next attempt, imported/manual counts and failure/conflict information. The existing enabled application worker checks the current Malaysia year at startup and hourly, retries failed imports daily and rechecks successful imports weekly. The verified sources are the 2026 notice and the [2027 official Johor notice](https://www.johor.gov.my/rakyat/cuti-umum-2-2). New-year records make the next annual import due; unknown years are deferred until an official source is verified. The 2027 parser requires all 18 declared dates and consistent weekdays before calculating substitute days. Settings loads rows and import status for one Malaysia year and shows a refresh warning if the loaded year is stale or either request fails. Official date changes requiring review are surfaced as conflicts. Manual holiday edits are retained.

`POST /api/hr/leave-requests/preview` accepts `staffUserId`, `startDate`, `endDate`, `startSession` and `endSession` (AM/PM). It returns calculated `days`, `scheduledDates`, and `holidayDates`. Employees preview their own requests, and HR managers may select staff. New leave submissions use the same personal schedule and Johor holiday calculation, with weekday fallback when there are no schedules in the range. Existing saved leave days retain their historical values.

New leave requests accept only `AnnualLeave`, `MedicalLeave`, and `UnpaidLeave`; historical `EmergencyLeave` records remain readable and reviewable. MC links cannot be supplied during creation: use the authorized MC upload endpoint after submitting. At approval, a medical request without an attached, nonempty `MedicalCertificate` document is recorded as annual leave if the current annual balance covers the entire request, otherwise as unpaid leave for the entire request. The automatic treatment is retained in decision notes. Approved unpaid leave feeds the existing payroll deduction and cross-period payroll checks; hourly payroll remains attendance-based. Decisions, MC uploads, cancellations, and balance mutations use the existing HR-wide PostgreSQL transaction lock; request status, balance deduction, and actor audit save atomically. No historical requests or leave-day computations are recalculated.
