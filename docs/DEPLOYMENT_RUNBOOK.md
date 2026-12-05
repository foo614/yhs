# YS Heng Deployment Runbook

This runbook is the operator checklist for proving and deploying the Docker VPS stack.

## Shinjiru Ubuntu CI/CD (Production)

Production API stdout/stderr is stored in the persistent host journal namespace
`ysheng-api`. Use `journalctl --namespace=ysheng-api -t ysheng-api --since '7 days ago'`
across API container recreations, and `journalctl --namespace=ysheng-api --disk-usage`
to measure storage. The namespace retains up to seven days with a 1 GiB target;
under pressure journald expires the oldest archived files first. Limits apply at
file granularity (16 MiB or hourly rotation), not as a byte-exact quota. Docker's
local read cache is disabled; use journalctl instead of docker logs for this service.
Existing JSON logs are not migrated and expire with their original container.

The production path publishes the Aspire AppHost into a Docker Compose artifact during CI, then deploys that verified artifact and the matching source commit to an Ubuntu VPS through GitHub Actions. It preserves the `postgres`, `api`, `worker`, `frontoffice`, and `backoffice` service names, PostgreSQL 17, and the `postgres_data` volume. An internal OpenTelemetry Collector fans API and worker logs, metrics, and traces out to both the Aspire dashboard and Grafana Cloud. The Aspire dashboard is reachable only through Caddy at `https://<BACKOFFICE_DOMAIN>/ops`; application, database, Collector, OTLP, and dashboard services have no public host ports. Caddy obtains and renews TLS certificates after DNS records resolve to the VPS.

Before the first deployment:

1. Create an Ubuntu 22.04 or 24.04 Shinjiru VPS and a dedicated Linux deployment user with SSH-key login. The user must be able to run `sudo -n` for the first bootstrap. Docker group access is effectively privileged access, so restrict this SSH key and protect the `main` branch.
2. Point the DNS A records for the front office and back office domains to the VPS public IPv4 address. The API shares the back office hostname under `/api/*` (and `/health*` for readiness), so it does not need a separate API DNS record. Add matching AAAA records only when IPv6 is configured and reachable. Ensure Shinjiru permits inbound TCP 80 and 443.
3. In GitHub, create the `production` environment. Configure required reviewers before adding secrets so production deployments are explicitly approved.
4. Add these `production` environment secrets:
   - `SHIJIRU_HOST`: the VPS hostname or IP address.
   - `SHIJIRU_SSH_PORT`: SSH port, normally `22`.
   - `SHIJIRU_DEPLOY_USER`: dedicated Linux deployment user.
   - `SHIJIRU_SSH_PRIVATE_KEY`: private key for that user.
   - `SHIJIRU_KNOWN_HOSTS`: the exact known-hosts line obtained out-of-band for the configured host and port. Do not use `StrictHostKeyChecking=no` or accept a host key during deployment.
   - `PRODUCTION_ENV_FILE`: the complete production environment file based on `infra/compose.env.example`, with real secrets and DNS names.

For manual WhatsApp enrollment, set the non-secret `WHATSAPP_ASSISTANT_BUSINESS_DISPLAY_NUMBER` as a GitHub `production` environment variable only after confirming the approved business number. Use 8–15 digits with no `+`, spaces, or punctuation. The deployment job validates the variable and updates only that exact entry in its staged copy of `PRODUCTION_ENV_FILE` before comparing the environment checksum or uploading it. An unset variable leaves the secret's existing entry byte-for-byte unchanged; malformed values or duplicate entries fail closed without printing the number or any secret. A changed effective environment selects a full deployment. This does not enable assistant, invitation, or notification sending.

