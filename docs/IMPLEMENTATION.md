# YS Heng MVP Implementation

This workspace contains the first implementation slice for the YS Heng digital platform.

## Remaining operations completion batch

The [remaining-operations plan](plans/2026-09-07-remaining-operations.md) tracks implementation, real-operation acceptance and release separately. Seller settlement uses server-calculated purchase-price minus bank-debt directions, separate term edits and state changes, expected-value conflict checks and preserved legacy amounts. New Repair suppliers are Active immediately; high-cost Repair and Finance payment approvals remain.

Named Ant Design forms normalize newly edited allowlisted business text, including make/model, people names, addresses and operational references. Credentials, emails, URLs, opaque values, existing loaded records and public Markdown remain unchanged. Empty Vehicle Markdown starts with neutral information prompts; existing authored copy is replaced only after confirmation. Repair and Loan headers show role-authorized operational counts.

The existing-vehicle VOC picker supports JPG, PNG, WebP and PDF through the shared review-first workflow. IC remains image-only. Empty OCR is not ready for use; IC/VOC do not expose receipt-item editing. Original evidence is saved before review. Confirmed values update a linked record only after explicit application; partial failures preserve locked reviewed input and retry only the unfinished step. Equivalent server-side OCR reviews and repair-receipt confirmations return the saved result without repeating writes or audits.

Finance legacy forms await mutations before closing, retain entries and show the server reason after failure. Voucher approval/payment controls use their dedicated transition endpoints on desktop and mobile. Settlement, document, OCR-list, and Cash Custody load failures are visible and retryable rather than silently appearing empty; unavailable totals are labelled unavailable. Manual Loan creation now requires Boss/Admin at both the page and API; normal Loan staff read, update, bank-decision and document-check access remains unchanged. Finance is not added to the exceptional manual-create entry. Finance V2 cash is linked one-to-one from each partial pending collection to its custody record; acceptance reconciles that collection and rejection reverses its allocation atomically.

