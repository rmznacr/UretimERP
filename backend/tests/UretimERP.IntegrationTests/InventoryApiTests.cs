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

namespace UretimERP.IntegrationTests;

public class InventoryApiTests
{
    [PostgresFact]
    public async Task PostingReservationReversalAndSecurity()
    {
        await using var setup = await SetupAsync();
        var stock = setup.Stock(10m);
        Assert.Equal(HttpStatusCode.Unauthorized, (await setup.Factory.CreateClient().GetAsync("/api/inventory/balances")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await setup.Admin.PostAsJsonAsync("/api/inventory/receipts", stock)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(setup.Viewer, "/api/inventory/receipts", stock)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await setup.Viewer.GetAsync("/api/inventory/balances")).StatusCode);
        var opening = await Post(setup.Admin, "/api/inventory/opening-balances", stock);
        Assert.Equal(10m, Assert.Single(opening.Balances).OnHand);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/inventory/opening-balances", stock with { IdempotencyKey = Key() })).StatusCode);
        var duplicate = await Post(setup.Admin, "/api/inventory/opening-balances", stock);
        Assert.Equal(opening.Id, duplicate.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/inventory/receipts", stock)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/inventory/opening-balances", stock with { Quantity = 2 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/inventory/receipts", stock with { IdempotencyKey = Key(), Quantity = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/inventory/receipts", stock with { IdempotencyKey = Key(), UnitId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/inventory/receipts", stock with { IdempotencyKey = Key(), ItemId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/inventory/reservations", setup.Reserve(11m))).StatusCode);

        var receipt = await Post(setup.Admin, "/api/inventory/receipts", stock with { IdempotencyKey = Key(), Quantity = 5 });
        Assert.Equal(15m, Assert.Single(receipt.Balances).OnHand);
        var reservation = await Post(setup.Admin, "/api/inventory/reservations", setup.Reserve(6m));
        Assert.Equal(9m, Assert.Single(reservation.Balances).Available);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/inventory/issues", stock with { IdempotencyKey = Key(), Quantity = 10 })).StatusCode);
        var issue = await Post(setup.Admin, "/api/inventory/issues", stock with { IdempotencyKey = Key(), Quantity = 4 });
        Assert.Equal(11m, Assert.Single(issue.Balances).OnHand);
        var consumed = await Post(setup.Admin, $"/api/inventory/reservations/{reservation.Reservation!.Id}/consume", new ReservationAction(Key(), 3m, "production test"));
        Assert.Equal(8m, Assert.Single(consumed.Balances).OnHand);
        Assert.Equal(3m, Assert.Single(consumed.Balances).Reserved);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/inventory/reservations/{reservation.Reservation.Id}/consume", new ReservationAction(Key(), 4m, null))).StatusCode);
        var reversed = await Post(setup.Admin, $"/api/inventory/operations/{consumed.Id}/reverse", new ReversalWrite(Key(), "correction"));
        Assert.Equal(11m, Assert.Single(reversed.Balances).OnHand);
        Assert.Equal(6m, Assert.Single(reversed.Balances).Reserved);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/inventory/operations/{consumed.Id}/reverse", new ReversalWrite(Key(), "again"))).StatusCode);
        var released = await Post(setup.Admin, $"/api/inventory/reservations/{reservation.Reservation.Id}/release", new ReservationAction(Key(), null, "cancel"));
        Assert.Equal(11m, Assert.Single(released.Balances).Available);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, $"/api/inventory/reservations/{reservation.Reservation.Id}/release", new ReservationAction(Key(), 1m, "cancel"))).StatusCode);
        var entries = await setup.Admin.GetFromJsonAsync<InventoryPage<EntryDto>>($"/api/inventory/entries?itemId={setup.Item}&pageSize=100");
        Assert.Equal(5, entries!.Total);
        Assert.Equal(11m, entries.Items.Sum(x => x.QuantityDelta));
        using var scope = setup.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var persisted = await db.Balances.SingleAsync(x => x.ItemId == setup.Item && x.WarehouseId == setup.Warehouse);
        Assert.Equal(11m, persisted.OnHand);
        Assert.Equal(0m, persisted.Reserved);
        var entry = await db.Entries.FirstAsync(x => x.OperationId == receipt.Id);
        entry.QuantityDelta = 999m;
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        using (var catalogScope = setup.Factory.Services.CreateScope())
        {
            var catalog = catalogScope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            (await catalog.Items.SingleAsync(x => x.Id == setup.Item)).IsActive = false;
            await catalog.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/inventory/receipts", stock with { IdempotencyKey = Key() })).StatusCode);
        using (var catalogScope = setup.Factory.Services.CreateScope())
        {
            var catalog = catalogScope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            (await catalog.Items.SingleAsync(x => x.Id == setup.Item)).IsActive = true;
            (await catalog.Warehouses.SingleAsync(x => x.Id == setup.Warehouse)).IsActive = false;
            await catalog.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/inventory/receipts", stock with { IdempotencyKey = Key() })).StatusCode);
    }

    [PostgresFact]
    public async Task TransferRollbackConcurrencyAndIdempotency()
    {
        await using var setup = await SetupAsync();
        var opening = await Post(setup.Admin, "/api/inventory/opening-balances", setup.Stock(5m));
        var transfer = new TransferWrite(Key(), setup.Item, setup.Warehouse, setup.OtherWarehouse, 8m, setup.Unit, "move", null);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/inventory/transfers", transfer)).StatusCode);
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            Assert.Equal(5m, (await db.Balances.SingleAsync(x => x.ItemId == setup.Item && x.WarehouseId == setup.Warehouse)).OnHand);
            Assert.False(await db.Balances.AnyAsync(x => x.ItemId == setup.Item && x.WarehouseId == setup.OtherWarehouse));
            Assert.Equal(1, await db.Entries.CountAsync(x => x.ItemId == setup.Item));
        }
        var moved = await Post(setup.Admin, "/api/inventory/transfers", transfer with { IdempotencyKey = Key(), Quantity = 2 });
        Assert.Equal(2, moved.Entries.Count);
        Assert.Equal(moved.Id, (await Post(setup.Admin, "/api/inventory/transfers", transfer with { IdempotencyKey = moved.IdempotencyKey, Quantity = 2 })).Id);
        var a = setup.Stock(2m) with { IdempotencyKey = Key() };
        var b = setup.Stock(2m) with { IdempotencyKey = Key() };
        var replies = await Task.WhenAll(Send(setup.Admin, "/api/inventory/issues", a), Send(setup.Admin, "/api/inventory/issues", b));
        Assert.Single(replies, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Single(replies, x => x.StatusCode == HttpStatusCode.Conflict);
        using var verifyScope = setup.Factory.Services.CreateScope();
        var verify = verifyScope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(1m, (await verify.Balances.SingleAsync(x => x.ItemId == setup.Item && x.WarehouseId == setup.Warehouse)).OnHand);
        Assert.Equal(2m, (await verify.Balances.SingleAsync(x => x.ItemId == setup.Item && x.WarehouseId == setup.OtherWarehouse)).OnHand);
        Assert.Equal(2, await verify.Entries.CountAsync(x => x.OperationId == moved.Id));
    }

    [PostgresFact]
    public async Task TransferTargetOverflowRollsBackSourceDebit()
    {
        await using var setup = await SetupAsync();
        await Post(setup.Admin, "/api/inventory/opening-balances", setup.Stock(3m));
        await Post(setup.Admin, "/api/inventory/opening-balances", setup.Stock(InventoryRules.MaxQuantity) with
        { IdempotencyKey = Key(), WarehouseId = setup.OtherWarehouse });
        var transfer = new TransferWrite(Key(), setup.Item, setup.Warehouse, setup.OtherWarehouse, 1m, setup.Unit, null, null);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/inventory/transfers", transfer)).StatusCode);
        using var scope = setup.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(3m, (await db.Balances.SingleAsync(x => x.ItemId == setup.Item && x.WarehouseId == setup.Warehouse)).OnHand);
        Assert.Equal(InventoryRules.MaxQuantity, (await db.Balances.SingleAsync(x => x.ItemId == setup.Item && x.WarehouseId == setup.OtherWarehouse)).OnHand);
        Assert.Equal(2, await db.Entries.CountAsync(x => x.ItemId == setup.Item));
    }

    private static string Key() => Guid.NewGuid().ToString("N");
    private static async Task<OperationDto> Post<T>(HttpClient client, string path, T body)
    {
        var response = await Send(client, path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OperationDto>())!;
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
            var suffix = Guid.NewGuid().ToString("N")[..10];
            const string password = "StrongPassword123!";
            var item = Guid.NewGuid(); var unit = Guid.NewGuid(); var warehouse = Guid.NewGuid(); var other = Guid.NewGuid();
            using (var scope = factory.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
                foreach (var (email, role) in new[] { ($"inventory-admin-{suffix}@example.test", IdentitySetup.AdminRole), ($"inventory-viewer-{suffix}@example.test", IdentitySetup.ViewerRole) })
                {
                    var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
                    Assert.True((await users.CreateAsync(user, password)).Succeeded);
                    Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
                }
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                catalog.Units.Add(new Unit { Id = unit, Code = $"KG-{suffix.ToUpperInvariant()}", Name = "Kilogram", Symbol = "kg" });
                catalog.Items.Add(new Item { Id = item, Sku = $"RAW-{suffix.ToUpperInvariant()}", Name = "Raw", Kind = ItemKind.RawMaterial, BaseUnitId = unit });
                catalog.Warehouses.AddRange(new Warehouse { Id = warehouse, Code = $"A-{suffix.ToUpperInvariant()}", Name = "A" },
                    new Warehouse { Id = other, Code = $"B-{suffix.ToUpperInvariant()}", Name = "B" });
                await catalog.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.OK, (await Send(admin, "/api/auth/login", new { email = $"inventory-admin-{suffix}@example.test", password })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Send(viewer, "/api/auth/login", new { email = $"inventory-viewer-{suffix}@example.test", password })).StatusCode);
            return new Setup(factory, admin, viewer, database, item, unit, warehouse, other);
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }
    private sealed record Csrf(string Token);
    private sealed record Setup(WebApplicationFactory<Program> Factory, HttpClient Admin, HttpClient Viewer, IsolatedPostgresDatabase Database,
        Guid Item, Guid Unit, Guid Warehouse, Guid OtherWarehouse) : IAsyncDisposable
    {
        public StockWrite Stock(decimal amount) => new(Key(), Item, Warehouse, amount, Unit, "test", null);
        public ReservationWrite Reserve(decimal amount) => new(Key(), Item, Warehouse, amount, Unit, "test", null);
        public async ValueTask DisposeAsync() { Admin.Dispose(); Viewer.Dispose(); await Factory.DisposeAsync(); await Database.DisposeAsync(); }
    }
}
