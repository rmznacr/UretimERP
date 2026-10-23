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
using UretimERP.Modules.ProductionOrders;
using UretimERP.Modules.Procurement;
using UretimERP.Modules.Sales;

namespace UretimERP.IntegrationTests;

public class PlanningApiTests
{
    private static readonly DateOnly Start = new(2026, 11, 1);

    [PostgresFact]
    public async Task RealPostgresPlanPreservesHistoryAndEnforcesRolesCsrfAndWarehouseIsolation()
    {
        await using var setup = await SetupAsync();
        var path = "/api/planning/runs";
        Assert.Equal(HttpStatusCode.Unauthorized, (await setup.Factory.CreateClient().GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await setup.Viewer.GetAsync(path)).StatusCode);
        var request = new PlanningRequest(Start, Start.AddDays(10));
        Assert.Equal(HttpStatusCode.BadRequest, (await setup.Admin.PostAsJsonAsync(path, request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(setup.Viewer, HttpMethod.Post, path, request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, HttpMethod.Post, path,
            request with { PoolWarehouses = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, HttpMethod.Put,
            $"/api/planning/policies/{setup.Raw}", new PlanningPolicyWrite(-1, null, null))).StatusCode);

        var first = await CreateRun(setup.Admin, request);
        Assert.Equal("M7-1", first.AlgorithmVersion);
        Assert.True(first.BucketCount > 0);
        var recommendations = await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningRecommendationDto>>(
            $"{path}/{first.Id}/recommendations?pageSize=1");
        Assert.Equal(2, recommendations!.Total); // finished product and raw component
        Assert.Single(recommendations.Items); // server-side pagination
        var production = await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningRecommendationDto>>(
            $"{path}/{first.Id}/recommendations?kind=Production");
        var finished = Assert.Single(production!.Items);
        Assert.Equal(setup.Finished, finished.ItemId);
        Assert.Equal(4m, finished.Quantity);
        Assert.Equal(Start.AddDays(3), finished.ReleaseDate);
        Assert.Equal(setup.Bom, finished.BomId);
        var purchase = await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningRecommendationDto>>(
            $"{path}/{first.Id}/recommendations?kind=Purchase");
        var raw = Assert.Single(purchase!.Items);
        Assert.Equal(8m, raw.Quantity);
        Assert.Equal(setup.Supplier, raw.SupplierId);
        Assert.Equal("SalesOrder", Assert.Single(raw.Pegging).SourceType);
        Assert.Contains("FIN-", raw.Pegging[0].Path);
        var buckets = await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningBucketDto>>(
            $"{path}/{first.Id}/buckets?itemId={setup.Raw}&pageSize=1");
        Assert.Equal(11, buckets!.Total);
        Assert.Single(buckets.Items);
        var receipt = await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningBucketDto>>(
            $"{path}/{first.Id}/buckets?itemId={setup.Raw}&from=2026-11-07&to=2026-11-07");
        Assert.Equal(6m, Assert.Single(receipt!.Items).ScheduledReceipts);
        var warnings = await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningWarningDto>>(
            $"{path}/{first.Id}/warnings?code=LateRelease");
        Assert.NotEmpty(warnings!.Items);

        var second = await CreateRun(setup.Admin, request);
        Assert.Equal(first.SourceHash, second.SourceHash);
        var secondPurchase = await setup.Admin.GetFromJsonAsync<PlanningPage<PlanningRecommendationDto>>(
            $"{path}/{second.Id}/recommendations?kind=Purchase");
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(raw with { Id = Guid.Empty }),
            System.Text.Json.JsonSerializer.Serialize(secondPurchase!.Items[0] with { Id = Guid.Empty }));

        using (var scope = setup.Factory.Services.CreateScope())
        {
            var planning = scope.ServiceProvider.GetRequiredService<PlanningDbContext>();
            var inventory = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            Assert.Equal(0, await inventory.Entries.CountAsync(x => x.ItemId == setup.Raw));
            Assert.Equal(0, await inventory.Operations.CountAsync(x => x.ActorUserId == setup.AdminId));
            Assert.Equal(2, await planning.Runs.CountAsync(x => x.Id == first.Id || x.Id == second.Id));
            await Assert.ThrowsAnyAsync<Exception>(() => planning.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM planning.\"Runs\" WHERE \"Id\" = {first.Id}"));
        }

        using (var scope = setup.Factory.Services.CreateScope())
        {
            var sales = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var original = await sales.Orders.Include(x => x.Lines).SingleAsync(x => x.Lines.Any(y => y.Id == setup.SalesLine));
            var sourceLine = original.Lines.Single();
            sales.Orders.Add(new SalesOrder { Id = Guid.NewGuid(), Number = $"SO-MORE-{Guid.NewGuid():N}",
                CustomerId = original.CustomerId, CustomerCode = original.CustomerCode, CustomerName = original.CustomerName,
                WarehouseId = original.WarehouseId, WarehouseCode = original.WarehouseCode, Currency = "TRY",
                OrderDate = Start, ExpectedDate = Start.AddDays(5), Status = SalesStatus.Confirmed,
                CreatedByUserId = setup.AdminId,
                Lines = [new SalesLine { Id = Guid.NewGuid(), Position = 1, ItemId = setup.Finished,
                    Sku = sourceLine.Sku, UnitId = sourceLine.UnitId, UnitCode = sourceLine.UnitCode, Quantity = 2 }] });
            await sales.SaveChangesAsync();
        }
        var third = await CreateRun(setup.Admin, request);
        Assert.NotEqual(first.SourceHash, third.SourceHash);
        Assert.Equal(8m, Assert.Single((await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningRecommendationDto>>(
            $"{path}/{first.Id}/recommendations?kind=Purchase"))!.Items).Quantity);
        Assert.Equal(12m, Assert.Single((await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningRecommendationDto>>(
            $"{path}/{third.Id}/recommendations?kind=Purchase"))!.Items).Quantity);
    }

