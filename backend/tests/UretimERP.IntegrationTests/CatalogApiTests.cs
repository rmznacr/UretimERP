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

namespace UretimERP.IntegrationTests;

public class CatalogApiTests
{
    [PostgresFact]
    public async Task CatalogPersistsAndEnforcesValidationRelationsRolesAndCsrf()
    {
        await using var database = await IsolatedPostgresDatabase.CreateAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", database.ConnectionString);
            builder.UseSetting("Bootstrap:Enabled", "false");
        });
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        using var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        using var viewer = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var adminEmail = $"catalog-admin-{suffix}@example.test";
        var viewerEmail = $"catalog-viewer-{suffix}@example.test";
        const string password = "StrongPassword123!";

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/catalog/items")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            foreach (var (email, role) in new[] { (adminEmail, IdentitySetup.AdminRole), (viewerEmail, IdentitySetup.ViewerRole) })
            {
                var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
                Assert.True((await users.CreateAsync(user, password)).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
            }
        }
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(admin, adminEmail, password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(viewer, viewerEmail, password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/catalog/items")).StatusCode);

        var unitInput = new { code = $"kg-{suffix}", name = "Kilogram", symbol = "kg", isActive = true };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/catalog/units", unitInput)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await WriteAsync(viewer, HttpMethod.Post, "/api/catalog/units", unitInput)).StatusCode);
        var unitResponse = await WriteAsync(admin, HttpMethod.Post, "/api/catalog/units", unitInput);
        Assert.Equal(HttpStatusCode.Created, unitResponse.StatusCode);
        var unit = await unitResponse.Content.ReadFromJsonAsync<UnitDto>();
        Assert.NotNull(unit);
        Assert.Equal(unitInput.code.ToUpperInvariant(), unit.Code);
        Assert.Equal(HttpStatusCode.Conflict, (await WriteAsync(admin, HttpMethod.Post, "/api/catalog/units", unitInput)).StatusCode);

        var warehouseInput = new { code = $"rm-{suffix}", name = "Raw materials", description = "Test warehouse", isActive = true };
        var warehouseResponse = await WriteAsync(admin, HttpMethod.Post, "/api/catalog/warehouses", warehouseInput);
        Assert.Equal(HttpStatusCode.Created, warehouseResponse.StatusCode);
        var warehouse = await warehouseResponse.Content.ReadFromJsonAsync<WarehouseDto>();
        Assert.NotNull(warehouse);
        Assert.Equal(HttpStatusCode.Conflict, (await WriteAsync(admin, HttpMethod.Post, "/api/catalog/warehouses", warehouseInput)).StatusCode);
        var warehousePage = await admin.GetFromJsonAsync<PageDto<WarehouseDto>>($"/api/catalog/warehouses?search={suffix}&active=true&page=1&pageSize=10");
        Assert.NotNull(warehousePage);
        Assert.Single(warehousePage.Items);

        var firstSupplierInput = new { code = $"sup-a-{suffix}", companyName = "Supplier A", contactName = "A", email = "a@example.test", phone = "123", isActive = true };
        var secondSupplierInput = new { code = $"sup-b-{suffix}", companyName = "Supplier B", contactName = "B", email = "b@example.test", phone = "456", isActive = true };
        var firstSupplierResponse = await WriteAsync(admin, HttpMethod.Post, "/api/catalog/suppliers", firstSupplierInput);
        var secondSupplierResponse = await WriteAsync(admin, HttpMethod.Post, "/api/catalog/suppliers", secondSupplierInput);
        Assert.Equal(HttpStatusCode.Created, firstSupplierResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, secondSupplierResponse.StatusCode);
        var supplierA = await firstSupplierResponse.Content.ReadFromJsonAsync<SupplierDto>();
        var supplierB = await secondSupplierResponse.Content.ReadFromJsonAsync<SupplierDto>();
        Assert.NotNull(supplierA);
        Assert.NotNull(supplierB);
        Assert.Equal(HttpStatusCode.Conflict, (await WriteAsync(admin, HttpMethod.Post, "/api/catalog/suppliers", firstSupplierInput)).StatusCode);
        var supplierPage = await admin.GetFromJsonAsync<PageDto<SupplierDto>>($"/api/catalog/suppliers?search=Supplier%20A&page=1&pageSize=10");
        Assert.NotNull(supplierPage);
        Assert.Contains(supplierPage.Items, x => x.Id == supplierA.Id);

        var sku = $"item-{suffix}";
        var itemInput = new ItemWrite(sku, "Test material", "Synthetic", ItemKind.RawMaterial,
            unit.Id, true, [supplierA.Id, supplierB.Id]);
        var invalid = itemInput with { Name = "", SupplierIds = [Guid.NewGuid()] };
        Assert.Equal(HttpStatusCode.BadRequest, (await WriteAsync(admin, HttpMethod.Post, "/api/catalog/items", invalid)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await WriteAsync(admin, HttpMethod.Post, "/api/catalog/items", itemInput with { SupplierIds = [Guid.NewGuid()] })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await WriteAsync(admin, HttpMethod.Post, "/api/catalog/items", itemInput with { BaseUnitId = Guid.NewGuid() })).StatusCode);
        var itemResponse = await WriteAsync(admin, HttpMethod.Post, "/api/catalog/items", itemInput);
        Assert.Equal(HttpStatusCode.Created, itemResponse.StatusCode);
        var item = await itemResponse.Content.ReadFromJsonAsync<ItemDto>();
        Assert.NotNull(item);
        Assert.Equal(2, item.SupplierIds.Count);
        Assert.Equal(HttpStatusCode.Conflict, (await WriteAsync(admin, HttpMethod.Post, "/api/catalog/items", itemInput)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await WriteAsync(viewer, HttpMethod.Put, $"/api/catalog/items/{item.Id}", itemInput)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/catalog/items/{item.Id}", itemInput)).StatusCode);

        var page = await admin.GetFromJsonAsync<PageDto<ItemDto>>($"/api/catalog/items?search={sku}&kind=RawMaterial&active=true&page=1&pageSize=1");
        Assert.NotNull(page);
        Assert.Equal(1, page.Total);
        Assert.Single(page.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/catalog/items?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/catalog/items/{item.Id}")).StatusCode);

        var updated = await WriteAsync(admin, HttpMethod.Put, $"/api/catalog/items/{item.Id}", itemInput with { SupplierIds = [supplierB.Id], IsActive = false });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var updatedItem = await updated.Content.ReadFromJsonAsync<ItemDto>();
        Assert.NotNull(updatedItem);
        Assert.False(updatedItem.IsActive);
        Assert.Equal([supplierB.Id], updatedItem.SupplierIds);
        var inactivePage = await admin.GetFromJsonAsync<PageDto<ItemDto>>($"/api/catalog/items?search={sku}&active=false");
        Assert.NotNull(inactivePage);
        Assert.Single(inactivePage.Items);
        Assert.Equal(HttpStatusCode.OK, (await WriteAsync(admin, HttpMethod.Put, $"/api/catalog/warehouses/{warehouse.Id}", new WarehouseWrite(warehouse.Code, warehouse.Name, null, false))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await WriteAsync(admin, HttpMethod.Put, $"/api/catalog/suppliers/{supplierA.Id}", new SupplierWrite(supplierA.Code, supplierA.CompanyName, null, null, null, false))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await WriteAsync(admin, HttpMethod.Put, $"/api/catalog/units/{unit.Id}", new UnitWrite(unit.Code, unit.Name, unit.Symbol, false))).StatusCode);

        using var dbScope = factory.Services.CreateScope();
        var db = dbScope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        db.Items.Add(new Item { Id = Guid.NewGuid(), Sku = item.Sku, Name = "Duplicate", Kind = ItemKind.RawMaterial, BaseUnitId = unit.Id });
        var duplicateError = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)duplicateError.InnerException!).SqlState);
        db.ChangeTracker.Clear();
        db.ItemSuppliers.Add(new ItemSupplier { ItemId = item.Id, SupplierId = Guid.NewGuid() });
        var relationError = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)relationError.InnerException!).SqlState);
        var audit = await db.ItemAuditEvents.AsNoTracking().Where(x => x.ItemId == item.Id)
            .OrderBy(x => x.OccurredAtUtc).ToListAsync();
        Assert.Equal(new[] { "Created", "Updated" }, audit.Select(x => x.Kind));
        Assert.All(audit, x => { Assert.NotEqual(Guid.Empty, x.ActorUserId); Assert.Equal(item.Sku, x.SourceReference); });
        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM catalog.\"ItemAuditEvents\" WHERE \"Id\" = {audit[0].Id}"));
    }

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        await WriteAsync(client, HttpMethod.Post, "/api/auth/login", new { email, password });

    private static async Task<HttpResponseMessage> WriteAsync<T>(HttpClient client, HttpMethod method, string path, T body)
    {
        var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/auth/csrf");
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        return await client.SendAsync(request);
    }

    private sealed record CsrfResponse(string Token);
}
