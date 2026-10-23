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
using UretimERP.Modules.Sales;

namespace UretimERP.IntegrationTests;

public class SalesApiTests
{
    [PostgresFact]
    public async Task NoStockDemandAllocationShipmentAndLedgerAreAtomicAndIdempotent()
    {
        await using var setup = await SetupAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await setup.Factory.CreateClient().GetAsync("/api/sales-orders/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await setup.Viewer.GetAsync("/api/sales-orders/")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await setup.Admin.PostAsJsonAsync("/api/customers/", setup.CustomerWrite())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(setup.Viewer, "/api/customers/", setup.CustomerWrite())).StatusCode);
        var customerResponse = await Send(setup.Admin, "/api/customers/", setup.CustomerWrite());
        Assert.Equal(HttpStatusCode.Created, customerResponse.StatusCode);
        var customer = (await customerResponse.Content.ReadFromJsonAsync<CustomerDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/customers/", setup.CustomerWrite())).StatusCode);
        var customerPage = await setup.Viewer.GetFromJsonAsync<SalesPage<CustomerDto>>($"/api/customers/?search={customer.Code}");
        Assert.Contains(customerPage!.Items, x => x.Id == customer.Id);
        var write = setup.OrderWrite(customer.Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/sales-orders/", write with { CustomerId = Guid.NewGuid(), IdempotencyKey = Key() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/sales-orders/", write with { Lines = [new SalesLineWrite(setup.Raw, 10, setup.Unit, 2)], IdempotencyKey = Key() })).StatusCode);
        var order = await Created(setup.Admin, write);
        Assert.Equal(SalesStatus.Draft, order.Status);
        Assert.Equal(20m, order.TotalAmount);
        Assert.Equal(order.Id, (await Created(setup.Admin, write)).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/sales-orders/", write with { Currency = "USD" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/sales-orders/", write with { IdempotencyKey = Key() })).StatusCode);
        var line = order.Lines.Single();
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/sales-orders/{order.Id}/allocate", new SalesAllocationWrite(Key(), line.Id, 1))).StatusCode);
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/confirm", new SalesTransition(Key()));
        Assert.Equal(SalesStatus.Confirmed, order.Status);
        Assert.Equal(10m, order.Lines[0].OpenDemand);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/sales-orders/{order.Id}/allocate", new SalesAllocationWrite(Key(), line.Id, 1))).StatusCode);
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
            await inventory.PostStockAsync(MovementKind.Receipt, new StockWrite(Key(), setup.Finished,
                setup.Warehouse, 6, setup.Unit, "Synthetic test receipt", null), setup.AdminId);
        }
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/allocate", new SalesAllocationWrite(Key(), line.Id, 4));
        Assert.Equal(4m, order.Lines[0].AllocatedQuantity);
        Assert.Equal(6m, order.Lines[0].OpenDemand);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/sales-orders/{order.Id}/allocate", new SalesAllocationWrite(Key(), line.Id, 3))).StatusCode);
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/allocate", new SalesAllocationWrite(Key(), line.Id, 2));
        var reservation = order.Lines[0].Allocations[0].InventoryReservationId;
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/inventory/reservations/{reservation}/consume", new ReservationAction(Key(), 1, "Other order"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/sales-orders/{order.Id}/ship", new SalesShipmentWrite(Key(), "SHIP-OVER-" + setup.Suffix, [new SalesShipmentLine(line.Id, 7)]))).StatusCode);
        var ship = new SalesShipmentWrite(Key(), "SHIP-PART-" + setup.Suffix, [new SalesShipmentLine(line.Id, 3)]);
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/ship", ship);
        Assert.Equal(SalesStatus.PartiallyShipped, order.Status);
        Assert.Equal(3m, order.Lines[0].ShippedQuantity);
        Assert.Equal(order.Id, (await Post(setup.Admin, $"/api/sales-orders/{order.Id}/ship", ship)).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/sales-orders/{order.Id}/ship", ship with { IdempotencyKey = Key() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/sales-orders/{order.Id}/cancel", new SalesTransition(Key()))).StatusCode);
        var responses = await Task.WhenAll(
            Send(setup.Admin, $"/api/sales-orders/{order.Id}/ship", new SalesShipmentWrite(Key(), "SHIP-A-" + setup.Suffix, [new SalesShipmentLine(line.Id, 3)])),
            Send(setup.Admin, $"/api/sales-orders/{order.Id}/ship", new SalesShipmentWrite(Key(), "SHIP-B-" + setup.Suffix, [new SalesShipmentLine(line.Id, 3)])));
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inv = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var balance = await inv.Balances.SingleAsync(x => x.ItemId == setup.Finished && x.WarehouseId == setup.Warehouse);
            Assert.Equal(0m, balance.OnHand);
            Assert.Equal(0m, balance.Reserved);
            Assert.Equal(balance.OnHand, await inv.Entries.Where(x => x.ItemId == setup.Finished && x.WarehouseId == setup.Warehouse).SumAsync(x => x.QuantityDelta));
        }
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
            await inventory.PostStockAsync(MovementKind.Receipt, new StockWrite(Key(), setup.Finished,
                setup.Warehouse, 4, setup.Unit, "Synthetic final receipt", null), setup.AdminId);
        }
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/allocate", new SalesAllocationWrite(Key(), line.Id, 4));
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/ship", new SalesShipmentWrite(Key(), "SHIP-FINAL-" + setup.Suffix, [new SalesShipmentLine(line.Id, 4)]));
        Assert.Equal(SalesStatus.Shipped, order.Status);
        Assert.Equal(10m, order.Lines[0].ShippedQuantity);
        Assert.Equal(0m, order.Lines[0].RemainingQuantity);
        var page = await setup.Viewer.GetFromJsonAsync<SalesPage<SalesDto>>($"/api/sales-orders/?status=Shipped&search={order.Number}");
        Assert.Contains(page!.Items, x => x.Id == order.Id);
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inv = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            var balance = await inv.Balances.SingleAsync(x => x.ItemId == setup.Finished && x.WarehouseId == setup.Warehouse);
            Assert.Equal(0m, balance.OnHand);
            Assert.Equal(balance.OnHand, await inv.Entries.Where(x => x.ItemId == setup.Finished && x.WarehouseId == setup.Warehouse).SumAsync(x => x.QuantityDelta));
            Assert.Equal(4, await inv.Entries.CountAsync(x => x.SourceReference != null && x.SourceReference.StartsWith($"SO:{order.Id:N}:")));
        }
    }

    [PostgresFact]
    public async Task CancelBeforeShipmentReleasesOnlyOwnReservation()
    {
        await using var setup = await SetupAsync();
        var customer = (await (await Send(setup.Admin, "/api/customers/", setup.CustomerWrite())).Content.ReadFromJsonAsync<CustomerDto>())!;
        using (var scope = setup.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<InventoryService>().PostStockAsync(MovementKind.Receipt,
                new StockWrite(Key(), setup.Finished, setup.Warehouse, 5, setup.Unit, "Synthetic", null), setup.AdminId);
        var order = await Created(setup.Admin, setup.OrderWrite(customer.Id));
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/confirm", new SalesTransition(Key()));
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/allocate", new SalesAllocationWrite(Key(), order.Lines[0].Id, 5));
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/cancel", new SalesTransition(Key()));
        Assert.Equal(SalesStatus.Cancelled, order.Status);
        using var scope2 = setup.Factory.Services.CreateScope();
        var balance = await scope2.ServiceProvider.GetRequiredService<InventoryDbContext>().Balances.SingleAsync(x => x.ItemId == setup.Finished && x.WarehouseId == setup.Warehouse);
        Assert.Equal(5m, balance.OnHand - balance.Reserved);
        Assert.Equal(0m, balance.Reserved);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/sales-orders/{order.Id}/ship", new SalesShipmentWrite(Key(), "SHIP-CANCEL-" + setup.Suffix, [new SalesShipmentLine(order.Lines[0].Id, 1)]))).StatusCode);
    }

    [PostgresFact]
    public async Task SecondInventoryFailureRollsBackFirstShipmentLine()
    {
        await using var setup = await SetupAsync();
        var customer = (await (await Send(setup.Admin, "/api/customers/", setup.CustomerWrite())).Content.ReadFromJsonAsync<CustomerDto>())!;
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
            foreach (var item in new[] { setup.Finished, setup.FinishedTwo })
                await inventory.PostStockAsync(MovementKind.Receipt,
                    new StockWrite(Key(), item, setup.Warehouse, 2, setup.Unit, "Synthetic", null), setup.AdminId);
        }
        var order = await Created(setup.Admin, setup.OrderWrite(customer.Id) with
        {
            Lines = [new SalesLineWrite(setup.Finished, 2, setup.Unit, 2),
                new SalesLineWrite(setup.FinishedTwo, 2, setup.Unit, 3)]
        });
        order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/confirm", new SalesTransition(Key()));
        foreach (var line in order.Lines.ToArray())
            order = await Post(setup.Admin, $"/api/sales-orders/{order.Id}/allocate", new SalesAllocationWrite(Key(), line.Id, 2));
        var ordered = order.Lines.OrderBy(x => x.ItemId).ToArray();
        var second = ordered[1];
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>();
            await inventory.ReleaseForSalesAsync(second.Allocations.Single().InventoryReservationId,
                new ReservationAction(Key(), null, "Synthetic drift for rollback test"), setup.AdminId,
                $"SO:{order.Id:N}:{second.Id:N}");
        }
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/sales-orders/{order.Id}/ship",
            new SalesShipmentWrite(Key(), "SHIP-ROLLBACK-" + setup.Suffix,
                ordered.Select(x => new SalesShipmentLine(x.Id, 2)).ToArray()))).StatusCode);
        using var verify = setup.Factory.Services.CreateScope();
        var inventoryDb = verify.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(0, await inventoryDb.Entries.CountAsync(x => x.SourceReference != null && x.SourceReference.StartsWith($"SO:{order.Id:N}:")));
        var firstBalance = await inventoryDb.Balances.SingleAsync(x => x.ItemId == ordered[0].ItemId && x.WarehouseId == setup.Warehouse);
        Assert.Equal(2m, firstBalance.OnHand);
        Assert.Equal(2m, firstBalance.Reserved);
        var persisted = await verify.ServiceProvider.GetRequiredService<SalesDbContext>().Orders.Include(x => x.Lines).SingleAsync(x => x.Id == order.Id);
        Assert.All(persisted.Lines, line => Assert.Equal(0m, line.ShippedQuantity));
    }

    private static string Key() => Guid.NewGuid().ToString("N");
    private static async Task<SalesDto> Created(HttpClient client, SalesWrite body)
    {
        var response = await Send(client, "/api/sales-orders/", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SalesDto>())!;
    }
    private static async Task<SalesDto> Post<T>(HttpClient client, string path, T body)
    {
        var response = await Send(client, path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SalesDto>())!;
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
            var finished = Guid.NewGuid(); var finishedTwo = Guid.NewGuid(); var raw = Guid.NewGuid(); var unit = Guid.NewGuid(); var warehouse = Guid.NewGuid();
            const string password = "StrongPassword123!";
            Guid adminId;
            using (var scope = factory.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
                foreach (var (email, role) in new[] { ($"sales-admin-{suffix}@example.test", IdentitySetup.AdminRole),
                    ($"sales-viewer-{suffix}@example.test", IdentitySetup.ViewerRole) })
                {
                    var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
                    Assert.True((await users.CreateAsync(user, password)).Succeeded);
                    Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
                }
                adminId = (await users.FindByEmailAsync($"sales-admin-{suffix}@example.test"))!.Id;
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                catalog.Units.Add(new Unit { Id = unit, Code = $"EA-{suffix}", Name = "Each", Symbol = "ea" });
                catalog.Items.AddRange(new Item { Id = finished, Sku = $"FIN-{suffix}", Name = "Finished", Kind = ItemKind.FinishedProduct, BaseUnitId = unit },
                    new Item { Id = finishedTwo, Sku = $"FIN2-{suffix}", Name = "Finished two", Kind = ItemKind.FinishedProduct, BaseUnitId = unit },
                    new Item { Id = raw, Sku = $"RAW-{suffix}", Name = "Raw", Kind = ItemKind.RawMaterial, BaseUnitId = unit });
                catalog.Warehouses.Add(new Warehouse { Id = warehouse, Code = $"WH-{suffix}", Name = "Warehouse" });
                await catalog.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.OK, (await Send(admin, "/api/auth/login", new { email = $"sales-admin-{suffix}@example.test", password })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Send(viewer, "/api/auth/login", new { email = $"sales-viewer-{suffix}@example.test", password })).StatusCode);
            return new Setup(factory, admin, viewer, database, adminId, finished, finishedTwo, raw, unit, warehouse, suffix);
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }
    private sealed record Csrf(string Token);
    private sealed record Setup(WebApplicationFactory<Program> Factory, HttpClient Admin, HttpClient Viewer, IsolatedPostgresDatabase Database,
        Guid AdminId, Guid Finished, Guid FinishedTwo, Guid Raw, Guid Unit, Guid Warehouse, string Suffix) : IAsyncDisposable
    {
        public CustomerWrite CustomerWrite() => new($"CUS-{Suffix}", "Test customer", "Contact", "contact@example.test", null, true);
        public SalesWrite OrderWrite(Guid customerId) => new(Key(), $"SO-{Guid.NewGuid():N}", customerId,
            new DateOnly(2026, 10, 23), new DateOnly(2026, 11, 1), Warehouse, "TRY", "Integration test",
            [new SalesLineWrite(Finished, 10, Unit, 2)]);
        public async ValueTask DisposeAsync() { Admin.Dispose(); Viewer.Dispose(); await Factory.DisposeAsync(); await Database.DisposeAsync(); }
    }
}