    [PostgresFact]
    public async Task RealSalesAllocationAndOpenWorkOrderReservationAreNetOnce()
    {
        await using var setup = await SetupAsync();
        Guid salesOrderId;
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var sales = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            salesOrderId = await sales.Lines.Where(x => x.Id == setup.SalesLine).Select(x => x.SalesOrderId).SingleAsync();
        }
        var allocation = await Send(setup.Admin, HttpMethod.Post, $"/api/sales-orders/{salesOrderId}/allocate",
            new { idempotencyKey = Guid.NewGuid().ToString("N"), lineId = setup.SalesLine, quantity = 2 });
        Assert.Equal(HttpStatusCode.OK, allocation.StatusCode);
        var workOrderId = Guid.NewGuid(); var rawReservationId = Guid.NewGuid();
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inventory = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            inventory.Balances.Add(new StockBalance { ItemId = setup.Raw, WarehouseId = setup.Main,
                OnHand = 4, Reserved = 4 });
            inventory.Reservations.Add(new StockReservation { Id = rawReservationId, ItemId = setup.Raw,
                WarehouseId = setup.Main, UnitId = setup.Unit, Quantity = 4, Remaining = 4,
                Status = ReservationStatus.Active, ActorUserId = setup.AdminId,
                SourceReference = $"WO:{workOrderId:N}" });
            await inventory.SaveChangesAsync();
            var production = scope.ServiceProvider.GetRequiredService<ProductionOrderDbContext>();
            production.Orders.Add(new ProductionOrder { Id = workOrderId, Number = $"WO-{Guid.NewGuid():N}",
                ProductId = setup.Finished, ProductSku = $"FIN-{setup.Suffix}", ProductUnitId = setup.Unit,
                ProductUnitCode = $"EA-{setup.Suffix}", BomId = setup.Bom, BomCode = $"B-{setup.Suffix}",
                BomVersion = 1, BomBaseQuantity = 1, PlannedQuantity = 2,
                SourceWarehouseId = setup.Main, TargetWarehouseId = setup.Main,
                SourceWarehouseCode = $"MAIN-{setup.Suffix}", TargetWarehouseCode = $"MAIN-{setup.Suffix}",
                PlannedStartUtc = new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc),
                PlannedEndUtc = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc),
                Status = ProductionStatus.Released, CreatedByUserId = setup.AdminId,
                Materials = [new ProductionMaterial { Id = Guid.NewGuid(), Position = 1, ItemId = setup.Raw,
                    Sku = $"RAW-{setup.Suffix}", UnitId = setup.Unit, UnitCode = $"EA-{setup.Suffix}",
                    QuantityPerBom = 2 }],
                Reservations = [new ProductionReservation { Id = Guid.NewGuid(), ItemId = setup.Raw,
                    UnitId = setup.Unit, RequiredQuantity = 4, InventoryReservationId = rawReservationId }] });
            await production.SaveChangesAsync();
        }
        var run = await CreateRun(setup.Admin, new PlanningRequest(Start, Start.AddDays(10)));
        var finished = await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningBucketDto>>(
            $"/api/planning/runs/{run.Id}/buckets?itemId={setup.Finished}&warehouseId={setup.Main}&from=2026-11-06&to=2026-11-06");
        var demand = Assert.Single(finished!.Items);
        Assert.Equal(6m, demand.GrossRequirements);
        Assert.Equal(2m, demand.CoveredByReservations);
        Assert.Equal(2m, demand.NetRequirements); // 2 allocated + 2 scheduled work-order output + 2 newly planned
        var raw = await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningBucketDto>>(
            $"/api/planning/runs/{run.Id}/buckets?itemId={setup.Raw}&warehouseId={setup.Main}&from=2026-11-02&to=2026-11-02");
        var material = Assert.Single(raw!.Items);
        Assert.Equal(4m, material.GrossRequirements);
        Assert.Equal(4m, material.CoveredByReservations);
        Assert.Equal(0m, material.NetRequirements);
        var proposals = await setup.Viewer.GetFromJsonAsync<PlanningPage<PlanningRecommendationDto>>(
            $"/api/planning/runs/{run.Id}/recommendations?kind=Purchase&itemId={setup.Raw}");
        Assert.Equal(4m, Assert.Single(proposals!.Items).Quantity);
    }

    private static async Task<PlanningRunDto> CreateRun(HttpClient client, PlanningRequest request)
    {
        var response = await Send(client, HttpMethod.Post, "/api/planning/runs", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlanningRunDto>())!;
    }
    private static async Task<HttpResponseMessage> Send<T>(HttpClient client, HttpMethod method, string path, T body)
    {
        var token = await client.GetFromJsonAsync<Csrf>("/api/auth/csrf");
        using var message = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        message.Headers.Add("X-CSRF-TOKEN", token!.Token);
        return await client.SendAsync(message);
    }
    private sealed record Csrf(string Token);

    private static async Task<Setup> SetupAsync()
    {
        var baseConnection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("URETIMERP_TEST_POSTGRES"));
        var databaseName = $"{baseConnection.Database}_planning_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(baseConnection.ConnectionString))
        {
            await connection.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
            await create.ExecuteNonQueryAsync();
        }
        baseConnection.Database = databaseName;
        var testConnection = baseConnection.ConnectionString;
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", testConnection);
            builder.UseSetting("Bootstrap:Enabled", "false");
        });
        var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var viewer = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/health")).StatusCode);
        var suffix = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var unit = Guid.NewGuid(); var finished = Guid.NewGuid(); var raw = Guid.NewGuid();
        var main = Guid.NewGuid(); var other = Guid.NewGuid(); var supplier = Guid.NewGuid();
        var bom = Guid.NewGuid(); var customer = Guid.NewGuid(); var line = Guid.NewGuid();
        const string password = "StrongPassword123!";
        Guid adminId;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var adminUser = new AppUser { UserName = $"plan-admin-{suffix}@example.test", Email = $"plan-admin-{suffix}@example.test", EmailConfirmed = true };
            var viewerUser = new AppUser { UserName = $"plan-viewer-{suffix}@example.test", Email = $"plan-viewer-{suffix}@example.test", EmailConfirmed = true };
            Assert.True((await users.CreateAsync(adminUser, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(adminUser, IdentitySetup.AdminRole)).Succeeded);
            Assert.True((await users.CreateAsync(viewerUser, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(viewerUser, IdentitySetup.ViewerRole)).Succeeded);
            adminId = adminUser.Id;
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            catalog.Units.Add(new Unit { Id = unit, Code = $"EA-{suffix}", Name = "Each", Symbol = "ea" });
            catalog.Items.AddRange(new Item { Id = finished, Sku = $"FIN-{suffix}", Name = "Finished", Kind = ItemKind.FinishedProduct, BaseUnitId = unit },
                new Item { Id = raw, Sku = $"RAW-{suffix}", Name = "Raw", Kind = ItemKind.RawMaterial, BaseUnitId = unit });
            catalog.Warehouses.AddRange(new Warehouse { Id = main, Code = $"MAIN-{suffix}", Name = "Main" },
                new Warehouse { Id = other, Code = $"OTHER-{suffix}", Name = "Other" });
            catalog.Suppliers.Add(new Supplier { Id = supplier, Code = $"SUP-{suffix}", CompanyName = "Supplier" });
            catalog.ItemSuppliers.Add(new ItemSupplier { ItemId = raw, SupplierId = supplier });
            await catalog.SaveChangesAsync();
            var manufacturing = scope.ServiceProvider.GetRequiredService<BomDbContext>();
            manufacturing.Boms.Add(new Bom { Id = bom, ProductId = finished, Code = $"B-{suffix}", Version = 1,
                BaseQuantity = 1, BaseUnitId = unit, Status = BomStatus.Draft,
                Lines = [new BomLine { Id = Guid.NewGuid(), Position = 1, ComponentItemId = raw, Quantity = 2, UnitId = unit }] });
            await manufacturing.SaveChangesAsync();
            var released = await manufacturing.Boms.SingleAsync(x => x.Id == bom);
            released.Status = BomStatus.Released;
            released.IsDefault = true;
            await manufacturing.SaveChangesAsync();
            var sales = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            sales.Customers.Add(new Customer { Id = customer, Code = $"C-{suffix}", CompanyName = "Customer" });
            sales.Orders.Add(new SalesOrder { Id = Guid.NewGuid(), Number = $"SO-{suffix}", CustomerId = customer,
                CustomerCode = $"C-{suffix}", CustomerName = "Customer", WarehouseId = main, WarehouseCode = $"MAIN-{suffix}",
                Currency = "TRY", OrderDate = Start, ExpectedDate = Start.AddDays(5), Status = SalesStatus.Confirmed,
                CreatedByUserId = adminId, Lines = [new SalesLine { Id = line, Position = 1, ItemId = finished,
                    Sku = $"FIN-{suffix}", UnitId = unit, UnitCode = $"EA-{suffix}", Quantity = 6 }] });
            await sales.SaveChangesAsync();
            var inventory = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            inventory.Balances.AddRange(new StockBalance { ItemId = finished, WarehouseId = main, OnHand = 2 },
                new StockBalance { ItemId = finished, WarehouseId = other, OnHand = 100 });
            await inventory.SaveChangesAsync();
            var procurement = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
            procurement.Orders.Add(new PurchaseOrder { Id = Guid.NewGuid(), Number = $"PO-{suffix}", SupplierId = supplier,
                SupplierCode = $"SUP-{suffix}", SupplierName = "Supplier", WarehouseId = main, WarehouseCode = $"MAIN-{suffix}",
                Currency = "TRY", OrderDate = Start, ExpectedDate = Start.AddDays(6), Status = PurchaseStatus.Confirmed,
                CreatedByUserId = adminId, Lines = [new PurchaseLine { Id = Guid.NewGuid(), Position = 1, ItemId = raw,
                    Sku = $"RAW-{suffix}", UnitId = unit, UnitCode = $"EA-{suffix}", Quantity = 6 }] });
            await procurement.SaveChangesAsync();
            var planning = scope.ServiceProvider.GetRequiredService<PlanningDbContext>();
            planning.Policies.AddRange(new ItemPlanningPolicy { ItemId = finished, ProductionLeadDays = 2 },
                new ItemPlanningPolicy { ItemId = raw, PurchaseLeadDays = 5, PreferredSupplierId = supplier });
            await planning.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.OK, (await Send(admin, HttpMethod.Post, "/api/auth/login", new { email = $"plan-admin-{suffix}@example.test", password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(viewer, HttpMethod.Post, "/api/auth/login", new { email = $"plan-viewer-{suffix}@example.test", password })).StatusCode);
        return new Setup(factory, admin, viewer, finished, raw, main, supplier, bom, line, unit,
            suffix, adminId, testConnection, databaseName);
    }
    private sealed record Setup(WebApplicationFactory<Program> Factory, HttpClient Admin, HttpClient Viewer,
        Guid Finished, Guid Raw, Guid Main, Guid Supplier, Guid Bom, Guid SalesLine, Guid Unit,
        string Suffix, Guid AdminId,
        string TestConnection, string DatabaseName) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Admin.Dispose(); Viewer.Dispose(); await Factory.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
            var builder = new NpgsqlConnectionStringBuilder(TestConnection) { Database = "postgres" };
            await using var connection = new NpgsqlConnection(builder.ConnectionString);
            await connection.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE \"{DatabaseName}\" WITH (FORCE)", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }
}
