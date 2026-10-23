# AI coding agent operating rules — UretimERP

Read README.md, docs/PRODUCT_REQUIREMENTS.md, docs/ARCHITECTURE.md, docs/DOMAIN_MODEL.md, docs/ROADMAP.md and the applicable ADRs before editing code.

## Non-negotiable engineering rules
1. Work only on the requested milestone and its dependencies. Do not invent subsequent modules or replace plans with mock interfaces.
2. Prefer a modular monolith; no microservices, broker, Redis, Kubernetes or AI components without a documented architectural need.
3. Persist meaningful business data in PostgreSQL; no fake API responses or frontend localStorage masquerading as persistence.
4. Keep **stock movement history append-only**; reversals are explicit compensating entries. A material posting and its related stock movements share a database transaction.
5. Enforce stock non-negativity and reservation consistency under **concurrency**; validate inside the transaction. Do not rely on a UI check.
6. Released BOMs cannot be edited; work orders reference a specific BOM revision or immutable snapshot.
7. Every mutating endpoint enforces authentication/authorization and validates its input. Never hardcode production credentials or commit secrets.
8. Do not log private data, credentials, tokens or connection strings.
9. Error responses should be consistent, safe and useful. Avoid swallowing exceptions.
10. Never claim tests passed without actually running them; disclose execution blockers and exact commands.

## Delivery protocol for each milestone
- Summarize what changed and why.
- List files and migrations added.
- Show real test/build outcomes and relevant failure cases.
- Call out known limitations, risk and deferred tasks.
- Update docs and the milestone checklist.
- Avoid broad cosmetic redesigns unless explicitly requested.

## Initial developer experience goals
- Windows 10 / PowerShell friendly; Docker Desktop optional for PostgreSQL.
- Resource-aware for ~8 GB RAM: only API, web, database in M1.
- Developer setup fully documented and reproducible.
- English portfolio README; Turkish working notes are acceptable.
