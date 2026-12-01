# YS Heng MVP Requirements Trace

This trace maps the requested YS Heng front-office/back-office/API MVP to current workspace evidence. The original Word documents are cross-checked in `docs/SOURCE_REQUIREMENTS_CROSSCHECK.md`, and the Google Stitch visual reference status is tracked in `docs/STITCH_VISUAL_REFERENCE.md`. This file is a handoff aid, not a replacement for running verification.

The current [remaining-operations acceptance ledger](plans/2026-09-07-remaining-operations.md) separately tracks seller-settlement directions, direct supplier creation, uppercase business inputs, Vehicle Markdown templates, shared VOC/OCR, approval controls, operational statistics and action feedback. Its pending decisions and real-operation results take precedence over broad historical module status labels below. Finance V2 physical-cash linking is not included in the supported non-cash verdict.

## Status Legend

- Implemented: code and documentation exist in the workspace.
- Verified: covered by tests, production build, browser check, or smoke script.
- Extension point: intentionally scoped outside MVP but represented in data model, UI, or docs.
- Blocked externally: code exists, but final proof depends on unavailable local infrastructure.

## Platform Shape

| Requirement | Status | Evidence |
| --- | --- | --- |
| React public front office | Implemented, verified | `apps/frontoffice`; Next.js app routes for home, inventory, vehicle detail, contact; `npm --workspace apps/frontoffice run build`; browser-verified standalone production server. |
| React back office with Ant Design Pro style | Implemented, verified | `apps/backoffice`; ProLayout/ProCard Ant Design operations portal; module command header with live workflow counters; Vite build with chunk splitting; Docker Compose smoke verifies the back-office shell and authenticated workflows. |
| Google Stitch visual reference | Handoff documented, exact matching pending exported assets | `docs/STITCH_VISUAL_REFERENCE.md`; current browser inspection reaches `Stitch - Projects` and a cross-origin `Stitch - Design with AI` canvas showing a `Web UI Prototype`, but screen internals/assets remain unavailable, so pixel-level Stitch fidelity cannot be verified until screenshots or export assets are provided. |
| .NET 10 API | Implemented, verified | `services/api/src/YSHeng.Api`; `global.json` pins .NET `10.0.100`; `dotnet test services\api\YSHeng.sln` passes. |
| PostgreSQL persistence | Implemented, verified locally | EF Core/Npgsql `AppDbContext`; PostgreSQL 17 clean local smoke runner; `local-clean-smoke.ps1` verifies DB-backed API readiness and workflows. |
| Docker/VPS deployment shape | Implemented, verified locally | Existing local Compose files remain available for development. `services/api/src/YSHeng.AppHost` publishes the production Docker Compose artifact in CI using pinned Aspire 13.6.5 packages; `infra/docker-compose.aspire.production.yml` layers Docker builds, health checks, restart policies, Caddy, a pinned Aspire dashboard, and a pinned internal OpenTelemetry Collector. The Collector adds production resource attributes and fans logs, metrics, and traces to authenticated Aspire and protected Grafana Cloud OTLP destinations with bounded queues and retries. Caddy routes only `/ops/*` to an internal adapter that preserves the dashboard's `/ops` base path, redirects, and cookie scope; dashboard and Collector have no direct host ports. Contract tests verify PostgreSQL 17, the `postgres_data` volume, service names, connection-string wiring, Collector fan-out, dashboard ingress, and no direct production host ports. Production rollout is manual-dispatch and environment-approval gated. |
| Deployment runbook | Implemented, guarded | `docs/DEPLOYMENT_RUNBOOK.md`; `infra/test-deployment-runbook.ps1` verifies the runbook covers env setup, Docker preflight, deploy, smoke proof, backup/restore, post-deploy hardening, Docker Desktop service warning behavior, and the clean local Compose proof command set. |
| GitHub CI verification | Implemented, guarded | `.github/workflows/ci.yml` runs web type-checks/tests/builds, .NET 10 API tests, and Docker-independent deployment contract checks on pushes and pull requests. GitHub Actions CI verifies the Docker-independent gate on every pushed commit. |
| Background worker/reminders | Implemented, verified locally | Worker container/service path in Compose; `ReminderWorker`; smoke checks reminder behavior across loan, delivery, payment, spend, debt recovery, and voucher flows. |

