# UretimERP — Manufacturing Resource Planning

**Status: Milestone M3 BOM management.** The ASP.NET Core 10 API, React/TypeScript web client, PostgreSQL Identity, Catalog and Manufacturing schemas, and CI are implemented.

This portfolio project follows a small furniture factory from customer order through materials, production and delivery. The architecture is a modular monolith: one API, one PostgreSQL database and a separate web client. M1 established login and role enforcement; M2 added item, unit, warehouse and supplier master data; M3 adds versioned, multi-level Bills of Materials.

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

   Development startup applies the committed Identity, Catalog and Manufacturing migrations, creates Admin and Viewer roles, and creates the first Admin only when no users exist. Set `Bootstrap__Enabled=false` after the first start. The API listens at `http://127.0.0.1:5068`.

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

Integration tests require an **isolated test database**. Set `URETIMERP_TEST_POSTGRES` to its connection string before `dotnet test`; otherwise the PostgreSQL tests are reported as skipped. Tests create synthetic users and Catalog records. Do not point them at a shared or production database. CI supplies a temporary PostgreSQL service and runs the integration tests.

Local M1 verification on 2026-10-22: restore/build, one unit test and one real PostgreSQL integration test passed; frontend install, lint, build and two component tests passed. `npm ci` reported zero known vulnerabilities. The committed `InitialIdentity` migration was applied to an isolated `uretimerp_test` database, and live API requests confirmed first Admin creation, login failures and success, Admin access, CSRF, logout, health and OpenAPI. The integration test confirmed Viewer access is denied. The separate `uretimerp` development database was left without Identity tables or test users. See the [M1 checklist](docs/ROADMAP.md).

Docker Desktop and Docker Engine were unavailable on the verification machine, so the Compose launch itself was not tested there. A temporary PostgreSQL 17.11 server from the [EDB Windows binaries ZIP](https://www.enterprisedb.com/download-postgresql-binaries) was used on `127.0.0.1:55432`; its binaries, data and generated local credentials are under the user's temporary directory, outside this repository. On a Windows machine with a Turkish system locale, initialize a portable cluster with `initdb --locale=C` to avoid a non-ASCII locale-name error. For the documented Docker setup, install and start Docker Desktop, then run `docker compose up -d db` with a private `.env` as shown above.

M2 verification on 2026-10-22 used a new `uretimerp_m2_test` database on that PostgreSQL server. The Identity and Catalog migrations are recorded there; the separate development database was not changed. `dotnet restore` and build passed with zero warnings/errors, and `dotnet test` passed 10 unit and 2 PostgreSQL integration tests with no skips. `npm ci`, lint, build and 5 component tests passed. The EF model matches the Catalog migration. Docker Compose remains unverified on this machine because Docker Desktop/Engine is absent.

M3 verification on 2026-10-23 uses a separate `uretimerp_m3_test` database on the same temporary PostgreSQL server. Identity, Catalog and Manufacturing migrations were applied there; the development database was not used for tests. Backend build, 14 unit tests and 4 real PostgreSQL integration tests passed with no skips. Frontend lint, build and 7 component tests passed. The browser was also used against this isolated database to create/edit a product and its two supplier links, verify Viewer read-only controls, inspect a Released BOM and calculate a multi-level material requirement. Docker Compose is still unverified because Docker is not installed here.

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

Error responses use Problem Details. Invalid credentials return 401, missing/invalid CSRF returns 400, missing session returns 401 and missing Admin role returns 403. Auth uses an HTTP-only cookie; no tokens are stored in frontend localStorage. The browser uses one Vite origin during development, so CORS is disabled. Production needs one HTTPS origin for UI and API, and both Identity and Catalog migrations must be applied explicitly with the EF tool before starting the API. See [ADR-0004](docs/decisions/0004-m1-cookie-auth.md).

Catalog writes validate codes, names, types, units and supplier references. Duplicate codes/SKUs return 409; invalid fields return validation Problem Details (400). Codes are normalized to uppercase. List responses contain `items`, `total`, `page` and `pageSize` (default 20, maximum 100). There are no delete or stock movement endpoints. The Admin UI supports create/edit; Viewer can browse and inspect details. See [ADR-0005](docs/decisions/0005-m2-catalog-master-data.md).

BOM creation accepts an active FinishedProduct/SemiFinished product, positive decimal base quantity, matching base unit and 1–200 active component lines. Each line has a positive decimal quantity and the component's base unit. A semi-finished line may select an explicit Released child BOM ID; future releases cannot silently change that reference. Product cycles are rejected. Released and Archived content cannot be edited; create a new Draft version instead. Product/version and code/version are unique, and only one default Released BOM is allowed per product. Concurrent default releases return one success and one 409. Archived child revisions remain available for historical calculations. See [ADR-0003](docs/decisions/0003-bom-versioning.md) and [ADR-0006](docs/decisions/0006-m3-bom-hierarchy-and-release.md).

To apply migrations explicitly from `backend/` (with `ConnectionStrings__Postgres` set):

```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project src/UretimERP.Modules.Identity --startup-project src/UretimERP.Api
dotnet tool run dotnet-ef database update --context CatalogDbContext --project src/UretimERP.Modules.Catalog --startup-project src/UretimERP.Api
dotnet tool run dotnet-ef database update --context BomDbContext --project src/UretimERP.Modules.Manufacturing --startup-project src/UretimERP.Api
```

## Repository layout

```text
backend/              ASP.NET API, Identity/Catalog/Manufacturing modules and migrations, xUnit tests
frontend/             React/Vite shell, component tests
docker-compose.yml    PostgreSQL only
docs/                 Requirements, architecture, roadmap and ADRs
samples/              Synthetic future business scenario
```

## Scope and roadmap

M3 contains BOM versions, multi-level hierarchy and material calculation. Stock, work orders, MRP and other workflows remain scheduled in [the roadmap](docs/ROADMAP.md); their web pages are labelled as not implemented. See [requirements](docs/PRODUCT_REQUIREMENTS.md), [architecture](docs/ARCHITECTURE.md), [domain rules](docs/DOMAIN_MODEL.md) and [test strategy](docs/TEST_STRATEGY.md).

This is an independent educational project, not a production-certified ERP. MIT license: [LICENSE](LICENSE).