`PRODUCTION_ENV_FILE` must make the URL and hostname pairs identical. With shared API/back-office routing, for example, use `PUBLIC_API_BASE_URL=https://portal.company.my`, `API_DOMAIN=portal.company.my`, and `BACKOFFICE_DOMAIN=portal.company.my`; Caddy sends `/api/*` and `/health*` to the API, `/ops/*` to the internal Aspire dashboard adapter, and other paths to the back office. The adapter keeps the dashboard's redirects, HTML base URL, and authentication cookie scoped to `/ops/`. The PowerShell and Ubuntu production validators reject default passwords, example/localhost domains, mismatched hostnames, non-HTTPS URLs, trailing slashes, placeholder dashboard credentials, and short dashboard credentials before the stack starts.

After the CI checks succeed on `main`, production remains paused. To deploy, open **Actions → Build, test and deploy → Run workflow**, select `main`, set `deploy_production` to true, and complete the `production`-environment approval. The job uploads the verified source commit plus its Aspire Compose artifact, installs Docker Engine/Compose from Docker's signed Ubuntu repository if absent, enables UFW for the configured SSH port plus 80/443, builds the images locally on the VPS, obtains TLS through Caddy, and runs read-only HTTPS smoke checks. Pull requests never receive production secrets.

The production job compares the current successful release SHA on the VPS with the verified target `main` SHA, including all intervening commits and both sides of renamed paths. It selects the union of affected components:

- `apps/backoffice/*`: back office.
- `apps/frontoffice/*`: front office; the shared `MarketingDescription` component and its `marketing-markdown` parser also select back office because they are imported there.
- `services/api/*`: API and worker together; `YSHeng.AppHost` changes require the full stack because they generate the Compose topology.
- Root `package.json` or `package-lock.json`: both web apps, without restarting the backend.
- Documentation and agent guidance: no deployment. A release containing only these changes, or an unchanged SHA, skips upload, bootstrap, and rollout and retains the existing production baseline.
- Infrastructure, workflow, unknown paths, changed production environment, or missing/diverged baselines: full stack.

Mixed application changes deploy only their selected services with `--no-deps`; they do not restart unrelated infrastructure. Web-only deployments skip the database backup. Any scope containing API/worker, and full deployments, retains the pre-deployment PostgreSQL backup. Each selected component must pass its existing readiness and security-header checks before the atomic `current` link update. All CI validation jobs remain mandatory. The Actions summary records the selected components and baseline/target SHAs; consult the job logs for full-deployment fallback reasons.

Run titles start with `Production deployment` only for a manual dispatch on `main` with `deploy_production=true`; all other runs start with `Validation`. The title also includes the pull request title, commit message, or selected ref. A production title identifies the requested operation, not successful deployment: check the validation jobs and `Deploy production (Shinjiru Ubuntu)` job for completion. The workflow file remains `ci.yml`, so CLI dispatch commands are unchanged.

The server never needs the Aspire CLI. CI runs the pinned CLI, writes `infra/aspire-output/docker-compose.yaml`, verifies that artifact, and transfers it with the release. The server combines it with `infra/docker-compose.aspire.production.yml`, which restores the production health checks, Caddy, restart policies, and Dockerfile builds. Direct `aspire deploy` is not part of this production path while that deployment command remains preview. Do not edit the generated output; rerun `./infra/publish-aspire-compose.ps1` after removing its existing output directory explicitly.

The bootstrap intentionally does not alter `sshd_config`, disable password login, or add offsite backup storage. Confirm a separate break-glass SSH session first, then apply SSH hardening under an approved server-access change. Copy `/var/lib/ysheng-backups` to encrypted offsite storage and test a restore before treating backups as recoverable.

## Prerequisites

- A VPS or local machine with Docker Compose and a responding Linux Docker engine.
- PowerShell for the checked-in `infra/*.ps1` scripts.
- Public URLs or IP-based URLs for:
  - `PUBLIC_API_BASE_URL`
  - `FRONTOFFICE_ORIGIN`
  - `BACKOFFICE_ORIGIN`
- Free host ports for PostgreSQL, API, front office, and back office, or explicit port overrides.

On Windows, run:

```powershell
.\infra\docker-preflight.ps1
```

If Windows reports `Docker Desktop service com.docker.service is Stopped`, the preflight continues and probes the Linux engine directly. Treat the Docker server version check as the readiness proof; if the server probe fails or times out, start Docker Desktop with the Linux engine enabled and rerun the preflight.

