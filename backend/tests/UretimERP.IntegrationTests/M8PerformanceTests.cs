using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Identity;
using UretimERP.Modules.Inventory;
using UretimERP.Modules.Manufacturing;
using UretimERP.Modules.Planning;
using UretimERP.Modules.Sales;
using Xunit.Abstractions;

namespace UretimERP.IntegrationTests;

public class M8PerformanceTests(ITestOutputHelper output)
{
    private static readonly DateOnly Start = new(2026, 11, 1);
    [PostgresFact]
    [Trait("Category", "Performance")]
    public async Task RealPostgresNineHundredItemsSixHundredBoms()
    {
        await using var database = await IsolatedPostgresDatabase.CreateAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", database.ConnectionString);
            builder.UseSetting("Bootstrap:Enabled", "false");
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/ready")).StatusCode);
        var unit = Guid.NewGuid(); var warehouse = Guid.NewGuid(); var supplier = Guid.NewGuid();
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var email = $"perf-{suffix}@example.test";
        const string password = "StrongPassword123!";
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, IdentitySetup.AdminRole)).Succeeded);
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            catalog.Units.Add(new Unit { Id = unit, Code = $"EA-{suffix}", Name = "Each", Symbol = "ea" });
            catalog.Warehouses.Add(new Warehouse { Id = warehouse, Code = $"WH-{suffix}", Name = "Benchmark" });
            catalog.Suppliers.Add(new Supplier { Id = supplier, Code = $"SUP-{suffix}", CompanyName = "Benchmark" });
            var raw = Enumerable.Range(0, 300).Select(_ => Guid.NewGuid()).ToArray();
            var semi = Enumerable.Range(0, 300).Select(_ => Guid.NewGuid()).ToArray();
            var final = Enumerable.Range(0, 300).Select(_ => Guid.NewGuid()).ToArray();
            var items = Enumerable.Range(0, 300).SelectMany(i => new[]
            {
                new Item { Id = raw[i], Sku = $"RAW-{suffix}-{i:000}", Name = "Raw", Kind = ItemKind.RawMaterial, BaseUnitId = unit },
                new Item { Id = semi[i], Sku = $"SEMI-{suffix}-{i:000}", Name = "Semi", Kind = ItemKind.SemiFinished, BaseUnitId = unit },
                new Item { Id = final[i], Sku = $"FIN-{suffix}-{i:000}", Name = "Final", Kind = ItemKind.FinishedProduct, BaseUnitId = unit }
            }).ToArray();
            catalog.Items.AddRange(items);
            catalog.ItemSuppliers.AddRange(raw.Select(x => new ItemSupplier { ItemId = x, SupplierId = supplier }));
            await catalog.SaveChangesAsync();

            var manufacturing = scope.ServiceProvider.GetRequiredService<BomDbContext>();
            var semiBoms = Enumerable.Range(0, 300).Select(i => new Bom { Id = Guid.NewGuid(), ProductId = semi[i],
                Code = $"B-SEMI-{suffix}-{i:000}", Version = 1, BaseQuantity = 1, BaseUnitId = unit,
                Status = BomStatus.Draft, Lines = [new BomLine { Id = Guid.NewGuid(), Position = 1,
                    ComponentItemId = raw[i], Quantity = 2, UnitId = unit }] }).ToArray();
            manufacturing.Boms.AddRange(semiBoms);
            await manufacturing.SaveChangesAsync();
            foreach (var bom in semiBoms) { bom.Status = BomStatus.Released; bom.IsDefault = true; }
            await manufacturing.SaveChangesAsync();
            var finalBoms = Enumerable.Range(0, 300).Select(i => new Bom { Id = Guid.NewGuid(), ProductId = final[i],
                Code = $"B-FIN-{suffix}-{i:000}", Version = 1, BaseQuantity = 1, BaseUnitId = unit,
                Status = BomStatus.Draft, Lines = [new BomLine { Id = Guid.NewGuid(), Position = 1,
                    ComponentItemId = semi[i], Quantity = 1, UnitId = unit, ChildBomId = semiBoms[i].Id }] }).ToArray();
            manufacturing.Boms.AddRange(finalBoms);
            await manufacturing.SaveChangesAsync();
            foreach (var bom in finalBoms) { bom.Status = BomStatus.Released; bom.IsDefault = true; }
            await manufacturing.SaveChangesAsync();

            var planning = scope.ServiceProvider.GetRequiredService<PlanningDbContext>();
            planning.Policies.AddRange(Enumerable.Range(0, 300).SelectMany(i => new[]
            {
                new ItemPlanningPolicy { ItemId = raw[i], PurchaseLeadDays = 5, PreferredSupplierId = supplier },
                new ItemPlanningPolicy { ItemId = semi[i], ProductionLeadDays = 2 },
                new ItemPlanningPolicy { ItemId = final[i], ProductionLeadDays = 2 }
            }));
            await planning.SaveChangesAsync();
            var inventory = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            inventory.Balances.AddRange(items.Select(x => new StockBalance
                { ItemId = x.Id, WarehouseId = warehouse, OnHand = 0, Reserved = 0 }));
            await inventory.SaveChangesAsync();
            var sales = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var customer = Guid.NewGuid();
            sales.Customers.Add(new Customer { Id = customer, Code = $"C-{suffix}", CompanyName = "Benchmark customer" });
            sales.Orders.AddRange(Enumerable.Range(0, 300).Select(i => new SalesOrder
            {
                Id = Guid.NewGuid(), Number = $"SO-{suffix}-{i:000}", CustomerId = customer,
                CustomerCode = $"C-{suffix}", CustomerName = "Benchmark customer",
                WarehouseId = warehouse, WarehouseCode = $"WH-{suffix}", Currency = "TRY",
                OrderDate = Start, ExpectedDate = Start.AddDays(20), Status = SalesStatus.Confirmed,
                CreatedByUserId = user.Id, Lines = [new SalesLine { Id = Guid.NewGuid(), Position = 1,
                    ItemId = final[i], Sku = $"FIN-{suffix}-{i:000}", UnitId = unit, UnitCode = $"EA-{suffix}",
                    Quantity = 1, UnitPrice = 10, LineTotal = 10 }]
            }));
            await sales.SaveChangesAsync();
        }
        var csrf = await client.GetFromJsonAsync<Csrf>("/api/auth/csrf");
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            { Content = JsonContent.Create(new { email, password }) };
        login.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(login)).StatusCode);

        var phases = new Dictionary<string, List<double>>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, current) =>
        {
            if (instrument.Meter.Name == "UretimERP.Planning") current.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((instrument, value, _, _) =>
        {
            lock (phases)
            {
                if (!phases.TryGetValue(instrument.Name, out var values)) phases[instrument.Name] = values = [];
                values.Add(value);
            }
        });
        listener.Start();
        var apiTimes = new List<double>();
        for (var i = 0; i < 3; i++)
        {
            var timer = Stopwatch.StartNew();
            var token = await client.GetFromJsonAsync<Csrf>("/api/auth/csrf");
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/planning/runs")
                { Content = JsonContent.Create(new { startDate = Start, endDate = Start.AddDays(30), poolWarehouses = false }) };
            request.Headers.Add("X-CSRF-TOKEN", token!.Token);
            var response = await client.SendAsync(request);
            timer.Stop();
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            apiTimes.Add(timer.Elapsed.TotalMilliseconds);
        }
        foreach (var name in new[] { "erp.mrp.source_read", "erp.mrp.compute", "erp.mrp.persist", "erp.mrp.total" })
        {
            Assert.Equal(3, phases[name].Count);
            output.WriteLine($"{name}: average={phases[name].Average():F1}ms p95={P95(phases[name]):F1}ms");
        }
        output.WriteLine($"MRP API: average={apiTimes.Average():F1}ms p95={P95(apiTimes):F1}ms");
        foreach (var (label, path) in new[] {
            ("dashboard", "/api/reports/dashboard"),
            ("catalog", "/api/catalog/items?page=5&pageSize=100"),
            ("balances", "/api/inventory/balances?page=5&pageSize=100") })
        {
            var times = new List<double>();
            for (var i = 0; i < 5; i++)
            {
                var watch = Stopwatch.StartNew();
                var response = await client.GetAsync(path);
                watch.Stop();
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                times.Add(watch.Elapsed.TotalMilliseconds);
            }
            output.WriteLine($"{label}: average={times.Average():F1}ms p95={P95(times):F1}ms");
        }
        using (var scope = factory.Services.CreateScope())
        {
            var planning = scope.ServiceProvider.GetRequiredService<PlanningDbContext>();
            Assert.Equal(900, await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Items.CountAsync());
            Assert.Equal(600, await scope.ServiceProvider.GetRequiredService<BomDbContext>().Boms.CountAsync());
            Assert.Equal(3, await planning.Runs.CountAsync());
            Assert.True(await planning.Buckets.CountAsync() >= 900);
        }
        await using (var connection = new NpgsqlConnection(database.ConnectionString))
        {
            await connection.OpenAsync();
            foreach (var (label, sql) in new[] {
                ("MRP buckets", "SELECT \"Id\" FROM planning.\"Buckets\" WHERE \"PlanningRunId\" = (SELECT \"Id\" FROM planning.\"Runs\" ORDER BY \"CreatedAtUtc\" DESC LIMIT 1) ORDER BY \"Date\" LIMIT 100"),
                ("stock balances", "SELECT \"ItemId\", \"WarehouseId\" FROM inventory.\"Balances\" ORDER BY \"WarehouseId\", \"ItemId\" LIMIT 100 OFFSET 400"),
                ("sales currency totals", "SELECT \"Currency\", SUM(\"TotalAmount\") FROM sales.\"Orders\" GROUP BY \"Currency\"") })
            {
                await using var command = new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS) " + sql, connection);
                await using var reader = await command.ExecuteReaderAsync();
                var plan = new List<string>();
                while (await reader.ReadAsync()) plan.Add(reader.GetString(0));
                output.WriteLine(label + " EXPLAIN: " + string.Join(" | ", plan.Where(x => x.Contains("Execution Time") || x.Contains("Seq Scan") || x.Contains("Index Scan") || x.Contains("Sort"))));
            }
        }
    }
    private static double P95(IReadOnlyList<double> values) => values.Order().ElementAt((int)Math.Ceiling(values.Count * .95) - 1);
    private sealed record Csrf(string Token);
}
