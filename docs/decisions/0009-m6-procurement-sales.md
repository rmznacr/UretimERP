# ADR-0009 — M6 Procurement and Sales posting

Status: Accepted (2026-10-23).

## Context and decision

Procurement and Sales own separate EF Core contexts and PostgreSQL schemas. Both read Catalog through `ICatalogLookup`; neither writes Catalog tables. Procurement uses Catalog suppliers and item–supplier links. Sales owns Customer records. Inventory remains the sole writer of stock operations, entries, balances and reservations. Cross-schema restrictive foreign keys retain referenced master data and reservation identity.

Orders store immutable item, unit, party and warehouse snapshots. PostgreSQL triggers reject event changes, order/line snapshot changes and hard deletes. Customer updates do not rewrite an existing order. Prices and quantities use `decimal`; one currency per order, without tax or exchange conversion.

## State and partial delivery

Purchase: Draft → Confirmed → PartiallyReceived → Received. Zero-receipt Draft/Confirmed orders may be cancelled. Receipt may be partial and may include several lines; quantity above ordered remainder is rejected. Partial receipt cannot be cancelled or returned in M6.

Sales: Draft → Confirmed → PartiallyShipped → Shipped. Confirmation does not reserve stock, so unmet demand remains visible. Explicit allocation reserves any positive amount up to open demand. Shipments may consume allocations in parts and may include several lines. Zero-shipment Draft/Confirmed orders can be cancelled; cancellation releases only that order's remaining allocations. Partial shipment cannot be cancelled, returned or closed early in M6.

## Atomic posting, concurrency and retries

Inventory opens the Npgsql transaction; the order context uses that same connection and transaction. Receipt calls Inventory Receipt per line. Allocation calls Inventory Reserve; shipment calls Inventory Consume for its own reservation IDs. Both contexts commit once after the order, ledger, balance, reservation and audit event changes are saved. An exception rolls back all operations. PostgreSQL integration tests deliberately fail a later line after an earlier stock operation and verify no partial ledger or order state remains.

Each mutation requires a unique idempotency key and hashes the normalized request plus actor. A repeated matching request returns the stored result; a changed request with the same key returns 409. Receipt and shipment references are separately unique. Transaction-scoped advisory locks serialize each order and key. Inventory's ordered product/warehouse locks enforce nonnegative and reservation consistency. `PO:` and `SO:` source references are protected from generic stock writes and reversals; generic Inventory consume/release cannot use an order reservation.

Order events are append-only, contain actor/time and Inventory operation IDs, and link `PO:`/`SO:` source references to ledger entries. Invoice, payment, return, tax, exchange conversion and automatic planning remain outside M6.