## Environment File

Create a production env file from the template:

```powershell
Copy-Item infra\compose.env.example .env
notepad .env
.\infra\validate-compose-env.ps1
```

Before production deploy, replace:

- `POSTGRES_PASSWORD`
- `SEED_ADMIN_PASSWORD`
- `ASPIRE_DASHBOARD_BROWSER_TOKEN`
- `ASPIRE_DASHBOARD_OTLP_API_KEY`
- `OTEL_COLLECTOR_INGEST_TOKEN`
- `GRAFANA_CLOUD_OTLP_ENDPOINT`
- `GRAFANA_CLOUD_OTLP_INSTANCE_ID`
- `GRAFANA_CLOUD_OTLP_API_TOKEN`

The production Collector also exports host-level CPU, load, memory, paging, physical-disk, root-filesystem, and physical-network metrics to the existing Aspire and Grafana Cloud exporters. It runs without privileged mode, Docker socket access, cAdvisor, or container discovery. The host filesystem is mounted read-only solely for the `hostmetrics` receiver; the container has all Linux capabilities dropped, `no-new-privileges`, a read-only root filesystem, and a small no-exec temporary filesystem. Collection excludes virtual filesystems, non-physical disks, loopback, Docker bridges, and virtual network interfaces to prevent sensitive or high-cardinality labels.

Import `infra/grafana/ysheng-vps-host-dashboard.json` into the Grafana Cloud stack connected to the OTLP endpoint. Confirm the dashboard receives `service.name = ysheng-vps-host` data for CPU, memory, root filesystem, disk I/O, and network throughput. Do not add Docker socket mounts, privileged mode, cAdvisor, per-process collection, container names, command lines, customer identifiers, or raw mount paths beyond `/`.

The host-side `ysheng-docker-capacity.timer` samples the ten approved Compose service labels every five minutes. The oneshot queries the local Engine and measures JSON log files by size. It sends numeric OTLP gauges via the authenticated internal collector HTTP listener without publishing a host port. Check `systemctl status ysheng-docker-capacity.timer` and the most recent oneshot exit status after release. Disable sampling with `systemctl disable --now ysheng-docker-capacity.timer` if disk accounting puts pressure on the host.

For the on-call dashboard, show running state, restart count, writable bytes and log bytes per Compose service; sort by the sum of log and writable bytes. Running state zero includes missing expected services. Missing storage data means unavailable. Image-layer bytes are Engine-wide and count shared layers once; volume bytes are also Engine-wide. Neither includes backup files. A stale sample should be reported as unknown.
- `PUBLIC_API_BASE_URL`
- `FRONTOFFICE_ORIGIN`
- `BACKOFFICE_ORIGIN`
- `API_DOMAIN` (the shared back-office/API hostname)
- `FRONTOFFICE_DOMAIN`
- `BACKOFFICE_DOMAIN`
- `TLS_EMAIL`
- `GOOGLE_DOCUMENT_AI_PROJECT_ID`
- `GOOGLE_DOCUMENT_AI_DEFAULT_PROCESSOR_ID`
- `GOOGLE_APPLICATION_CREDENTIALS_HOST_PATH`

Generate the two dashboard values and `OTEL_COLLECTOR_INGEST_TOKEN` independently on a secure workstation with `openssl rand -hex 32`. The browser token protects the `/ops` user interface, the dashboard OTLP key authenticates only the Collector's Aspire exporter, and the Collector ingest token authenticates only API/worker telemetry. Do not reuse any value, put it in a URL, or paste it into tickets, pull requests, chat, source control, or CI logs.

For Grafana Cloud stack `fld614`, copy the OTLP endpoint and numeric instance ID from the stack's OpenTelemetry configuration and create a dedicated access-policy token with only logs, metrics, and traces write scopes. Store all three only inside `PRODUCTION_ENV_FILE`; never paste the token or an authorization header into a ticket, pull request, chat, or log. Rotate any credential immediately after accidental disclosure. The Collector receives internal OTLP/gRPC and independently exports to the existing Aspire dashboard and Grafana Cloud; see `docs/OBSERVABILITY_RUNBOOK.md` for flow, verification, failure behavior, and alert definitions.

