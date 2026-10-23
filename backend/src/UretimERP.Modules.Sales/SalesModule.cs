using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Inventory;

namespace UretimERP.Modules.Sales;

public static class SalesModule
{
    public static IServiceCollection AddSalesModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<SalesDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<SalesService>();
        return services;
    }

    public static IEndpointRouteBuilder MapSalesModule(this IEndpointRouteBuilder app)
    {
        var customers = app.MapGroup("/api/customers").RequireAuthorization();
        customers.MapGet("/", (SalesService service, string? search, bool? active, int page = 1, int pageSize = 20) =>
            Run(() => service.CustomersAsync(search, active, page, pageSize)));
        customers.MapGet("/{id:guid}", (Guid id, SalesService service) => Run(() => service.CustomerAsync(id)));
        customers.MapPost("/", (CustomerWrite request, SalesService service) =>
            Run(() => service.CreateCustomerAsync(request), value => $"/api/customers/{value.Id}")).SecureWrite();
        customers.MapPut("/{id:guid}", (Guid id, CustomerWrite request, SalesService service) =>
            Run(() => service.UpdateCustomerAsync(id, request))).SecureWrite();

        var orders = app.MapGroup("/api/sales-orders").RequireAuthorization();
        orders.MapGet("/", (SalesService service, SalesStatus? status, Guid? customerId,
            string? search, int page = 1, int pageSize = 20) =>
            Run(() => service.ListAsync(status, customerId, search, page, pageSize)));
        orders.MapGet("/{id:guid}", (Guid id, SalesService service) => Run(() => service.GetAsync(id)));
        orders.MapPost("/", (SalesWrite request, SalesService service, ClaimsPrincipal user) =>
            Run(() => service.CreateAsync(request, Actor(user)), value => $"/api/sales-orders/{value.Id}")).SecureWrite();
        orders.MapPost("/{id:guid}/confirm", (Guid id, SalesTransition request, SalesService service, ClaimsPrincipal user) =>
            Run(() => service.ConfirmAsync(id, request, Actor(user)))).SecureWrite();
        orders.MapPost("/{id:guid}/allocate", (Guid id, SalesAllocationWrite request, SalesService service, ClaimsPrincipal user) =>
            Run(() => service.AllocateAsync(id, request, Actor(user)))).SecureWrite();
        orders.MapPost("/{id:guid}/ship", (Guid id, SalesShipmentWrite request, SalesService service, ClaimsPrincipal user) =>
            Run(() => service.ShipAsync(id, request, Actor(user)))).SecureWrite();
        orders.MapPost("/{id:guid}/cancel", (Guid id, SalesTransition request, SalesService service, ClaimsPrincipal user) =>
            Run(() => service.CancelAsync(id, request, Actor(user)))).SecureWrite();
        return app;
    }

    private static Guid Actor(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id : throw new SalesException(401, "Authentication required.");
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
        catch (SalesException error)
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
