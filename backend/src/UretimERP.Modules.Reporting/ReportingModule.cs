using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UretimERP.Modules.Inventory;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Planning;
using UretimERP.Modules.Procurement;
using UretimERP.Modules.ProductionOrders;
using UretimERP.Modules.Sales;

namespace UretimERP.Modules.Reporting;

public sealed record ReportFilter(DateOnly? From, DateOnly? To, Guid? WarehouseId, Guid? ItemId,
    string? Status, int Page = 1, int PageSize = 20, string Sort = "date", bool Descending = true);
public sealed record ReportPage<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
public sealed record MoneyTotal(string Currency, decimal Amount);
public sealed record QuantityTotal(string Unit, decimal Quantity);
public sealed record DayCount(DateOnly Date, decimal Value);
public sealed record DayUnitQuantity(DateOnly Date, string Unit, decimal Value);
public sealed record StatusCount(string Status, int Count);
public sealed record OrderReportRow(Guid Id, string Number, DateOnly OrderDate, string Status,
    string Partner, string Warehouse, string Currency, decimal Amount, decimal OutstandingQuantity);
public sealed record BalanceReportRow(Guid ItemId, Guid WarehouseId, decimal OnHand, decimal Reserved, decimal Available);
public sealed record MovementReportRow(Guid Id, DateTime OccurredAtUtc, Guid ItemId, Guid WarehouseId,
    string Kind, decimal QuantityDelta, string? SourceReference);
public sealed record ProductionReportRow(Guid Id, string Number, DateTime CreatedAtUtc, string Status,
    Guid ProductId, Guid WarehouseId, string Unit, decimal Planned, decimal Produced);
public sealed record RecommendationReportRow(Guid Id, DateOnly NeedDate, string Kind, Guid ItemId,
    Guid WarehouseId, string Sku, string Unit, decimal Quantity, DateOnly ReleaseDate);
public sealed record StockSlice(string Sku, string Warehouse, string Unit, decimal OnHand, decimal Reserved, decimal Available);
public sealed record DashboardReport(
    int SalesOrders, IReadOnlyList<MoneyTotal> SalesOrderAmounts, int OpenSalesOrders, int CompletedShipments,
    IReadOnlyList<QuantityTotal> PendingShipmentQuantities, int PurchaseOrders, int OpenPurchaseOrders, int CompletedReceipts,
    IReadOnlyList<QuantityTotal> PendingReceiptQuantities, IReadOnlyList<MoneyTotal> PurchaseOrderAmounts,
    int StockMovements, int StockWarnings, int OpenReservations, IReadOnlyList<StockSlice> StockDistribution,
    int OpenProductionOrders, int ProductionInProgress, IReadOnlyList<QuantityTotal> CompletedProductionQuantities, int OverdueProductionOrders,
    DateTime? LatestPlanningRunUtc, int PurchaseRecommendations, int ProductionRecommendations,
    int LatePlanningWarnings, int MaterialShortages,
    IReadOnlyList<DayCount> SalesTrend, IReadOnlyList<DayCount> PurchaseTrend,
    IReadOnlyList<DayCount> ReceiptsTrend, IReadOnlyList<DayUnitQuantity> ProductionTrend,
    IReadOnlyList<StatusCount> SalesStatuses, IReadOnlyList<StatusCount> PurchaseStatuses,
    IReadOnlyList<StatusCount> ProductionStatuses);

