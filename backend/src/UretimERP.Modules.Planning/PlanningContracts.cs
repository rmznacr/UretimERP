using System.Text.Json.Serialization;

namespace UretimERP.Modules.Planning;

public sealed record PlanningRequest(DateOnly? StartDate, DateOnly? EndDate, bool PoolWarehouses = false);
public sealed record PlanningPolicyWrite(int? PurchaseLeadDays, int? ProductionLeadDays, Guid? PreferredSupplierId);
public sealed record PlanningPolicyDto(Guid ItemId, int? PurchaseLeadDays, int? ProductionLeadDays,
    Guid? PreferredSupplierId, DateTime UpdatedAtUtc);
public sealed record PlanningPage<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
public sealed record PlanningRunDto(Guid Id, DateOnly StartDate, DateOnly EndDate, bool PoolWarehouses,
    string AlgorithmVersion, string SourceHash, Guid ActorUserId, DateTime CreatedAtUtc,
    int BucketCount, int RecommendationCount, int WarningCount);
public sealed record PlanningPeg(string SourceType, string Reference, Guid? SourceId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity,
    string Path);
public sealed record PlanningBucketDto(Guid ItemId, string Sku, Guid WarehouseId, string WarehouseCode,
    Guid UnitId, string UnitCode, DateOnly Date,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal GrossRequirements,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal CoveredByReservations,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal AvailableInventory,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal ScheduledReceipts,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal NetRequirements,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal PlannedOrderReceipts,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal PlannedOrderReleases,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal ProjectedAvailable);
public sealed record PlanningRecommendationDto(Guid Id, string Kind, Guid ItemId, string Sku,
    Guid WarehouseId, string WarehouseCode, Guid UnitId, string UnitCode,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity,
    DateOnly NeedDate, DateOnly ReleaseDate, Guid? BomId, string? BomCode, int? BomVersion,
    Guid? SupplierId, string? SupplierCode, string Reason, IReadOnlyList<PlanningPeg> Pegging);
public sealed record PlanningWarningDto(string Code, string Message, Guid? ItemId, Guid? SourceId, DateOnly? Date);

public sealed class PlanningException(int statusCode, string title, Dictionary<string, string[]>? errors = null) : Exception(title)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
    public Dictionary<string, string[]>? Errors { get; } = errors;
}
