# ADR-0011: Read-only reporting over module-owned data

Status: Accepted for M8A (2026-10-23)

## Context

The dashboard must show current business activity without introducing a second source of truth or changing M1–M7 transactions. Sales and purchase orders can use different currencies and item quantities can use different units. A saved MRP run is a historical snapshot, not an executable order.

## Decision

The Reporting module depends on the existing Catalog, Sales, Procurement, Inventory, Production Orders and Planning read models. It has no writes, database context or migration. Existing modules do not depend on Reporting. All routes require the existing authenticated cookie; Admin and Viewer may read. Reports use no-tracking queries, database-side filters and aggregates, stable sorting, bounded pages and DTOs. The CSV export walks 500-row pages instead of materializing an entire table. Cells that could be treated as spreadsheet formulas are prefixed with an apostrophe; output uses UTF-8 with BOM and quoted fields.

Date filters on sales and purchase reports select **order date**. The shipment and receipt counts for the selected orders include their events, regardless of event date. Production reports select order creation time. Movement reports select movement occurrence time. Recommendation reports select need date from the latest saved run. Current stock balances and the top twelve stock distribution records are current-state views; date filters do not reconstruct historical stock. The dashboard's latest MRP run is independent of the selected order date range. The user interface labels order amounts as ordered, not recognized revenue or expense. Money is grouped by currency; quantities are grouped by base unit where aggregated.

## Consequences

The dashboard executes multiple bounded aggregate queries and is not a single cross-module snapshot. A concurrent posting can make adjacent cards reflect different instants. The current release exposes six detailed report families: sales orders, purchase orders, balances, movements, production orders and the latest run's recommendations. Historic as-of stock reporting and a dedicated analytics warehouse are deferred. The module's lack of persistence requires no M8A migration.