public sealed class ReportingService(CatalogDbContext catalog, SalesDbContext sales, ProcurementDbContext procurement,
    InventoryDbContext inventory, ProductionOrderDbContext production, PlanningDbContext planning)
{
    public static bool Valid(ReportFilter f) => f.Page is > 0 and <= 1_000_000 && f.PageSize is >= 1 and <= 100
        && (f.From is null || f.To is null || f.From <= f.To)
        && (f.From is null || f.To is null || f.To.Value.DayNumber - f.From.Value.DayNumber <= 3660)
        && f.Sort is "date" or "number" or "amount" or "status";

    private IQueryable<SalesOrder> Sales(ReportFilter f)
    {
        var q = sales.Orders.AsNoTracking().AsQueryable();
        if (f.From is { } from) q = q.Where(x => x.OrderDate >= from);
        if (f.To is { } to) q = q.Where(x => x.OrderDate <= to);
        if (f.WarehouseId is { } warehouse) q = q.Where(x => x.WarehouseId == warehouse);
        if (f.ItemId is { } item) q = q.Where(x => x.Lines.Any(l => l.ItemId == item));
        if (!string.IsNullOrWhiteSpace(f.Status) && Enum.TryParse<SalesStatus>(f.Status, true, out var status))
            q = q.Where(x => x.Status == status);
        return q;
    }
    private IQueryable<PurchaseOrder> Purchases(ReportFilter f)
    {
        var q = procurement.Orders.AsNoTracking().AsQueryable();
        if (f.From is { } from) q = q.Where(x => x.OrderDate >= from);
        if (f.To is { } to) q = q.Where(x => x.OrderDate <= to);
        if (f.WarehouseId is { } warehouse) q = q.Where(x => x.WarehouseId == warehouse);
        if (f.ItemId is { } item) q = q.Where(x => x.Lines.Any(l => l.ItemId == item));
        if (!string.IsNullOrWhiteSpace(f.Status) && Enum.TryParse<PurchaseStatus>(f.Status, true, out var status))
            q = q.Where(x => x.Status == status);
        return q;
    }
    public static bool ValidStatus(string kind, string? status) => string.IsNullOrWhiteSpace(status) ||
        (kind == "sales" && Enum.TryParse<SalesStatus>(status, true, out var sale) && Enum.IsDefined(sale)) ||
        (kind == "purchases" && Enum.TryParse<PurchaseStatus>(status, true, out var purchase) && Enum.IsDefined(purchase)) ||
        (kind == "production" && Enum.TryParse<ProductionStatus>(status, true, out var production) && Enum.IsDefined(production)) ||
        (kind == "movements" && Enum.TryParse<MovementKind>(status, true, out var movement) && Enum.IsDefined(movement)) ||
        (kind == "recommendations" && status is "Purchase" or "Production");

    private static IOrderedQueryable<SalesOrder> OrderSales(IQueryable<SalesOrder> q, ReportFilter f) =>
        (f.Sort, f.Descending) switch
        {
            ("number", true) => q.OrderByDescending(x => x.Number).ThenBy(x => x.Id),
            ("number", false) => q.OrderBy(x => x.Number).ThenBy(x => x.Id),
            ("amount", true) => q.OrderByDescending(x => x.TotalAmount).ThenBy(x => x.Id),
            ("amount", false) => q.OrderBy(x => x.TotalAmount).ThenBy(x => x.Id),
            ("status", true) => q.OrderByDescending(x => x.Status).ThenBy(x => x.Id),
            ("status", false) => q.OrderBy(x => x.Status).ThenBy(x => x.Id),
            (_, true) => q.OrderByDescending(x => x.OrderDate).ThenBy(x => x.Id),
            _ => q.OrderBy(x => x.OrderDate).ThenBy(x => x.Id)
        };
    private static IOrderedQueryable<PurchaseOrder> OrderPurchases(IQueryable<PurchaseOrder> q, ReportFilter f) =>
        (f.Sort, f.Descending) switch
        {
            ("number", true) => q.OrderByDescending(x => x.Number).ThenBy(x => x.Id),
            ("number", false) => q.OrderBy(x => x.Number).ThenBy(x => x.Id),
            ("amount", true) => q.OrderByDescending(x => x.TotalAmount).ThenBy(x => x.Id),
            ("amount", false) => q.OrderBy(x => x.TotalAmount).ThenBy(x => x.Id),
            ("status", true) => q.OrderByDescending(x => x.Status).ThenBy(x => x.Id),
            ("status", false) => q.OrderBy(x => x.Status).ThenBy(x => x.Id),
            (_, true) => q.OrderByDescending(x => x.OrderDate).ThenBy(x => x.Id),
            _ => q.OrderBy(x => x.OrderDate).ThenBy(x => x.Id)
        };

    public async Task<ReportPage<OrderReportRow>> SalesPage(ReportFilter f)
    {
        var q = Sales(f);
        var total = await q.CountAsync();
        var rows = await OrderSales(q, f).Skip((f.Page - 1) * f.PageSize).Take(f.PageSize)
            .Select(x => new OrderReportRow(x.Id, x.Number, x.OrderDate, x.Status.ToString(),
                x.CustomerName, x.WarehouseCode, x.Currency, x.TotalAmount,
                x.Lines.Sum(l => l.Quantity - l.ShippedQuantity))).ToListAsync();
        return new(rows, total, f.Page, f.PageSize);
    }
    public async Task<ReportPage<OrderReportRow>> PurchasePage(ReportFilter f)
    {
        var q = Purchases(f);
        var total = await q.CountAsync();
        var rows = await OrderPurchases(q, f).Skip((f.Page - 1) * f.PageSize).Take(f.PageSize)
            .Select(x => new OrderReportRow(x.Id, x.Number, x.OrderDate, x.Status.ToString(),
                x.SupplierName, x.WarehouseCode, x.Currency, x.TotalAmount,
                x.Lines.Sum(l => l.Quantity - l.ReceivedQuantity))).ToListAsync();
        return new(rows, total, f.Page, f.PageSize);
    }
    public async Task<ReportPage<BalanceReportRow>> BalancePage(ReportFilter f)
    {
        var q = inventory.Balances.AsNoTracking().AsQueryable();
        if (f.ItemId is { } item) q = q.Where(x => x.ItemId == item);
        if (f.WarehouseId is { } warehouse) q = q.Where(x => x.WarehouseId == warehouse);
        var total = await q.CountAsync();
        var rows = await q.OrderBy(x => x.WarehouseId).ThenBy(x => x.ItemId)
            .Skip((f.Page - 1) * f.PageSize).Take(f.PageSize)
            .Select(x => new BalanceReportRow(x.ItemId, x.WarehouseId, x.OnHand, x.Reserved,
                x.OnHand - x.Reserved)).ToListAsync();
        return new(rows, total, f.Page, f.PageSize);
    }
    public async Task<ReportPage<MovementReportRow>> MovementPage(ReportFilter f)
    {
        var q = inventory.Entries.AsNoTracking().AsQueryable();
        if (f.ItemId is { } item) q = q.Where(x => x.ItemId == item);
        if (f.WarehouseId is { } warehouse) q = q.Where(x => x.WarehouseId == warehouse);
        if (f.From is { } from) q = q.Where(x => x.OccurredAtUtc >= from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (f.To is { } to) q = q.Where(x => x.OccurredAtUtc < to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (!string.IsNullOrWhiteSpace(f.Status) && Enum.TryParse<MovementKind>(f.Status, true, out var status))
            q = q.Where(x => x.Kind == status);
        var total = await q.CountAsync();
        q = f.Descending ? q.OrderByDescending(x => x.OccurredAtUtc).ThenBy(x => x.Id)
            : q.OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Id);
        var rows = await q.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize)
            .Select(x => new MovementReportRow(x.Id, x.OccurredAtUtc, x.ItemId, x.WarehouseId,
                x.Kind.ToString(), x.QuantityDelta, x.SourceReference)).ToListAsync();
        return new(rows, total, f.Page, f.PageSize);
    }
    public async Task<ReportPage<ProductionReportRow>> ProductionPage(ReportFilter f)
    {
        var q = production.Orders.AsNoTracking().AsQueryable();
        if (f.ItemId is { } item) q = q.Where(x => x.ProductId == item);
        if (f.WarehouseId is { } warehouse) q = q.Where(x => x.TargetWarehouseId == warehouse);
        if (f.From is { } from) q = q.Where(x => x.CreatedAtUtc >= from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (f.To is { } to) q = q.Where(x => x.CreatedAtUtc < to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (!string.IsNullOrWhiteSpace(f.Status) && Enum.TryParse<ProductionStatus>(f.Status, true, out var status))
            q = q.Where(x => x.Status == status);
        var total = await q.CountAsync();
        q = (f.Sort, f.Descending) switch
        {
            ("number", true) => q.OrderByDescending(x => x.Number).ThenBy(x => x.Id),
            ("number", false) => q.OrderBy(x => x.Number).ThenBy(x => x.Id),
            ("status", true) => q.OrderByDescending(x => x.Status).ThenBy(x => x.Id),
            ("status", false) => q.OrderBy(x => x.Status).ThenBy(x => x.Id),
            (_, true) => q.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id),
            _ => q.OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
        };
        var rows = await q.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize)
            .Select(x => new ProductionReportRow(x.Id, x.Number, x.CreatedAtUtc, x.Status.ToString(),
                x.ProductId, x.TargetWarehouseId, x.ProductUnitCode, x.PlannedQuantity, x.ProducedQuantity)).ToListAsync();
        return new(rows, total, f.Page, f.PageSize);
    }
    public async Task<ReportPage<RecommendationReportRow>> RecommendationPage(ReportFilter f)
    {
        var latest = await planning.Runs.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
        var q = planning.Recommendations.AsNoTracking().Where(x => x.PlanningRunId == latest);
        if (f.ItemId is { } item) q = q.Where(x => x.ItemId == item);
        if (f.WarehouseId is { } warehouse) q = q.Where(x => x.WarehouseId == warehouse);
        if (f.From is { } from) q = q.Where(x => x.NeedDate >= from);
        if (f.To is { } to) q = q.Where(x => x.NeedDate <= to);
        if (!string.IsNullOrWhiteSpace(f.Status)) q = q.Where(x => x.Kind == f.Status);
        var total = await q.CountAsync();
        q = f.Descending ? q.OrderByDescending(x => x.NeedDate).ThenBy(x => x.Id)
            : q.OrderBy(x => x.NeedDate).ThenBy(x => x.Id);
        var rows = await q.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize)
            .Select(x => new RecommendationReportRow(x.Id, x.NeedDate, x.Kind, x.ItemId, x.WarehouseId,
                x.Sku, x.UnitCode, x.Quantity, x.ReleaseDate)).ToListAsync();
        return new(rows, total, f.Page, f.PageSize);
    }
    public async Task<DashboardReport> Dashboard(ReportFilter f)
    {
        var s = Sales(f);
        var p = Purchases(f);
        var prod = production.Orders.AsNoTracking().AsQueryable();
        if (f.ItemId is { } item) prod = prod.Where(x => x.ProductId == item);
        if (f.WarehouseId is { } warehouse) prod = prod.Where(x => x.TargetWarehouseId == warehouse);
        if (f.From is { } from) prod = prod.Where(x => x.CreatedAtUtc >= from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (f.To is { } to) prod = prod.Where(x => x.CreatedAtUtc < to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var entries = inventory.Entries.AsNoTracking().AsQueryable();
        if (f.ItemId is { } entryItem) entries = entries.Where(x => x.ItemId == entryItem);
        if (f.WarehouseId is { } entryWarehouse) entries = entries.Where(x => x.WarehouseId == entryWarehouse);
        if (f.From is { } entryFrom) entries = entries.Where(x => x.OccurredAtUtc >= entryFrom.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (f.To is { } entryTo) entries = entries.Where(x => x.OccurredAtUtc < entryTo.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var balances = inventory.Balances.AsNoTracking().AsQueryable();
        if (f.ItemId is { } balanceItem) balances = balances.Where(x => x.ItemId == balanceItem);
        if (f.WarehouseId is { } balanceWarehouse) balances = balances.Where(x => x.WarehouseId == balanceWarehouse);
        var reservations = inventory.Reservations.AsNoTracking().Where(x => x.Status == ReservationStatus.Active);
        if (f.ItemId is { } reservationItem) reservations = reservations.Where(x => x.ItemId == reservationItem);
        if (f.WarehouseId is { } reservationWarehouse) reservations = reservations.Where(x => x.WarehouseId == reservationWarehouse);
        var last = await planning.Runs.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new { x.Id, x.CreatedAtUtc }).FirstOrDefaultAsync();
        var recommendations = planning.Recommendations.AsNoTracking().Where(x => last != null && x.PlanningRunId == last.Id);
        if (f.ItemId is { } recItem) recommendations = recommendations.Where(x => x.ItemId == recItem);
        if (f.WarehouseId is { } recWarehouse) recommendations = recommendations.Where(x => x.WarehouseId == recWarehouse);
        var warnings = planning.Warnings.AsNoTracking().Where(x => last != null && x.PlanningRunId == last.Id);
        if (f.ItemId is { } warnItem) warnings = warnings.Where(x => x.ItemId == warnItem);
        var now = DateTime.UtcNow;
        var salesAmounts = await s.GroupBy(x => x.Currency)
            .Select(g => new MoneyTotal(g.Key, g.Sum(x => x.TotalAmount))).ToListAsync();
        var purchaseAmounts = await p.GroupBy(x => x.Currency)
            .Select(g => new MoneyTotal(g.Key, g.Sum(x => x.TotalAmount))).ToListAsync();
        var stockRows = await balances.OrderByDescending(x => x.OnHand).ThenBy(x => x.ItemId).Take(12)
            .Select(x => new { x.ItemId, x.WarehouseId, x.OnHand, x.Reserved }).ToListAsync();
        var itemIds = stockRows.Select(x => x.ItemId).ToArray();
        var warehouseIds = stockRows.Select(x => x.WarehouseId).ToArray();
        var itemNames = await catalog.Items.AsNoTracking().Where(x => itemIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Sku, x.BaseUnitId }).ToListAsync();
        var unitIds = itemNames.Select(x => x.BaseUnitId).ToArray();
        var units = await catalog.Units.AsNoTracking().Where(x => unitIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Code);
        var warehouseNames = await catalog.Warehouses.AsNoTracking().Where(x => warehouseIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Code);
        var names = itemNames.ToDictionary(x => x.Id);
        var stockDistribution = stockRows.Select(x => new StockSlice(
            names.TryGetValue(x.ItemId, out var itemName) ? itemName.Sku : x.ItemId.ToString(),
            warehouseNames.GetValueOrDefault(x.WarehouseId, x.WarehouseId.ToString()),
            itemName is not null ? units.GetValueOrDefault(itemName.BaseUnitId, "") : "",
            x.OnHand, x.Reserved, x.OnHand - x.Reserved)).ToList();
        return new DashboardReport(
            await s.CountAsync(), salesAmounts, await s.CountAsync(x => x.Status != SalesStatus.Shipped && x.Status != SalesStatus.Cancelled),
            await s.SelectMany(x => x.Events).CountAsync(x => x.Kind == "Shipped"),
            await s.Where(x => x.Status != SalesStatus.Cancelled).SelectMany(x => x.Lines)
                .GroupBy(x => x.UnitCode).Select(g => new QuantityTotal(g.Key, g.Sum(x => x.Quantity - x.ShippedQuantity))).ToListAsync(),
            await p.CountAsync(), await p.CountAsync(x => x.Status != PurchaseStatus.Received && x.Status != PurchaseStatus.Cancelled),
            await p.SelectMany(x => x.Events).CountAsync(x => x.Kind == "Received"),
            await p.Where(x => x.Status != PurchaseStatus.Cancelled).SelectMany(x => x.Lines)
                .GroupBy(x => x.UnitCode).Select(g => new QuantityTotal(g.Key, g.Sum(x => x.Quantity - x.ReceivedQuantity))).ToListAsync(),
            purchaseAmounts,
            await entries.CountAsync(), await balances.CountAsync(x => x.OnHand < 0 || x.Reserved < 0 || x.Reserved > x.OnHand),
            await reservations.CountAsync(), stockDistribution,
            await prod.CountAsync(x => x.Status == ProductionStatus.Released || x.Status == ProductionStatus.InProgress),
            await prod.CountAsync(x => x.Status == ProductionStatus.InProgress),
            await prod.Where(x => x.Status == ProductionStatus.Completed).GroupBy(x => x.ProductUnitCode)
                .Select(g => new QuantityTotal(g.Key, g.Sum(x => x.ProducedQuantity))).ToListAsync(),
            await prod.CountAsync(x => x.PlannedEndUtc < now && x.Status != ProductionStatus.Completed && x.Status != ProductionStatus.Cancelled),
            last?.CreatedAtUtc, await recommendations.CountAsync(x => x.Kind == "Purchase"),
            await recommendations.CountAsync(x => x.Kind == "Production"),
            await warnings.CountAsync(x => x.Code == "LateRelease"),
            await planning.Buckets.AsNoTracking().CountAsync(x => last != null && x.PlanningRunId == last.Id && x.NetRequirements > 0 &&
                (!f.ItemId.HasValue || x.ItemId == f.ItemId.Value) && (!f.WarehouseId.HasValue || x.WarehouseId == f.WarehouseId.Value)),
            await s.GroupBy(x => x.OrderDate).OrderBy(x => x.Key).Select(g => new DayCount(g.Key, g.Count())).Take(366).ToListAsync(),
            await p.GroupBy(x => x.OrderDate).OrderBy(x => x.Key).Select(g => new DayCount(g.Key, g.Count())).Take(366).ToListAsync(),
            await p.SelectMany(x => x.Events).Where(x => x.Kind == "Received")
                .GroupBy(x => DateOnly.FromDateTime(x.OccurredAtUtc)).OrderBy(x => x.Key)
                .Select(g => new DayCount(g.Key, g.Count())).Take(366).ToListAsync(),
            await prod.SelectMany(o => o.Events.Select(e => new { e.Kind, e.OccurredAtUtc, e.OutputQuantity, o.ProductUnitCode }))
                .Where(x => x.Kind == "Produced")
                .GroupBy(x => new { Date = DateOnly.FromDateTime(x.OccurredAtUtc), x.ProductUnitCode })
                .OrderBy(x => x.Key.Date).ThenBy(x => x.Key.ProductUnitCode)
                .Select(g => new DayUnitQuantity(g.Key.Date, g.Key.ProductUnitCode, g.Sum(x => x.OutputQuantity ?? 0)))
                .Take(366).ToListAsync(),
            await s.GroupBy(x => x.Status).Select(g => new StatusCount(g.Key.ToString(), g.Count())).ToListAsync(),
            await p.GroupBy(x => x.Status).Select(g => new StatusCount(g.Key.ToString(), g.Count())).ToListAsync(),
            await prod.GroupBy(x => x.Status).Select(g => new StatusCount(g.Key.ToString(), g.Count())).ToListAsync());
    }
}

public static class ReportingModule
{
    public static IServiceCollection AddReportingModule(this IServiceCollection services) =>
        services.AddScoped<ReportingService>();

    public static void MapReportingModule(this WebApplication app)
    {
        var group = app.MapGroup("/api/reports").RequireAuthorization();
        group.MapGet("/dashboard", async ([AsParameters] ReportFilter filter, ReportingService service) =>
            ReportingService.Valid(filter) && string.IsNullOrWhiteSpace(filter.Status)
                ? Results.Ok(await service.Dashboard(filter))
                : Results.Problem(statusCode: 400, title: "Invalid report filter."));
        group.MapGet("/{kind}", async (string kind, [AsParameters] ReportFilter filter, ReportingService service) =>
        {
            if (!ReportingService.Valid(filter) || !ReportingService.ValidStatus(kind, filter.Status))
                return Results.Problem(statusCode: 400, title: "Invalid report filter.");
            return kind switch
            {
                "sales" => Results.Ok(await service.SalesPage(filter)),
                "purchases" => Results.Ok(await service.PurchasePage(filter)),
                "balances" when string.IsNullOrWhiteSpace(filter.Status) => Results.Ok(await service.BalancePage(filter)),
                "movements" => Results.Ok(await service.MovementPage(filter)),
                "production" => Results.Ok(await service.ProductionPage(filter)),
                "recommendations" => Results.Ok(await service.RecommendationPage(filter)),
                _ => Results.Problem(statusCode: 404, title: "Report not found.")
            };
        });
        group.MapGet("/{kind}/csv", async (string kind, [AsParameters] ReportFilter filter, ReportingService service, HttpContext context) =>
        {
            if (!ReportingService.Valid(filter) || !ReportingService.ValidStatus(kind, filter.Status) ||
                kind is not ("sales" or "purchases" or "balances" or "movements" or "production" or "recommendations"))
                return Results.Problem(statusCode: 400, title: "Invalid report filter.");
            context.Response.ContentType = "text/csv; charset=utf-8";
            context.Response.Headers.ContentDisposition = $"attachment; filename=\"uretimerp-{kind}-{DateTime.UtcNow:yyyyMMdd}.csv\"";
            await context.Response.WriteAsync("\uFEFF");
            await context.Response.WriteAsync(kind switch
            {
                "balances" => "ItemId,WarehouseId,OnHand,Reserved,Available\r\n",
                "movements" => "Id,OccurredAtUtc,ItemId,WarehouseId,Kind,QuantityDelta,SourceReference\r\n",
                "production" => "Id,Number,CreatedAtUtc,Status,ProductId,WarehouseId,Unit,Planned,Produced\r\n",
                "recommendations" => "Id,NeedDate,Kind,ItemId,WarehouseId,Sku,Unit,Quantity,ReleaseDate\r\n",
                _ => "Id,Number,OrderDate,Status,Partner,Warehouse,Currency,OrderAmount,OutstandingQuantity\r\n"
            });
            // Fetch bounded pages; no full-table materialization.
            for (var page = 1; ; page++)
            {
                var batch = filter with { Page = page, PageSize = 500 };
                if (kind == "balances")
                {
                    var data = await service.BalancePage(batch);
                    foreach (var row in data.Items)
                        await context.Response.WriteAsync(Csv.Row(row.ItemId, row.WarehouseId, row.OnHand, row.Reserved, row.Available));
                    if (page * 500 >= data.Total) break;
                }
                else if (kind == "movements")
                {
                    var data = await service.MovementPage(batch);
                    foreach (var row in data.Items)
                        await context.Response.WriteAsync(Csv.Row(row.Id, row.OccurredAtUtc, row.ItemId,
                            row.WarehouseId, row.Kind, row.QuantityDelta, row.SourceReference));
                    if (page * 500 >= data.Total) break;
                }
                else if (kind == "production")
                {
                    var data = await service.ProductionPage(batch);
                    foreach (var row in data.Items)
                        await context.Response.WriteAsync(Csv.Row(row.Id, row.Number, row.CreatedAtUtc, row.Status,
                            row.ProductId, row.WarehouseId, row.Unit, row.Planned, row.Produced));
                    if (page * 500 >= data.Total) break;
                }
                else if (kind == "recommendations")
                {
                    var data = await service.RecommendationPage(batch);
                    foreach (var row in data.Items)
                        await context.Response.WriteAsync(Csv.Row(row.Id, row.NeedDate, row.Kind, row.ItemId,
                            row.WarehouseId, row.Sku, row.Unit, row.Quantity, row.ReleaseDate));
                    if (page * 500 >= data.Total) break;
                }
                else
                {
                    var data = kind == "sales" ? await service.SalesPage(batch) : await service.PurchasePage(batch);
                    foreach (var row in data.Items)
                        await context.Response.WriteAsync(Csv.Row(row.Id, row.Number, row.OrderDate, row.Status,
                            row.Partner, row.Warehouse, row.Currency, row.Amount, row.OutstandingQuantity));
                    if (page * 500 >= data.Total) break;
                }
            }
            return Results.Empty;
        });
    }
}

public static class Csv
{
    public static string Row(params object?[] fields) => string.Join(",", fields.Select(Cell)) + "\r\n";
    public static string Cell(object? value)
    {
        var text = value switch
        {
            null => "",
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };
        var significant = text.TrimStart();
        if (significant.Length > 0 && "=+-@".Contains(significant[0])) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
