using System.Text.Json.Serialization;

namespace UretimERP.Modules.Inventory;

public sealed record StockWrite(string? IdempotencyKey, Guid? ItemId, Guid? WarehouseId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity,
    Guid? UnitId, string? Reason, string? SourceReference);
public sealed record TransferWrite(string? IdempotencyKey, Guid? ItemId, Guid? SourceWarehouseId, Guid? TargetWarehouseId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity,
    Guid? UnitId, string? Reason, string? SourceReference);
public sealed record ReservationWrite(string? IdempotencyKey, Guid? ItemId, Guid? WarehouseId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity,
    Guid? UnitId, string? Reason, string? SourceReference);
public sealed record ReservationAction(string? IdempotencyKey,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity,
    string? Reason);
public sealed record ReversalWrite(string? IdempotencyKey, string? Reason);

public sealed record BalanceDto(Guid ItemId, string Sku, Guid WarehouseId, string WarehouseCode, Guid UnitId, string UnitCode,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal OnHand,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Reserved,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Available);
public sealed record EntryDto(Guid Id, Guid OperationId, string OperationReference, int Sequence, Guid ItemId, string Sku,
    Guid WarehouseId, string WarehouseCode, Guid UnitId, string UnitCode, MovementKind Kind,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal QuantityDelta,
    DateTime OccurredAtUtc, Guid ActorUserId, string? Reason, string? SourceReference, Guid? ReversesEntryId);
public sealed record ReservationDto(Guid Id, Guid ItemId, string Sku, Guid WarehouseId, string WarehouseCode, Guid UnitId, string UnitCode,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Remaining,
    ReservationStatus Status, Guid ActorUserId, string? SourceReference, DateTime CreatedAtUtc, DateTime UpdatedAtUtc);
public sealed record OperationDto(Guid Id, string IdempotencyKey, string Kind, DateTime OccurredAtUtc, Guid ActorUserId,
    Guid? ReversesOperationId, IReadOnlyList<EntryDto> Entries, IReadOnlyList<BalanceDto> Balances, ReservationDto? Reservation);
public sealed record InventoryPage<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed class InventoryException(int statusCode, string title, Dictionary<string, string[]>? errors = null) : Exception(title)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
    public Dictionary<string, string[]>? Errors { get; } = errors;
}
