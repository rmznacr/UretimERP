using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Inventory;

namespace UretimERP.Modules.Procurement;

public static class ProcurementModule
{
    public static IServiceCollection AddProcurementModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ProcurementDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<ProcurementService>();
        return services;
    }

    public static IEndpointRouteBuilder MapProcurementModule(this IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/api/purchase-orders").RequireAuthorization();
        orders.MapGet("/", (ProcurementService service, PurchaseStatus? status, Guid? supplierId,
            string? search, int page = 1, int pageSize = 20) =>
            Run(() => service.ListAsync(status, supplierId, search, page, pageSize)));
        orders.MapGet("/{id:guid}", (Guid id, ProcurementService service) => Run(() => service.GetAsync(id)));
        orders.MapPost("/", (PurchaseWrite request, ProcurementService service, ClaimsPrincipal user) =>
            Run(() => service.CreateAsync(request, Actor(user)), value => $"/api/purchase-orders/{value.Id}")).SecureWrite();
        orders.MapPost("/{id:guid}/confirm", (Guid id, PurchaseTransition request, ProcurementService service, ClaimsPrincipal user) =>
            Run(() => service.ConfirmAsync(id, request, Actor(user)))).SecureWrite();
        orders.MapPost("/{id:guid}/receive", (Guid id, PurchaseReceiptWrite request, ProcurementService service, ClaimsPrincipal user) =>
            Run(() => service.ReceiveAsync(id, request, Actor(user)))).SecureWrite();
        orders.MapPost("/{id:guid}/cancel", (Guid id, PurchaseTransition request, ProcurementService service, ClaimsPrincipal user) =>
            Run(() => service.CancelAsync(id, request, Actor(user)))).SecureWrite();
        return app;
    }

    private static Guid Actor(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id : throw new ProcurementException(401, "Authentication required.");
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
        catch (ProcurementException error)
        {
            return error.Errors is null ? Results.Problem(statusCode: error.StatusCode, title: error.Title)
                : Results.ValidationProblem(error.Errors);
        }
        catch (InventoryException error)
        {
            return error.Errors is null ? Results.Problem(statusCode: error.StatusCode, title: error.Title)
                : Results.ValidationProblem(error.Errors);
        }
    }
}
