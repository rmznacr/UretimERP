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
using UretimERP.Modules.Procurement;

namespace UretimERP.IntegrationTests;

public class ProcurementApiTests
{
    [PostgresFact]
    public async Task ReceiptLifecycleIsAtomicIdempotentConcurrentAndSecured()
    {
        await using var setup = await SetupAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await setup.Factory.CreateClient().GetAsync("/api/purchase-orders/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await setup.Viewer.GetAsync("/api/purchase-orders/")).StatusCode);
        var write = setup.Write();
        Assert.Equal(HttpStatusCode.BadRequest, (await setup.Admin.PostAsJsonAsync("/api/purchase-orders/", write)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(setup.Viewer, "/api/purchase-orders/", write)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/purchase-orders/", write with { SupplierId = Guid.NewGuid(), IdempotencyKey = Key() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, "/api/purchase-orders/", write with { Lines = [new PurchaseLineWrite(Guid.NewGuid(), 10, setup.Unit, 2)], IdempotencyKey = Key() })).StatusCode);
        var order = await Created(setup.Admin, write);
        Assert.Equal(PurchaseStatus.Draft, order.Status);
        Assert.Equal(35m, order.TotalAmount);
        Assert.Equal(order.Id, (await Created(setup.Admin, write)).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/purchase-orders/", write with { Currency = "USD" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, "/api/purchase-orders/", write with { IdempotencyKey = Key() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/purchase-orders/{order.Id}/receive",
            new PurchaseReceiptWrite(Key(), "REC-UNCONFIRMED", [new PurchaseReceiptLine(order.Lines[0].Id, 1)]))).StatusCode);
        order = await Post(setup.Admin, $"/api/purchase-orders/{order.Id}/confirm", new PurchaseTransition(Key()));
        Assert.Equal(PurchaseStatus.Confirmed, order.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/purchase-orders/{order.Id}/confirm", new PurchaseTransition(Key()))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/purchase-orders/{order.Id}/receive",
            new PurchaseReceiptWrite(Key(), "REC-OVER", [new PurchaseReceiptLine(order.Lines[0].Id, 11)]))).StatusCode);

