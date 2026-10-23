using System.Text.Json.Serialization;

namespace UretimERP.Modules.Manufacturing;

public sealed record BomLineWrite(Guid? ComponentItemId,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? Quantity,
    Guid? UnitId, Guid? ChildBomId);
public sealed record BomWrite(Guid? ProductId, string? Code, int? Version,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? BaseQuantity,
    Guid? BaseUnitId, IReadOnlyList<BomLineWrite>? Lines);
public sealed record BomEdit(
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal? BaseQuantity,
    Guid? BaseUnitId, IReadOnlyList<BomLineWrite>? Lines, long? Revision);
public sealed record BomVersionWrite(int? Version);
public sealed record BomTransition(long? Revision, bool? MakeDefault);
public sealed record BomLineDto(Guid Id, int Position, Guid ComponentItemId, string ComponentSku,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity,
    Guid UnitId, string UnitCode, Guid? ChildBomId);
public sealed record BomDto(Guid Id, Guid ProductId, string ProductSku, string Code, int Version,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal BaseQuantity, Guid BaseUnitId,
    string BaseUnitCode, BomStatus Status, bool IsDefault, long Revision, DateTime CreatedAtUtc, DateTime UpdatedAtUtc, IReadOnlyList<BomLineDto> Lines);
public sealed record BomPage(IReadOnlyList<BomDto> Items, int Total, int Page, int PageSize);
public sealed record BomTreeNode(Guid BomId, Guid ProductId, string ProductSku, int Version,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity, Guid UnitId, string UnitCode,
    IReadOnlyList<BomTreeLine> Lines);
public sealed record BomTreeLine(Guid ComponentItemId, string ComponentSku,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity,
    Guid UnitId, string UnitCode, BomTreeNode? Child);
public sealed record MaterialNeed(Guid ItemId, string Sku,
    [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString)] decimal Quantity,
    Guid UnitId, string UnitCode);
public sealed record BomCalculation(BomTreeNode Tree, IReadOnlyList<MaterialNeed> Materials);

public sealed class BomException(int statusCode, string title, Dictionary<string, string[]>? errors = null) : Exception(title)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
    public Dictionary<string, string[]>? Errors { get; } = errors;
}
