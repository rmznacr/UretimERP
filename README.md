# UretimERP — Manufacturing Resource Planning

**Status: Milestone M8 verified locally and in GitHub Actions.** The ASP.NET Core 10 API, React/TypeScript web client, PostgreSQL Identity, Catalog, Manufacturing, Inventory, Production Orders, Procurement, Sales and Planning schemas, and CI are implemented.

This portfolio project follows a small furniture factory from customer order through materials, production and delivery. The architecture is a modular monolith: one API, one PostgreSQL database and a separate web client. M1 established login and role enforcement; M2 added master data; M3 added versioned Bills of Materials; M4 added the stock ledger; M5 added production orders; M6 added purchase receipts and sales shipments; M7 calculates daily material needs and traceable proposals.

## What it covers

| Area | Working capability |
| --- | --- |
| Identity and catalog | Cookie login, Admin/Viewer roles, products, units, warehouses, suppliers and customers |
| Manufacturing and inventory | Versioned immutable BOMs, append-only stock ledger, reservations, production order lifecycle |
| Commercial flow | Purchase orders and receipts, sales allocation and shipment |
| Planning and reporting | Dated MRP snapshots, source-linked proposals, dashboard, paged reports and safe CSV exports |

The API uses ASP.NET Core 10, EF Core 10 and PostgreSQL 17; the client uses React 19, TypeScript and Vite. xUnit and Vitest cover the backend and client. The architecture keeps transactional writes in their owning modules and provides read-only reporting over existing tables:

```mermaid
flowchart LR
    Web[React client] --> API[ASP.NET Core API]
    API --> Identity[Identity]
    API --> Catalog[Catalog]
    API --> BOM[Manufacturing BOM]
    API --> Inventory[Inventory ledger]
    API --> Orders[Production / Procurement / Sales]
    API --> Planning[MRP Planning]
    API --> Reporting[Read-only Reporting]
    Identity & Catalog & BOM & Inventory & Orders & Planning & Reporting --> DB[(PostgreSQL)]
```

## Screenshots

These captures are from browser sessions with synthetic test accounts and data; they contain no production credentials or customer records.

| Workflow | Capture |
| --- | --- |
| Stock posting and reservation | [Inventory](docs/m4-browser-verification.jpg) |
| Completed production order | [Production](docs/m5-browser-verification.jpg) |
| Purchase receipt | [Procurement](docs/m6-procurement-browser-verification.jpg) |
| Allocated and shipped order | [Sales](docs/m6-browser-verification.jpg) |
| Live reporting after isolated M8 workflow | [Dashboard](docs/m8-dashboard-browser-verification.jpg) |

## Engineering choices and limits

The stock ledger is append-only and its balances and reservations are updated in the same PostgreSQL transaction. Ordered locks and idempotency keys protect concurrent writes and retries. Released BOMs cannot be edited; production orders retain a BOM snapshot. MRP stores its source hash, dated buckets and recommendations without creating purchase or production orders. Reporting separates currency and unit totals and escapes spreadsheet formulas in CSV. See the [architecture](docs/ARCHITECTURE.md), [domain model](docs/DOMAIN_MODEL.md), [reporting ADR](docs/decisions/0011-m8-reporting-read-model.md), [security review](docs/M8_SECURITY_REVIEW.md) and [performance report](docs/M8_PERFORMANCE.md).

This is a single-company demonstration, without accounting, returns, unit conversion or capacity scheduling. Production needs an operator-managed HTTPS origin, secret management, backups and deployment monitoring. Future work could add explicit returns, approved unit conversions and capacity-aware planning after separate domain decisions. No application hosting, release or version tag has been published.

## Requirements

- .NET SDK 10
- Node.js 22+ and npm
- PostgreSQL 17, either installed locally or through Docker Desktop
- Windows 10 PowerShell or a comparable shell

## Run locally with PowerShell

1. Copy `.env.example` to `.env` and replace `POSTGRES_PASSWORD` with your own local password. Start only the database:

   ```powershell
   Copy-Item .env.example .env
   docker compose up -d db
   docker compose ps
   ```

   If Docker is unavailable, start a local PostgreSQL 17 instance and create database/user `uretimerp` with your own password. The API requires a reachable PostgreSQL connection.