        using (var scope = setup.Factory.Services.CreateScope())
        {
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            (await catalog.Items.SingleAsync(x => x.Id == setup.Other)).IsActive = false;
            await catalog.SaveChangesAsync();
        }
        var firstLine = order.Lines.Single(x => x.ItemId == setup.Raw);
        var secondLine = order.Lines.Single(x => x.ItemId == setup.Other);
        var receipt = new PurchaseReceiptWrite(Key(), "REC-ROLLBACK-" + setup.Suffix,
            [new PurchaseReceiptLine(firstLine.Id, 4), new PurchaseReceiptLine(secondLine.Id, 2)]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(setup.Admin, $"/api/purchase-orders/{order.Id}/receive", receipt)).StatusCode);
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inv = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            Assert.Equal(0, await inv.Entries.CountAsync(x => x.SourceReference == $"PO:{order.Id:N}:{receipt.Reference}"));
            Assert.Equal(0m, (await scope.ServiceProvider.GetRequiredService<ProcurementDbContext>().Lines.SingleAsync(x => x.Id == firstLine.Id)).ReceivedQuantity);
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            (await catalog.Items.SingleAsync(x => x.Id == setup.Other)).IsActive = true;
            await catalog.SaveChangesAsync();
        }
        order = await Post(setup.Admin, $"/api/purchase-orders/{order.Id}/receive", receipt);
        Assert.Equal(PurchaseStatus.PartiallyReceived, order.Status);
        Assert.Equal(4m, order.Lines.Single(x => x.Id == firstLine.Id).ReceivedQuantity);
        Assert.Equal(2m, order.Lines.Single(x => x.Id == secondLine.Id).ReceivedQuantity);
        Assert.Equal(order.Id, (await Post(setup.Admin, $"/api/purchase-orders/{order.Id}/receive", receipt)).Id);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/purchase-orders/{order.Id}/receive",
            receipt with { IdempotencyKey = Key() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/purchase-orders/{order.Id}/cancel", new PurchaseTransition(Key()))).StatusCode);
        var responses = await Task.WhenAll(
            Send(setup.Admin, $"/api/purchase-orders/{order.Id}/receive", new PurchaseReceiptWrite(Key(), "REC-A-" + setup.Suffix, [new PurchaseReceiptLine(firstLine.Id, 6)])),
            Send(setup.Admin, $"/api/purchase-orders/{order.Id}/receive", new PurchaseReceiptWrite(Key(), "REC-B-" + setup.Suffix, [new PurchaseReceiptLine(firstLine.Id, 6)])));
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict);
        order = (await setup.Admin.GetFromJsonAsync<PurchaseDto>($"/api/purchase-orders/{order.Id}"))!;
        Assert.Equal(10m, order.Lines.Single(x => x.Id == firstLine.Id).ReceivedQuantity);
        Assert.Equal(PurchaseStatus.PartiallyReceived, order.Status);
        order = await Post(setup.Admin, $"/api/purchase-orders/{order.Id}/receive",
            new PurchaseReceiptWrite(Key(), "REC-FINAL-" + setup.Suffix, [new PurchaseReceiptLine(secondLine.Id, 3)]));
        Assert.Equal(PurchaseStatus.Received, order.Status);
        var page = await setup.Viewer.GetFromJsonAsync<PurchasePage>($"/api/purchase-orders/?status=Received&search={order.Number}");
        Assert.Contains(page!.Items, x => x.Id == order.Id);
        using (var scope = setup.Factory.Services.CreateScope())
        {
            var inv = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            Assert.Equal(10m, (await inv.Balances.SingleAsync(x => x.ItemId == setup.Raw && x.WarehouseId == setup.Warehouse)).OnHand);
            Assert.Equal(5m, (await inv.Balances.SingleAsync(x => x.ItemId == setup.Other && x.WarehouseId == setup.Warehouse)).OnHand);
            foreach (var balance in await inv.Balances.Where(x => x.WarehouseId == setup.Warehouse).ToListAsync())
                Assert.Equal(balance.OnHand, await inv.Entries.Where(x => x.ItemId == balance.ItemId && x.WarehouseId == balance.WarehouseId).SumAsync(x => x.QuantityDelta));
            Assert.Equal(4, await inv.Entries.CountAsync(x => x.SourceReference != null && x.SourceReference.StartsWith($"PO:{order.Id:N}:")));
        }
    }

    [PostgresFact]
    public async Task UnreceivedOrderCancelsWithoutStock()
    {
        await using var setup = await SetupAsync();
        var order = await Created(setup.Admin, setup.Write());
        order = await Post(setup.Admin, $"/api/purchase-orders/{order.Id}/confirm", new PurchaseTransition(Key()));
        order = await Post(setup.Admin, $"/api/purchase-orders/{order.Id}/cancel", new PurchaseTransition(Key()));
        Assert.Equal(PurchaseStatus.Cancelled, order.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await Send(setup.Admin, $"/api/purchase-orders/{order.Id}/receive",
            new PurchaseReceiptWrite(Key(), "REC-CANCEL-" + setup.Suffix, [new PurchaseReceiptLine(order.Lines[0].Id, 1)]))).StatusCode);
        using var scope = setup.Factory.Services.CreateScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Entries.CountAsync(x => x.SourceReference != null && x.SourceReference.StartsWith($"PO:{order.Id:N}:")));
    }

    private static string Key() => Guid.NewGuid().ToString("N");
    private static async Task<PurchaseDto> Created(HttpClient client, PurchaseWrite body)
    {
        var response = await Send(client, "/api/purchase-orders/", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PurchaseDto>())!;
    }
    private static async Task<PurchaseDto> Post<T>(HttpClient client, string path, T body)
    {
        var response = await Send(client, path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PurchaseDto>())!;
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
            var raw = Guid.NewGuid(); var other = Guid.NewGuid(); var unit = Guid.NewGuid();
            var supplier = Guid.NewGuid(); var warehouse = Guid.NewGuid();
            const string password = "StrongPassword123!";
            using (var scope = factory.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
                foreach (var (email, role) in new[] { ($"buy-admin-{suffix}@example.test", IdentitySetup.AdminRole),
                    ($"buy-viewer-{suffix}@example.test", IdentitySetup.ViewerRole) })
                {
                    var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
                    Assert.True((await users.CreateAsync(user, password)).Succeeded);
                    Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
                }
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                catalog.Units.Add(new Unit { Id = unit, Code = $"KG-{suffix}", Name = "Kilogram", Symbol = "kg" });
                catalog.Items.AddRange(new Item { Id = raw, Sku = $"RAW-{suffix}", Name = "Raw", Kind = ItemKind.RawMaterial, BaseUnitId = unit },
                    new Item { Id = other, Sku = $"OTHER-{suffix}", Name = "Other", Kind = ItemKind.Consumable, BaseUnitId = unit });
                catalog.Suppliers.Add(new Supplier { Id = supplier, Code = $"SUP-{suffix}", CompanyName = "Test supplier" });
                catalog.Warehouses.Add(new Warehouse { Id = warehouse, Code = $"WH-{suffix}", Name = "Warehouse" });
                catalog.ItemSuppliers.AddRange(new ItemSupplier { ItemId = raw, SupplierId = supplier },
                    new ItemSupplier { ItemId = other, SupplierId = supplier });
                await catalog.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.OK, (await Send(admin, "/api/auth/login", new { email = $"buy-admin-{suffix}@example.test", password })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Send(viewer, "/api/auth/login", new { email = $"buy-viewer-{suffix}@example.test", password })).StatusCode);
            return new Setup(factory, admin, viewer, database, raw, other, unit, supplier, warehouse, suffix);
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }
    private sealed record Csrf(string Token);
    private sealed record Setup(WebApplicationFactory<Program> Factory, HttpClient Admin, HttpClient Viewer, IsolatedPostgresDatabase Database,
        Guid Raw, Guid Other, Guid Unit, Guid Supplier, Guid Warehouse, string Suffix) : IAsyncDisposable
    {
        public PurchaseWrite Write() => new(Key(), $"PO-{Guid.NewGuid():N}", Supplier,
            new DateOnly(2026, 10, 23), new DateOnly(2026, 11, 1), Warehouse, "TRY", "Integration test",
            [new PurchaseLineWrite(Raw, 10, Unit, 2), new PurchaseLineWrite(Other, 5, Unit, 3)]);
        public async ValueTask DisposeAsync() { Admin.Dispose(); Viewer.Dispose(); await Factory.DisposeAsync(); await Database.DisposeAsync(); }
    }
}
