using Microsoft.EntityFrameworkCore;

namespace UretimERP.Modules.Catalog;

public sealed record CatalogItemInfo(Guid Id, string Sku, ItemKind Kind, Guid BaseUnitId, string BaseUnitCode, bool IsActive);
public sealed record CatalogUnitInfo(Guid Id, string Code, bool IsActive);

public interface ICatalogLookup
{
    Task<CatalogItemInfo?> ItemAsync(Guid id);
    Task<CatalogUnitInfo?> UnitAsync(Guid id);
}

internal sealed class CatalogLookup(CatalogDbContext db) : ICatalogLookup
{
    public async Task<CatalogItemInfo?> ItemAsync(Guid id) => await db.Items.AsNoTracking()
        .Where(x => x.Id == id)
        .Select(x => new CatalogItemInfo(x.Id, x.Sku, x.Kind, x.BaseUnitId, x.BaseUnit.Code, x.IsActive))
        .SingleOrDefaultAsync();

    public async Task<CatalogUnitInfo?> UnitAsync(Guid id) => await db.Units.AsNoTracking()
        .Where(x => x.Id == id)
        .Select(x => new CatalogUnitInfo(x.Id, x.Code, x.IsActive))
        .SingleOrDefaultAsync();
}
