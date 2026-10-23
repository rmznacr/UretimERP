using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Identity;
using UretimERP.Modules.Inventory;
using UretimERP.Modules.Manufacturing;
using UretimERP.Modules.ProductionOrders;

namespace UretimERP.IntegrationTests;

public class ProductionOrderApiTests
{
    [PostgresFact]
    public async Task LifecycleSnapshotAtomicReservationPartialOutputAndSecurity()
    {
        await using var setup = await SetupAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await setup.Factory.CreateClient().GetAsync("/api/production-orders/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await setup.Viewer.GetAsync("/api/production-orders/")).StatusCode);
        var write = setup.Write(10m);
        Assert.Equal(HttpStatusCode.BadRequest, (await setup.Admin.PostAsJsonAsync("/api/production-orders/", write)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(setup.Viewer, "/api/production-orders/", write)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/production-orders/", write with { PlannedQuantity = 0, IdempotencyKey = Key() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/production-orders/", write with { BomId = setup.DraftBom, IdempotencyKey = Key() })).StatusCode);
        var order = await Created(setup.Admin, write);
        Assert.Equal(ProductionStatus.Draft, order.Status);
        Assert.Equal(20m, order.Requirements.Single(x => x.ItemId == setup.Raw).RequiredQuantity);
        Assert.Equal(10m, order.Requirements.Single(x => x.ItemId == setup.Semi).RequiredQuantity);
        Assert.Equal(order.Id, (await Created(setup.Admin, write)).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/production-orders/", write with { PlannedQuantity = 11 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/production-orders/", write with { IdempotencyKey = Key() })).StatusCode);

        using (var scope = setup.Factory.Services.CreateScope())
        {
            var bomDb = scope.ServiceProvider.GetRequiredService<BomDbContext>();
            var second = new Bom { Id = Guid.NewGuid(), ProductId = setup.Product, Code = setup.BomCode, Version = 2,
                BaseQuantity = 1m, BaseUnitId = setup.Unit, Status = BomStatus.Draft, CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow, Lines = [new BomLine { Id = Guid.NewGuid(), Position = 1,
                    ComponentItemId = setup.Raw, Quantity = 99m, UnitId = setup.Unit }] };
            bomDb.Boms.Add(second);
            await bomDb.SaveChangesAsync();
            second.Status = BomStatus.Released;
            await bomDb.SaveChangesAsync();
        }
        order = (await setup.Admin.GetFromJsonAsync<ProductionOrderDto>($"/api/production-orders/{order.Id}"))!;
        Assert.Equal(1, order.BomVersion);
        Assert.Equal(2m, order.Materials.Single(x => x.ItemId == setup.Raw).QuantityPerBom);

        await setup.Open(setup.Raw, 25m);
        var releaseKey = Key();
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/production-orders/{order.Id}/release", new ProductionTransition(releaseKey))).StatusCode);
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inv = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            Assert.Equal(0, await inv.Reservations.CountAsync(x => x.SourceReference == $"WO:{order.Id:N}"));
            Assert.Equal(0m, (await inv.Balances.SingleAsync(x => x.ItemId == setup.Raw && x.WarehouseId == setup.Source)).Reserved);
        }
        await setup.Open(setup.Semi, 12m);
        order = await Post(setup.Admin, $"/api/production-orders/{order.Id}/release", new ProductionTransition(releaseKey));
        Assert.Equal(ProductionStatus.Released, order.Status);
        Assert.Equal(2, order.Requirements.Count(x => x.ReservationId.HasValue));
        Assert.Equal(order.Id, (await Post(setup.Admin, $"/api/production-orders/{order.Id}/release", new ProductionTransition(releaseKey))).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/production-orders/{order.Id}/release", new ProductionTransition(Key()))).StatusCode);
        var rawReservation = order.Requirements.Single(x => x.ItemId == setup.Raw).ReservationId!.Value;
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/inventory/reservations/{rawReservation}/consume",
            new ReservationAction(Key(), 1m, "unrelated"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/inventory/reservations/{rawReservation}/release",
            new ReservationAction(Key(), null, "unrelated"))).StatusCode);
        order = await Post(setup.Admin, $"/api/production-orders/{order.Id}/start", new ProductionTransition(Key()));
        Assert.Equal(ProductionStatus.InProgress, order.Status);
        Assert.NotNull(order.ActualStartUtc);

        using (var scope = setup.Factory.Services.CreateScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            (await catalog.Warehouses.SingleAsync(x => x.Id == setup.Target)).IsActive = false;
            await catalog.SaveChangesAsync();
        }
        var outputKey = Key();
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, $"/api/production-orders/{order.Id}/output",
            new ProductionResultWrite(outputKey, 3m))).StatusCode);
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inv = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            Assert.Equal(0, await inv.Entries.CountAsync(x => x.SourceReference == $"WO:{order.Id:N}"));
            Assert.Equal(20m, (await inv.Reservations.SingleAsync(x => x.Id == rawReservation)).Remaining);
            Assert.Equal(0m, (await scope.ServiceProvider.GetRequiredService<ProductionOrderDbContext>().Orders.SingleAsync(x => x.Id == order.Id)).ProducedQuantity);
        }
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            (await catalog.Warehouses.SingleAsync(x => x.Id == setup.Target)).IsActive = true;
            await catalog.SaveChangesAsync();
        }
        order = await Post(setup.Admin, $"/api/production-orders/{order.Id}/output", new ProductionResultWrite(outputKey, 3m));
        Assert.Equal(3m, order.ProducedQuantity);
        Assert.Equal(7m, order.RemainingQuantity);
        Assert.Equal(ProductionStatus.InProgress, order.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/production-orders/{order.Id}/cancel", new ProductionTransition(Key()))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/production-orders/{order.Id}/output", new ProductionResultWrite(Key(), 8m))).StatusCode);
        Assert.Equal(order.Id, (await Post(setup.Admin, $"/api/production-orders/{order.Id}/output", new ProductionResultWrite(outputKey, 3m))).Id);
        var responses = await Task.WhenAll(
            Send(setup.Admin, $"/api/production-orders/{order.Id}/output", new ProductionResultWrite(Key(), 7m)),
            Send(setup.Admin, $"/api/production-orders/{order.Id}/output", new ProductionResultWrite(Key(), 7m)));
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        order = (await setup.Admin.GetFromJsonAsync<ProductionOrderDto>($"/api/production-orders/{order.Id}"))!;
        Assert.Equal(ProductionStatus.Completed, order.Status);
        Assert.Equal(10m, order.ProducedQuantity);
        Assert.NotNull(order.ActualEndUtc);
        Assert.Equal(2, order.Events.Count(x => x.Kind == "Produced"));
        Assert.Equal(3, order.Events.Single(x => x.Kind == "Produced" && x.OutputQuantity == 3m).InventoryOperationIds.Count);
        var page = await setup.Viewer.GetFromJsonAsync<ProductionPage>($"/api/production-orders/?status=Completed&search={order.Number}&page=1&pageSize=10");
        Assert.Contains(page!.Items, x => x.Id == order.Id);
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inv = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            Assert.Equal((5m, 0m), await Balance(inv, setup.Raw, setup.Source));
            Assert.Equal((2m, 0m), await Balance(inv, setup.Semi, setup.Source));
            Assert.Equal((10m, 0m), await Balance(inv, setup.Product, setup.Target));
            foreach (var balance in await inv.Balances.Where(x => x.ItemId == setup.Raw || x.ItemId == setup.Semi || x.ItemId == setup.Product).ToListAsync())
                Assert.Equal(balance.OnHand, await inv.Entries.Where(x => x.ItemId == balance.ItemId && x.WarehouseId == balance.WarehouseId).SumAsync(x => x.QuantityDelta));
            Assert.Equal(6, await inv.Entries.CountAsync(x => x.SourceReference == $"WO:{order.Id:N}"));
        }
    }

    [PostgresFact]
    public async Task CancellationReleasesAllReservationsBeforeOutput()
    {
        await using var setup = await SetupAsync();
        await setup.Open(setup.Raw, 10m); await setup.Open(setup.Semi, 10m);
        var order = await Created(setup.Admin, setup.Write(4m));
        order = await Post(setup.Admin, $"/api/production-orders/{order.Id}/release", new ProductionTransition(Key()));
        Assert.Equal(8m, order.Requirements.Single(x => x.ItemId == setup.Raw).RequiredQuantity);
        order = await Post(setup.Admin, $"/api/production-orders/{order.Id}/cancel", new ProductionTransition(Key()));
        Assert.Equal(ProductionStatus.Cancelled, order.Status);
        using var scope = setup.Factory.Services.CreateScope();
        var inv = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal((10m, 0m), await Balance(inv, setup.Raw, setup.Source));
        Assert.Equal((10m, 0m), await Balance(inv, setup.Semi, setup.Source));
        Assert.Equal(2, await inv.Reservations.CountAsync(x => x.SourceReference == $"WO:{order.Id:N}" && x.Status == ReservationStatus.Released));
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/production-orders/{order.Id}/start", new ProductionTransition(Key()))).StatusCode);
    }

    private static async Task<(decimal OnHand, decimal Reserved)> Balance(InventoryDbContext db, Guid itemId, Guid warehouseId)
    {
        var row = await db.Balances.SingleAsync(x => x.ItemId == itemId && x.WarehouseId == warehouseId);
        return (row.OnHand, row.Reserved);
    }
    private static string Key() => Guid.NewGuid().ToString("N");
    private static async Task<ProductionOrderDto> Created(HttpClient client, ProductionOrderWrite write)
    {
        var response = await Send(client, "/api/production-orders/", write);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProductionOrderDto>())!;
    }
    private static async Task<ProductionOrderDto> Post<T>(HttpClient client, string path, T body)
    {
        var response = await Send(client, path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProductionOrderDto>())!;
    }
    private static async Task<HttpResponseMessage> Send<T>(HttpClient client, string path, T body)
    {
        var token = await client.GetFromJsonAsync<Csrf>("/api/auth/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token!.Token);
        return await client.SendAsync(request);
    }
    private static async Task<Setup> SetupAsync()
    {
        var database = await IsolatedPostgresDatabase.CreateAsync();
        try
        {
            var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Postgres", database.ConnectionString);
                builder.UseSetting("Bootstrap:Enabled", "false");
            });
            var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
            var viewer = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
            await factory.CreateClient().GetAsync("/health");
            var suffix = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
            var product = Guid.NewGuid(); var raw = Guid.NewGuid(); var semi = Guid.NewGuid(); var unit = Guid.NewGuid();
            var source = Guid.NewGuid(); var target = Guid.NewGuid(); var bomId = Guid.NewGuid(); var draftId = Guid.NewGuid();
            const string password = "StrongPassword123!";
            using (var scope = factory.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
                foreach (var (email, role) in new[] { ($"po-admin-{suffix}@example.test", IdentitySetup.AdminRole),
                    ($"po-viewer-{suffix}@example.test", IdentitySetup.ViewerRole) })
                {
                    var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
                    Assert.True((await users.CreateAsync(user, password)).Succeeded);
                    Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
                }
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                catalog.Units.Add(new Unit { Id = unit, Code = $"KG-{suffix}", Name = "Kilogram", Symbol = "kg" });
                catalog.Items.AddRange(new Item { Id = product, Sku = $"PROD-{suffix}", Name = "Product", Kind = ItemKind.FinishedProduct, BaseUnitId = unit },
                    new Item { Id = raw, Sku = $"RAW-{suffix}", Name = "Raw", Kind = ItemKind.RawMaterial, BaseUnitId = unit },
                    new Item { Id = semi, Sku = $"SEMI-{suffix}", Name = "Semi", Kind = ItemKind.SemiFinished, BaseUnitId = unit });
                catalog.Warehouses.AddRange(new Warehouse { Id = source, Code = $"SRC-{suffix}", Name = "Source" },
                    new Warehouse { Id = target, Code = $"DST-{suffix}", Name = "Target" });
                await catalog.SaveChangesAsync();
                var bomDb = scope.ServiceProvider.GetRequiredService<BomDbContext>();
                var now = DateTime.UtcNow;
                var released = new Bom { Id = bomId, ProductId = product, Code = $"BOM-{suffix}", Version = 1,
                    BaseQuantity = 1m, BaseUnitId = unit, Status = BomStatus.Draft, CreatedAtUtc = now, UpdatedAtUtc = now,
                    Lines = [new BomLine { Id = Guid.NewGuid(), Position = 1, ComponentItemId = raw, Quantity = 2m, UnitId = unit },
                        new BomLine { Id = Guid.NewGuid(), Position = 2, ComponentItemId = semi, Quantity = 1m, UnitId = unit }] };
                bomDb.Boms.AddRange(released,
                    new Bom { Id = draftId, ProductId = product, Code = $"BOM-{suffix}", Version = 3,
                        BaseQuantity = 1m, BaseUnitId = unit, Status = BomStatus.Draft, CreatedAtUtc = now, UpdatedAtUtc = now,
                        Lines = [new BomLine { Id = Guid.NewGuid(), Position = 1, ComponentItemId = raw, Quantity = 1m, UnitId = unit }] });
                await bomDb.SaveChangesAsync();
                released.Status = BomStatus.Released;
                await bomDb.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.OK, (await Send(admin, "/api/auth/login", new { email = $"po-admin-{suffix}@example.test", password })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Send(viewer, "/api/auth/login", new { email = $"po-viewer-{suffix}@example.test", password })).StatusCode);
            return new Setup(factory, admin, viewer, database, product, raw, semi, unit, source, target, bomId, draftId, $"BOM-{suffix}");
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }
    private sealed record Csrf(string Token);
    private sealed record Setup(WebApplicationFactory<Program> Factory, HttpClient Admin, HttpClient Viewer, IsolatedPostgresDatabase Database,
        Guid Product, Guid Raw, Guid Semi, Guid Unit, Guid Source, Guid Target, Guid Bom, Guid DraftBom, string BomCode) : IAsyncDisposable
    {
        public ProductionOrderWrite Write(decimal quantity) => new(Key(), $"WO-{Guid.NewGuid():N}", Product, Bom, quantity,
            Source, Target, null, null, "Integration test");
        public async Task Open(Guid item, decimal amount)
        {
            var response = await Send(Admin, "/api/inventory/opening-balances",
                new StockWrite(Key(), item, Source, amount, Unit, "Production test opening", null));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        public async ValueTask DisposeAsync() { Admin.Dispose(); Viewer.Dispose(); await Factory.DisposeAsync(); await Database.DisposeAsync(); }
    }
}
