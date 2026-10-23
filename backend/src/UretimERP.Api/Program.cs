using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UretimERP.Modules.Identity;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Manufacturing;
using UretimERP.Modules.Inventory;
using UretimERP.Modules.ProductionOrders;
using UretimERP.Modules.Procurement;
using UretimERP.Modules.Sales;
using UretimERP.Modules.Planning;
using UretimERP.Modules.Reporting;
using UretimERP.Api;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");

builder.Services.AddDbContext<IdentityDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddCatalogModule(connectionString);
builder.Services.AddBomModule(connectionString);
builder.Services.AddInventoryModule(connectionString);
builder.Services.AddProductionOrderModule(connectionString);
builder.Services.AddProcurementModule(connectionString);
builder.Services.AddSalesModule(connectionString);
builder.Services.AddPlanningModule(connectionString);
builder.Services.AddReportingModule();
builder.Services.AddSingleton<QueryTimingInterceptor>();
builder.Services.ConfigureDbContext<IdentityDbContext>((sp, options) => options.AddInterceptors(sp.GetRequiredService<QueryTimingInterceptor>()));
builder.Services.ConfigureDbContext<CatalogDbContext>((sp, options) => options.AddInterceptors(sp.GetRequiredService<QueryTimingInterceptor>()));
builder.Services.ConfigureDbContext<BomDbContext>((sp, options) => options.AddInterceptors(sp.GetRequiredService<QueryTimingInterceptor>()));
builder.Services.ConfigureDbContext<InventoryDbContext>((sp, options) => options.AddInterceptors(sp.GetRequiredService<QueryTimingInterceptor>()));
builder.Services.ConfigureDbContext<ProductionOrderDbContext>((sp, options) => options.AddInterceptors(sp.GetRequiredService<QueryTimingInterceptor>()));
builder.Services.ConfigureDbContext<ProcurementDbContext>((sp, options) => options.AddInterceptors(sp.GetRequiredService<QueryTimingInterceptor>()));
builder.Services.ConfigureDbContext<SalesDbContext>((sp, options) => options.AddInterceptors(sp.GetRequiredService<QueryTimingInterceptor>()));
builder.Services.ConfigureDbContext<PlanningDbContext>((sp, options) => options.AddInterceptors(sp.GetRequiredService<QueryTimingInterceptor>()));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
});
builder.Services.AddHttpsRedirection(options => options.HttpsPort = 443);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
    var trustedProxy = builder.Configuration["Hosting:TrustedProxyIp"];
    if (!string.IsNullOrWhiteSpace(trustedProxy)) options.KnownProxies.Add(IPAddress.Parse(trustedProxy));
});
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddIdentity<AppUser, IdentityRole<Guid>>(options =>
{
    options.Password.RequiredLength = 12;
    options.Password.RequireDigit = true;
    options.Password.RequireNonAlphanumeric = true;
    options.User.RequireUniqueEmail = true;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
})
.AddEntityFrameworkStores<IdentityDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "UretimERP.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.SlidingExpiration = true;
    options.Events.OnRedirectToLogin = context => Results.Problem(statusCode: 401, title: "Authentication required.").ExecuteAsync(context.Response.HttpContext);
    options.Events.OnRedirectToAccessDenied = context => Results.Problem(statusCode: 403, title: "Access denied.").ExecuteAsync(context.Response.HttpContext);
});
builder.Services.AddAuthorization(options => options.AddPolicy("AdminOnly", policy => policy.RequireRole(IdentitySetup.AdminRole)));
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "UretimERP.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseForwardedHeaders();
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseRequestObservability();
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    app.Logger.LogError("Unhandled request error: {ExceptionType}",
        context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error.GetType().Name ?? "Unknown");
    await Results.Problem(statusCode: 500, title: "An unexpected error occurred.").ExecuteAsync(context);
}));
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.MapGet("/health", async (IdentityDbContext db) =>
    await db.Database.CanConnectAsync()
        ? Results.Ok(new { status = "healthy", database = "connected" })
        : Results.Problem(statusCode: 503, title: "Database unavailable."));
app.MapGet("/ready", async (IdentityDbContext db) =>
{
    var ready = await db.Database.CanConnectAsync();
    ApiTelemetry.ReadinessChecks.Add(1, new KeyValuePair<string, object?>("ready", ready));
    return ready ? Results.Ok(new { status = "ready" }) : Results.Problem(statusCode: 503, title: "Database unavailable.");
});

app.MapGet("/api/auth/csrf", (HttpContext context, IAntiforgery antiforgery) =>
{
    var tokens = antiforgery.GetAndStoreTokens(context);
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(new { token = tokens.RequestToken });
});

var auth = app.MapGroup("/api/auth");
auth.MapPost("/login", async (LoginRequest request, HttpContext context, IAntiforgery antiforgery, SignInManager<AppUser> signIn) =>
{
    if (!await ValidateCsrfAsync(context, antiforgery)) return Results.Problem(statusCode: 400, title: "Invalid CSRF token.");
    if (!new EmailAddressAttribute().IsValid(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["credentials"] = ["A valid email and password are required."] });
    var result = await signIn.PasswordSignInAsync(request.Email, request.Password, isPersistent: false, lockoutOnFailure: true);
    if (result.IsLockedOut) return Results.Problem(statusCode: 429, title: "Account temporarily locked.");
    if (!result.Succeeded) return Results.Problem(statusCode: 401, title: "Invalid credentials.");
    return Results.Ok(new { authenticated = true });
}).RequireRateLimiting("login");
auth.MapPost("/logout", async (HttpContext context, IAntiforgery antiforgery, SignInManager<AppUser> signIn) =>
{
    if (!await ValidateCsrfAsync(context, antiforgery)) return Results.Problem(statusCode: 400, title: "Invalid CSRF token.");
    await signIn.SignOutAsync();
    return Results.NoContent();
}).RequireAuthorization();
auth.MapGet("/me", (ClaimsPrincipal user) => Results.Ok(new { email = user.FindFirstValue(ClaimTypes.Email), roles = user.FindAll(ClaimTypes.Role).Select(c => c.Value) })).RequireAuthorization();
app.MapGet("/api/admin/access-check", () => Results.Ok(new { access = "granted" })).RequireAuthorization("AdminOnly");
app.MapCatalogModule();
app.MapBomModule();
app.MapInventoryModule();
app.MapProductionOrderModule();
app.MapProcurementModule();
app.MapSalesModule();
app.MapPlanningModule();
app.MapReportingModule();

await IdentitySetup.InitializeAsync(app.Services, app.Environment, app.Configuration);
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<BomDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<InventoryDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<ProductionOrderDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<ProcurementDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<SalesDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<PlanningDbContext>().Database.MigrateAsync();
}
app.Run();

static async Task<bool> ValidateCsrfAsync(HttpContext context, IAntiforgery antiforgery)
{
    try { await antiforgery.ValidateRequestAsync(context); return true; }
    catch (AntiforgeryValidationException) { return false; }
}

public sealed record LoginRequest(string Email, string Password);
public partial class Program;