## Public Front Office

| Requirement | Status | Evidence |
| --- | --- | --- |
| Available vehicle inventory | Implemented, verified | `GET /api/public/vehicles`; front-office inventory page; smoke checks public inventory and filtered inventory. |
| Vehicle detail pages | Implemented, verified | `GET /api/public/vehicles/{id}`; `/vehicles/[id]`; public metadata and selectable gallery behavior; smoke and browser checks for seeded vehicle detail. |
| Public lead/enquiry capture | Implemented | Vehicle-specific `POST /api/public/leads` plus general `POST /api/public/contact-enquiries`; both validate public fields and retain optional source attribution. General enquiries appear in Sales triage as `Website contact enquiry`. |
| Hide sold/non-public/internal data | Implemented, verified | Public DTO and front-office filtering strip internal purchase/refurbishment/commission fields; smoke checks public DTO does not expose internal values. |
| Vehicle photos/thumbnails | Implemented | Public primary-photo endpoint plus gallery metadata and full-photo routes; upload/download smoke checks; UI fallback for a vehicle without uploaded photos. |
| Search indexing | Implemented | Dynamic `sitemap.ts`, `robots.ts`, organization JSON-LD, available-vehicle `ItemList`, and per-vehicle `Vehicle` structured data. |
| English/Chinese public UI | Implemented, verified | `apps/frontoffice/app/i18n.ts`; language switch; smoke checks Chinese home, inventory, detail; browser check for Chinese detail lead form. |

## Back Office Modules

| Module | Status | Evidence |
| --- | --- | --- |
| Dashboard | Implemented, verified | Current unsold-stock cost and projected margin, selected-period realised sold profit, aging buckets, and the role-scoped priority queue; backend, back-office, and smoke checks. |
| Vehicles/intake | Implemented, verified | Vehicle CRUD, customer/owner links, purchase invoice tracking, duplicate plate validation, upload metadata. |
| Repairs/refurbishment | Implemented, verified | Repair jobs, repair parts, supplier invoices, duplicate/wrong-plate validation, derived supplier summary, supplier invoice aging, high-cost repair approval gates, repair document uploads. |
| Loan workflow | Implemented, verified | Broker intake, persisted take ownership, LOU/deal and bank-option fields, status rules, document completeness check, 2-day reminders, loan-owned uploads, and searchable rejected history. |
| Delivery workflow | Implemented; focused verification pending | One active plan per vehicle; canonical buyer lock with controlled Boss/Admin correction for legacy rows; active-staff PIC; server-derived Plan delivery, Prepare car, Clear documents, and Handover stages; inspection, polish/tint/wash, coverage, notice, outstation, handover, exact delivery evidence, Finance and open-invoice-request release gates, activity history, and immutable terminal records. |
| Finance/payment tracking | Implemented for V2 non-cash collections; physical-cash V2 linking remains follow-up work | YS Heng sales-invoice PDF generation; server-calculated nett price with audited different-user Boss/Admin variance approval; multiple idempotent partial collections with globally unique active references; collection-linked evidence with strict PDF/image validation; role-restricted audited reconciliation; pending, approved, disbursed, reconciled, and reversed states; reconciled-only balance and delivery-aware sold-state derivation; canonical-buyer locking; legacy compatibility; AutoCount Excel mapping export for manual submission; settlements, spend, commissions, debt recovery, and vouchers. |
| Leads triage | Implemented; focused verification pending | Public enquiries appear in back office, lead/customer linking, status/customer-link filters, duplicate phone reuse, Sales-agent attribution, and a server-scoped Cars I’m Handling view with monthly sold and current-process counts plus the current handoff owner and next action. |
| Audit log | Implemented, verified | Authenticated mutations write staff actor; Boss/Admin audit log filters by actor/action/entity. |
| Admin users/roles | Implemented, verified | Staff creation, role update, display-name update, password reset, enable/disable, validation, role enforcement. |
| HR/Salary | Implemented as first workforce-operations release | Staff self-service attendance and leave/MC requests; Boss-only approved-leave availability calendar; office CIDR attendance verification with no raw-IP history; audited HR corrections; AL/MC balances; monthly and hourly payroll profiles; and payslip generation under authenticated back-office access. WhatsApp/AI conflict reminders and outstation assignment remain blocked follow-up work. |