Validation rejects placeholder passwords, placeholder dashboard credentials, `example.com`, localhost public URLs, loopback public URLs, and trailing slashes on public URLs.

### Staff WhatsApp activation boundary

`infra/docker-compose.aspire.production.yml` passes the assistant and shared WhatsApp dispatcher settings only to `api`; the general `worker` does not run a duplicate staff sender. Customer capture and sending are hard-coded off; every staff capture, staff sending, invitation, webhook, sender-approval, and template-approval switch in `infra/compose.env.example` defaults off. Deploying this configuration does not send invitations or staff/customer notifications.

For a later separately approved phone test, configure the approved Meta sender through `WHATSAPP_ASSISTANT_PHONE_NUMBER_ID`, `WHATSAPP_ASSISTANT_BUSINESS_ACCOUNT_ID`, `WHATSAPP_ASSISTANT_GRAPH_API_VERSION`, token, and webhook secrets. Compose passes those same source values to the shared dispatcher, so sender/account identities and callback credentials cannot diverge in this deployment path. Keep assistant test mode on and use one consenting test recipient for assistant replies; assistant test mode does **not** fence proactive staff notifications. Keep proactive sending and category policies disabled except for explicitly reviewed, verified staff recipients in a separate controlled test. Record sender approval evidence and configure a positive shared daily provider-attempt cap. BossAdmin saved sending limits override the server default without restarting the worker. Legacy budget-owner, monthly-budget, maximum-cost and cost-ceiling values remain inert compatibility configuration; they neither authorize nor block dispatch and do not represent billing. Attempts include retries and allocated submissions, not billed-message counts. The Compose mapping reserves four fixed template slots: `staff_invite_v1` and `staff_notice_v1`, each in `ms` and `en_US`. Supply each approved Meta template name and its approval evidence before marking its corresponding `WHATSAPP_*_TEMPLATE_APPROVED` value true. Staff messages and invitations require exactly one valid entry for their own template key and language. Missing or unapproved unrelated entries do not block that message; duplicate entries for its exact key and language fail closed. Unused template slots may remain off. Never use a placeholder template name or claim approval from configuration alone.

BossAdmin reminder settings show shared sender configuration issues and staff-notice readiness separately for English and Bahasa Malaysia. These diagnostics contain no secret values and do not call Meta. A configured token is not proof that it is unexpired or correctly permissioned, and a local approval flag is not proof of current Meta approval. Verify both through authorised provider access before a controlled send. Do not create synthetic finance or delivery records to test messaging.

Only after the sender, templates, daily attempt cap, callback, consent and test-recipient checks are reviewed should an operator separately enable `WHATSAPP_ASSISTANT_ENABLED`, `WHATSAPP_ASSISTANT_WEBHOOK_ENABLED`, `WHATSAPP_WEBHOOK_ENABLED`, and the intended `WHATSAPP_INVITATION_ENABLED` or `WHATSAPP_STAFF_CAPTURE_ENABLED` / `WHATSAPP_STAFF_SENDING_ENABLED` flags. Staff alert policies also remain disabled until a Boss/Admin explicitly enables each category; verified bindings and current roles are required at dispatch. Customer capture and sending require a separate code change and rollout approval. Do not paste real credentials, phone numbers, or approval evidence into source, tickets, logs, or this runbook.

## Google Document AI OCR

Create an Enterprise Document OCR processor in the configured `GOOGLE_DOCUMENT_AI_LOCATION` (the template uses `asia-southeast1`). Optional Invoice Parser and Expense Parser processor IDs improve structured extraction for invoices and receipts. Use a dedicated service account with only the Document AI API User role needed to process these processors.

