using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;

namespace UretimERP.Modules.Catalog;

public static class CatalogModule
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CatalogDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<CatalogService>();
        services.AddScoped<ICatalogLookup, CatalogLookup>();
        return services;
    }

    public static IEndpointRouteBuilder MapCatalogModule(this IEndpointRouteBuilder app)
    {
        var catalog = app.MapGroup("/api/catalog").RequireAuthorization();

        catalog.MapGet("/units", (CatalogService service, string? search = null, bool? active = null, int page = 1, int pageSize = 20) =>
            Run(() => service.ListUnitsAsync(search, active, page, pageSize)));
        catalog.MapGet("/units/{id:guid}", (Guid id, CatalogService service) => Run(() => service.GetUnitAsync(id)));
        catalog.MapPost("/units", (UnitWrite request, CatalogService service) =>
            Run(() => service.CreateUnitAsync(request), "/api/catalog/units", (UnitDto x) => x.Id)).SecureWrite();
        catalog.MapPut("/units/{id:guid}", (Guid id, UnitWrite request, CatalogService service) =>
            Run(() => service.UpdateUnitAsync(id, request))).SecureWrite();

        catalog.MapGet("/items", (CatalogService service, string? search = null, ItemKind? kind = null, bool? active = null, int page = 1, int pageSize = 20) =>
            Run(() => service.ListItemsAsync(search, kind, active, page, pageSize)));
        catalog.MapGet("/items/{id:guid}", (Guid id, CatalogService service) => Run(() => service.GetItemAsync(id)));
        catalog.MapPost("/items", (ItemWrite request, CatalogService service, ClaimsPrincipal user) =>
            Run(() => service.CreateItemAsync(request, Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!)), "/api/catalog/items", (ItemDto x) => x.Id)).SecureWrite();
        catalog.MapPut("/items/{id:guid}", (Guid id, ItemWrite request, CatalogService service, ClaimsPrincipal user) =>
            Run(() => service.UpdateItemAsync(id, request, Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!)))).SecureWrite();

        catalog.MapGet("/warehouses", (CatalogService service, string? search = null, bool? active = null, int page = 1, int pageSize = 20) =>
            Run(() => service.ListWarehousesAsync(search, active, page, pageSize)));
        catalog.MapGet("/warehouses/{id:guid}", (Guid id, CatalogService service) => Run(() => service.GetWarehouseAsync(id)));
        catalog.MapPost("/warehouses", (WarehouseWrite request, CatalogService service) =>
            Run(() => service.CreateWarehouseAsync(request), "/api/catalog/warehouses", (WarehouseDto x) => x.Id)).SecureWrite();
        catalog.MapPut("/warehouses/{id:guid}", (Guid id, WarehouseWrite request, CatalogService service) =>
            Run(() => service.UpdateWarehouseAsync(id, request))).SecureWrite();

        catalog.MapGet("/suppliers", (CatalogService service, string? search = null, bool? active = null, int page = 1, int pageSize = 20) =>
            Run(() => service.ListSuppliersAsync(search, active, page, pageSize)));
        catalog.MapGet("/suppliers/{id:guid}", (Guid id, CatalogService service) => Run(() => service.GetSupplierAsync(id)));
        catalog.MapPost("/suppliers", (SupplierWrite request, CatalogService service) =>
            Run(() => service.CreateSupplierAsync(request), "/api/catalog/suppliers", (SupplierDto x) => x.Id)).SecureWrite();
        catalog.MapPut("/suppliers/{id:guid}", (Guid id, SupplierWrite request, CatalogService service) =>
            Run(() => service.UpdateSupplierAsync(id, request))).SecureWrite();

        return app;
    }

    private static RouteHandlerBuilder SecureWrite(this RouteHandlerBuilder route) =>
        route.RequireAuthorization("AdminOnly").AddEndpointFilter(async (context, next) =>
        {
            var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
            try { await antiforgery.ValidateRequestAsync(context.HttpContext); }
            catch (AntiforgeryValidationException) { return Results.Problem(statusCode: 400, title: "Invalid CSRF token."); }
            return await next(context);
        });

    private static async Task<IResult> Run<T>(Func<Task<T>> operation, string? createdPath = null, Func<T, Guid>? id = null)
    {
        try
        {
            var value = await operation();
            return createdPath is not null && id is not null
                ? Results.Created($"{createdPath}/{id(value)}", value)
                : Results.Ok(value);
        }
        catch (CatalogException error)
        {
            return error.Errors is not null ? Results.ValidationProblem(error.Errors)
                : Results.Problem(statusCode: error.StatusCode, title: error.Title);
        }
    }
}
