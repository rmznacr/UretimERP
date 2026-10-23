# ADR-0012: Module-owned audit and lightweight telemetry

Status: Accepted for M8B (2026-10-23)

## Context

Inventory, production, procurement, sales and planning already retain events with an actor and operation reference. Product edits and BOM releases lacked equivalent evidence. A separate audit service would introduce a second transaction for these writes. Operations also needed request, query and MRP timings without requiring a local metrics server.

## Decision

Catalog owns ItemAuditEvents and Manufacturing owns BomAuditEvents. The relevant service adds each row before the existing SaveChanges call, so the business change and audit row commit or roll back together. Each row has a UUID operation ID, actor user ID, UTC time, action and resource reference. PostgreSQL triggers reject UPDATE and DELETE. These tables contain no password, cookie, token or connection string.

The API emits structured route/status/duration logs in a scope with a validated UUID correlation ID. Histograms and counters use System.Diagnostics.Metrics. A singleton EF command interceptor records command duration and failure count without storing SQL text or parameters. Planning records source-read, computation, persistence and total duration separately. HTTP 409 conflicts on stock/order routes are counted. Readiness checks report success/failure. Consumers can attach a MeterListener or future OpenTelemetry exporter without a broker or mandatory local service.

Production uses HTTPS redirect, HSTS and Secure cookies. Only a configured trusted proxy IP may supply forwarded protocol. Login has an IP-partitioned fixed-window limiter in addition to Identity lockout. CORS remains disabled for the one-origin deployment.

## Consequences

Audit tables add two migrations. A database owner can still bypass audit triggers; production role separation and backups matter. Metrics are emitted but not retained without an external listener; no dashboard for telemetry is bundled. Request logs use normalized route patterns to bound cardinality and never include query strings or bodies. Proxy deployments must configure their trusted proxy address and ingress rate limits explicitly.
