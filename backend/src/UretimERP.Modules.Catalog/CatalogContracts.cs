namespace UretimERP.Modules.Catalog;

public sealed record UnitWrite(string? Code, string? Name, string? Symbol, bool? IsActive);
public sealed record UnitDto(Guid Id, string Code, string Name, string Symbol, bool IsActive);

public sealed record ItemWrite(string? Sku, string? Name, string? Description, ItemKind? Kind,
    Guid? BaseUnitId, bool? IsActive, IReadOnlyList<Guid>? SupplierIds);
public sealed record ItemDto(Guid Id, string Sku, string Name, string? Description, ItemKind Kind,
    Guid BaseUnitId, string BaseUnitCode, bool IsActive, IReadOnlyList<Guid> SupplierIds);

public sealed record WarehouseWrite(string? Code, string? Name, string? Description, bool? IsActive);
public sealed record WarehouseDto(Guid Id, string Code, string Name, string? Description, bool IsActive);

public sealed record SupplierWrite(string? Code, string? CompanyName, string? ContactName,
    string? Email, string? Phone, bool? IsActive);
public sealed record SupplierDto(Guid Id, string Code, string CompanyName, string? ContactName,
    string? Email, string? Phone, bool IsActive);

public sealed record PageDto<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public sealed class CatalogException(int statusCode, string title, Dictionary<string, string[]>? errors = null) : Exception(title)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
    public Dictionary<string, string[]>? Errors { get; } = errors;
}
