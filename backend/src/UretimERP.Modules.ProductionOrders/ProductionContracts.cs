using System.Text.Json.Serialization;

namespace UretimERP.Modules.ProductionOrders;

public sealed record ProductionOrderWrite(string? IdempotencyKey, string? Number, Guid? ProductId, Guid? BomId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? PlannedQuantity,
    Guid? SourceWarehouseId, Guid? TargetWarehouseId, DateTime? PlannedStartUtc, DateTime? PlannedEndUtc, string? Description);
public sealed record ProductionTransition(string? IdempotencyKey);
public sealed record ProductionResultWrite(string? IdempotencyKey,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity);
public sealed record ProductionMaterialDto(int Position, Guid ItemId, string Sku, Guid UnitId, string UnitCode,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal QuantityPerBom);
public sealed record ProductionRequirementDto(Guid ItemId, string Sku, Guid UnitId, string UnitCode,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal RequiredQuantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal AvailableQuantity,
    bool Sufficient, Guid? ReservationId);
public sealed record ProductionEventDto(Guid Id, string Kind, string IdempotencyKey, DateTime OccurredAtUtc, Guid ActorUserId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? OutputQuantity,
    IReadOnlyList<Guid> InventoryOperationIds);
public sealed record ProductionOrderDto(Guid Id, string Number, Guid ProductId, string ProductSku, Guid ProductUnitId, string ProductUnitCode,
    Guid BomId, string BomCode, int BomVersion,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal BomBaseQuantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal PlannedQuantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal ProducedQuantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal RemainingQuantity,
    Guid SourceWarehouseId, string SourceWarehouseCode, Guid TargetWarehouseId, string TargetWarehouseCode,
    DateTime? PlannedStartUtc, DateTime? PlannedEndUtc, DateTime? ActualStartUtc, DateTime? ActualEndUtc,
    ProductionStatus Status, string? Description, Guid CreatedByUserId, DateTime CreatedAtUtc, DateTime UpdatedAtUtc,
    IReadOnlyList<ProductionMaterialDto> Materials, IReadOnlyList<ProductionRequirementDto> Requirements,
    IReadOnlyList<ProductionEventDto> Events);
public sealed record ProductionPage(IReadOnlyList<ProductionOrderDto> Items, int Total, int Page, int PageSize);

public sealed class ProductionException(int statusCode, string title, Dictionary<string, string[]>? errors = null) : Exception(title)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
    public Dictionary<string, string[]>? Errors { get; } = errors;
}
