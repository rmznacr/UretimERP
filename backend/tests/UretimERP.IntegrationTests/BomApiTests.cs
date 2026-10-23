using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Identity;
using UretimERP.Modules.Manufacturing;

namespace UretimERP.IntegrationTests;

public class BomApiTests
{
    [PostgresFact]
    public async Task BomLifecycleHierarchyValidationAndSecurity()
    {
        await using var setup = await SetupAsync();
        var admin = setup.Admin; var viewer = setup.Viewer;
        var unit = setup.Unit; var raw = setup.Raw; var semi = setup.Semi; var finished = setup.Finished;
        var suffix = Guid.NewGuid().ToString("N")[..10];

        Assert.Equal(HttpStatusCode.Unauthorized, (await setup.Factory.CreateClient().GetAsync("/api/boms/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/boms/")).StatusCode);
        var semiWrite = Write(semi, $"BOM-SEMI-{suffix}", 1, unit, [new BomLineWrite(raw, 2m, unit, null)]);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/boms/", semiWrite)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(viewer, HttpMethod.Post, "/api/boms/", semiWrite)).StatusCode);
        var invalid = semiWrite with { Lines = [new BomLineWrite(raw, 0m, unit, null)] };
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/boms/", invalid)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/boms/", semiWrite with { Lines = [new BomLineWrite(Guid.NewGuid(), 1m, unit, null)] })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/boms/", semiWrite with { Lines = [new BomLineWrite(semi, 1m, unit, null)] })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/boms/", semiWrite with { BaseUnitId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/boms/", semiWrite with { ProductId = raw })).StatusCode);

        var semiBom = await CreatedAsync(admin, semiWrite);
        Assert.Equal(BomStatus.Draft, semiBom.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Post, "/api/boms/", semiWrite)).StatusCode);
        var edit = new BomEdit(1m, unit, [new BomLineWrite(raw, 2m, unit, null)], semiBom.Revision);
        var editResponse = await SendAsync(admin, HttpMethod.Put, $"/api/boms/{semiBom.Id}", edit);
        Assert.Equal(HttpStatusCode.OK, editResponse.StatusCode);
        semiBom = (await editResponse.Content.ReadFromJsonAsync<BomDto>())!;
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Put, $"/api/boms/{semiBom.Id}", edit)).StatusCode);
        semiBom = await TransitionAsync(admin, semiBom, "release", true);
        Assert.Equal(BomStatus.Released, semiBom.Status);
        using (var auditScope = setup.Factory.Services.CreateScope())
        {
            var auditDb = auditScope.ServiceProvider.GetRequiredService<BomDbContext>();
            var audit = await auditDb.BomAuditEvents.AsNoTracking().SingleAsync(x => x.BomId == semiBom.Id);
            Assert.Equal("Released", audit.Kind);
            Assert.NotEqual(Guid.Empty, audit.ActorUserId);
            Assert.Equal($"{semiBom.Code}:{semiBom.Version}", audit.SourceReference);
            await Assert.ThrowsAnyAsync<Exception>(() => auditDb.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM manufacturing.\"BomAuditEvents\" WHERE \"Id\" = {audit.Id}"));
        }
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Put, $"/api/boms/{semiBom.Id}", edit with { Revision = semiBom.Revision })).StatusCode);
        var otherUnitResponse = await SendAsync(admin, HttpMethod.Post, "/api/catalog/units",
            new UnitWrite($"M-{suffix}", "Metre", "m", true));
        Assert.Equal(HttpStatusCode.Created, otherUnitResponse.StatusCode);
        var otherUnit = (await otherUnitResponse.Content.ReadFromJsonAsync<UnitDto>())!;
        var semiItem = (await admin.GetFromJsonAsync<ItemDto>($"/api/catalog/items/{semi}"))!;
        var changeUnit = new ItemWrite(semiItem.Sku, semiItem.Name, semiItem.Description, semiItem.Kind,
            otherUnit.Id, true, []);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Put, $"/api/catalog/items/{semi}", changeUnit)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Put, $"/api/catalog/items/{semi}", changeUnit with { BaseUnitId = unit, Kind = ItemKind.RawMaterial })).StatusCode);

        var finalWrite = Write(finished, $"BOM-FINAL-{suffix}", 1, unit,
            [new BomLineWrite(raw, 1m, unit, null), new BomLineWrite(semi, 3m, unit, semiBom.Id)]);
        var finalBom = await CreatedAsync(admin, finalWrite);
        finalBom = await TransitionAsync(admin, finalBom, "release", true);
        var calculation = await admin.GetFromJsonAsync<BomCalculation>($"/api/boms/{finalBom.Id}/calculation?quantity=2");
        Assert.NotNull(calculation);
        Assert.Equal(14m, Assert.Single(calculation.Materials).Quantity);
        Assert.NotNull(calculation.Tree.Lines.Single(x => x.ComponentItemId == semi).Child);
        Assert.Equal(1, calculation.Tree.Lines.Single(x => x.ComponentItemId == semi).Child!.Version);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/boms/{finalBom.Id}/calculation?quantity=0")).StatusCode);
        var page = await admin.GetFromJsonAsync<BomPage>($"/api/boms/?productId={finished}&status=Released&search=BOM-FINAL&page=1&pageSize=10");
        Assert.NotNull(page);
        Assert.Contains(page.Items, x => x.Id == finalBom.Id);

        var nextResponse = await SendAsync(admin, HttpMethod.Post, $"/api/boms/{semiBom.Id}/versions", new BomVersionWrite(2));
        Assert.Equal(HttpStatusCode.Created, nextResponse.StatusCode);
        var semiV2 = (await nextResponse.Content.ReadFromJsonAsync<BomDto>())!;
        Assert.Equal(BomStatus.Draft, semiV2.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Post, $"/api/boms/{semiBom.Id}/versions", new BomVersionWrite(2))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Post, $"/api/boms/{semiV2.Id}/release", new BomTransition(semiV2.Revision, true))).StatusCode);
        semiV2 = await TransitionAsync(admin, semiV2, "release", false);
        Assert.Equal(1, (await admin.GetFromJsonAsync<BomCalculation>($"/api/boms/{finalBom.Id}/calculation?quantity=1"))!.Tree.Lines.Single(x => x.ComponentItemId == semi).Child!.Version);
        semiBom = await TransitionAsync(admin, semiBom, "archive", false);
        Assert.Equal(BomStatus.Archived, semiBom.Status);

        // A version graph can be acyclic while its product graph cycles: A v2 -> B v1 -> A v1.
        var another = await CreatedAsync(admin, Write(finished, $"BOM-CYCLE-{suffix}", 2, unit,
            [new BomLineWrite(semi, 1m, unit, semiV2.Id)]));
        another = await TransitionAsync(admin, another, "release", false);
        var cyclic = Write(semi, $"BOM-CYCLE-SEMI-{suffix}", 3, unit,
            [new BomLineWrite(finished, 1m, unit, another.Id)]);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/boms/", cyclic)).StatusCode);

        using var scope = setup.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BomDbContext>();
        var immutableLine = await db.Lines.FirstAsync(x => x.BomId == semiBom.Id);
        immutableLine.Quantity = 9m;
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task ConcurrentDefaultReleaseAllowsOnlyOneWinner()
    {
        await using var setup = await SetupAsync();
        var admin = setup.Admin; var unit = setup.Unit; var raw = setup.Raw; var finished = setup.Finished;
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var one = await CreatedAsync(admin, Write(finished, $"BOM-RACE-A-{suffix}", 1, unit, [new BomLineWrite(raw, 1m, unit, null)]));
        var two = await CreatedAsync(admin, Write(finished, $"BOM-RACE-B-{suffix}", 2, unit, [new BomLineWrite(raw, 1m, unit, null)]));
        var responses = await Task.WhenAll(
            SendAsync(admin, HttpMethod.Post, $"/api/boms/{one.Id}/release", new BomTransition(one.Revision, true)),
            SendAsync(admin, HttpMethod.Post, $"/api/boms/{two.Id}/release", new BomTransition(two.Revision, true)));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        using var scope = setup.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BomDbContext>();
        Assert.Equal(1, await db.Boms.CountAsync(x => x.ProductId == finished && x.Status == BomStatus.Released && x.IsDefault));
    }

    private static BomWrite Write(Guid product, string code, int version, Guid unit, IReadOnlyList<BomLineWrite> lines) =>
        new(product, code, version, 1m, unit, lines);

    private static async Task<BomDto> CreatedAsync(HttpClient client, BomWrite input)
    {
        var response = await SendAsync(client, HttpMethod.Post, "/api/boms/", input);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.String, body.RootElement.GetProperty("baseQuantity").ValueKind);
        Assert.Equal(JsonValueKind.String, body.RootElement.GetProperty("lines")[0].GetProperty("quantity").ValueKind);
        return (await response.Content.ReadFromJsonAsync<BomDto>())!;
    }

    private static async Task<BomDto> TransitionAsync(HttpClient client, BomDto bom, string action, bool makeDefault)
    {
        var response = await SendAsync(client, HttpMethod.Post, $"/api/boms/{bom.Id}/{action}", new BomTransition(bom.Revision, makeDefault));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BomDto>())!;
    }

    private static async Task<HttpResponseMessage> SendAsync<T>(HttpClient client, HttpMethod method, string path, T body)
    {
        var token = await client.GetFromJsonAsync<Csrf>("/api/auth/csrf");
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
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
            var suffix = Guid.NewGuid().ToString("N")[..10];
            const string password = "StrongPassword123!";
            await factory.CreateClient().GetAsync("/health");
            Guid unitId, rawId, semiId, finishedId;
            using (var scope = factory.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
                foreach (var (email, role) in new[] { ($"bom-admin-{suffix}@example.test", IdentitySetup.AdminRole), ($"bom-viewer-{suffix}@example.test", IdentitySetup.ViewerRole) })
                {
                    var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
                    Assert.True((await users.CreateAsync(user, password)).Succeeded);
                    Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
                }
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                unitId = Guid.NewGuid(); rawId = Guid.NewGuid(); semiId = Guid.NewGuid(); finishedId = Guid.NewGuid();
                catalog.Units.Add(new Unit { Id = unitId, Code = $"KG-{suffix.ToUpperInvariant()}", Name = "Kilogram", Symbol = "kg" });
                catalog.Items.AddRange(
                    new Item { Id = rawId, Sku = $"RAW-{suffix.ToUpperInvariant()}", Name = "Raw", Kind = ItemKind.RawMaterial, BaseUnitId = unitId },
                    new Item { Id = semiId, Sku = $"SEMI-{suffix.ToUpperInvariant()}", Name = "Semi", Kind = ItemKind.SemiFinished, BaseUnitId = unitId },
                    new Item { Id = finishedId, Sku = $"FINAL-{suffix.ToUpperInvariant()}", Name = "Final", Kind = ItemKind.FinishedProduct, BaseUnitId = unitId });
                await catalog.SaveChangesAsync();
            }
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(admin, HttpMethod.Post, "/api/auth/login", new { email = $"bom-admin-{suffix}@example.test", password })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(viewer, HttpMethod.Post, "/api/auth/login", new { email = $"bom-viewer-{suffix}@example.test", password })).StatusCode);
            return new Setup(factory, admin, viewer, database, unitId, rawId, semiId, finishedId);
        }
        catch
        {
            await database.DisposeAsync();
            throw;
        }
    }

    private sealed record Csrf(string Token);
    private sealed record Setup(WebApplicationFactory<Program> Factory, HttpClient Admin, HttpClient Viewer, IsolatedPostgresDatabase Database,
        Guid Unit, Guid Raw, Guid Semi, Guid Finished) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Admin.Dispose(); Viewer.Dispose();
            await Factory.DisposeAsync();
            await Database.DisposeAsync();
        }
    }
}