Place its Application Default Credentials file at `GOOGLE_APPLICATION_CREDENTIALS_HOST_PATH` on the VPS, outside the release directory, owned by root and readable only by the deployment/runtime account. Do not place the JSON in `PRODUCTION_ENV_FILE`, GitHub logs, tickets, or source control. The production Compose override mounts it read-only at `/run/secrets/google-document-ai.json`.

IC and finance uploads contain personal or financial data and are sent to Google Cloud for processing. Confirm the selected region, retention configuration, customer notice/consent, and organizational privacy requirements before enabling production OCR. Keep the existing staff review step enabled; OCR output is advisory draft data rather than an automatic record update.

## Aspire Operations Dashboard

After a successful production deployment, open `https://<BACKOFFICE_DOMAIN>/ops/`. The dashboard displays sensitive runtime telemetry, so it is separate from the back-office login. At `/ops/login`, enter `ASPIRE_DASHBOARD_BROWSER_TOKEN` from the protected production secret. Do not use the optional `?t=` login URL because it can leak into browser history, logs, and support messages.

The dashboard image is pinned to the x86_64 digest used by the Ubuntu VPS. It has no direct host port, accepts OTLP only with the separate API key, and disables its Telemetry HTTP API. An internal Nginx adapter is necessary because the dashboard is otherwise root-path-only; it has no host port and only rewrites dashboard paths and cookies to `/ops/`. Automatic production smoke checks intentionally do not authenticate to `/ops`, so they never read or echo either dashboard secret. The dashboard prints a tokenized login URL in its container startup log, so do not paste `docker logs production-dashboard` into tickets or chat. Put the future VPN or identity-aware proxy in front of `/ops` as an additional internal-access control; retain the dashboard token after that change.

For local Docker Desktop smoke testing only:

```powershell
Copy-Item infra\compose.env.local.example .env
.\infra\docker-preflight.ps1 -AllowExampleEnvValues
```

## Preflight

Run preflight before every deploy:

```powershell
.\infra\docker-preflight.ps1
```

The preflight checks Dockerfiles, Compose service wiring, the Docker engine, env validation, Compose config, and host port conflicts. It fails before build/start when service wiring, env values, or Docker server readiness are unsafe.

## First Deploy

After `.env` is ready:

```powershell
.\infra\deploy-vps.ps1
```

The deploy helper:

- validates `.env`
- checks the Compose contract
- runs Docker preflight
- builds and starts the Compose stack
- waits for API readiness, front office, and back office URLs
- runs `infra/smoke-test.ps1`

Use a custom env file with:

```powershell
.\infra\deploy-vps.ps1 -EnvPath .env.production
```

## Smoke Proof

The deployment is not proven until this succeeds against the deployed stack:

```powershell
.\infra\smoke-test.ps1 `
  -ApiBaseUrl $env:PUBLIC_API_BASE_URL `
  -FrontOfficeUrl $env:FRONTOFFICE_ORIGIN `
  -BackOfficeUrl $env:BACKOFFICE_ORIGIN
