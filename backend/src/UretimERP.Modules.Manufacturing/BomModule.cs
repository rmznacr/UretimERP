using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Catalog;
using System.Security.Claims;

namespace UretimERP.Modules.Manufacturing;

public static class BomModule
{
    public static IServiceCollection AddBomModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<BomDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<BomService>();
        return services;
    }

    public static IEndpointRouteBuilder MapBomModule(this IEndpointRouteBuilder app)
    {
        var boms = app.MapGroup("/api/boms").RequireAuthorization();
        boms.MapGet("/", (BomService service, Guid? productId, BomStatus? status, string? search, int page = 1, int pageSize = 20) =>
            Run(() => service.ListAsync(productId, status, search, page, pageSize)));
        boms.MapGet("/{id:guid}", (Guid id, BomService service) => Run(() => service.GetAsync(id)));
        boms.MapGet("/{id:guid}/calculation", (Guid id, decimal quantity, BomService service) =>
            Run(() => service.CalculateAsync(id, quantity)));
        boms.MapPost("/", (BomWrite request, BomService service) =>
            Run(() => service.CreateAsync(request), (BomDto value) => $"/api/boms/{value.Id}")).SecureWrite();
        boms.MapPut("/{id:guid}", (Guid id, BomEdit request, BomService service) =>
            Run(() => service.EditAsync(id, request))).SecureWrite();
        boms.MapPost("/{id:guid}/versions", (Guid id, BomVersionWrite request, BomService service) =>
            Run(() => service.NewVersionAsync(id, request), (BomDto value) => $"/api/boms/{value.Id}")).SecureWrite();
        boms.MapPost("/{id:guid}/release", (Guid id, BomTransition request, BomService service, ClaimsPrincipal user) =>
            Run(() => service.ReleaseAsync(id, request, Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!)))).SecureWrite();
        boms.MapPost("/{id:guid}/archive", (Guid id, BomTransition request, BomService service) =>
            Run(() => service.ArchiveAsync(id, request))).SecureWrite();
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

    private static async Task<IResult> Run<T>(Func<Task<T>> action, Func<T, string>? createdPath = null)
    {
        try
        {
            var result = await action();
            return createdPath is null ? Results.Ok(result) : Results.Created(createdPath(result), result);
        }
        catch (BomException error)
        {
            return error.Errors is null ? Results.Problem(statusCode: error.StatusCode, title: error.Title)
                : Results.ValidationProblem(error.Errors);
        }
        catch (CatalogException error)
        {
            return error.Errors is null ? Results.Problem(statusCode: error.StatusCode, title: error.Title)
                : Results.ValidationProblem(error.Errors);
        }
    }
}
