using System.Text.Json.Serialization;

namespace UretimERP.Modules.Procurement;

public sealed record PurchaseLineWrite(Guid? ItemId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity,
    Guid? UnitId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? UnitPrice);
public sealed record PurchaseWrite(string? IdempotencyKey, string? Number, Guid? SupplierId, DateOnly? OrderDate,
    DateOnly? ExpectedDate, Guid? WarehouseId, string? Currency, string? Description, IReadOnlyList<PurchaseLineWrite>? Lines);
public sealed record PurchaseTransition(string? IdempotencyKey);
public sealed record PurchaseReceiptLine(Guid LineId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity);
public sealed record PurchaseReceiptWrite(string? IdempotencyKey, string? Reference, IReadOnlyList<PurchaseReceiptLine>? Lines);

public sealed record PurchaseLineDto(Guid Id, int Position, Guid ItemId, string Sku, Guid UnitId, string UnitCode,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal ReceivedQuantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal RemainingQuantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal UnitPrice,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal LineTotal);
public sealed record PurchaseEventDto(Guid Id, string Kind, DateTime OccurredAtUtc, Guid ActorUserId,
    string? ReceiptReference, IReadOnlyList<Guid> InventoryOperationIds);
public sealed record PurchaseDto(Guid Id, string Number, Guid SupplierId, string SupplierCode, string SupplierName,
    DateOnly OrderDate, DateOnly? ExpectedDate, Guid WarehouseId, string WarehouseCode, string Currency,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal TotalAmount,
    PurchaseStatus Status, string? Description, Guid CreatedByUserId, DateTime CreatedAtUtc, DateTime UpdatedAtUtc,
    IReadOnlyList<PurchaseLineDto> Lines, IReadOnlyList<PurchaseEventDto> Events);
public sealed record PurchasePage(IReadOnlyList<PurchaseDto> Items, int Total, int Page, int PageSize);

public sealed class ProcurementException(int statusCode, string title, Dictionary<string, string[]>? errors = null) : Exception(title)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
    public Dictionary<string, string[]>? Errors { get; } = errors;
}
