using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Inventory;
using UretimERP.Modules.Manufacturing;

namespace UretimERP.Modules.ProductionOrders;

public static class ProductionOrderModule
{
    public static IServiceCollection AddProductionOrderModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ProductionOrderDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<ProductionOrderService>();
        return services;
    }

    public static IEndpointRouteBuilder MapProductionOrderModule(this IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/api/production-orders").RequireAuthorization();
        orders.MapGet("/", (ProductionOrderService service, ProductionStatus? status, Guid? productId,
            string? search, int page = 1, int pageSize = 20) =>
            Run(() => service.ListAsync(status, productId, search, page, pageSize)));
        orders.MapGet("/{id:guid}", (Guid id, ProductionOrderService service) => Run(() => service.GetAsync(id)));
        orders.MapPost("/", (ProductionOrderWrite request, ProductionOrderService service, ClaimsPrincipal user) =>
            Run(() => service.CreateAsync(request, Actor(user)), value => $"/api/production-orders/{value.Id}")).SecureWrite();
        orders.MapPost("/{id:guid}/release", (Guid id, ProductionTransition request, ProductionOrderService service, ClaimsPrincipal user) =>
            Run(() => service.ReleaseAsync(id, request, Actor(user)))).SecureWrite();
        orders.MapPost("/{id:guid}/start", (Guid id, ProductionTransition request, ProductionOrderService service, ClaimsPrincipal user) =>
            Run(() => service.StartAsync(id, request, Actor(user)))).SecureWrite();
        orders.MapPost("/{id:guid}/output", (Guid id, ProductionResultWrite request, ProductionOrderService service, ClaimsPrincipal user) =>
            Run(() => service.RecordOutputAsync(id, request, Actor(user)))).SecureWrite();
        orders.MapPost("/{id:guid}/cancel", (Guid id, ProductionTransition request, ProductionOrderService service, ClaimsPrincipal user) =>
            Run(() => service.CancelAsync(id, request, Actor(user)))).SecureWrite();
        return app;
    }

    private static Guid Actor(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : throw new ProductionException(401, "Authentication required.");

    private static RouteHandlerBuilder SecureWrite(this RouteHandlerBuilder route) =>
        route.RequireAuthorization("AdminOnly").AddEndpointFilter(async (context, next) =>
        {
            var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
            try { await antiforgery.ValidateRequestAsync(context.HttpContext); }
            catch (AntiforgeryValidationException) { return Results.Problem(statusCode: 400, title: "Invalid CSRF token."); }
            return await next(context);
        });

    private static async Task<IResult> Run<T>(Func<Task<T>> action, Func<T, string>? createdPath = null)
    {
        try
        {
            var value = await action();
            return createdPath is null ? Results.Ok(value) : Results.Created(createdPath(value), value);
        }
        catch (ProductionException error)
        {
            return error.Errors is null ? Results.Problem(statusCode: error.StatusCode, title: error.Title)
                : Results.ValidationProblem(error.Errors);
        }
        catch (InventoryException error)
        {
            return error.Errors is null ? Results.Problem(statusCode: error.StatusCode, title: error.Title)
                : Results.ValidationProblem(error.Errors);
        }
        catch (BomException error)
        {
            return error.Errors is null ? Results.Problem(statusCode: error.StatusCode, title: error.Title)
                : Results.ValidationProblem(error.Errors);
        }
    }
}
