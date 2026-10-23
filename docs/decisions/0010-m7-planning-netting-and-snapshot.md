# ADR-0010: Daily MRP netting and immutable source snapshot

Status: Accepted (M7, 2026-10-23)

## Context

M7 must explain open sales demand against current stock, reservations, confirmed purchases, released work orders and versioned BOMs. Inventory remains the authority for physical stock. A planning run must not create or alter an order or stock movement, and concurrent writes must not mix source states.

## Decision

Planning is a module in the existing monolith with its own `planning` PostgreSQL schema and DbContext. It reads the existing module tables through explicit, scalar snapshot records. All source reads and the result insert share one PostgreSQL `REPEATABLE READ` transaction and connection. The serialized, sorted source snapshot, SHA-256 hash, algorithm version, actor, parameters, daily buckets, recommendations, warning rows and demand paths are stored per run. Database triggers reject UPDATE/DELETE of completed runs and results. Each invocation creates a new run; equivalent inputs produce equivalent business values and source hash, while generated run/result IDs and timestamps differ.

### Daily netting

The horizon is inclusive and capped at 366 calendar days. Each item and warehouse is planned independently; `poolWarehouses=true` is rejected. No transfer is inferred. Opening free stock is `OnHand − Reserved`. Sales gross is ordered quantity less shipped quantity. The part still covered by a live, matching sales Inventory reservation is shown separately and excluded from free-stock netting. Its allocation and reservation amounts must agree or the run fails with 409. A released work order's remaining material quantity is dated at its planned start and its active `WO:` reservation covers that demand; the reservation is already absent from opening free stock. Reservation identity, source, item and warehouse must match. Uncovered demand consumes free stock, then confirmed receipts available on or before that day; any shortage creates a planned receipt if a usable BOM or purchase path and lead time exist. The daily bucket retains gross, reserved coverage, opening available, scheduled receipts, net shortage, planned receipt/release and projected available. Projected available can stay negative when source data is incomplete and no proposal is safe.

Confirmed/partially received purchase lines contribute only their remaining quantity on the expected date. A missing purchase date excludes its receipt with a warning. Released/in-progress work orders contribute remaining output on their planned end date; missing end excludes it. Overdue dated receipts are projected at the horizon start with a warning. Sales missing/overdue due dates and work-order missing/overdue starts are placed at the horizon start with warnings. Events beyond the horizon do not create in-horizon receipts or demand.

### BOM and dates

Released default BOMs and explicit immutable child revision IDs are traversed. Parent shortages create component demand on the parent's release date, clamped to the horizon start when late. A semi-finished item's existing stock and dated receipts are netted before its uncovered quantity is expanded further. Shared raw material demand from several parents is aggregated in the daily purchase proposal while pegging preserves each demand's path and contribution. BOM base/component units must equal catalog base units. Missing BOM/lead time yields a warning and no falsely dated recommendation; invalid unit, child revision, reservation or cycle yields 409. Arithmetic uses `decimal`, six-place rounding for scaled component quantities and calendar-day lead times. A proposed release before the horizon is retained and warned as late. Working calendars and capacity are out of scope.

Admin-only policy updates and run creation require the existing cookie authentication and CSRF token. Viewer can read paged history, buckets, recommendations and warnings. The UI obtains real API data. Proposals never call Procurement, Production Orders or Inventory mutation APIs.

## Consequences

Snapshot JSON costs storage proportional to source size, and the first version reads all relevant master/source records instead of incrementally recalculating. An M7 run reflects one database snapshot; it does not lock writers out. Planners should rerun after source changes and compare hashes. Missing lead time deliberately blocks a dated proposal. No multi-warehouse transfer, work-center capacity, holiday or cost optimization is implied.
