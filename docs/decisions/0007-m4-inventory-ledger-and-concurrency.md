# ADR-0007 — M4 inventory ledger, balances, reservations and concurrency

Status: Accepted (2026-10-23)

## Decision

Inventory stays inside the modular monolith in its own PostgreSQL `inventory` schema. Catalog exposes read-only item, unit and warehouse lookups. Inventory migration adds foreign keys to those Catalog tables. New operations require active item, unit and warehouse records, with quantity expressed in the item's base unit. No conversion is inferred.

`Entries` is the physical-stock ledger. Each signed `numeric(20,6)` delta belongs to a unique operation and sequence. Transfer creates both entries in one transaction. A correction creates opposite `Reversal` entries, referencing the original entries; each operation may be reversed once. PostgreSQL triggers reject update/delete on `Entries`, `ReservationEvents` and `Operations`. Catalog item base unit cannot change once inventory references it. Operations and ledger entries record actor and UTC time. No physical history is removed.

`Balances` stores a materialized projection per item and warehouse. `OnHand = SUM(Entries.QuantityDelta)` and `Available = OnHand - Reserved`. `Reserved` equals the sum of `Remaining` for active reservations. Every posting updates the balance, operation, ledger entries and reservation event in **one PostgreSQL transaction**. DB checks enforce nonnegative OnHand/Reserved and Reserved ≤ OnHand. These totals can be reconciled with:

```sql
SELECT b."ItemId", b."WarehouseId", b."OnHand", COALESCE(e.total, 0) AS ledger_on_hand,
       b."Reserved", COALESCE(r.total, 0) AS reservation_total
FROM inventory."Balances" b
LEFT JOIN (SELECT "ItemId", "WarehouseId", SUM("QuantityDelta") AS total
           FROM inventory."Entries" GROUP BY "ItemId", "WarehouseId") e
  ON e."ItemId" = b."ItemId" AND e."WarehouseId" = b."WarehouseId"
LEFT JOIN (SELECT "ItemId", "WarehouseId", SUM("Remaining") AS total
           FROM inventory."Reservations" WHERE "Status" = 'Active' GROUP BY "ItemId", "WarehouseId") r
  ON r."ItemId" = b."ItemId" AND r."WarehouseId" = b."WarehouseId"
WHERE b."OnHand" <> COALESCE(e.total, 0) OR b."Reserved" <> COALESCE(r.total, 0);
```

Reservations have original quantity, remaining quantity and Active/Released/Consumed state. Creation and release affect only Reserved. Consumption decreases OnHand and Reserved equally and writes a physical entry. An append-only reservation event records each change. Reversing a consumption reinstates the reservation and both balance components; a released reservation cannot be reinstated through reversal.

Every write carries an 8–100 character `idempotencyKey`. The unique database index and transaction-scoped advisory lock serialize attempts with the same key. A SHA-256 hash of operation kind, normalized payload and actor is stored. An identical retry returns the original result; changed data or actor receives 409. The React client preserves the key for the same path and payload after a failed response and clears it only after a successful response. Operation result JSON is stored for exact replay.

The service acquires a transaction-scoped advisory lock for the idempotency key, then sorted item/warehouse locks before reading balances. This serializes concurrent mutations even when a balance row does not exist yet, and deterministic ordering reduces transfer deadlocks. Checks for physical and available stock run **under these locks** before SaveChanges. A transaction rollback discards both sides of a failed transfer. No UI-only stock check is trusted.

## Trade-offs and limits

Advisory locks require every inventory writer to use this service or the same lock protocol. Direct privileged SQL writes could corrupt the balance projection; the reconciliation query detects that drift. The UI loads at most 100 Catalog options per list in this milestone; larger catalogs need searchable selectors later. There is no automated repair job or stock valuation in M4. Idempotency records are retained indefinitely to preserve audit and replay semantics.
