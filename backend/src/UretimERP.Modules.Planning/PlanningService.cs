using System.Data;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Inventory;
using UretimERP.Modules.Manufacturing;
using UretimERP.Modules.ProductionOrders;
using UretimERP.Modules.Procurement;
using UretimERP.Modules.Sales;

namespace UretimERP.Modules.Planning;

public static class PlanningTelemetry
{
    public static readonly Meter Meter = new("UretimERP.Planning", "1.0.0");
    public static readonly Histogram<double> SourceReadMilliseconds = Meter.CreateHistogram<double>("erp.mrp.source_read", "ms");
    public static readonly Histogram<double> ComputeMilliseconds = Meter.CreateHistogram<double>("erp.mrp.compute", "ms");
    public static readonly Histogram<double> PersistMilliseconds = Meter.CreateHistogram<double>("erp.mrp.persist", "ms");
    public static readonly Histogram<double> TotalMilliseconds = Meter.CreateHistogram<double>("erp.mrp.total", "ms");
    public static readonly Counter<long> Failures = Meter.CreateCounter<long>("erp.mrp.failures");
}

public sealed class PlanningService(PlanningDbContext db, PlanningSnapshotReader reader,
    CatalogDbContext catalog, BomDbContext boms, InventoryDbContext inventory,
    SalesDbContext sales, ProcurementDbContext procurement, ProductionOrderDbContext production)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    { Converters = { new JsonStringEnumConverter() } };

    public async Task<PlanningPolicyDto> PolicyAsync(Guid itemId)
    {
        var policy = await db.Policies.AsNoTracking().FirstOrDefaultAsync(x => x.ItemId == itemId);
        return policy is null ? new(itemId, null, null, null, DateTime.MinValue) : ToPolicy(policy);
    }
    public async Task<PlanningPolicyDto> SavePolicyAsync(Guid itemId, PlanningPolicyWrite request)
    {
        if (itemId == Guid.Empty) throw Invalid("itemId", "Choose an item.");
        if (request.PurchaseLeadDays is < 0 or > 365 || request.ProductionLeadDays is < 0 or > 365)
            throw Invalid("leadDays", "Use 0–365 calendar days.");
        var item = await catalog.Items.AsNoTracking().FirstOrDefaultAsync(x => x.Id == itemId);
        if (item?.IsActive != true) throw Invalid("itemId", "Choose an active item.");
        if (request.PreferredSupplierId.HasValue &&
            !await catalog.ItemSuppliers.AsNoTracking().AnyAsync(x => x.ItemId == itemId &&
                x.SupplierId == request.PreferredSupplierId && x.Supplier.IsActive))
            throw Invalid("preferredSupplierId", "Choose an active supplier linked to the item.");
        var policy = await db.Policies.FindAsync(itemId);
        if (policy is null) { policy = new ItemPlanningPolicy { ItemId = itemId }; db.Policies.Add(policy); }
        policy.PurchaseLeadDays = request.PurchaseLeadDays;
        policy.ProductionLeadDays = request.ProductionLeadDays;
        policy.PreferredSupplierId = request.PreferredSupplierId;
        policy.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return ToPolicy(policy);
    }
    private static PlanningPolicyDto ToPolicy(ItemPlanningPolicy value) => new(value.ItemId,
        value.PurchaseLeadDays, value.ProductionLeadDays, value.PreferredSupplierId, value.UpdatedAtUtc);

    public async Task<PlanningRunDto> RunAsync(PlanningRequest request, Guid actor)
    {
        if (request.StartDate is null) throw Invalid("startDate", "Choose a planning start date.");
        if (request.EndDate is null || request.EndDate < request.StartDate ||
            request.EndDate.Value.DayNumber - request.StartDate.Value.DayNumber > 365)
            throw Invalid("endDate", "Use an inclusive horizon of 1–366 calendar days.");
        if (request.PoolWarehouses)
            throw Invalid("poolWarehouses", "M7 plans warehouses independently; automatic transfer is unavailable.");

        var totalTimer = Stopwatch.StartNew();
        var completed = false;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var contexts = new DbContext[] { catalog, boms, inventory, sales, procurement, production };
        try
        {
            foreach (var context in contexts)
            {
                context.Database.SetDbConnection(db.Database.GetDbConnection());
                await context.Database.UseTransactionAsync(transaction.GetDbTransaction());
            }
            var phaseTimer = Stopwatch.StartNew();
            var snapshot = await reader.ReadAsync();
            PlanningTelemetry.SourceReadMilliseconds.Record(phaseTimer.Elapsed.TotalMilliseconds);
            var snapshotJson = JsonSerializer.Serialize(snapshot, JsonOptions);
            var sourceHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(snapshotJson)));
            phaseTimer.Restart();
            var result = PlanningEngine.Calculate(snapshot, request.StartDate.Value, request.EndDate.Value);
            PlanningTelemetry.ComputeMilliseconds.Record(phaseTimer.Elapsed.TotalMilliseconds);
            phaseTimer.Restart();
            var run = new PlanningRun { Id = Guid.NewGuid(), StartDate = request.StartDate.Value,
                EndDate = request.EndDate.Value, PoolWarehouses = false,
                AlgorithmVersion = PlanningEngine.AlgorithmVersion, SourceHash = sourceHash,
                SnapshotJson = snapshotJson, ActorUserId = actor, CreatedAtUtc = DateTime.UtcNow };
            db.Runs.Add(run);
            foreach (var bucket in result.Buckets) bucket.PlanningRunId = run.Id;
            foreach (var recommendation in result.Recommendations) recommendation.PlanningRunId = run.Id;
            foreach (var warning in result.Warnings) warning.PlanningRunId = run.Id;
            db.Buckets.AddRange(result.Buckets);
            db.Recommendations.AddRange(result.Recommendations);
            db.Warnings.AddRange(result.Warnings);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            PlanningTelemetry.PersistMilliseconds.Record(phaseTimer.Elapsed.TotalMilliseconds);
            completed = true;
            return ToRun(run, result.Buckets.Count, result.Recommendations.Count, result.Warnings.Count);
        }
        finally
        {
            foreach (var context in contexts.Reverse())
                await context.Database.UseTransactionAsync(null);
            PlanningTelemetry.TotalMilliseconds.Record(totalTimer.Elapsed.TotalMilliseconds);
            if (!completed) PlanningTelemetry.Failures.Add(1);
        }
    }

    public async Task<PlanningPage<PlanningRunDto>> RunsAsync(int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        var total = await db.Runs.CountAsync();
        var rows = await db.Runs.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var ids = rows.Select(x => x.Id).ToArray();
        var bucketCounts = await db.Buckets.Where(x => ids.Contains(x.PlanningRunId)).GroupBy(x => x.PlanningRunId)
            .Select(x => new { Id = x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count);
        var recommendationCounts = await db.Recommendations.Where(x => ids.Contains(x.PlanningRunId)).GroupBy(x => x.PlanningRunId)
            .Select(x => new { Id = x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count);
        var warningCounts = await db.Warnings.Where(x => ids.Contains(x.PlanningRunId)).GroupBy(x => x.PlanningRunId)
            .Select(x => new { Id = x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count);
        return new(rows.Select(x => ToRun(x, bucketCounts.GetValueOrDefault(x.Id),
            recommendationCounts.GetValueOrDefault(x.Id), warningCounts.GetValueOrDefault(x.Id))).ToArray(), total, page, pageSize);
    }
    public async Task<PlanningRunDto> GetAsync(Guid id)
    {
        var run = await db.Runs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new PlanningException(404, "Planning run not found.");
        return ToRun(run, await db.Buckets.CountAsync(x => x.PlanningRunId == id),
            await db.Recommendations.CountAsync(x => x.PlanningRunId == id),
            await db.Warnings.CountAsync(x => x.PlanningRunId == id));
    }
    public async Task<PlanningPage<PlanningBucketDto>> BucketsAsync(Guid id, Guid? itemId,
        Guid? warehouseId, DateOnly? from, DateOnly? to, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        await RequireRunAsync(id);
        if (from.HasValue && to < from) throw Invalid("to", "End filter must follow start filter.");
        var query = db.Buckets.AsNoTracking().Where(x => x.PlanningRunId == id);
        if (itemId.HasValue) query = query.Where(x => x.ItemId == itemId);
        if (warehouseId.HasValue) query = query.Where(x => x.WarehouseId == warehouseId);
        if (from.HasValue) query = query.Where(x => x.Date >= from);
        if (to.HasValue) query = query.Where(x => x.Date <= to);
        var total = await query.CountAsync();
        var rows = await query.OrderBy(x => x.Sku).ThenBy(x => x.WarehouseCode).ThenBy(x => x.Date)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(x => new PlanningBucketDto(x.ItemId, x.Sku, x.WarehouseId, x.WarehouseCode,
            x.UnitId, x.UnitCode, x.Date, x.GrossRequirements, x.CoveredByReservations,
            x.AvailableInventory, x.ScheduledReceipts, x.NetRequirements, x.PlannedOrderReceipts,
            x.PlannedOrderReleases, x.ProjectedAvailable)).ToArray(), total, page, pageSize);
    }
    public async Task<PlanningPage<PlanningRecommendationDto>> RecommendationsAsync(Guid id,
        string? kind, Guid? itemId, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        await RequireRunAsync(id);
        if (kind is not null && kind is not ("Purchase" or "Production"))
            throw Invalid("kind", "Choose Purchase or Production.");
        var query = db.Recommendations.AsNoTracking().Where(x => x.PlanningRunId == id);
        if (kind is not null) query = query.Where(x => x.Kind == kind);
        if (itemId.HasValue) query = query.Where(x => x.ItemId == itemId);
        var total = await query.CountAsync();
        var rows = await query.OrderBy(x => x.NeedDate).ThenBy(x => x.Sku).ThenBy(x => x.WarehouseCode)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(x => new PlanningRecommendationDto(x.Id, x.Kind, x.ItemId, x.Sku,
            x.WarehouseId, x.WarehouseCode, x.UnitId, x.UnitCode, x.Quantity, x.NeedDate,
            x.ReleaseDate, x.BomId, x.BomCode, x.BomVersion, x.SupplierId, x.SupplierCode,
            x.Reason, JsonSerializer.Deserialize<List<PlanningPeg>>(x.PeggingJson, JsonOptions)!)).ToArray(),
            total, page, pageSize);
    }
    public async Task<PlanningPage<PlanningWarningDto>> WarningsAsync(Guid id, string? code, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        await RequireRunAsync(id);
        if (code?.Length > 48) throw Invalid("code", "Use at most 48 characters.");
        var query = db.Warnings.AsNoTracking().Where(x => x.PlanningRunId == id);
        if (!string.IsNullOrEmpty(code)) query = query.Where(x => x.Code == code);
        var total = await query.CountAsync();
        var rows = await query.OrderBy(x => x.Code).ThenBy(x => x.Date).ThenBy(x => x.ItemId)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(x => new PlanningWarningDto(x.Code, x.Message, x.ItemId, x.SourceId, x.Date)).ToArray(),
            total, page, pageSize);
    }
    private async Task RequireRunAsync(Guid id)
    {
        if (!await db.Runs.AnyAsync(x => x.Id == id)) throw new PlanningException(404, "Planning run not found.");
    }
    private static PlanningRunDto ToRun(PlanningRun run, int buckets, int recommendations, int warnings) =>
        new(run.Id, run.StartDate, run.EndDate, run.PoolWarehouses, run.AlgorithmVersion, run.SourceHash,
            run.ActorUserId, run.CreatedAtUtc, buckets, recommendations, warnings);
    private static PlanningException Invalid(string field, string message) => new(400, "Validation failed.",
        new Dictionary<string, string[]> { [field] = [message] });
}
