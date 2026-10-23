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
using UretimERP.Modules.Planning;
using UretimERP.Modules.ProductionOrders;
using UretimERP.Modules.Procurement;
using UretimERP.Modules.Reporting;
using UretimERP.Modules.Sales;

namespace UretimERP.IntegrationTests;

public class M8EndToEndTests
{
    [PostgresFact]
    public async Task PurchaseProductionShipmentAndPlanningReconcileInOneIsolatedDatabase()
    {
        await using var database = await IsolatedPostgresDatabase.CreateAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", database.ConnectionString);
            builder.UseSetting("Bootstrap:Enabled", "false");
        });
        using var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/health")).StatusCode);
        const string email = "m8-e2e-admin@example.test";
        const string password = "StrongPassword123!";
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, IdentitySetup.AdminRole)).Succeeded);
        }
        await Ok(admin, "/api/auth/login", new { email, password });

        var unit = await Created<UnitDto>(admin, "/api/catalog/units", new UnitWrite("EA-E2E", "Each", "ea", true));
        var warehouse = await Created<WarehouseDto>(admin, "/api/catalog/warehouses",
            new WarehouseWrite("WH-E2E", "E2E warehouse", null, true));
        var supplier = await Created<SupplierDto>(admin, "/api/catalog/suppliers",
            new SupplierWrite("SUP-E2E", "E2E supplier", null, null, null, true));
        var raw = await Created<ItemDto>(admin, "/api/catalog/items",
            new ItemWrite("RAW-E2E", "Raw material", null, ItemKind.RawMaterial, unit.Id, true, [supplier.Id]));
        var finished = await Created<ItemDto>(admin, "/api/catalog/items",
            new ItemWrite("FIN-E2E", "Finished product", null, ItemKind.FinishedProduct, unit.Id, true, []));
        var customer = await Created<CustomerDto>(admin, "/api/customers/",
            new CustomerWrite("CUST-E2E", "E2E customer", null, null, null, true));

        var bom = await Created<BomDto>(admin, "/api/boms/",
            new BomWrite(finished.Id, "BOM-E2E", 1, 1, unit.Id, [new BomLineWrite(raw.Id, 2, unit.Id, null)]));
        bom = await Ok<BomDto>(admin, $"/api/boms/{bom.Id}/release", new BomTransition(bom.Revision, true));
        Assert.Equal(BomStatus.Released, bom.Status);

        var orderDate = new DateOnly(2026, 11, 1);
        var purchase = await Created<PurchaseDto>(admin, "/api/purchase-orders/",
            new PurchaseWrite(Key(), "PO-E2E", supplier.Id, orderDate, orderDate.AddDays(1), warehouse.Id,
                "TRY", null, [new PurchaseLineWrite(raw.Id, 4, unit.Id, 5)]));
        purchase = await Ok<PurchaseDto>(admin, $"/api/purchase-orders/{purchase.Id}/confirm", new PurchaseTransition(Key()));
        purchase = await Ok<PurchaseDto>(admin, $"/api/purchase-orders/{purchase.Id}/receive",
            new PurchaseReceiptWrite(Key(), "REC-E2E", [new PurchaseReceiptLine(purchase.Lines.Single().Id, 4)]));
        Assert.Equal(PurchaseStatus.Received, purchase.Status);
        await Balance(factory, raw.Id, warehouse.Id, 4, 0);

        var production = await Created<ProductionOrderDto>(admin, "/api/production-orders/",
            new ProductionOrderWrite(Key(), "WO-E2E", finished.Id, bom.Id, 2, warehouse.Id, warehouse.Id,
                new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc), null));
        production = await Ok<ProductionOrderDto>(admin, $"/api/production-orders/{production.Id}/release",
            new ProductionTransition(Key()));
        Assert.Equal(ProductionStatus.Released, production.Status);
        Assert.NotNull(production.Requirements.Single().ReservationId);
        await Balance(factory, raw.Id, warehouse.Id, 4, 4);
        production = await Ok<ProductionOrderDto>(admin, $"/api/production-orders/{production.Id}/start",
            new ProductionTransition(Key()));
        production = await Ok<ProductionOrderDto>(admin, $"/api/production-orders/{production.Id}/output",
            new ProductionResultWrite(Key(), 2));
        Assert.Equal(ProductionStatus.Completed, production.Status);
        await Balance(factory, raw.Id, warehouse.Id, 0, 0);
        await Balance(factory, finished.Id, warehouse.Id, 2, 0);

        var sale = await Created<SalesDto>(admin, "/api/sales-orders/",
            new SalesWrite(Key(), "SO-E2E", customer.Id, orderDate.AddDays(2), orderDate.AddDays(3),
                warehouse.Id, "TRY", null, [new SalesLineWrite(finished.Id, 2, unit.Id, 12)]));
        sale = await Ok<SalesDto>(admin, $"/api/sales-orders/{sale.Id}/confirm", new SalesTransition(Key()));
        sale = await Ok<SalesDto>(admin, $"/api/sales-orders/{sale.Id}/allocate",
            new SalesAllocationWrite(Key(), sale.Lines.Single().Id, 2));
        await Balance(factory, finished.Id, warehouse.Id, 2, 2);
        sale = await Ok<SalesDto>(admin, $"/api/sales-orders/{sale.Id}/ship",
            new SalesShipmentWrite(Key(), "SHIP-E2E", [new SalesShipmentLine(sale.Lines.Single().Id, 2)]));
        Assert.Equal(SalesStatus.Shipped, sale.Status);
        await Balance(factory, finished.Id, warehouse.Id, 0, 0);

        var nextSale = await Created<SalesDto>(admin, "/api/sales-orders/",
            new SalesWrite(Key(), "SO-NEXT-E2E", customer.Id, orderDate.AddDays(3), orderDate.AddDays(6),
                warehouse.Id, "TRY", null, [new SalesLineWrite(finished.Id, 3, unit.Id, 12)]));
        nextSale = await Ok<SalesDto>(admin, $"/api/sales-orders/{nextSale.Id}/confirm", new SalesTransition(Key()));
        await Ok<PlanningPolicyDto>(admin, $"/api/planning/policies/{finished.Id}",
            new PlanningPolicyWrite(null, 1, null), HttpMethod.Put);
        await Ok<PlanningPolicyDto>(admin, $"/api/planning/policies/{raw.Id}",
            new PlanningPolicyWrite(1, null, supplier.Id), HttpMethod.Put);
        var run = await Created<PlanningRunDto>(admin, "/api/planning/runs",
            new PlanningRequest(orderDate, orderDate.AddDays(10)));
        var recommendations = await admin.GetFromJsonAsync<PlanningPage<PlanningRecommendationDto>>(
            $"/api/planning/runs/{run.Id}/recommendations");
        Assert.NotNull(recommendations);
        Assert.Contains(recommendations.Items, x => x.Kind == "Production" && x.ItemId == finished.Id);
        Assert.Contains(recommendations.Items, x => x.Kind == "Purchase" && x.ItemId == raw.Id);

        var dashboard = await admin.GetFromJsonAsync<DashboardReport>("/api/reports/dashboard");
        Assert.NotNull(dashboard);
        Assert.Equal(2, dashboard.SalesOrders);
        Assert.Equal(1, dashboard.PurchaseOrders);
        Assert.Equal(1, dashboard.CompletedReceipts);
        Assert.Equal(1, dashboard.CompletedShipments);
        Assert.Equal(2, Assert.Single(dashboard.CompletedProductionQuantities).Quantity);
        foreach (var report in new[] { "sales", "purchases", "balances", "movements", "production", "recommendations" })
            Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/reports/{report}")).StatusCode);
        await Balance(factory, raw.Id, warehouse.Id, 0, 0);
        await Balance(factory, finished.Id, warehouse.Id, 0, 0);
    }

    private static string Key() => Guid.NewGuid().ToString("N");

    private static async Task<T> Created<T>(HttpClient client, string path, object body)
    {
        var response = await Send(client, path, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<T> Ok<T>(HttpClient client, string path, object body, HttpMethod? method = null)
    {
        var response = await Send(client, path, body, method);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task Ok(HttpClient client, string path, object body)
    {
        var response = await Send(client, path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, string path, object body, HttpMethod? method = null)
    {
        var token = await client.GetFromJsonAsync<Csrf>("/api/auth/csrf");
        using var message = new HttpRequestMessage(method ?? HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        message.Headers.Add("X-CSRF-TOKEN", token!.Token);
        return await client.SendAsync(message);
    }

    private static async Task Balance(WebApplicationFactory<Program> factory, Guid itemId,
        Guid warehouseId, decimal onHand, decimal reserved)
    {
        using var scope = factory.Services.CreateScope();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var balance = await inventory.Balances.AsNoTracking().SingleOrDefaultAsync(x => x.ItemId == itemId && x.WarehouseId == warehouseId);
        Assert.Equal(onHand, balance?.OnHand ?? 0);
        Assert.Equal(reserved, balance?.Reserved ?? 0);
        Assert.True((balance?.OnHand ?? 0) >= (balance?.Reserved ?? 0));
        Assert.Equal(onHand, await inventory.Entries.Where(x => x.ItemId == itemId && x.WarehouseId == warehouseId)
            .SumAsync(x => (decimal?)x.QuantityDelta) ?? 0);
    }

    private sealed record Csrf(string Token);
}
