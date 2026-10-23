using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace UretimERP.Modules.Inventory;

public static class InventoryModule
{
    public static IServiceCollection AddInventoryModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<InventoryDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<InventoryService>();
        return services;
    }

    public static IEndpointRouteBuilder MapInventoryModule(this IEndpointRouteBuilder app)
    {
        var inventory = app.MapGroup("/api/inventory").RequireAuthorization();
        inventory.MapGet("/balances", (InventoryService service, Guid? itemId, Guid? warehouseId, int page = 1, int pageSize = 20) =>
            Run(() => service.BalancesAsync(itemId, warehouseId, page, pageSize)));
        inventory.MapGet("/entries", (InventoryService service, Guid? itemId, Guid? warehouseId, int page = 1, int pageSize = 20) =>
            Run(() => service.EntriesAsync(itemId, warehouseId, page, pageSize)));
        inventory.MapGet("/reservations", (InventoryService service, Guid? itemId, Guid? warehouseId, ReservationStatus? status, int page = 1, int pageSize = 20) =>
            Run(() => service.ReservationsAsync(itemId, warehouseId, status, page, pageSize)));
        inventory.MapGet("/reservations/{id:guid}", (Guid id, InventoryService service) => Run(() => service.ReservationAsync(id)));
        inventory.MapGet("/operations/{id:guid}", (Guid id, InventoryService service) => Run(() => service.OperationAsync(id)));
        inventory.MapPost("/opening-balances", (StockWrite request, InventoryService service, ClaimsPrincipal user) =>
            Run(() => service.PostStockAsync(MovementKind.OpeningBalance, request, Actor(user)))).SecureWrite();
        inventory.MapPost("/receipts", (StockWrite request, InventoryService service, ClaimsPrincipal user) =>
            Run(() => service.PostStockAsync(MovementKind.Receipt, request, Actor(user)))).SecureWrite();
        inventory.MapPost("/issues", (StockWrite request, InventoryService service, ClaimsPrincipal user) =>
            Run(() => service.PostStockAsync(MovementKind.Issue, request, Actor(user)))).SecureWrite();
        inventory.MapPost("/adjustments", (StockWrite request, InventoryService service, ClaimsPrincipal user) =>
            Run(() => service.PostStockAsync(MovementKind.Adjustment, request, Actor(user)))).SecureWrite();
        inventory.MapPost("/transfers", (TransferWrite request, InventoryService service, ClaimsPrincipal user) =>
            Run(() => service.TransferAsync(request, Actor(user)))).SecureWrite();
        inventory.MapPost("/reservations", (ReservationWrite request, InventoryService service, ClaimsPrincipal user) =>
            Run(() => service.ReserveAsync(request, Actor(user)))).SecureWrite();
        inventory.MapPost("/reservations/{id:guid}/release", (Guid id, ReservationAction request, InventoryService service, ClaimsPrincipal user) =>
            Run(() => service.ReleaseReservationAsync(id, request, Actor(user)))).SecureWrite();
        inventory.MapPost("/reservations/{id:guid}/consume", (Guid id, ReservationAction request, InventoryService service, ClaimsPrincipal user) =>
            Run(() => service.ConsumeReservationAsync(id, request, Actor(user)))).SecureWrite();
        inventory.MapPost("/operations/{id:guid}/reverse", (Guid id, ReversalWrite request, InventoryService service, ClaimsPrincipal user) =>
            Run(() => service.ReverseAsync(id, request, Actor(user)))).SecureWrite();
        return app;
    }

    private static Guid Actor(ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : throw new InventoryException(401, "Authentication required.");

    private static RouteHandlerBuilder SecureWrite(this RouteHandlerBuilder route) =>
        route.RequireAuthorization("AdminOnly").AddEndpointFilter(async (context, next) =>
        {
            var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
            try { await antiforgery.ValidateRequestAsync(context.HttpContext); }
            catch (AntiforgeryValidationException) { return Results.Problem(statusCode: 400, title: "Invalid CSRF token."); }
            return await next(context);
        });

    private static async Task<IResult> Run<T>(Func<Task<T>> action)
    {
        try { return Results.Ok(await action()); }
        catch (InventoryException error)
        {
            return error.Errors is null ? Results.Problem(statusCode: error.StatusCode, title: error.Title)
                : Results.ValidationProblem(error.Errors);
        }
    }
}
