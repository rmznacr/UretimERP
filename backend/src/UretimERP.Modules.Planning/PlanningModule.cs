using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Inventory;

namespace UretimERP.Modules.Planning;

public static class PlanningModule
{
    public static IServiceCollection AddPlanningModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<PlanningDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<PlanningSnapshotReader>();
        services.AddScoped<PlanningService>();
        return services;
    }
    public static IEndpointRouteBuilder MapPlanningModule(this IEndpointRouteBuilder app)
    {
        var planning = app.MapGroup("/api/planning").RequireAuthorization();
        planning.MapGet("/policies/{itemId:guid}", (Guid itemId, PlanningService service) =>
            Run(() => service.PolicyAsync(itemId)));
        planning.MapPut("/policies/{itemId:guid}", (Guid itemId, PlanningPolicyWrite request, PlanningService service) =>
            Run(() => service.SavePolicyAsync(itemId, request))).SecureWrite();
        planning.MapGet("/runs", (PlanningService service, int page = 1, int pageSize = 20) =>
            Run(() => service.RunsAsync(page, pageSize)));
        planning.MapPost("/runs", (PlanningRequest request, PlanningService service, ClaimsPrincipal user) =>
            Run(() => service.RunAsync(request, Actor(user)), value => $"/api/planning/runs/{value.Id}")).SecureWrite();
        planning.MapGet("/runs/{id:guid}", (Guid id, PlanningService service) => Run(() => service.GetAsync(id)));
        planning.MapGet("/runs/{id:guid}/buckets", (Guid id, PlanningService service, Guid? itemId,
            Guid? warehouseId, DateOnly? from, DateOnly? to, int page = 1, int pageSize = 50) =>
            Run(() => service.BucketsAsync(id, itemId, warehouseId, from, to, page, pageSize)));
        planning.MapGet("/runs/{id:guid}/recommendations", (Guid id, PlanningService service,
            string? kind, Guid? itemId, int page = 1, int pageSize = 20) =>
            Run(() => service.RecommendationsAsync(id, kind, itemId, page, pageSize)));
        planning.MapGet("/runs/{id:guid}/warnings", (Guid id, PlanningService service,
            string? code, int page = 1, int pageSize = 20) =>
            Run(() => service.WarningsAsync(id, code, page, pageSize)));
        return app;
    }
    private static Guid Actor(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id : throw new PlanningException(401, "Authentication required.");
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
            var result = await action();
            return createdPath is null ? Results.Ok(result) : Results.Created(createdPath(result), result);
        }
        catch (PlanningException error)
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