```

The smoke suite verifies API health/readiness, defensive headers, credentialed CORS, public inventory and leads, back-office login, role enforcement, workflows, upload/download blobs, dashboard reminders, audit logs, and status automation.

For the Shinjiru CI/CD path, the deployment job uses the smaller read-only `infra/ubuntu/production-smoke.sh` because the full PowerShell smoke suite creates workflow data and is not suitable for automatic production runs.

## Existing Database Deploy

For an existing live database:

```powershell
.\infra\deploy-vps.ps1 -BackupBeforeDeploy
```

The backup helper uses the selected `-EnvPath`, reads `POSTGRES_DB` and `POSTGRES_USER` from that file unless explicitly overridden, creates a custom-format PostgreSQL dump, copies it out of the container, and verifies the dump is non-empty.

## Backup And Restore

Create a backup:

```powershell
.\infra\backup-postgres.ps1
```

Restore is destructive and requires explicit confirmation:

```powershell
.\infra\restore-postgres.ps1 -BackupPath backups\ysheng-YYYYMMDD-HHMMSS.dump -ConfirmRestore
```

Use `-EnvPath` for non-default env files:

```powershell
.\infra\backup-postgres.ps1 -EnvPath .env.production
.\infra\restore-postgres.ps1 -EnvPath .env.production -BackupPath backups\ysheng-YYYYMMDD-HHMMSS.dump -ConfirmRestore
```

## Post-Deploy Hardening

After the first successful smoke proof:

- Change the seeded admin password.
- Set `SEED_DATA_ENABLED=false` if future restarts should skip seed checks.
- Schedule regular `infra/backup-postgres.ps1` backups because MVP photos and documents are PostgreSQL blobs.
- On Shinjiru, verify `systemctl list-timers ysheng-backup.timer` and copy `/var/lib/ysheng-backups` to encrypted offsite storage with a defined retention policy.
- Keep `PUBLIC_API_BASE_URL`, `FRONTOFFICE_ORIGIN`, and `BACKOFFICE_ORIGIN` aligned so cookie-auth CORS remains valid.
- Keep the latest successful GitHub Actions CI run attached to the deployed commit.

## Current Local Proof

Docker Desktop was updated and the clean Compose proof now passes on this Windows machine. Because an older local Compose volume had a stale schema, the proof used a separate project name and alternate ports:

```powershell
$env:POSTGRES_PORT="55532"
$env:API_PORT="5200"
$env:FRONTOFFICE_PORT="3200"
$env:BACKOFFICE_PORT="3201"
$env:PUBLIC_API_BASE_URL="http://localhost:5200"
$env:FRONTOFFICE_ORIGIN="http://localhost:3200"
$env:BACKOFFICE_ORIGIN="http://localhost:3201"
docker compose -p yshengproof -f infra/docker-compose.yml build
docker compose -p yshengproof -f infra/docker-compose.yml up -d
.\infra\smoke-test.ps1 -ApiBaseUrl http://localhost:5200 -FrontOfficeUrl http://localhost:3200 -BackOfficeUrl http://localhost:3201
```

The smoke suite completed with `YS Heng stack smoke test passed.` Use a fresh Compose project or reset the local volume when validating schema changes against Docker; stale volumes can keep old tables around.

For the normal default-port path on a clean host, use:

```powershell
.\infra\docker-preflight.ps1
docker compose -f infra\docker-compose.yml build
docker compose -f infra\docker-compose.yml up -d
.\infra\smoke-test.ps1
```

## Facebook Reel analytics

Set the official numeric Facebook Page ID in FACEBOOK_REELS_PAGE_ID and the dedicated Page access token in FACEBOOK_REELS_PAGE_ACCESS_TOKEN inside PRODUCTION_ENV_FILE. The production Compose override passes them to the API for verifying staff mappings and to the worker for refreshing counts. Credentials are separate from the WhatsApp integration.

Use a Page token issued by an account with the Page ANALYZE task and the required Meta app permissions, including read_insights and pages_manage_engagement. Verify the token with read-only Graph requests on the server. Use Authorization: Bearer with the token loaded from the environment. Keep credentials and full provider responses out of logs and chat.

1. Call GET /v27.0/{page-id}/video_reels on graph.facebook.com. Confirm the expected published Reel ID is present, paging when necessary.
2. Call GET /v27.0/{reel-id}/video_insights?metric=fb_reels_total_plays&period=lifetime on the same host. Confirm Meta returns a numeric value for the metric. OAuth or permission errors indicate the credential is unsuitable. An empty metric is unavailable.
3. Map the Reel once from Dashboard as Sales or BossAdmin, then verify the corresponding BossAdmin ranking and Reel detail after the worker runs. The worker checks for due rows every five minutes and targets a six-hour refresh per Reel. Meta defines lifetime plays to include replays.

[Meta Reel publishing and listing](https://developers.facebook.com/documentation/video-api/guides/reels-publishing) and [Meta Video Insights](https://developers.facebook.com/docs/graph-api/reference/video/video_insights/) describe the provider contract.
