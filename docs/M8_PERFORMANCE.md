# M8 performance measurement (2026-10-23)

Environment: Windows 10 Home, AMD Ryzen 7 7800X3D (16 logical processors), 31.1 GB RAM, local PostgreSQL 17.11 on loopback port 55432, .NET 10.0.13. No Docker or remote network path was involved. These figures are local development measurements, not a production service-level objective.

Run the repeatable test with a test-named PostgreSQL connection:

    dotnet test backend/tests/UretimERP.IntegrationTests/UretimERP.IntegrationTests.csproj --filter FullyQualifiedName~M8PerformanceTests

The test creates and drops its own database. It seeds 900 Catalog items (300 raw, 300 semi-finished, 300 finished), 600 two-level released BOMs, 900 zero balances, 900 planning policies, 300 confirmed sales orders and one supplier. It runs the MRP API three times for a 31-day horizon, producing at least 900 buckets per run, then calls dashboard, Catalog page 5 and Inventory balance page 5 five times each. Timings come from Stopwatch and System.Diagnostics.Metrics; p95 is the nearest-rank observed value. Three MRP samples make p95 effectively the maximum, so treat it as a coarse signal. The first read call includes cold-cache effects.

| Operation | Repeats | Average | p95 |
| --- | ---: | ---: | ---: |
| MRP PostgreSQL source read | 3 | 79.2 ms | 182.3 ms |
| MRP pure compute | 3 | 154.2 ms | 179.5 ms |
| MRP result persistence and commit | 3 | 2,958.5 ms | 3,521.8 ms |
| MRP service total | 3 | 3,208.8 ms | 3,923.8 ms |
| MRP API end-to-end | 3 | 3,223.9 ms | 3,946.3 ms |
| Dashboard API | 5 | 49.8 ms | 193.3 ms |
| Catalog page 5, 100 rows | 5 | 6.7 ms | 23.8 ms |
| Inventory balance page 5, 100 rows | 5 | 61.4 ms | 99.2 ms |

EXPLAIN ANALYZE with BUFFERS on the same test database:

- Latest-run buckets ordered by date, first 100: existing run and bucket indexes found the 27,900 rows, followed by a 37 kB top-N sort; execution 4.347 ms.
- Balance page 5: warehouse index plus incremental sort; execution 0.233 ms.
- Sales totals by currency over 300 rows: sequential scan and aggregate; execution 0.075 ms.

The MRP result write dominates at this scale. The investigated read queries are milliseconds on this dataset, so no speculative index was added. Further optimization should profile EF insert batching and larger retained-run history before changing schema. Results are not a claim of measured improvement.
