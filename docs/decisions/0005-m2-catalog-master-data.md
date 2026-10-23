# ADR-0005: M2 catalog master data ownership

- **Status:** Accepted
- **Date:** 2026-10-22

## Decision

The Catalog module owns item, base unit, warehouse and supplier master records in the `catalog` PostgreSQL schema. Supplier master data is included here for M2; a future Procurement module may reference suppliers through an application contract but must not write Catalog tables directly. The API hosts Catalog registration and routes without moving business validation into endpoints.

Item kinds are `RawMaterial`, `SemiFinished`, `FinishedProduct` and `Consumable`. A single base unit is referenced by foreign key; unit conversion is outside M2. An item may reference multiple suppliers through `ItemSuppliers` with a composite key and restrictive foreign keys. Warehouses and items have stable IDs for future stock records, but M2 stores no stock quantity or movement.

Codes and SKUs are trimmed and normalized to uppercase. Unique database indexes and uppercase check constraints enforce canonical uniqueness even under concurrent writes. M2 exposes no hard delete: records use `IsActive`, preserving references. Catalog reads require a signed-in user; writes require the M1 Admin policy and antiforgery token. DTOs define the HTTP contract.

## Consequences

Inactive records remain queryable for history. An inactive base unit cannot be newly assigned to an item, while an existing item may keep it. Supplier links can include inactive suppliers so prior associations remain visible. Future Inventory and Procurement work must define its own transaction and cross-module access rules before writing stock or purchasing data.