The pinned Ant Design 5 and React 19 combination also needs the documented client-renderer compatibility registration in `apps/backoffice/src/antdReact19.ts`, loaded before the app root. Without it, static confirmation dialogs can do nothing even when their click handler runs. The registration reuses a client root for each container and unmounts it asynchronously; it adds no dependency and can be removed when the UI framework is migrated. See [Ant Design React 19 compatibility](https://5x.ant.design/docs/react/v5-for-19-cn/).

Normal Loan updates now track the post-lock reload so successful responses match the persisted state. Advisory locking, identity and document checks, audit, and normal Loan permissions remain unchanged. Vehicle Details keeps all tab panes mounted without accumulating hidden-wrapper spacing. Vehicle intake shows persistent validation and failure feedback, prevents duplicate submission and navigation while saving, and treats a saved vehicle with a failed list refresh as saved rather than inviting another creation. Nested Leads filters fit mobile widths.

Final local checks passed: 335 backend tests, 405 back-office tests, type checking and production build, 37 focused real Loan API/browser checks, and mounted Vehicle wizard/tab checks at four widths. Broader acceptance and known limitations are recorded separately in the plan; local acceptance is not deployment proof.

## Mobile form and selector polish

Loan status filters retain a visible All loan statuses default. Customer 360 choices show name and phone, with a No phone recorded fallback; customer IDs remain selection values. Existing CustomerProfile authorization and delivery-linked scoping apply to the options response.

## Back-office responsive acceptance

- Use the shared mobile card and action styles. Record actions are content-width, right-aligned and at least 44px tall; status metadata remains separate. Bilingual labels may wrap only inside their controls.
- Reproduce reported layout problems with populated synthetic records, including long names, multiple actions, disabled actions and terminal states. Empty lists alone do not demonstrate a working record layout.
- Reuse `apps/backoffice/scripts/responsive-check.mjs`; extend its coverage when a new or changed page, drawer, or tab leaves a critical task-completion regression uncovered, following `codex-agent.md`. It runs in existing web CI at phone, breakpoint, tablet and desktop widths, and rejects page overflow, clipped control text, overlapping or stretched record actions, small record-action touch targets, incorrect alignment and oversized collapsed search forms.
- Keep the fixture requests local and mutation-free. The suite covers the BossAdmin-accessible surfaces and representative data; it does not replace targeted role-specific, upload-preview, error-state or physical Safari checks when those paths change. Passing geometry checks is not a complete visual design review.

## Applications

- `apps/frontoffice`: public Next.js vehicle inventory and lead capture.
- `apps/backoffice`: Ant Design Pro-style operations portal for dashboard, vehicles, repair, loan, delivery, finance, leads, audit log, and admin roles.
- `services/api`: .NET 10 Web API with PostgreSQL, ASP.NET Identity, EF Core models, public endpoints, back-office endpoints, upload limits, and dashboard business rules.
- `infra/docker-compose.yml` plus `infra/docker-compose.production.yml`: Docker VPS deployment shape for PostgreSQL, API, worker container, front office, back office, and production Caddy TLS termination. Application and database ports bind only to loopback; Caddy is the only public ingress on 80/443.
- `services/api/src/YSHeng.AppHost` and `YSHeng.ServiceDefaults`: Aspire 13.6.5 topology and shared telemetry/resilience defaults. The AppHost preserves the existing Dockerfiles, PostgreSQL 17, `postgres_data` volume, `ConnectionStrings:Default`, and API health-route contract; it publishes a Compose artifact rather than deploying directly.
- `infra/publish-aspire-compose.ps1`, `infra/docker-compose.aspire.production.yml`, and the Aspire contract tests: generate and verify the ignored CI artifact, then layer production-only builds, health checks, restarts, Caddy, and the protected Aspire dashboard onto it. The dashboard is available only through `/ops`; an internal Nginx adapter preserves the `/ops` base path, redirects, cookie scope, and Blazor navigation while Caddy recovers only the dashboard's exact root-relative script and language-endpoint allowlist. Neither service has a direct host port. The dashboard requires a browser token, authenticates OTLP telemetry with a separate API key, and disables its Telemetry HTTP API. The production GitHub Actions job is manual-dispatch plus environment-approval gated.
- `infra/test-dockerfiles.ps1`: static Dockerfile contract checks for .NET 10 images, React app build/runtime commands, ports, API health dependency tooling, and public API URL build arguments.
- `infra/test-compose-contract.ps1`: static Compose contract checks for required services, Dockerfile references, ports, healthchecks, API/worker environment wiring, and service dependencies when Docker Desktop is unavailable.
- The front-office container uses `API_BASE_URL=http://api:8080` only for server-side public-data fetches. Browser and rendered photo URLs continue to use `PUBLIC_API_BASE_URL`.
- The front-office container maps the already validated `FRONTOFFICE_ORIGIN` into `NEXT_PUBLIC_SITE_URL` at build and runtime so production canonicals, social metadata, robots, sitemap, and structured-data URLs cannot silently retain the localhost development fallback.
- `infra/test-compose-env.ps1`: regression checks for production `.env` validation, including required keys, placeholder secrets, public URL shape, local-only/example domains, trailing slashes, and local Docker example override behavior.
- `infra/test-deployment-scripts.ps1`: static deployment script checks for deploy ordering, smoke-test URL wiring, PostgreSQL backup custom-format dumps, restore confirmation, and temporary dump cleanup.
- `infra/test-deployment-runbook.ps1`: static deployment runbook check for VPS env setup, preflight, deploy, smoke proof, backup/restore, Docker Desktop service warning behavior, and clean local Compose proof instructions.
- `infra/test-requirements-trace.ps1`: static requirements trace check for the main MVP platform, workflow, API, file-handling, automation, verification, and Docker-blocker evidence.
- `.github/workflows/ci.yml`: GitHub Actions CI for web type-checks/tests/builds, .NET 10 API tests, Docker-independent deployment contract checks, a verified Aspire Compose artifact, and a manual-dispatch production-environment-gated Shinjiru Ubuntu deployment job.
- `docs/SOURCE_REQUIREMENTS_CROSSCHECK.md`: source-document workflow mapping for the supplied YS Heng requirement Word documents, guarded by `infra/test-source-requirements-crosscheck.ps1`.
- `docs/STITCH_VISUAL_REFERENCE.md`: Google Stitch visual-reference access result and asset handoff, guarded by `infra/test-stitch-reference-handoff.ps1`.
- API endpoint, role-policy, upload-category, enum, and validation-shape reference is maintained in `docs/API.md`.
- Backend contract tests now verify that documented API paths, role-policy rows, document upload ownership, and enum values in `docs/API.md` match the minimal API route mappings, authorization setup, `DepartmentAccess` upload rules, and domain enums, so workflow/status/category/security contract drift is caught during `dotnet test`.
- Back-office contract tests also compare exported TypeScript workflow/status/upload-category unions in `apps/backoffice/src/api.ts` against the backend domain enums, with `VehiclePhoto` intentionally excluded from document-upload categories because photos use the separate thumbnailing endpoint.
- Back-office contract tests compare the `StaffRole` TypeScript union against `SeedData.Roles`, so Admin role assignment options stay aligned with the ASP.NET Identity roles seeded by the API.
- Front-office contract tests compare the public stock-owner and vehicle-status unions in `apps/frontoffice/app/vehicles/service.ts` against the backend domain enums, so public inventory filtering stays aligned when backend vehicle statuses evolve.
- Front-office and back-office contract tests also compare client API path literals against the backend minimal API route map, catching mistyped public or operations API URLs before browser smoke checks.
- The back-office Vite build splits React, Ant Design, Pro Components, and vendor dependencies into smaller chunks so the production portal build avoids oversized single-bundle warnings.
- Vehicle photo and document uploads are stored in PostgreSQL blobs with metadata for MIME type, category, checksum, linked entity, and authenticated uploader; vehicle photos also create cached JPEG thumbnails with SkiaSharp.
- ASP.NET multipart parsing allows a small request overhead above the 10 MB document payload limit, while endpoint validation still enforces 10 MB documents and the stricter 5 MB vehicle-photo limit before storing blobs.
- Document uploads reject the `VehiclePhoto` category so photos stay on the photo endpoint with thumbnail generation and the separate 5 MB image limit.
- Uploaded IC, VOC, receipt, and invoice OCR runs exclusively through Google Document AI with optional specialized invoice and expense processors, storing reviewable draft fields in `OcrJobs` while preserving document category authorization. Local Docker runs require the same Google project, processor, and read-only Application Default Credentials setup; there is no mock runtime provider.
- Back-office vehicle intake shows uploaded website photo metadata, including uploader and checksum, next to document metadata and download/preview links.
- Public vehicle listings now request the latest uploaded vehicle thumbnail from `/api/public/vehicles/{id}/photo` and gracefully fall back to initials when no photo exists.
- Public vehicle detail pages now fetch `GET /api/public/vehicles/{id}` directly and return not-found for vehicles the public API rejects.
- Vehicle staff can now author an optional public listing description in a restricted Markdown subset with a matching preview; the public detail response returns it only for visible available vehicles, and raw HTML/unsafe links are not rendered.
- Public vehicle detail pages now include a client-side flat-rate loan estimate calculator with bounded down payment, rate, and tenure inputs plus a clear estimate-only disclosure; it does not create or persist a loan application or quote.
- Public vehicle detail pages now check the detail endpoint before loading inventory for related vehicles, avoiding list fetches for rejected/non-public vehicles.
- Public home, inventory, contact, and vehicle detail pages now expose localized English/Chinese canonicals, reciprocal language alternates, social metadata, a branded browser icon, and verifiable AutoDealer/Product/Car structured data for public search and sharing; representative fallback photos are not claimed as actual vehicle images.
- Four localized, answer-first buyer guides cover used cars in Kluang, vehicles under RM30,000, car-loan assistance, and trade-ins with unique metadata, canonical URLs, structured data, supported inventory/contact links, and sitemap discovery.
- Verified business identity, registration, showroom address, phone, Facebook, Google Maps, and the supplied TikTok feature are centralized for consistent public pages and structured data; unconfirmed opening hours and testimonials remain unpublished.
- `infra/verify-public-discovery.ps1` provides a credential-free production check for public SEO/GEO discovery signals, while `docs/SEO_GEO_MEASUREMENT.md` records the baseline and monthly outcome scorecard.
- Public vehicle detail pages now use a selectable in-page gallery for multiple uploaded photos while preserving the missing-photo fallback.
- Public lead submissions now capture optional source page, referrer, and UTM campaign context for Sales triage without expanding public vehicle DTOs.
- The API now applies defensive response headers (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, and `Permissions-Policy`) to reduce production browser exposure for the public and back-office API surface.
- The front-office standalone production server has been browser-verified for English home, Chinese inventory, and Chinese vehicle detail/lead form rendering.
- Public vehicle API responses now use a public DTO that excludes purchase price, charges, refurbishment, commission, and visibility internals.
- Front-office vehicle mapping now strips internal purchase/refurbishment/commission fields before data reaches listing/detail UI components.
- Front-office inventory now filters mapped and fallback vehicles to `Available` status before listing/detail UI receives public stock.
- Front-office search now carries homepage make, model, year, price, stock owner, and sort URL parameters into structured inventory filters, with make selection preserved separately from free-text model/plate search.
- The public front office now supports English and Chinese UI copy through a language switch on home, inventory, vehicle detail, contact, vehicle cards, footer, mobile navigation, and lead capture.
- Repair, loan, delivery, and finance screens now expose operational tables/forms instead of static workflow cards; repair jobs now load from the API, track Repair Part/Spare Part separately from What To Do, and can be marked checklist-done from the Repair screen.
- The back-office portal now shows a module command header with live workflow counters and current role tags above each operations module, improving scanability before staff enter dense tables and forms.
- Every back-office module now provides a reusable `How to use / 使用指南` drawer with role-aware plain-language steps, a replayable first-visit tour, and browser-local per-user/role completion memory. The comprehensive drawer follows every visible tab or major page section and explains its purpose, required information, ordered actions, completion check, handoff, and known enforcement limits without changing workflow permissions or records.
- Back-office row actions are standardized into one right-side action column; separate left-side Open/Details columns are avoided so tables scan consistently.
- Back-office create forms now submit vehicles, supplier invoices, repair jobs, loans, delivery schedules, and payment records to the .NET API when staff are logged in.
- Back-office API failures now surface the first structured backend validation error message from `errors[]`, including upload failures, instead of a generic HTTP status message.
- Finance payment records now track receipt number, invoice number, bank name, and bank follow-up date; reconciled payments require receipt and invoice references before saving.
- Finance payment records now track Boss Check, and final reconciliation is blocked until the boss verification step is marked checked.
- Finance payment records track Prepare Document and Checklist Validation as manual Bank workflow checklist states; staff export the bank-collection spreadsheet and submit it to AutoCount outside this system.
- Finance payment records now also capture customer invoice detail fields from the portal requirement docs: sales price, interest/additional charges, NCD amount, windscreen charges, and outstation delivery date.
- Customer and previous-owner records now capture TIN for AutoCount master-data review.
- Purchase invoices now require an active supplier, invoice date, and classified fee lines whose amounts equal the invoice total. Finance confirms the classification before export.
- Supplier Master uses Active/Inactive operational status with address, phone, TIN and optional AutoCount creditor code. New suppliers are Active; activation and deactivation are audited. Existing Draft/Approved suppliers migrate to Active while retaining historical approval metadata and audit records. Inactive suppliers remain visible on historical records and cannot be newly selected. See [FOO-115](plans/2026-09-11-foo-115-supplier-status.md).
- Delivery records insurance and road-tax provider, invoice date, amount, reference, and paid-on-behalf status as a Finance-review draft.
- Finance sales now snapshot the responsible sales agent, optional loan-bank reference, and customer-paid-on-behalf insurance, road-tax, and advance lines.
- Payment vouchers now capture payment method, source account, cheque or transfer reference, bank charge, accounting account, and separate creator, approver, and payer evidence.
- The AutoCount review workbook uses the video-confirmed vehicle sale account `5S00-0000` (letter S), correcting the earlier `5500-0000` transcription, with classification `025`; insurance account `4001-I001` and road-tax account `4001-R001` with classification `006`; vehicle purchase `6P00-0000`; purchase processing `6P00-1000`; parking `6T00-1000`; refurbishment `6R00-0000`; insurance paid on behalf `4001-I002`; loan application fee `8000-L002`. `TaxCode` remains blank until Finance confirms the separate tax mapping.
- BossAdmin can export a selected company's non-cancelled inspection bookings as a separate read-only AutoCount review workbook. Both mappings use creditor name `PUSPAKOM SDN BHD`; YSHeng Automotive uses creditor `4T00-P004`, item `INSPECTION (PUSPAKOM)`, account `6I00-0000`, UOM `UNIT`; YSHeng Auto uses creditor `4001-P002`, the same item, account `6020-O01`, UOM `JOB`. Each vehicle allocation is one quantity-1 PI line; the original receipt and manually entered Supplier Invoice No/D/O No are preserved without automatic suffixing or AutoCount document numbering. See [FOO-260 plan](plans/2026-11-14-foo-260-inspection-autocount-export.md).
- AutoCount export appends invoice snapshots, item codes, quantity, UOM, unit price, discount and reference fields while preserving original sheet order and columns. Sales invoices and purchase headers show line totals, differences and review status. Purchase headers and repair receipt review are reference-only; post Purchases lines once. A unique vehicle/supplier/invoice receipt match supplies confirmed repair lines. Operational repair costs are removed from Expenses only when the linked supplier invoice totals equal the repair cost; partial or inconsistent totals remain review-only with a stated difference. Unmatched repair costs use repair start/creation dates. CurrentSupplier fields are current master references, separate from invoice snapshots. StockItems shows suggested vehicle setup, and blank master fields are for Finance review. The mapping version is `native-paste-2026-12-06.2`. PasteGuide and individual PI/RI/SI sheets support Edit > Paste Whole Document into an empty native Purchase Invoice or Sales > Invoice draft. Finance invoice clipboard sheets map the vehicle plate to Car Plate No. through the native Description header. Car purchase and sales use C.O.D. Car purchase Other Info shows the vehicle description. Sales Other Info reads the issued lender snapshot when available. AutoCount matches the vehicle stock item by plate. PasteGuide directs staff to set classification 025 once on a new or unclassified vehicle stock item and reselect it on the invoice. Configured items carry their classification onto the sale. The guide also lists the invoice-specific SalesLines classification range for checking the remaining lines. Copy supplier invoice and D/O references separately from the corresponding PasteGuide cells after the whole-document paste. Repeat paste appends detail, so use once and discard/restart an unsaved draft to retry; choose No on Auto Price Rule prompts. Inconsistent totals or missing dates block paste sheets. Direct Excel paste was verified for synthetic purchase, repair and sales drafts. A mapped non-stock repair invoice was also saved by the user in DEMO and reopened successfully; purchase/sales Save, client master/tax mappings and File > Import From Excel remain unverified. See [FOO-184 plan](plans/2026-09-27-foo-184-autocount-export.md).
- Finance payment validation rejects negative customer invoice detail amounts before they enter payment tracking.
- Finance payment records can now be edited from the Finance screen so staff can correct car plate, nett price, receipt/invoice references, bank follow-up metadata, customer invoice fields, and reconciliation checklist state without recreating the payment.
- Reconciled payment records reject duplicate receipt or payment invoice references with normalized spacing/case so finance cannot reuse final documents by accident.
- Unreconciled payment records with due bank follow-up dates appear in the dashboard reminder inbox.
- Unreconciled payment records in Pending, Approved, or Disbursed workflow states appear in the dashboard reminder inbox for Bank status follow-up.
- The background reminder worker now scans payment bank follow-up and payment status follow-up reminders alongside loan, settlement, delivery, daily spend, and debt recovery reminders.
- Finance now tracks Daily Spend items such as the monthly Electric Bill, validates amount/description/due date, and adds due unpaid items to the dashboard reminder inbox.
- Finance Daily Spend rows can now be edited from the Finance screen so staff can correct description, amount, due date, and paid/due state without recreating the expense.
- Finance now tracks broker commissions by car plate, validates broker name/amount/vehicle link, supports paid/reopen updates, tracks CP58 required/prepared follow-up state without generating CP58 forms, and dashboard profit uses detailed broker commission rows when present.
- Finance broker commission rows can now be edited from the Finance screen so staff can correct car plate, broker name, amount, paid state, and CP58 required/prepared flags without recreating the commission.
- Finance now tracks debt recovery balance cases by car plate and customer, validates balance/follow-up/customer links, and adds due open balances to the dashboard reminder inbox; WhatsApp balance reminders remain an extension point.
- Finance debt recovery cases can now be edited from the Finance screen so staff can correct car plate, customer, balance, follow-up date, status, and notes without recreating the case.
- Finance now tracks Payment Vouchers for outstation pickup allowances by car plate, including payee, purpose, issue date, approval, paid, and reopen states for salary/payment voucher follow-up.
- Finance Payment Voucher rows can now be edited from the Finance screen so staff can correct car plate, payee, amount, purpose, issue date, status, and notes without recreating the voucher.
- Open Pending or Approved Payment Vouchers now appear in the dashboard reminder inbox until marked Paid.
- Dashboard profit now subtracts outstation pickup allowance costs, using detailed Payment Voucher rows when present and falling back to the vehicle intake allowance amount for older records.
- Dashboard stock aging now includes 0-30, 31-60, and 61+ day buckets so Boss/Admin can see whether unsold inventory is becoming stale, while the existing over-60 count remains available as the headline aging metric.
- The Boss/Admin dashboard now ranks vehicle-linked enquiry demand, effective repair cost by vehicle, and sold units by make/model, while a six-month lead-volume chart and case-status view separate enquiry follow-up from confirmed vehicle sales. Known smoke-test workflow vehicles are excluded from the sales ranking.
- Dashboard reminder due dates are tagged as overdue, due today, or upcoming for faster Boss/Admin triage.
- Dashboard priority actions place overdue/due-today workflow tasks and cash follow-up in one decision queue, with direct links to the responsible module.
- The dashboard reminder API also accepts `type` and `due` query filters; the back-office reminder controls call that filtered endpoint, and the smoke suite checks an overdue bank follow-up filter against the running stack.
- The Finance table disables one-click reconciliation until the payment has receipt and invoice references, management review, and the completed internal finance checklist, matching the API validation rule.
- The Finance table also disables one-click reconciliation when the receipt or payment invoice reference is already used by another row.
- The Finance payment entry form warns before submitting a new reconciled payment with duplicate receipt or payment invoice references.
- The Finance payment entry form warns before submitting non-positive nett prices.
- Seller settlement uses canonical vehicle Owner and a positive purchase-price snapshot minus the reviewed bank debt. A positive difference is payable to the seller, a negative difference is collectible from the seller, and equality is an internal offset. Payment and collection totals/reminders are separate; offsets require explicit confirmation, not a cash payment.
- Finance settlement creation and open-term edits preserve input on failure. Closed records must be reopened separately; immutable vehicle/Owner/purchase snapshots and historical amounts are not rewritten. Term edits and completion/reopen send expected amount, direction, bank debt, deadline and status; stale requests return a conflict instead of overwriting another user's work.
- Settlement reads are strict and show a blocking retry error when records or source prices cannot load. Unavailable totals are not displayed as zero. Manual AutoCount export includes direction and source amounts for staff review and does not automatically post a payment, receipt or offset.
- The Finance table exposes an Undo action for reconciled payments so staff can correct a final reconciliation back to Disbursed and trigger vehicle status recalculation.
- The Finance screen now exposes finance-owned receipt and payment invoice uploads linked to the payment vehicle for audit and reconciliation evidence.
- A staff login panel is included in the Ant Design Pro portal and uses ASP.NET Identity cookie login.
- The staff login panel no longer prefills the seeded demo password, so production bundles do not expose the default credential in the form state.
- Boss/Admin users can create staff accounts and update each staff member's department roles from the Admin screen.
- Boss/Admin users can edit staff display names from the Admin screen while preserving email and department roles.
- Boss/Admin users can reset staff passwords from the Admin screen without changing the staff member's email, display name, or department roles.
- Boss/Admin users can disable or enable staff accounts from the Admin screen; disabled staff cannot sign in, while their audit history and role assignments are preserved.
- HR/Salary now implements the next MVP slice: all authenticated staff can use self-service attendance, leave/MC requests, and own payslips, while HR/Admin can review attendance, approve leave, manage AL/MC balances, configure working-day pay periods, maintain payroll profiles, upload/review MC files, and generate payslips.
- HR payslips calculate daily salary from monthly base salary divided by configured working days, deduct approved unpaid leave, add overtime and allowances, subtract manual deductions, and support reviewed per-period EPF/SOCSO/EIS/PCB amounts. Eligible monthly profiles can preview EPF, SOCSO and EIS using the schedules documented in docs/API.md. HR enters PCB.
- HR payslips use an explicit preview-and-confirm generation step and can be downloaded as an audited one-page PDF summary; the endpoint applies the same self-service versus HR/Admin ownership boundary and does not invent statutory deductions or identity numbers that are not stored in payroll data. FOO-177 adds explicit monthly statutory amounts and independent Boss Admin approval before publication.
- Authenticated back-office reloads now request only the data sets needed by the staff member's department roles, reducing noisy forbidden calls and keeping role-limited sessions scoped to their modules.
- Workflow departments now use a narrow back-office vehicle lookup endpoint for car plate selectors instead of loading full vehicle financial/intake records.
- Full back-office vehicle records remain readable only by Boss/Admin and Sales; Loan, Delivery, Finance, and Repair use lookup DTOs.
- The API exposes read-only vehicle lookup access to workflow departments that need car plates, while vehicle intake, updates, photos, and documents remain limited to Boss/Admin and Sales.
- The API exposes customer read access to Boss/Admin, Sales, and Loan roles so the Loan workflow customer selector works without granting customer creation rights.
- Staff account creation, profile updates, password resets, status toggles, and role updates now return structured validation errors for missing email, display name, initial or reset password, empty role assignments, invalid department roles, or unsafe self-disable attempts.
- The Admin role editor keeps staff assigned to at least one known department role before sending role updates to the API.
- The Admin staff creation form warns before submitting blank staff details, invalid department roles, or duplicate staff emails.
- Vehicle intake captures purchase price, selling price, additional charges, refurbishment budget, and commission so dashboard profit fields are not silently zeroed.
- Vehicle intake records can now be edited from the Vehicles screen so staff can correct plate, model, pricing, Boss Confirm, UCD, contact links, visibility, and outstation pickup details after the initial entry.
- Vehicle intake now also tracks Boss Confirm, Contra Range Price, and UCD Status Tracking from the original intake workflow terms.
- Vehicle intake can link the stock record to existing customer and previous-owner records, and rejects unknown contact links before saving.
- Customer detail records now include address and notes alongside name, phone, IC, and email for invoice, loan, and delivery follow-up.
- Customer and previous-owner records can now be updated after creation so staff can correct contact, IC, address, notes, and owner details without creating duplicate records.
- Vehicle intake now tracks outstation pickup allowance, scheduled pickup date/time, and booking slip reference from the 收车 workflow.
- The Vehicle intake form top-aligns each responsive field row and validates Malaysian registration-number structure on both client and API: uppercase normalization, a JPJ-style series/index plus a 1-4 digit number, supported regional suffixes and special-series underscores, and duplicate matching across optional spacing. This is a format check; staff still confirm issuance against the JPJ registration document.
- Vehicle intake now includes structured purchase invoice tracking linked to the car plate, alongside purchase invoice document upload.
- Vehicle intake uses four focused steps: vehicle and parties, stock and pricing, seller settlement, and final review. Public-description Markdown remains editable after intake instead of occupying the create wizard.
- Finance/Admin can atomically create an open seller settlement with a new vehicle. The previous owner and purchase price come from intake; reviewed bank debt determines payment, collection or offset. Sales-only intake cannot create the finance record. Missing/zero purchase price cannot create a settlement, but intake without a settlement still follows its existing rules.

- Vehicle master profiles now include stock location and an auditable stock movement history for stock owner, status, and physical location changes.
- OCR review now lets staff correct and save one final value set, preserving the original extraction, every changed field or line item, reviewer context, timestamps, and field-accuracy counts before values are applied to vehicle workflows.
- Purchase invoices can now be edited from the Vehicles screen so staff can correct purchase amount, invoice number, or car-plate linkage without duplicate invoice records.
- Purchase invoices reject duplicate invoice numbers with normalized spacing/case before purchase costs are recorded twice.
- The Vehicles purchase invoice form warns before submitting duplicate invoice numbers, blank invoice numbers, or non-positive purchase amounts.
- Supplier invoices reject blank supplier names or invoice numbers, duplicate supplier/invoice pairs with normalized spacing/case, unknown vehicle links, amounts that are non-positive or have more than two decimal places, and due/paid dates earlier than the invoice date.
- Supplier invoices can capture the plate printed on the supplier invoice and reject wrong-plate mismatches against the selected car plate.
- Supplier invoices can now be edited from the Repair screen so staff can correct supplier, invoice, printed-plate, amount, or optional dates while preserving duplicate, wrong-plate, amount, and date validation; legacy records with no invoice date remain valid.
- Manual Repair creation and supplier-invoice editing use a strict RM amount input and calendar date pickers that retain the `YYYY-MM-DD` API format. Vehicle selectors show the plate above year/make/model and search by plate, make, or model.
- The Repair task entry form warns before submitting duplicate supplier/invoice pairs, blank supplier invoice fields, wrong invoice plates, or non-positive repair amounts.
- The Repair task entry form also warns before creating a repair row with a blank task description or negative repair cost.
- The Repair task entry form captures Repair Part / Spare Part separately from the task action so refurbishment records match the original Repair Part, What To Do, and Checklist workflow.
- Repair task records can now be edited from the Repair screen so staff can correct car plate, repair part, work description, cost, and checklist state without recreating the task.
- The Repair screen now exposes repair-owned document uploads for Repair Invoice files linked to the repair car plate.
- Plate-linked repair cost validation, loan document completeness, and delivery release readiness are covered by backend rules.
- Vehicle `LoanProcessing` and `Sold` statuses are workflow-owned: ordinary vehicle intake edits cannot set them, active work remains private in `LoanProcessing`, and `Sold` requires both a reconciled payment and a released delivery.
- Active Pending, Approved, or Done loans atomically establish or verify the vehicle's canonical buyer; loan completion accepts a valid same-loan LOU or a previously accepted original Loan document for that buyer and vehicle while preserving every other completion gate.
- Existing loan documents without recorded buyer ownership stay readable but must be re-uploaded through the loan checklist before an in-flight loan can be completed; no automatic ownership backfill is performed.
- Repair approval is a Boss/Admin-only server action. Ordinary repair edits cannot supply approval identity, and changing the vehicle, task, repair part, or cost resets the prior approval.
- Finance management review is a Boss/Admin-only server action. Ordinary payment edits cannot assert the review flag, and changes to payment evidence, amounts, banking details, or finance checklist invalidate the prior review.
- Delivery now uses one scannable workboard with four server-derived active stages: Plan delivery, Prepare car, Clear documents, and Handover. Completed and cancelled records remain visible as read-only history.
- New delivery entry asks only for the car, an active staff PIC, date/time, and showroom or outstation details. The server locks the car's canonical buyer, starts the internal workflow state, and refuses a second active delivery for the same vehicle.
- The workboard exposes one next action and one blocker per row. Opening a delivery expands the current stage; earlier stages remain collapsed summaries so staff do not face one long form.
- Delivery keeps inspection booking, inspection completion, polish, tint, car wash, delivery-document preparation, insurance, road tax, customer notice, handover, and final-checklist data without exposing raw status editing.
- Delivery evidence must be uploaded against the exact delivery schedule and locked buyer. Vehicle-only files or files from an older delivery do not satisfy the current plan.
- Required delivery categories are `DeliveryDocument`, `InspectionReport`, `Policy`, `RoadTaxReceipt`, `HandoverPhoto`, and `SignedHandover`. The API detects PDF/image content before storing evidence instead of trusting the declared MIME type.
- Historical delivery rows without a locked buyer are not guessed or backfilled. Customer 360 may retain a conservative read-only association, while workboard update, evidence upload, and release stay blocked until Boss/Admin locks the vehicle's current canonical buyer with a reason; the server rejects correction after conflicting evidence exists. Ordinary vehicle edits cannot replace the canonical buyer once non-cancelled delivery history exists.
- The Clear documents stage shows Finance only as Waiting or Cleared. Delivery may send a reasoned invoice-update request, but only Finance can edit invoice and payment records; an unresolved request blocks handover and release.
- The release action requires the complete schedule-bound checklist and evidence, current coverage on the delivery date, customer notice, final handover confirmation, no open invoice-update request, and a reconciled Finance payment. Release identity and time are server-owned.
- Released and cancelled delivery records are terminal. Ordinary updates, repeat release, and other delivery actions cannot mutate them.
- Delivery activity records create, update, evidence upload, invoice request, release, and cancellation events with the authenticated actor and server timestamp.
- The Leads module includes a separate Cars I’m Handling view. Sales staff see only their assigned vehicles, Sold this month, Cars in progress, current process, and a combined current handoff showing the responsible department and next action; Boss/Admin can select an agent and see a compact agent identity, including when a failed filter request leaves previous results visible. A released car is complete only while Finance remains reconciled; after a correction it returns to the in-progress list with Finance as the owner of the next action.
- A lead closed as Sold establishes the vehicle's Sales agent attribution. The server uses that attribution for Cars I’m Handling and the monthly sold count.
- Delivery preparation reminders still stop after staff mark the 2-day notice as sent.
- Document upload authorization remains category-aware: Sales owns intake documents, Loan owns loan documents, Delivery owns schedule-bound delivery evidence, Repair owns repair invoices, and Finance owns payment evidence; Boss/Admin retains cross-department access.
- Repair jobs reject blank task descriptions and negative costs before they affect dashboard repair cost or estimated profit.
- The Loan screen calls the backend document-check rule and shows whether a same-loan LOU or accepted original Loan document satisfies completion without asking staff for a duplicate upload.
- Loan quick actions now keep LOU Done consistent by marking LOU Approved before completing the loan workflow.
- Loan records can now be edited from the Loan screen so the taken processor or Boss/Admin can maintain LOU/deal fields, bank-specific options, workflow status, and LOU approval/done flags without recreating the loan. Take ownership and its actor/time are persisted across sessions.
- The Loan submission form warns before submitting manual Approved/Done status combinations that are missing the required LOU Approved or LOU Done flags.
- Loan creation assigns the created date server-side when the intake does not provide one; active follow-up uses that date.
- The API rejects loan records where the loan is approved before LOU Approved is recorded, where LOU is marked done before approval, or where the loan is completed before LOU Done is recorded.
- The Loan submission form now uses a searchable customer selector with name, phone, and IC labels instead of requiring staff to paste a customer GUID.
- The Loan screen keeps category ownership intact: Loan staff upload LOU and optional edited documents, Sales supplies original Loan evidence, and Boss/Admin retains cross-role access. Uploaded Loan files show actual Malaysia date/time in MYT and sort newest-first by full timestamp; legacy date-only values remain date-only.
- Pending loans now use an explicit decision action from the taken case details. Approval and rejection are server-audited with actor/time, rejection requires a reason, and rejected files remain available read-only while the vehicle returns to Available/private unless another workflow owns its state. Old rejected records are hidden from the default list after one month but remain searchable.
- Loan document uploads now open a review drawer before transfer, show upload progress, and require explicit confirmation; uploaded PDF, JPEG, PNG, and WebP files can be previewed through authenticated content fetches, while other types remain download-only.
- Loan Document image uploads can use the existing OCR review flow to extract bank, LOU amount, rate, tenure, and terms; staff must review and confirm values before they update the loan. Insurance AI remains outside this scope.
- Uploaded files in Vehicle, Repair, Loan, Delivery, Finance, HR, and Customer 360 views use authenticated content fetches for inline PDF/image previews, with a separate protected original-download action.
- Customer 360 presents timestamps in UTC+8 and keeps date-only values unchanged. A permission-aware customer summary and section links help staff scan the profile; vehicle selection narrows linked history without assigning customer-level records to an inferred purchase.
- Customer 360 is available in the sidebar for its existing authorized roles. Its labelled customer selector uses a responsive width and separate name/identifier lines in the dropdown so staff can distinguish customers with matching or long names.
- Customer 360 authorized uploads support filename/category filtering, newest-first pagination, and protected image thumbnails with full preview and original download. Document requirements are grouped by vehicle/category while retaining every owning Loan/Delivery record and permitted exact source link. Active blockers exclude rejected/completed loans and cancelled/released deliveries; historical workflow exceptions and general history gaps appear separately. This view does not change workflow gates.
- Customer 360 finance uses the same summary calculation as Finance: reconciled collections contribute to collected/remaining amounts, pending and reversed collections do not count as collected, and receipt history includes both collection and legacy cash handover links. Voided/reversed receipts remain identifiable in history without offering a valid receipt download. Finance/BossAdmin visibility is unchanged.
- An explicit Customer 360 URL never falls back to another customer when unavailable or inaccessible. Selection and request guards prevent stale or mismatched profiles from rendering; Retry/Refresh reads the selected profile and shows the last successful refresh time. Coverage references and expiry dates remain read-only, use the Singapore business date, and show expired, expiring within 30 days (inclusive), current, or missing-date status. Corrections belong in Delivery.
- Dated operational lists default to latest first, before desktop/mobile pagination. Refurbishment uses raw creation timestamps; Loans use submission time; Finance uses the displayed creation, invoice, issue, deadline, due or follow-up date, and invoice-update requests use request time; Delivery uses scheduled date/time; HR uses attendance, request, creation or generation dates. Leads default to newest received, with Close ASAP available explicitly. Missing dates sort last. Desktop date columns can reverse the order. Dashboard urgency queues, reference tables without record dates, OCR line items and photo galleries retain their purpose-specific order. WhatsApp history keeps server-side newest-first pagination, without a misleading current-page-only sorter.
- Customer 360 opens exact Loan and Delivery records through their existing ID routes. Vehicles, Finance, and Leads actions open their modules; those modules do not yet provide equivalent read-only record links. Receipts without a resolvable payment-to-vehicle link remain accessible under All vehicles and Unlinked records.
- Active loan workflow records retain a created date so 2-day follow-up reminders can be calculated reliably.
- Dashboard repair cost and estimated profit now use detailed repair job costs when repair rows exist for a vehicle, falling back to the vehicle refurbishment total for older intake records.
- Dashboard `TotalProfit` and the backward-compatible `EstimatedProfit` field both represent projected margin on current unsold stock. Selected-period realised sold profit remains separate in `ActualProfit`.
- Dashboard summary now includes Top Supplier from supplier invoice totals and Sales Performance from closed public enquiries, matching the management dashboard suggestions.
- Dashboard `TotalProfit` and the backward-compatible `EstimatedProfit` field both represent projected margin on current unsold stock. Selected-period realised sold profit remains separate in `ActualProfit`.
- Public leads now require a visible available vehicle, and back-office workflow records reject unknown vehicle/customer links before saving.
- Front-office enquiry submission now trims public lead payloads and surfaces backend validation messages instead of a generic failure only.
- Front-office enquiry submission now blocks blank vehicle, name, or phone fields before calling the API and maps known validation codes to English/Chinese form messages.
- Back-office lead updates now keep customer name, phone, and vehicle links valid before sales follow-up status changes are saved.
- Back-office lead conversion can link a public enquiry to a created customer record, and lead updates reject unknown customer links.
- The Leads table shows whether each public enquiry is still new or already linked to a customer record.
- The Leads screen can filter public enquiries by follow-up status and whether a customer record is linked, so Sales can triage new website leads faster.
- Back-office lead records can now be edited from the Leads screen so Sales can correct car plate, linked customer, customer name, phone, message, and status without recreating the enquiry.
- Lead conversion reuses an existing customer with the same normalized phone number before creating a new customer record, ignoring common spaces and separators.
- Vehicle intake rejects blank identity fields, invalid model year, invalid price totals, and unknown customer/owner links before records enter inventory.
- Vehicle intake management approval is enforced by the API: Sales can create and maintain pending intake, only Boss/Admin can approve or revoke approval, and unapproved vehicles remain hidden from public inventory and lead capture.
- Vehicle intake now rejects duplicate car plates with a structured validation error before the database unique index is hit.
- Customer and owner creation rejects blank or duplicate normalized phone records before contacts are used by loan and vehicle workflows.
- The Customer and Owner forms warn before submitting blank names, blank phones, or duplicate normalized phone records.
- Customer address and notes persistence is smoke-tested so detailed customer records survive the API round trip.
- Loan submissions automatically move the linked vehicle to Loan Processing and hide it from public inventory. Loan and payment vehicle links are immutable after creation, and their status mutations share the same vehicle-scoped serialization used by Delivery release. Reconciled payment alone does not mark the car Sold; the vehicle becomes Sold and remains private only after Delivery confirms release. Correcting the payment back to a non-reconciled state returns the vehicle to Loan Processing/private while preserving the original sale timestamp for later re-clearance.
- Back-office update endpoints return 404 for missing workflow records before attempting detached EF updates, avoiding false success or server errors.
- Back-office route/body id mismatches now return a structured `message` response across update endpoints so the portal can display specific validation text.
- Authenticated back-office mutations write audit entries with the logged-in staff email instead of a generic system actor.
- Boss/Admin users now have a dedicated Audit Log module in the back office, in addition to the Admin tab, for reviewing authenticated workflow mutations.
- Boss/Admin users can search the Audit Log across actor, action, and entity name, then use field-specific filters when investigating staff or workflow changes.
- The reminder worker is enabled only when `Worker__Enabled=true`, and worker-mode startup skips development seed data so the API and worker do not race while creating Identity roles.
- The reminder worker retries when it starts before the API has created the PostgreSQL schema, so the worker container stays alive during fresh Docker deployments.

## Local URLs

- Front office: `http://localhost:3000`
- Back office: `http://localhost:3001`
- API: `http://localhost:5000`

## Docker VPS Verification

The API and worker use a PostgreSQL advisory lock during startup. Each waits up to 90 seconds for the other to finish database initialization. The dedicated connection closes before hosted services start. If a running process causes a deadlock during the delivery schema update, only that SQL batch retries, at most twice. Other database errors still stop startup.

Run the deployment stack from the workspace root:

```powershell
docker compose -f infra/docker-compose.yml build
docker compose -f infra/docker-compose.yml up -d
.\infra\smoke-test.ps1
```

The smoke test checks:

- `GET /health` on the .NET API and `GET /health/ready` for PostgreSQL-backed readiness.
- Defensive API response headers are smoke-tested on `/health`, including content-type sniffing, frame blocking, referrer, and permissions-policy headers.
- Back-office credentialed CORS preflight is smoke-tested against `/api/auth/me`, so the configured back-office origin is verified before browser cookie-auth workflows run.
- Public vehicle inventory returns the seeded `VPK1234` vehicle.
- Public vehicle inventory and detail API smoke checks return the seeded `VPK1234` vehicle without exposing internal purchase/refurbishment/commission fields.
- The front office renders YS Heng content.
- The front-office vehicle detail page renders a public seeded vehicle.
- The front-office filtered inventory URL is smoke-tested with make, model, year, price, stock owner, and sort parameters.
- Chinese public front-office smoke checks verify `?lang=zh` home, inventory, and vehicle detail pages render Chinese copy with the seeded public vehicle.
- The back office renders the portal shell.
- Seeded Boss/Admin login works through Identity cookie auth.
- Authenticated dashboard summary returns protected operational metrics, including `totalProfit` aligned with the backward-compatible `estimatedProfit` field.
- Dashboard vehicle aging bucket output is smoke-tested so the management summary includes both the headline over-60 count and the full aging breakdown.
- Department role enforcement is smoke-tested with a Sales user that can access vehicles but is blocked from Finance APIs.
- Finance role enforcement is smoke-tested with access to payments, customer lookup for balance/debt follow-up, and owner lookup for settlement follow-up.
- HR/Salary role enforcement is smoke-tested with HR users blocked from vehicle, finance, and dashboard APIs while HR records remain scoped so ordinary staff see only their own attendance, leave, MC, and payslip data.
- Staff user creation, password reset, active/disabled login control, and role-update validation are smoke-tested before role enforcement so bad admin input fails predictably.
- Authenticated mutation audit logging is smoke-tested by creating a vehicle and verifying the audit log actor is the logged-in admin email.
- Audit Log actor/action/entity filters are smoke-tested against the same authenticated vehicle mutation.
- Purchase invoice creation/listing and structured purchase invoice validation are smoke-tested through the authenticated Vehicles workflow.
- Duplicate purchase invoices are smoke-tested with alternate spacing/case before purchase costs enter the workflow twice.
- Public lead creation stores an enquiry that appears in the authenticated back-office Leads API.
- Invalid public lead submissions return structured validation errors for missing customer name or phone.
- Invalid back-office lead updates return structured validation errors for missing customer name or phone.
- Back-office lead customer linking is smoke-tested by creating a customer from a public enquiry and preserving the lead `customerId`.
- Duplicate customer and previous-owner phone numbers are smoke-tested with alternate spacing/separators so lead conversion and intake do not fragment contact records.
- Loan intake assigns the server-owned created date when omitted; active follow-up and reminders use that date and the persisted take owner.
- Loan records with Approved/Done workflow status but missing LOU Approved, LOU Done but missing LOU Approved, or Done status without LOU Done, return structured validation errors.
- Duplicate vehicle plates return a structured validation error during authenticated vehicle intake.
- Authenticated vehicle intake preserves linked customer and previous-owner details.
- Supplier invoice submissions return structured validation errors for missing supplier names or invoice numbers.
- Repair part persistence is smoke-tested by creating a repair row and verifying the Repair Part and What To Do values return from the Repairs API.
- Duplicate supplier invoices are smoke-tested with alternate spacing/case before repair costs enter the workflow.
- Wrong-plate supplier invoices are smoke-tested before repair costs enter the workflow.
- Supplier invoice rows now expose a derived supplier master summary and aging states for unmatched, due-soon, overdue, and paid invoices.
- High-cost repair tasks require approval before they can be completed or counted as final repair cost/profit.
- Delivery smoke uses one active schedule for the workflow vehicle and verifies the server rejects a second active plan.
- Delivery workboard smoke checks the locked buyer/PIC, server-derived stage and next action, and active staff PIC choices.
- Delivery-owned upload smoke links all required categories to the exact schedule and verifies a mismatched delivery owner is rejected.
- Delivery release smoke verifies that complete operational evidence is still blocked while Finance is waiting, then succeeds through the dedicated release action only after reconciliation.
- Released delivery smoke verifies the terminal record rejects later edits.
- Delivery 2-day notice reminders are smoke-tested before and after the notice is marked sent.
- Sales workboard smoke checks the server-scoped current-process response without exposing Finance amounts.
- Payment, broker commission, debt recovery, payment voucher, and settlement APIs reject invalid finance amounts and missing required references before they affect dashboard totals; settlement owner links and broker CP58 state are validated, and reconciled payment validation checks receipt and invoice references, Boss Check, finance checklist completion, duplicate receipt/invoice reuse, and bank follow-up reminders.
- Finance/Admin users can export payment CSV from `/api/payments/export`; unauthorized back-office users receive a structured 403 before payment rows are loaded, and successful exports write audit records.
- Payment Pending/Approved/Disbursed status reminders are smoke-tested through the dashboard reminder inbox.
- Dashboard reminder type/due filtering is smoke-tested through `/api/dashboard/reminders?type=PaymentBankFollowUp&due=Overdue`.
- Dashboard metrics and reminder rows now include module drill-down targets, and API failure fallback uses empty dashboard values instead of demo management totals.
- Payment voucher and broker commission profit impacts are smoke-tested through the dashboard `totalProfit` field, with the backward-compatible `estimatedProfit` field checked for alignment.
- Payment voucher follow-up reminders are smoke-tested before and after the voucher is marked Paid.
- Customer invoice amount fields on payment records are smoke-tested for persistence and negative-amount validation; the smoke path also verifies that client-supplied Finance dates cannot override the active Delivery schedule's outstation date.
- Missing payment updates return HTTP 404 instead of an unhandled server error.
- Authenticated photo and document uploads store PostgreSQL blobs and expose metadata/content download endpoints, including uploader and SHA-256 checksum metadata for back-office traceability; document upload categories are scoped by department workflow.
- Finance receipt and payment invoice uploads are smoke-tested with a Finance user, including forbidden checks for Sales uploading finance receipts and Finance uploading Loan documents.
- Unsupported vehicle photo uploads return a structured validation error instead of an unhandled server error.
- Document uploads using the photo category return a structured validation error instead of mixing photo records into document blobs.
- Authenticated workflow smoke creates a vehicle/customer/loan/payment and verifies loan, payment reconciliation, and payment correction status automation against public and back-office inventory.

Docker Desktop must be running with the Linux engine enabled before these commands can work on Windows.
The Compose stack includes healthchecks for PostgreSQL, the .NET API `/health/ready` readiness endpoint, the front office, and the back office; front/back containers wait for the API to become healthy before starting. `/health/ready` verifies PostgreSQL connectivity, while `/health` remains a lightweight service identity check for smoke tests.
For VPS deployment, copy `infra/compose.env.example` to `.env` in the repository root and change the database/admin passwords before running Compose:

```powershell
Copy-Item infra\compose.env.example .env
notepad .env
.\infra\validate-compose-env.ps1
```

The API container defaults to `ASPNETCORE_ENVIRONMENT=Production` and uses `SEED_DATA_ENABLED=true` for first-run schema, role, admin, and demo inventory setup. After the database has been initialized and the admin password has been changed, set `SEED_DATA_ENABLED=false` if you want future container restarts to skip seed checks.

Run the bounded preflight first if Docker Desktop may be asleep or ports may already be occupied:

```powershell
.\infra\docker-preflight.ps1
```

The preflight checks Dockerfiles and the Compose contract first, then checks the Docker engine, validates the Compose file, reports default port conflicts, and times out Docker probes instead of leaving hanging CLI processes. On Windows, a stopped `com.docker.service` is reported as a warning while the script continues to probe the Linux engine directly; if the Docker server probe fails or times out, it prints read-only diagnostics for the Docker CLI path, active Docker context, Docker Desktop process/service state, and WSL distro state before stopping.
When `.env` exists, the preflight also runs `infra/validate-compose-env.ps1`; use `-SkipEnvValidation` only for local diagnostics before the VPS `.env` file has been created.
Normal `.env` validation rejects placeholder secrets, sample `example.com` domains, `localhost`/loopback public URLs, and trailing slashes on public URL values, so `PUBLIC_API_BASE_URL`, `FRONTOFFICE_ORIGIN`, and `BACKOFFICE_ORIGIN` must be changed to real VPS domains or public IP URLs before deployment.
For local Docker Desktop smoke testing only, copy `infra/compose.env.local.example` to `.env` and run `infra/docker-preflight.ps1 -AllowExampleEnvValues`; the local example intentionally uses localhost URLs and default demo credentials.
For a VPS deploy after `.env` is ready, use:

```powershell
.\infra\deploy-vps.ps1
```

Use `-BackupBeforeDeploy` for an existing live database, and `-SkipSmoke` only when smoke URLs are intentionally unreachable from the deploy host. The deploy helper passes the selected `-EnvPath` through to the backup helper, so custom VPS env files are used consistently for backup, Compose startup, and smoke URLs. Before running the full smoke suite, deploy waits for API readiness plus the front-office and back-office URLs using the configured timeout.
When Docker Desktop is unavailable but local PostgreSQL 17 tooling is installed, run the current code against a clean temporary PostgreSQL database and the same smoke checks:

```powershell
npm run build
.\infra\local-clean-smoke.ps1
```

This local runner starts temporary PostgreSQL/API/front-office/back-office processes on alternate ports, waits for DB-backed API readiness, runs `infra/smoke-test.ps1`, and stops those temporary processes afterward. It is useful for current-code verification, but it does not replace Docker Compose verification for deployment completion.
The local verification gate also runs `infra/test-dockerfiles.ps1`, `infra/test-compose-contract.ps1`, `infra/test-compose-env.ps1`, `infra/test-deployment-scripts.ps1`, `infra/test-deployment-runbook.ps1`, `infra/test-requirements-trace.ps1`, `infra/test-source-requirements-crosscheck.ps1`, and `infra/test-stitch-reference-handoff.ps1`, so the Dockerfiles, checked-in Compose shape, VPS `.env` guardrails, deploy/backup/restore script invariants, deployment runbook, requirements trace, source-document coverage map, and Stitch visual-reference handoff are tested even when Docker Desktop is unavailable. `infra/docker-preflight.ps1` now runs the Dockerfile and Compose contract checks before probing Docker, and `infra/deploy-vps.ps1` runs the same Compose contract check before Docker preflight, so broken service wiring fails before any build or deploy step.
GitHub Actions CI runs the Docker-independent verification path on every push and pull request; Docker Compose runtime smoke remains a deployment-host proof because it requires a responding Docker engine.
Local clean-smoke logs and temporary PostgreSQL data are written under the OS temp folder at `ysheng-local-clean-smoke`, so repeated verification does not leave generated files in the repository root.
Because vehicle photos and documents are stored as PostgreSQL blobs for the MVP, keep database backups as part of VPS operations:

```powershell
.\infra\backup-postgres.ps1
.\infra\restore-postgres.ps1 -BackupPath backups\ysheng-YYYYMMDD-HHMMSS.dump -ConfirmRestore
```

The backup and restore helpers read `POSTGRES_DB` and `POSTGRES_USER` from the selected env file unless those values are passed explicitly; use `-EnvPath` when operating against a non-default VPS env file. The restore command is destructive and requires `-ConfirmRestore` intentionally. Backup files are written under `backups/`, which is ignored by git.
If local ports are already occupied, override ports before running compose and pass matching URLs to the smoke test:

```powershell
$env:POSTGRES_PORT="55432"
$env:API_PORT="5100"
$env:FRONTOFFICE_PORT="3100"
$env:BACKOFFICE_PORT="3101"
$env:PUBLIC_API_BASE_URL="http://localhost:5100"
$env:FRONTOFFICE_ORIGIN="http://localhost:3100"
$env:BACKOFFICE_ORIGIN="http://localhost:3101"
docker compose -f infra/docker-compose.yml up -d --build
.\infra\smoke-test.ps1 -ApiBaseUrl http://localhost:5100 -FrontOfficeUrl http://localhost:3100 -BackOfficeUrl http://localhost:3101
```
When using alternate browser ports, keep `FRONTOFFICE_ORIGIN` and `BACKOFFICE_ORIGIN` aligned with the public app URLs so browser cookie-auth requests pass API CORS checks.

## Default Admin

- Email: `admin@ysheng.local`
- Password: `ChangeMe123!`

Change this before production.

## Current Tooling Note

The project targets `.NET 10` as requested. Backend tests have been verified with the .NET 10 SDK resolved by the local toolchain.
Docker Compose verification requires Docker Desktop with the Linux engine responding, plus free ports `3000`, `3001`, `5000`, and `5432` before `docker compose up -d` and `.\infra\smoke-test.ps1`.

Delivery scheduling, rescheduling, and insurance/road-tax expiry controls use Ant Design date/time pickers while retaining `YYYY-MM-DD` dates and `HH:mm` times. Historical windscreen fields remain stored for compatibility and are not shown or required by Delivery.


### FOO-177 attendance corrections and payroll review

Staff submit actual attendance times with a reason; a separate HR/Admin reviewer approves changes. Dated Malaysian-time schedules enable an early clock-out confirmation and reason. Original times, requests and decisions remain recorded. The legacy direct correction endpoint is retired.

HR previews and prepares payroll drafts, reviews calculated or manually assessed employee/employer EPF, SOCSO and EIS amounts and enters PCB with an official calculation reference, and submits directly to a separate Boss Admin for approval and publication. Published and finalized historical legacy payslips are immutable; drafts may be refreshed, clearing statutory amounts for rechecking. Legacy generated slips for open periods, or generated before their period ended, may be rebuilt into drafts for the new approval flow without locking attendance. Staff see their own published/legacy slips. Finance can review payroll without access to private HR leave/MC records.

This is reviewed statutory amount entry, not automatic tax assessment or filing. Sources checked 20 September 2026: [KWSP mandatory contributions](https://www.kwsp.gov.my/en/employer/responsibilities/mandatory-contribution), [PERKESO contribution schedules](https://www.perkeso.gov.my/en/contribution-rate/), [HASiL PCB specifications](https://www.hasil.gov.my/majikan/jadual-pcb-dan-spesifikasi-data/). Apply the correct employee category and payroll year externally; never use a flat guessed rate. FOO-162 references the earlier user sample but does not attach it, the payslip now uses English-only labels and the existing Payment Voucher visual style, as approved by the user.

The additive schema is applied by the existing SeedData initialization path; existing records are retained. PostgreSQL HR writes share a transaction-scoped advisory lock so attendance changes and payroll submission cannot race. Version checks prevent stale payroll decisions. No production deployment is implied by this source change.

### FOO-203 selected-staff payslip preparation

Payroll preparation uses one selected month and an explicit selection of eligible staff. New preparation and existing-draft recalculation are separate actions. Confirmation displays only the selected changes, including the statutory reset when recalculating. Server-side preview fingerprints bind confirmation to the reviewed period, profile, attendance, leave and existing payslip; any changed selection is rejected before saving any record. Unselected staff and locked payslips are preserved. This changes the generation request contract, but adds no database schema or automatic statutory calculation. Incomplete statutory entries are not presented as final net salary in the payslip PDF.
