using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Identity;

namespace UretimERP.IntegrationTests;

public class AuthApiTests
{
    [PostgresFact]
    public async Task ProductionUsesHttpsSecureCookiesAndHidesOpenApi()
    {
        await using var database = await IsolatedPostgresDatabase.CreateAsync();
        await using (var setup = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", database.ConnectionString);
            builder.UseSetting("Bootstrap:Enabled", "false");
        }))
        {
            Assert.Equal(HttpStatusCode.OK, (await setup.CreateClient().GetAsync("/health")).StatusCode);
            using var scope = setup.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var account = new AppUser { UserName = "secure@example.test", Email = "secure@example.test", EmailConfirmed = true };
            Assert.True((await users.CreateAsync(account, "StrongPassword123!")).Succeeded);
            Assert.True((await users.AddToRoleAsync(account, IdentitySetup.AdminRole)).Succeeded);
        }
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:Postgres", database.ConnectionString);
            builder.UseSetting("Bootstrap:Enabled", "false");
        });
        using var http = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var redirect = await http.GetAsync("/health");
        Assert.Equal(HttpStatusCode.TemporaryRedirect, redirect.StatusCode);
        Assert.Equal("https", redirect.Headers.Location!.Scheme);
        using var secure = factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
        Assert.Equal(HttpStatusCode.NotFound, (await secure.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await secure.GetAsync("/ready")).StatusCode);
        var csrf = await secure.GetAsync("/api/auth/csrf");
        Assert.Contains(csrf.Headers.GetValues("Set-Cookie"), value =>
            value.Contains("Secure", StringComparison.OrdinalIgnoreCase) &&
            value.Contains("HttpOnly", StringComparison.OrdinalIgnoreCase));
        var token = await csrf.Content.ReadFromJsonAsync<CsrfResponse>();
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            { Content = JsonContent.Create(new { email = "secure@example.test", password = "StrongPassword123!" }) };
        login.Headers.Add("X-CSRF-TOKEN", token!.Token);
        var response = await secure.SendAsync(login);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), value =>
            value.Contains("Secure", StringComparison.OrdinalIgnoreCase) &&
            value.Contains("HttpOnly", StringComparison.OrdinalIgnoreCase) &&
            value.Contains("SameSite=Lax", StringComparison.OrdinalIgnoreCase));
    }

    [PostgresFact]
    public async Task LoginRequiresCsrfAndAdminPolicyRejectsViewer()
    {
        await using var database = await IsolatedPostgresDatabase.CreateAsync();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", database.ConnectionString);
            builder.UseSetting("Bootstrap:Enabled", "false");
        });
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var viewerEmail = $"viewer-{Guid.NewGuid():N}@example.test";
        var adminEmail = $"admin-{Guid.NewGuid():N}@example.test";
        const string password = "StrongPassword123!";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/access-check")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/login", new { email = viewerEmail, password })).StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            foreach (var (email, role) in new[] { (viewerEmail, IdentitySetup.ViewerRole), (adminEmail, IdentitySetup.AdminRole) })
            {
                var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
                Assert.True((await users.CreateAsync(user, password)).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
            }
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, viewerEmail, "wrong-password")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, viewerEmail, password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/access-check")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostWithCsrfAsync(client, "/api/auth/logout")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, adminEmail, password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/access-check")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/openapi/v1.json")).StatusCode);
        using (var correlated = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me"))
        {
            correlated.Headers.Add("X-Correlation-ID", "arbitrary-client-value");
            var response = await client.SendAsync(correlated);
            Assert.True(Guid.TryParse(response.Headers.GetValues("X-Correlation-ID").Single(), out _));
        }
        var throttled = false;
        for (var attempt = 0; attempt < 25; attempt++)
        {
            var response = await LoginAsync(client, "nobody@example.test", "invalid-password");
            if (response.StatusCode == HttpStatusCode.TooManyRequests) { throttled = true; break; }
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        Assert.True(throttled);
    }

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        await PostWithCsrfAsync(client, "/api/auth/login", JsonContent.Create(new { email, password }));

    private static async Task<HttpResponseMessage> PostWithCsrfAsync(HttpClient client, string path, HttpContent? content = null)
    {
        var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/auth/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
        request.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        return await client.SendAsync(request);
    }

    private sealed record CsrfResponse(string Token);
}