## API And Security

| Requirement | Status | Evidence |
| --- | --- | --- |
| ASP.NET Identity auth | Implemented, verified | Cookie login/logout/me endpoints; staff login panel; smoke checks admin and department users. |
| Role/policy authorization | Implemented, verified | Policies in `Program.cs`; smoke checks Sales/Finance/HR restrictions and allowed access. |
| Public unauthenticated routes | Implemented, verified | Public routes under `/api/public/*`; smoke checks public inventory and lead creation without staff auth. |
| Finance policy | Implemented, verified | Finance endpoints require Finance; smoke checks Sales blocked from finance and Finance can access payments. |
| Structured validation errors | Implemented, verified | Business rules return validation codes/messages; UI surfaces backend validation; tests and smoke cover many invalid inputs. |
| Route/body id mismatch validation | Implemented, verified | PUT endpoints return structured mismatch messages; smoke/test coverage. |
| Credentialed CORS for back office | Implemented, verified | API `AllowedOrigins` configuration allows the front/back office origins with credentials; stack smoke checks the back-office preflight headers against `/api/auth/me`. |
| Defensive API response headers | Implemented, verified | `SecurityHeaders.Apply` adds content-type sniffing, framing, referrer, and permissions-policy headers; backend tests and stack smoke cover the configured values. |
| API reference | Implemented, guarded | `docs/API.md`; `ApiDocumentationTests` verifies documented paths match mapped minimal API routes. |

## File Handling

| Requirement | Status | Evidence |
| --- | --- | --- |
| PostgreSQL blob storage | Implemented; focused verification pending | `VehiclePhoto` and `DocumentBlob` bytea columns; workflow ownership includes exact repair, payment, collection, and delivery schedule links; the smoke path is updated for exact delivery ownership. |
| Metadata/checksum/uploader/category | Implemented, verified | API stores and returns file metadata; smoke checks checksum/uploader metadata. |
| Thumbnail generation | Implemented, verified | SkiaSharp thumbnail creation and public photo selection; public listing uses photo endpoint. |
| Upload size limits | Implemented; focused verification pending | 5 MB photos, 10 MB documents; delivery evidence uses detected PDF/image signatures and collection evidence uses strict PdfPig PDF parsing or bounded image decoding; focused tests and the updated smoke path cover invalid content. |
| Category-aware authorization | Implemented, verified | Upload policy maps categories to module roles; smoke checks finance/sales category restrictions. |

## Automation And Extension Boundaries

| Requirement | Status | Evidence |
| --- | --- | --- |
| Rules-based reminders | Implemented, verified | Reminder worker and dashboard reminder inbox with due/type filters and dashboard drill-down targets; smoke checks loan, delivery, payment, spend, debt, voucher reminders. |
| Workflow validations/status changes | Implemented; focused verification pending | Loan moves vehicles to LoanProcessing/private; delivery accepts one active plan, locks buyer/PIC, and keeps terminal records immutable; a Finance V2 receivable is settled only by reconciled collections, while `Sold` requires that clearance plus released delivery; focused tests and the updated smoke path cover the new gates. |
| Audit trails | Implemented, verified | Mutation audit records with authenticated staff email; public lead audit actor. |
| OCR/AI/WhatsApp/accounting export | OCR and manual accounting export implemented for first scope; staff WhatsApp categories integrated with default-off sending gates | Document OCR uses Google Document AI with optional specialized invoice/expense processors and stores extracted draft fields in `OcrJobs`; Finance exports customers, vehicles, sales invoices, collections, purchases, payments, and expenses for staff review and manual AutoCount submission; it is not a verified direct integration. Staff WhatsApp includes invitation-first enrollment, role-aware help, masked delivery history, due/OCR/HR reminders and transactionally captured vehicle, delivery and receipt events with current-fact dispatch checks. Verified live templates and provider delivery remain separate activation gates; customer WhatsApp remains separately disabled. Loan eligibility prediction, photo optimization, and profit prediction remain extension points. |
| Salary/pay slip/CP58 generation | Implemented for monthly and hourly HR payslips; CP58 remains extension point | Existing monthly profiles retain their configured divisor. Worker26 compares HR-reviewed credited days with 26. Short days are deducted at base salary divided by calendar days in the payroll month, as in the attached payslip workbook. Extra days earn base salary divided by 26. Clerical profiles use the calendar-month divisor. Boss Admin marks special cases on the loan. For bank-approved cases, the pre-generation review lists the employee and monthly upload evidence, estimates RM100 per loan across all banks and versions, and lets Boss Admin exclude cases or adjust individual amounts. Payslips use the confirmed total. Hourly payslips use completed eligible attendance time, hourly rate, allowances, and manual deductions; no automatic break, overtime multiplier, or paid leave/MC hours. CP58 state remains represented without generating statutory forms. |

