using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace UretimERP.Api;

public static class ApiTelemetry
{
    public static readonly Meter Meter = new("UretimERP.Api", "1.0.0");
    public static readonly Histogram<double> HttpMilliseconds = Meter.CreateHistogram<double>("http.server.duration", "ms");
    public static readonly Counter<long> HttpErrors = Meter.CreateCounter<long>("http.server.errors");
    public static readonly Counter<long> TransactionConflicts = Meter.CreateCounter<long>("erp.transaction.conflicts");
    public static readonly Counter<long> OperationErrors = Meter.CreateCounter<long>("erp.operation.errors");
    public static readonly Counter<long> ReadinessChecks = Meter.CreateCounter<long>("erp.readiness.checks");
    public static readonly Histogram<double> DatabaseMilliseconds = Meter.CreateHistogram<double>("db.client.duration", "ms");
    public static readonly Counter<long> DatabaseErrors = Meter.CreateCounter<long>("db.client.errors");
}

public sealed class QueryTimingInterceptor : DbCommandInterceptor
{
    private static void Observe(CommandExecutedEventData data) =>
        ApiTelemetry.DatabaseMilliseconds.Record(data.Duration.TotalMilliseconds,
            new KeyValuePair<string, object?>("operation", data.ExecuteMethod.ToString()));

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData data, DbDataReader result)
    {
        Observe(data);
        return result;
    }
    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData data,
        DbDataReader result, CancellationToken cancellationToken = default)
    {
        Observe(data);
        return ValueTask.FromResult(result);
    }
    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData data, int result)
    {
        Observe(data);
        return result;
    }
    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData data,
        int result, CancellationToken cancellationToken = default)
    {
        Observe(data);
        return ValueTask.FromResult(result);
    }
    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData data, object? result)
    {
        Observe(data);
        return result;
    }
    public override ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData data,
        object? result, CancellationToken cancellationToken = default)
    {
        Observe(data);
        return ValueTask.FromResult(result);
    }
    public override void CommandFailed(DbCommand command, CommandErrorEventData data)
    {
        ApiTelemetry.DatabaseErrors.Add(1);
    }
    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData data,
        CancellationToken cancellationToken = default)
    {
        ApiTelemetry.DatabaseErrors.Add(1);
        return Task.CompletedTask;
    }
}

public static class RequestObservability
{
    public static IApplicationBuilder UseRequestObservability(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var supplied = context.Request.Headers["X-Correlation-ID"].ToString();
            var correlationId = Guid.TryParse(supplied, out var parsed) ? parsed.ToString("N") : Guid.NewGuid().ToString("N");
            context.Response.Headers["X-Correlation-ID"] = correlationId;
            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("UretimERP.Request");
            using var scope = logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId });
            var stopwatch = Stopwatch.StartNew();
            try { await next(context); }
            finally
            {
                stopwatch.Stop();
                var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
                var tags = new KeyValuePair<string, object?>[]
                {
                    new("route", route), new("method", context.Request.Method),
                    new("status", context.Response.StatusCode)
                };
                ApiTelemetry.HttpMilliseconds.Record(stopwatch.Elapsed.TotalMilliseconds, tags);
                if (context.Response.StatusCode >= 400)
                {
                    ApiTelemetry.HttpErrors.Add(1, tags);
                    if (context.Response.StatusCode == 409 && (route.Contains("inventory") || route.Contains("production-orders") ||
                        route.Contains("purchase-orders") || route.Contains("sales-orders")))
                        ApiTelemetry.TransactionConflicts.Add(1, new KeyValuePair<string, object?>("route", route));
                    if (route.Contains("inventory") || route.Contains("production-orders"))
                        ApiTelemetry.OperationErrors.Add(1, new KeyValuePair<string, object?>("route", route));
                }
                logger.LogInformation("HTTP {Method} {Route} completed with {StatusCode} in {ElapsedMilliseconds:F1} ms",
                    context.Request.Method, route, context.Response.StatusCode, stopwatch.Elapsed.TotalMilliseconds);
            }
        });
}
