using System.Net;
using System.Net.Http.Json;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Identity;
using UretimERP.Modules.Reporting;
using UretimERP.Modules.Sales;

namespace UretimERP.IntegrationTests;

public class ReportingApiTests
{
    [PostgresFact]
    public async Task ViewerReadsRealAggregatesFiltersPagesAndSafeCsv()
    {
        await using var database = await IsolatedPostgresDatabase.CreateAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", database.ConnectionString);
            builder.UseSetting("Bootstrap:Enabled", "false");
        });
        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/reports/dashboard")).StatusCode);
        using var viewer = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var email = $"report-{Guid.NewGuid():N}@example.test";
        const string password = "StrongPassword123!";
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, IdentitySetup.ViewerRole)).Succeeded);
            var sales = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
            var customer = Guid.NewGuid();
            var warehouse = Guid.NewGuid(); var item = Guid.NewGuid(); var unit = Guid.NewGuid();
            var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
            catalog.Units.Add(new Unit { Id = unit, Code = "EA-REPORT", Name = "Each", Symbol = "ea" });
            catalog.Items.Add(new Item { Id = item, Sku = "REPORT-ITEM", Name = "Report item",
                Kind = ItemKind.FinishedProduct, BaseUnitId = unit });
            catalog.Warehouses.Add(new Warehouse { Id = warehouse, Code = "WH-REPORT", Name = "Warehouse" });
            await catalog.SaveChangesAsync();
            sales.Customers.Add(new Customer { Id = customer, Code = "REPORT-CUSTOMER", CompanyName = "=evil" });
            sales.Orders.Add(new SalesOrder { Id = Guid.NewGuid(), Number = "SO-REPORT",
                CustomerId = customer, CustomerCode = "REPORT-CUSTOMER", CustomerName = "=evil",
                WarehouseId = warehouse, WarehouseCode = "WH-REPORT", Currency = "TRY",
                OrderDate = new DateOnly(2026, 10, 23), Status = SalesStatus.Confirmed, TotalAmount = 25,
                CreatedByUserId = user.Id, Lines = [new SalesLine { Id = Guid.NewGuid(), Position = 1,
                    ItemId = item, Sku = "REPORT-ITEM", UnitId = unit, UnitCode = "ea",
                    Quantity = 3, UnitPrice = 25m / 3, LineTotal = 25 }] });
            await sales.SaveChangesAsync();
        }
        var token = await viewer.GetFromJsonAsync<Csrf>("/api/auth/csrf");
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            { Content = JsonContent.Create(new { email, password }) };
        login.Headers.Add("X-CSRF-TOKEN", token!.Token);
        Assert.Equal(HttpStatusCode.OK, (await viewer.SendAsync(login)).StatusCode);

        var databaseMeasurements = 0;
        var requestMeasurements = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meter) =>
        {
            if (instrument.Meter.Name == "UretimERP.Api") meter.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((instrument, _, _, _) =>
        {
            if (instrument.Name == "db.client.duration") Interlocked.Increment(ref databaseMeasurements);
            if (instrument.Name == "http.server.duration") Interlocked.Increment(ref requestMeasurements);
        });
        listener.Start();
        var dashboardResponse = await viewer.GetAsync("/api/reports/dashboard");
        Assert.Equal(HttpStatusCode.OK, dashboardResponse.StatusCode);
        Assert.True(databaseMeasurements > 0);
        Assert.True(requestMeasurements > 0);
        var dashboard = await dashboardResponse.Content.ReadFromJsonAsync<DashboardReport>();
        Assert.Equal(1, dashboard!.SalesOrders);
        Assert.Equal(25, Assert.Single(dashboard.SalesOrderAmounts).Amount);
        Assert.Equal(3, Assert.Single(dashboard.PendingShipmentQuantities).Quantity);
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.GetAsync("/api/reports/sales?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.GetAsync("/api/reports/sales?sort=DROP")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.GetAsync("/api/reports/sales?status=999")).StatusCode);
        var page = await viewer.GetFromJsonAsync<ReportPage<OrderReportRow>>(
            "/api/reports/sales?from=2026-10-23&to=2026-10-23&page=1&pageSize=1");
        Assert.Equal(1, page!.Total);
        Assert.Equal("SO-REPORT", Assert.Single(page.Items).Number);
        var empty = await viewer.GetFromJsonAsync<ReportPage<OrderReportRow>>("/api/reports/sales?from=2026-10-24");
        Assert.Equal(0, empty!.Total);
        foreach (var report in new[] { "purchases", "balances", "movements", "production", "recommendations" })
        {
            Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/reports/{report}")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/reports/{report}/csv")).StatusCode);
        }
        var csv = await viewer.GetStringAsync("/api/reports/sales/csv?from=2026-10-23&to=2026-10-23");
        Assert.StartsWith("\uFEFFId,Number,OrderDate", csv);
        Assert.Contains("\"'=evil\"", csv);
    }
    private sealed record Csrf(string Token);
}
