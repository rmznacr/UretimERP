# ADR-0006: M3 BOM hierarchy, immutable references and release locking

- **Status:** Accepted
- **Date:** 2026-10-23

## Decision

Manufacturing owns `Boms` and `BomLines` in its own PostgreSQL schema and consumes a read-only Catalog lookup contract. Cross-schema restrictive foreign keys protect referenced Catalog items and units. A BOM is uniquely identified by its product/version and code/version. A line may point to a specific **Released BOM ID** for a semi-finished component. The child version never follows the current default. Product-path cycle checks reject indirect dependencies, even when the underlying revision graph is acyclic.

Quantities use `numeric(20,6)` in PostgreSQL and .NET `decimal`; the BOM JSON contract encodes decimal quantities as strings so JavaScript cannot round them in transit. Calculations scale each line by requested quantity / BOM base quantity. Leaf requirements are summed by item and unit. M3 has no conversion table, so both BOM base and line units must equal their item's base unit. A product already referenced by a BOM cannot change its base unit; a BOM product cannot change type. Catalog active state can change without erasing historical BOMs.

Draft edits require a revision token. Released and Archived content is immutable at the API and database trigger levels. New versions clone a Released BOM as Draft. A release request executes in one transaction and takes a transaction-scoped advisory lock keyed by product ID before checking default availability. A partial unique index allows at most one default Released BOM per product and is the final protection against concurrent writers. A second concurrent default release receives 409; the user can archive the old default or release a non-default version.

Archive changes only status/default flags, never lines. A parent may keep an explicit child reference after that child becomes Archived; calculation still uses the preserved child version. There are no hard delete endpoints. Future work orders will reference a BOM ID, not a mutable product default.

## Consequences

The UI can browse historical versions and reproduce material calculations. Catalog and Manufacturing migrations must be applied in order: Identity, Catalog, then Manufacturing. Release is guarded for concurrent API requests, while direct SQL writes remain subject to unique indexes, foreign keys and immutability triggers. MRP, stock and production orders remain outside M3.