2. In the first PowerShell terminal, set session-only API configuration and start the API. Use your own admin password with at least 12 characters, a digit and a symbol. No password is committed or printed by the API.

   ```powershell
   $env:ConnectionStrings__Postgres = 'Host=127.0.0.1;Port=5432;Database=uretimerp;Username=uretimerp;Password=<your local password>'
   $env:Bootstrap__Enabled = 'true'
   $env:Bootstrap__AdminEmail = 'admin@example.test'
   $env:Bootstrap__AdminPassword = '<your unique admin password>'
   dotnet restore backend/UretimERP.slnx
   dotnet run --project backend/src/UretimERP.Api --launch-profile http
   ```

   Development startup applies the committed Identity, Catalog, Manufacturing, Inventory, Production Orders, Procurement and Sales migrations, creates Admin and Viewer roles, and creates the first Admin only when no users exist. Set `Bootstrap__Enabled=false` after the first start. The API listens at `http://127.0.0.1:5068`.

3. In a second PowerShell terminal, run the web client:

   ```powershell
   cd frontend
   npm ci
   npm run dev
   ```

   Open `http://127.0.0.1:5173` and sign in with the email and password supplied above. Vite proxies `/api` to the API. API OpenAPI JSON is available at `http://127.0.0.1:5068/openapi/v1.json` in Development.

## Verify

```powershell
dotnet restore backend/UretimERP.slnx
dotnet build backend/UretimERP.slnx --no-restore
dotnet test backend/UretimERP.slnx --no-build --no-restore
cd frontend
npm ci
npm run lint
npm run build
npm run test
```

Integration tests require a PostgreSQL connection named for testing. Set `URETIMERP_TEST_POSTGRES` before `dotnet test`; otherwise the PostgreSQL tests are reported as skipped. Each test creates and drops its own temporary database, so the configured database is only a guarded connection target and is never cleared. The configured name must contain `test`; the role needs CREATE DATABASE privilege. Do not point tests at a production server. CI supplies a temporary PostgreSQL service and runs the integration tests.

Local M1 verification on 2026-10-22: restore/build, one unit test and one real PostgreSQL integration test passed; frontend install, lint, build and two component tests passed. `npm ci` reported zero known vulnerabilities. The committed `InitialIdentity` migration was applied to an isolated `uretimerp_test` database, and live API requests confirmed first Admin creation, login failures and success, Admin access, CSRF, logout, health and OpenAPI. The integration test confirmed Viewer access is denied. The separate `uretimerp` development database was left without Identity tables or test users. See the [M1 checklist](docs/ROADMAP.md).