## Verification Evidence

Current primary verification command:

```powershell
.\infra\verify-local.ps1
```

This runs web type-checking, front-office tests, back-office tests, backend tests, Dockerfile contract tests, Docker Compose contract tests, Compose environment validation tests, deployment script contract tests, deployment runbook tests, requirements trace tests, source requirements crosscheck tests, Stitch visual reference handoff tests, production web builds, and the clean local PostgreSQL/API/front/back smoke stack.

Recent verified counts:

- Front-office tests: 20 passed.
- Back-office tests: 101 passed.
- Backend tests: 97 passed.
- Dockerfile contract tests: passed.
- Docker Compose contract tests: passed.
- Compose environment validation tests: passed.
- Deployment script contract tests: passed.
- Deployment runbook tests: passed.
- Requirements trace tests: passed.
- Source requirements crosscheck tests: passed.
- Stitch visual reference handoff tests: passed.
- GitHub Actions CI verifies the Docker-independent gate on every pushed commit.
- Record the latest successful GitHub Actions run in release notes or deployment handoff before production rollout.
- Clean local stack smoke: passed end to end.
- Docker Compose build/up/smoke: passed end to end with project `yshengproof`, API `http://localhost:5200`, front office `http://localhost:3200`, and back office `http://localhost:3201`.
- Back-office production browser check: passed with no console errors.
- Front-office standalone production browser check: passed with no console errors.

## Docker Proof Note

The clean Docker Compose proof passes on this machine after Docker Desktop was updated. The preflight may still print:

```text
Docker Desktop service com.docker.service is Stopped; continuing to probe the Linux engine directly.
```

That is now a warning, not a blocker, when `docker version` returns a server version. An earlier default Compose project had a stale PostgreSQL volume missing newer columns, so schema-sensitive proof should use a fresh Compose project/volume or reset the local test volume before smoking current code.

The verified clean proof path used:

```powershell
.\infra\docker-preflight.ps1
docker compose -p yshengproof -f infra\docker-compose.yml build
docker compose -p yshengproof -f infra\docker-compose.yml up -d
.\infra\smoke-test.ps1 -ApiBaseUrl http://localhost:5200 -FrontOfficeUrl http://localhost:3200 -BackOfficeUrl http://localhost:3201
```


FOO-177 extends HR with staff-requested attendance corrections, independent HR approval, dated schedules, early-checkout confirmation, and Finance then Boss payroll approval/publication. Statutory EPF/SOCSO/EIS/PCB fields are reviewed monthly inputs, not an automatic assessment engine. Published-payroll amendments and automatic statutory calculation/filing remain outside this release. The supplied payslip sample and slide 65 informed the Worker26 and clerical monthly methods.

Broker monthly pay uses the actual deal month. Three deals earn RM1,700 basic pay, five earn a further RM500 and eight earn a further RM1,000 in total target bonus. Each confirmed rest day reduces basic pay by RM50, down to zero. HR and Boss Admin can inspect the dates. Broker claims follow their separate approval and payment process.

FOO-203 makes payslip preparation staff-selective and separates new drafts from explicit recalculation. A reviewed preview token is required for each selected staff member; changed inputs reject the whole confirmation without affecting unselected payslips. Existing review/publication locks and manual statutory assessment remain unchanged. Incomplete statutory entries are not labelled final net salary in the PDF.
