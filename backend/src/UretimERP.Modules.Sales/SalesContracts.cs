using System.Text.Json.Serialization;

namespace UretimERP.Modules.Sales;

public sealed record CustomerWrite(string? Code, string? CompanyName, string? ContactName, string? Email,
    string? Phone, bool? IsActive);
public sealed record CustomerDto(Guid Id, string Code, string CompanyName, string? ContactName, string? Email,
    string? Phone, bool IsActive);
public sealed record SalesPage<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed record SalesLineWrite(Guid? ItemId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity,
    Guid? UnitId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? UnitPrice);
public sealed record SalesWrite(string? IdempotencyKey, string? Number, Guid? CustomerId, DateOnly? OrderDate,
    DateOnly? ExpectedDate, Guid? WarehouseId, string? Currency, string? Description, IReadOnlyList<SalesLineWrite>? Lines);
public sealed record SalesTransition(string? IdempotencyKey);
public sealed record SalesAllocationWrite(string? IdempotencyKey, Guid? LineId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity);
public sealed record SalesShipmentLine(Guid LineId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity);
public sealed record SalesShipmentWrite(string? IdempotencyKey, string? Reference, IReadOnlyList<SalesShipmentLine>? Lines);

public sealed record SalesAllocationDto(Guid Id, Guid InventoryReservationId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal ConsumedQuantity,
    bool Released);
public sealed record SalesLineDto(Guid Id, int Position, Guid ItemId, string Sku, Guid UnitId, string UnitCode,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal AllocatedQuantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal ShippedQuantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal OpenDemand,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal RemainingQuantity,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal UnitPrice,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal LineTotal,
    IReadOnlyList<SalesAllocationDto> Allocations);
public sealed record SalesEventDto(Guid Id, string Kind, DateTime OccurredAtUtc, Guid ActorUserId,
    string? ShipmentReference, IReadOnlyList<Guid> InventoryOperationIds);
public sealed record SalesDto(Guid Id, string Number, Guid CustomerId, string CustomerCode, string CustomerName,
    DateOnly OrderDate, DateOnly? ExpectedDate, Guid WarehouseId, string WarehouseCode, string Currency,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal TotalAmount,
    SalesStatus Status, string? Description, Guid CreatedByUserId, DateTime CreatedAtUtc, DateTime UpdatedAtUtc,
    IReadOnlyList<SalesLineDto> Lines, IReadOnlyList<SalesEventDto> Events);

public sealed class SalesException(int statusCode, string title, Dictionary<string, string[]>? errors = null) : Exception(title)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
    public Dictionary<string, string[]>? Errors { get; } = errors;
}