Docker Desktop and Docker Engine were unavailable on the verification machine, so the Compose launch itself was not tested there. A temporary PostgreSQL 17.11 server from the [EDB Windows binaries ZIP](https://www.enterprisedb.com/download-postgresql-binaries) was used on `127.0.0.1:55432`; its binaries, data and generated local credentials are under the user's temporary directory, outside this repository. On a Windows machine with a Turkish system locale, initialize a portable cluster with `initdb --locale=C` to avoid a non-ASCII locale-name error. For the documented Docker setup, install and start Docker Desktop, then run `docker compose up -d db` with a private `.env` as shown above.

M2 verification on 2026-10-22 used a new `uretimerp_m2_test` database on that PostgreSQL server. The Identity and Catalog migrations are recorded there; the separate development database was not changed. `dotnet restore` and build passed with zero warnings/errors, and `dotnet test` passed 10 unit and 2 PostgreSQL integration tests with no skips. `npm ci`, lint, build and 5 component tests passed. The EF model matches the Catalog migration. Docker Compose remains unverified on this machine because Docker Desktop/Engine is absent.

M3 verification on 2026-10-23 uses a separate `uretimerp_m3_test` database on the same temporary PostgreSQL server. Identity, Catalog and Manufacturing migrations were applied there; the development database was not used for tests. Backend build, 14 unit tests and 4 real PostgreSQL integration tests passed with no skips. Frontend lint, build and 7 component tests passed. The browser was also used against this isolated database to create/edit a product and its two supplier links, verify Viewer read-only controls, inspect a Released BOM and calculate a multi-level material requirement. Docker Compose is still unverified because Docker is not installed here.

M4 verification on 2026-10-23 uses a new, isolated `uretimerp_m4_test` database on the same real PostgreSQL server. Identity, Catalog, Manufacturing and Inventory migrations were applied there. The development database was not used. Backend build passed with zero warnings/errors; 19 unit and 7 real PostgreSQL integration tests passed with no skips. Frontend lint/build and 10 component tests passed. Inventory tests cover signed postings, nonnegative balances, reservations, consumption and release, transfer rollback, concurrency, idempotent retries and append-only history. A real browser run posted +2, reserved 3 and issued 4, ending at 6 available. The ledger/balance reconciliation query found zero differences. See the [M4 checklist](docs/ROADMAP.md) and [ADR-0007](docs/decisions/0007-m4-inventory-ledger-and-concurrency.md) for the reconciliation SQL.

M5 verification on 2026-10-23 used the isolated `uretimerp_m5_test` database on the same real PostgreSQL 17.11 server. The Production Orders migration `20261023100919_InitialProductionOrders` was applied there; the development database was not used. Backend tests passed: 22 unit and 9 PostgreSQL integration, no skips. Frontend lint/build and 12 component tests passed. A real browser completed `WO-BROWSER-M5-001` from Draft through Released and InProgress to Completed, reserving and consuming two materials and receiving one finished item. The module snapshots direct BOM lines, reserves all required materials on release, and posts consumption, output and order changes in one PostgreSQL transaction. A partial output prevents cancellation in M5. Product and BOM selection use server-side search and paging, without a first-100-record limit. The screenshot is [here](docs/m5-browser-verification.jpg); see the [M5 checklist](docs/ROADMAP.md) and [ADR-0008](docs/decisions/0008-m5-production-orders-and-atomic-posting.md).

M6 verification on 2026-10-23 used the separate `uretimerp_m6_test` database on the same real PostgreSQL 17.11 server. `20261023103440_InitialProcurement` and `20261023164216_InitialSales` were applied only there. The final backend and frontend results are recorded in the [M6 checklist](docs/ROADMAP.md). PostgreSQL tests cover partial and concurrent purchase receipts, sales allocation and concurrent shipment, idempotent retries, cancellation, and rollback across order and inventory contexts. A real browser completed `PO-BROWSER-M6-001` through [receipt](docs/m6-procurement-browser-verification.jpg) and `SO-BROWSER-M6-001` through [allocation and shipment](docs/m6-browser-verification.jpg). The development database was not modified. Docker Compose remains unverified because Docker Desktop/Engine is absent on this machine.

The M0 document checks remain available:

```powershell
python scripts/validate_docs.py
python -m unittest discover -s tests/spec -p 'test_*.py'
```

## API contract and security

| Route | Purpose |
| --- | --- |
| `GET /health` | Real PostgreSQL connectivity check (200 or 503) |
| `GET /api/auth/csrf` | Antiforgery request token for mutating calls |
| `POST /api/auth/login` | Email/password login; requires `X-CSRF-TOKEN` |
| `POST /api/auth/logout` | Authenticated logout; requires `X-CSRF-TOKEN` |
| `GET /api/auth/me` | Current email and roles; requires authentication |
| `GET /api/admin/access-check` | Example Admin-only policy |
| `GET /api/catalog/items`, `/units`, `/warehouses`, `/suppliers` | Authenticated lists with `search`, `active`, `page`, `pageSize`; items also accept `kind` |
| `GET /api/catalog/{resource}/{id}` | Authenticated record detail |
| `POST /api/catalog/{resource}` | Admin-only create, with `X-CSRF-TOKEN` |
| `PUT /api/catalog/{resource}/{id}` | Admin-only update or activation change, with `X-CSRF-TOKEN` |
| `GET /api/boms/`, `/api/boms/{id}` | Authenticated list/detail; list supports `productId`, `status`, `search`, `page`, `pageSize` |
| `POST /api/boms/`, `PUT /api/boms/{id}` | Admin-only create/edit Draft, with `X-CSRF-TOKEN`; edit requires `revision` |
| `POST /api/boms/{id}/versions` | Admin-only clone Released revision into a new Draft version |
| `POST /api/boms/{id}/release`, `/archive` | Admin-only status transitions with `revision`; release also requires `makeDefault` |
| `GET /api/boms/{id}/calculation?quantity=...` | Authenticated hierarchy and leaf material totals for Released/Archived revision |
| `GET /api/inventory/balances`, `/entries`, `/reservations` | Authenticated paginated lists, optional `itemId` and `warehouseId`; reservations also accept `status` |
| `GET /api/inventory/reservations/{id}`, `/operations/{id}` | Authenticated detail and original operation result |
| `POST /api/inventory/opening-balances`, `/receipts`, `/issues`, `/adjustments` | Admin-only signed or positive stock posting with CSRF and idempotency key |
| `POST /api/inventory/transfers`, `/reservations` | Admin-only atomic transfer or reservation creation |
| `POST /api/inventory/reservations/{id}/release`, `/consume` | Admin-only release remaining amount or consume a specified amount |
| `POST /api/inventory/operations/{id}/reverse` | Admin-only controlled opposite entries for a stock operation |
| `GET /api/production-orders/`, `/{id}` | Authenticated paginated list/detail, with optional `status`, `productId` and `search` |
| `POST /api/production-orders/` | Admin-only Draft creation with released BOM snapshot, CSRF and idempotency key |
| `POST /api/production-orders/{id}/release`, `/start`, `/output`, `/cancel` | Admin-only transitions; each requires CSRF and an idempotency key; output also requires `quantity` |
| `GET /api/purchase-orders/`, `/{id}` | Authenticated purchase list/detail; optional `status`, `supplierId`, `search`, paging |
| `POST /api/purchase-orders/`, `/{id}/confirm`, `/{id}/receive`, `/{id}/cancel` | Admin-only purchase lifecycle; CSRF and idempotency key required; receipt requires unique `reference` and line quantities |
| `GET /api/customers/`, `/{id}` | Authenticated customer list/detail; optional `search`, `active`, paging |
| `POST /api/customers/`, `PUT /api/customers/{id}` | Admin-only customer create/update; CSRF required |
| `GET /api/sales-orders/`, `/{id}` | Authenticated sales list/detail; optional `status`, `customerId`, `search`, paging |
| `POST /api/sales-orders/`, `/{id}/confirm`, `/{id}/allocate`, `/{id}/ship`, `/{id}/cancel` | Admin-only sales lifecycle; CSRF and idempotency key required; shipment requires unique `reference` and line quantities |

Error responses use Problem Details. Invalid credentials return 401, missing/invalid CSRF returns 400, missing session returns 401 and missing Admin role returns 403. Auth uses an HTTP-only cookie; no tokens are stored in frontend localStorage. The browser uses one Vite origin during development, so CORS is disabled. Production needs one HTTPS origin for UI and API, and all module migrations must be applied explicitly with the EF tool before starting the API. See [ADR-0004](docs/decisions/0004-m1-cookie-auth.md).

Catalog writes validate codes, names, types, units and supplier references. Duplicate codes/SKUs return 409; invalid fields return validation Problem Details (400). Codes are normalized to uppercase. List responses contain `items`, `total`, `page` and `pageSize` (default 20, maximum 100). Catalog records have no hard-delete endpoint. The Admin UI supports create/edit; Viewer can browse and inspect details. See [ADR-0005](docs/decisions/0005-m2-catalog-master-data.md).

BOM creation accepts an active FinishedProduct/SemiFinished product, positive decimal base quantity, matching base unit and 1–200 active component lines. Each line has a positive decimal quantity and the component's base unit. A semi-finished line may select an explicit Released child BOM ID; future releases cannot silently change that reference. Product cycles are rejected. Released and Archived content cannot be edited; create a new Draft version instead. Product/version and code/version are unique, and only one default Released BOM is allowed per product. Concurrent default releases return one success and one 409. Archived child revisions remain available for historical calculations. See [ADR-0003](docs/decisions/0003-bom-versioning.md) and [ADR-0006](docs/decisions/0006-m3-bom-hierarchy-and-release.md).

Inventory writes require a unique `idempotencyKey` (8–100 safe characters), Catalog item/warehouse IDs, the item's active base `unitId`, and a decimal quantity of at most six fractional places. Adjustment quantity may be signed and requires a reason. Release applies to the full remaining reservation and omits `quantity`; consumption requires positive `quantity`. A repeated key with identical operation data returns the original result; changed data returns 409. Insufficient stock or a repeated opening balance returns 409. Stock entries and reservation events are append-only; reversal writes opposite entries. Balance changes and ledger writes commit together. The React Inventory page supports balances, history, postings, transfers and reservations with Admin write and Viewer read access. See [ADR-0007](docs/decisions/0007-m4-inventory-ledger-and-concurrency.md).

To apply migrations explicitly from `backend/` (with `ConnectionStrings__Postgres` set):

```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project src/UretimERP.Modules.Identity --startup-project src/UretimERP.Api
dotnet tool run dotnet-ef database update --context CatalogDbContext --project src/UretimERP.Modules.Catalog --startup-project src/UretimERP.Api
dotnet tool run dotnet-ef database update --context BomDbContext --project src/UretimERP.Modules.Manufacturing --startup-project src/UretimERP.Api
dotnet tool run dotnet-ef database update --context InventoryDbContext --project src/UretimERP.Modules.Inventory --startup-project src/UretimERP.Api
dotnet tool run dotnet-ef database update --context ProductionOrderDbContext --project src/UretimERP.Modules.ProductionOrders --startup-project src/UretimERP.Api
dotnet tool run dotnet-ef database update --context ProcurementDbContext --project src/UretimERP.Modules.Procurement --startup-project src/UretimERP.Api
dotnet tool run dotnet-ef database update --context SalesDbContext --project src/UretimERP.Modules.Sales --startup-project src/UretimERP.Api
dotnet tool run dotnet-ef database update --context PlanningDbContext --project src/UretimERP.Modules.Planning --startup-project src/UretimERP.Api
```

## M7 planning

An Admin sets optional per-item purchase/production lead days and runs `POST /api/planning/runs` with `startDate`, `endDate` and `poolWarehouses: false`. Viewer can read history and results. `GET /api/planning/runs` is paged; `GET /api/planning/runs/{id}` returns one run. `GET /api/planning/runs/{id}/buckets` supports `itemId`, `warehouseId`, `from`, `to` and paging. `GET /api/planning/runs/{id}/recommendations` supports `kind` (`Purchase`/`Production`), `itemId` and paging; each proposal includes BOM/supplier and pegging paths. `GET /api/planning/runs/{id}/warnings` supports `code` and paging. `GET/PUT /api/planning/policies/{itemId}` reads or updates item lead times and a linked preferred supplier. PUT and POST require Admin and `X-CSRF-TOKEN`. All endpoints use the existing cookie session.

Each run uses one PostgreSQL repeatable-read source snapshot and saves its hash, version, actor, daily results, warnings and source paths. Results are immutable. Depots are planned independently, and the API rejects pooling; no stock transfer is assumed. Confirmed purchases and released work-order outputs become available only on their expected date. Sales allocations and work-order material reservations are checked against Inventory and counted once. Missing lead time or BOM produces an explicit warning rather than an invented dated proposal; late releases remain visible. A recommendation never creates a real purchase or production order. Calendar days are used; holidays, capacity, costs and automatic conversion remain outside M7. See [ADR-0010](docs/decisions/0010-m7-planning-netting-and-snapshot.md).

The M7 verification uses the isolated real PostgreSQL 17.11 `uretimerp_m7_test` database. The Planning API integration fixture creates a further temporary database per test and removes it afterward. Backend: 35 unit and 16 integration tests passed, none skipped. Frontend: 19 component tests passed; lint and build passed. The Planning migration `20261023171301_InitialPlanning` is applied and EF reports no model drift. A real browser showed confirmed sales demand flowing into a saved plan, a 6-unit production proposal, a 12-unit purchase proposal with two demand paths, and a late-release warning on a clean temporary test database. The [M7 checklist](docs/ROADMAP.md) records verification details. The development database was not changed.

## M8 reporting (M8A)

The Overview page reads live PostgreSQL aggregates for sales, purchasing, inventory, production and the latest saved MRP run. It includes order trends, production and receipt charts, current stock distribution, proposal counts and status breakdowns. Admin and Viewer can read six paged report families under `/api/reports`: `sales`, `purchases`, `balances`, `movements`, `production` and `recommendations`. Each has a `/csv` export with UTF-8 BOM and spreadsheet formula protection. Filters include dates, item and warehouse IDs; status, date/number/amount sorting and direction apply where meaningful. The CSV export fetches bounded 500-row pages.

Sales and purchase amounts are **ordered amounts**, grouped by currency. They are neither recognized revenue nor booked expense. Quantities are grouped by item base unit when aggregated. Date filters select the order date for sales/purchasing, creation date for production, movement time for stock entries and need date for recommendations. Current stock is not a historical as-of report. See [ADR-0011](docs/decisions/0011-m8-reporting-read-model.md).

M8A verification on real PostgreSQL 17.11: 35 backend unit, 17 integration and 21 frontend component tests passed with no skips; backend/frontend builds and frontend lint passed. Integration fixtures now use a disposable database per test. Two full 16-test runs before the reporting test was added passed in different orders, leaving zero temporary databases.

## M8 reliability and security (M8B)

Product changes and BOM release now write append-only audit events with actor, UTC time, operation ID and source reference in the same transaction. The migrations are `20261023203603_AddItemAuditEvents` (Catalog) and `20261023203607_AddBomAuditEvents` (Manufacturing); apply them with the existing migration commands. Production enables HTTPS redirect, HSTS and Secure cookies. Set `Hosting__TrustedProxyIp` to the exact trusted reverse-proxy IP when TLS terminates upstream; serve UI and API from one HTTPS origin. Login has a 20/minute remote-IP limit in addition to account lockout. `/ready` reports PostgreSQL availability, while OpenAPI remains Development-only.

Structured request logs contain correlation ID, normalized route, status and duration; EF command and MRP stage durations are exposed through .NET meters without recording SQL text or credentials. The [security review](docs/M8_SECURITY_REVIEW.md), [performance measurements](docs/M8_PERFORMANCE.md), [backup/restore procedure](docs/OPERATIONS.md) and [ADR-0012](docs/decisions/0012-m8-audit-and-telemetry.md) describe the evidence and limits. A 900-item/600-BOM real PostgreSQL scenario and isolated pg_dump/pg_restore check passed. See the M8 checklist for the final regression gate and M8C status.

## Release preparation (M8C)

The [CI workflow](.github/workflows/ci.yml) defines PR and `main` checks for .NET restore/build/tests against a PostgreSQL 17 service, NuGet and npm audits, frontend install/lint/build/component tests, and documentation checks. The [first published `main` run](https://github.com/rmznacr/UretimERP/actions/runs/40025304977) passed all three jobs: 35 unit and 20 PostgreSQL integration tests (0 skipped), 21 frontend component tests, and 4 documentation fixture tests. The local PostgreSQL end-to-end test creates raw and finished products, supplier and customer, releases a BOM, receives a purchase, reserves and completes production, allocates and ships a sale, plans a new demand, and checks dashboard/report aggregates plus ledger-to-balance reconciliation. Against a separate isolated database populated by the same test flow, the browser confirmed login, dashboard totals (2 sales orders, 1 purchase, 1 receipt, 1 shipment, 2 completed units) and both MRP recommendation rows. The complete business chain was exercised through HTTP integration tests; browser verification covered the final UI state. No application release or `v1.0.0` tag has been created.

## Repository layout

```text
backend/              ASP.NET API, modular domain projects and migrations, xUnit tests
frontend/             React/Vite shell, component tests
docker-compose.yml    PostgreSQL only
docs/                 Requirements, architecture, roadmap and ADRs
samples/              Synthetic future business scenario
```

## Scope and roadmap

M7 contains saved MRP runs, daily net requirements, BOM explosion, purchase/production recommendations, pegging and warnings. Automatic order creation, warehouse transfer, capacity optimization, invoicing and payments remain outside M7. See [the roadmap](docs/ROADMAP.md), [requirements](docs/PRODUCT_REQUIREMENTS.md), [architecture](docs/ARCHITECTURE.md), [domain rules](docs/DOMAIN_MODEL.md) and [test strategy](docs/TEST_STRATEGY.md).

This is an independent educational project, not a production-certified ERP. MIT license: [LICENSE](LICENSE).
