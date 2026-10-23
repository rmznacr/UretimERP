# ADR-0008 — M5 production orders and atomic stock posting

Date: 2026-10-23
Status: Accepted

## Context

An order must remain tied to the recipe used when it was created. Releasing an order must reserve every required component or none. Recording output must consume only that order's reservations, add the finished item to stock and advance the order together. Inventory owns stock records; Production Orders owns the order and its history.

## Decision

- `production` is a separate schema and EF Core module. The order stores the BOM ID, code, version, base quantity, output item/unit and an immutable copy of its **direct** component lines. The released BOM is required at creation. Later BOM versions cannot change an existing order. Sub BOMs do not start automatically; a semi-finished direct component is a stocked item.
- States are `Draft → Released → InProgress → Completed`. `Draft`, `Released` and `InProgress` with zero output may become `Cancelled`; cancel releases all remaining reservations. An order with partial output cannot be cancelled or closed early in M5. The transition and event history are server controlled.
- Production coordinates its DbContext and Inventory's DbContext on one Npgsql connection and PostgreSQL transaction. It calls Inventory application methods to lock affected balances, reserve, consume or release; it does not write Inventory tables itself. All material and output postings commit with the order/event update. A failed final receipt rolls back prior consumption.
- A transaction-scoped advisory lock serializes each order and each idempotency key. Inventory locks item/warehouse pairs in deterministic order and checks available stock inside the transaction. The database enforces unique order numbers and idempotency keys, foreign keys and immutable snapshot/event records.
- Requirements and output use `decimal` at six decimal places. Each material consumption is the difference between the rounded **cumulative** requirement at new and prior produced quantity. This avoids drift across partial results. A repeated request with the same key and payload returns its saved result; key reuse with different data is rejected.
- Production reservations use a `WO:{orderId}` reference and cannot be consumed or released via generic Inventory endpoints. Production stock operations cannot be reversed via the generic reversal endpoint. Corrections to partially produced orders require a later, explicitly designed workflow.

## Consequences

This design preserves Inventory's append-only ledger and a narrow module interface while allowing an atomic M5 workflow in the modular monolith. Cross-context transaction coordination assumes one PostgreSQL database; splitting modules into services would require a new consistency design. M5 excludes scrap, alternative material, automatic suborders, MRP, machine capacity and costs.
