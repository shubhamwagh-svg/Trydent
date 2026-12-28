# CFS.Alerts (.NET 9 — JNCH Public Notice 120/2026)

Backend Alerts & Device Health Monitoring microservice for the CFS Portal. Built with the same Clean Architecture stack as `CFS.Gate`, `CFS.YardOps`, and `CFS.Admin`: .NET 9, FastEndpoints, MediatR CQRS, FluentValidation, EF Core / PostgreSQL, RSA JWT validation (CFS.Admin public keys), and SignalR real-time updates.

## Projects

- `CFS.Alerts.Domain` — All 76 PN 120 & Proposed alert catalog definitions, ISO 6346 container check-digit validator, immutable alert/history/device/security-hold entities.
- `CFS.Alerts.Application` — CQRS commands & queries, FluentValidation validators, verified cross-service `AlertEvaluationEngine`, automatic SLA `EscalationProcessor`, and device monitoring handlers.
- `CFS.Alerts.Infrastructure` — `AlertsDbContext` (`cfs_alerts`), verified read-only Npgsql readers for `cfs_gate`, `cfs_yardops`, and `cfs_admin`, SMTP Email + HTTP SMS webhook dispatcher, and background evaluation/escalation workers.
- `CFS.Alerts.Api` — FastEndpoints HTTP API, RS256 JWT validation, tenant/permission authorization, `AlertsHub` SignalR hub, Swagger + `SignalRDocumentProcessor`, health checks.
- `CFS.Alerts.Test` — 200+ automated verification test cases covering all modules, positive triggers, false-positive guards, deduplication, lifecycle, SLA escalation, device monitoring, and security-hold isolation.

## API Contract

Both `/api/...` (YardOps convention) and `/api/v1/...` (Gate convention) are supported transparently.

### Portal Alert Endpoints
| Method & Path | Purpose |
| --- | --- |
| `GET /api/alerts` | Paged list; filter by `module`, `code`, `level`, `status`, `containerNo`, `taskId`, `assignee`, `deviceId`, `equipmentId`, `operatorId`, `from`, `to`, `q`, `sort` |
| `GET /api/alerts/summary` | Counts by `level`, `status`, and `module`, plus escalated/overdue/critical totals |
| `GET /api/alerts/{id}` | Full alert record (by `ALT-000123` or UUID) with evidence, notes, and history |
| `GET /api/alerts/{id}/history` | Immutable append-only audit log of every state change |
| `POST /api/alerts/{id}/acknowledge` | Take responsibility (`OPEN` -> `ACKNOWLEDGED`) |
| `POST /api/alerts/{id}/assign` | Assign alert to a user |
| `POST /api/alerts/{id}/notes` | Add investigation note, image URLs, or document URLs (`-> IN_PROGRESS`) |
| `POST /api/alerts/{id}/resolve` | Close alert (`actionTaken` is mandatory; never releases any hold) |
| `GET /api/alerts/rules` | Read all site-scoped alert rules (all 76 PN 120 & Proposed codes) |
| `PUT /api/alerts/rules` | Update one or more site-scoped alert rules (level, threshold, response time, escalation, channels, recipients) |
| `PUT /api/alerts/rules/{code}` | Update a single alert rule by code |
| `GET /api/alerts/export` | Audit export (`format=csv` or `format=json`) |
| `GET /api/alerts/settings` & `PUT /api/alerts/settings` | Configure per-site working hours, holidays, restricted zones, Hold Zones, device timeout, and escalation contacts |
| `GET /api/alerts/holds/security` | List System Security Holds (separate from Customs Regulatory Holds) |
| `POST /api/alerts/holds/security/{id}/release` | Release a System Security Hold (designated senior CFS staff only; unauthorized attempts raise `HOLD_RELEASE_DENIED`) |

### Device Monitoring Endpoints (PDF p.12)
| Method & Path | Purpose |
| --- | --- |
| `GET /api/devices/status` | Live status & health of all monitored gate cameras, stacker edge boxes/GPS/cameras/sensors, CCTV, and network links |
| `GET /api/devices/{id}/status-history` | Full status change history with `startedAt`, `endedAt`, and `totalDowntimeSeconds` |
| `PUT /api/devices/{id}/maintenance` | Place device into or out of planned maintenance with `plannedEndAt` |
| `POST /api/devices/heartbeat` | Ingest 30s heartbeat, explicit `SwitchedOff` signal, or health telemetry |

### Backend Internal & Verification Endpoints
| Method & Path | Purpose |
| --- | --- |
| `POST /api/alerts/internal/raise` | Service-to-service endpoint for Gate, YardOps, Admin, and future modules |
| `POST /api/alerts/evaluate` | Trigger an immediate verified cross-service evaluation sweep for the current site |

### Real-Time SignalR Hub
- **Hub URL:** `/api/alerts/hub?clientId={guid}&siteId={guid}` (optional `&operatorId=...&equipmentId=...&taskId=...` for operator tablets)
- **Server -> Client events:**
  - `AlertRaised` (payload: `AlertDto`)
  - `AlertUpdated` (payload: `AlertDto`)
  - `DeviceStatusChanged` (payload: `DeviceStatusChangedEventDto`)

## Backend Verification Finding (PDF p.18 Open Question)
Inspected `CFS.YardOps`: `public.yard_events` **does** have a `task_id VARCHAR(50)` column (added in `Program.cs` line 338). However, `TaskYardEventSyncService.SyncOnDropEventAsync` only populates `yard_events.task_id` when a DROP event matches an active task; unmatched drops leave `task_id` as `NULL` (explaining why the 2–9 Dec unknown-drop export had no task IDs). `AlertEvaluationEngine` therefore checks `yard_events.task_id` **and** cross-verifies against `yard_tasks`, `task_audit_logs`, and `task_approvals` before raising `YARD_MOVE_WITHOUT_TASK` or `TASK_WRONG_DESTINATION`.
