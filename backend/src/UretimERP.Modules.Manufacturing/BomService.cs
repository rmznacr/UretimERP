using Microsoft.EntityFrameworkCore;
using Npgsql;
using UretimERP.Modules.Catalog;

namespace UretimERP.Modules.Manufacturing;

public sealed class BomService(BomDbContext db, ICatalogLookup catalog)
{

    public async Task<BomPage> ListAsync(Guid? productId, BomStatus? status, string? search, int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100 || page - 1 > int.MaxValue / pageSize) throw Invalid("page", "Use page >= 1 and pageSize 1–100.");
        if (status.HasValue && !Enum.IsDefined(status.Value)) throw Invalid("status", "Choose a valid status.");
        var term = search?.Trim();
        if (term?.Length > 100) throw Invalid("search", "Use at most 100 characters.");
        var query = db.Boms.AsNoTracking().AsQueryable();
        if (productId.HasValue) query = query.Where(x => x.ProductId == productId.Value);
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);
        if (!string.IsNullOrEmpty(term))
        {
            var escaped = term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            query = query.Where(x => EF.Functions.ILike(x.Code, $"%{escaped}%"));
        }
        var total = await query.CountAsync();
        var boms = await query.Include(x => x.Lines).OrderBy(x => x.Code).ThenByDescending(x => x.Version)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var result = new List<BomDto>();
        foreach (var bom in boms) result.Add(await ToDtoAsync(bom));
        return new(result, total, page, pageSize);
    }

    public async Task<BomDto> GetAsync(Guid id) => await ToDtoAsync(await LoadAsync(id));

    public async Task<BomDto> CreateAsync(BomWrite request)
    {
        var data = await ValidateAsync(request.ProductId, request.Code, request.Version, request.BaseQuantity,
            request.BaseUnitId, request.Lines, null);
        var now = DateTime.UtcNow;
        var bom = new Bom { Id = Guid.NewGuid(), ProductId = data.ProductId, Code = data.Code, Version = data.Version,
            BaseQuantity = data.BaseQuantity, BaseUnitId = data.BaseUnitId, CreatedAtUtc = now, UpdatedAtUtc = now,
            Lines = MakeLines(data.Lines) };
        db.Boms.Add(bom);
        await SaveAsync();
        return await GetAsync(bom.Id);
    }

    public async Task<BomDto> EditAsync(Guid id, BomEdit request)
    {
        var bom = await LoadTrackedAsync(id);
        RequireDraft(bom);
        RequireRevision(bom, request.Revision);
        var data = await ValidateAsync(bom.ProductId, bom.Code, bom.Version, request.BaseQuantity,
            request.BaseUnitId, request.Lines, id);
        bom.BaseQuantity = data.BaseQuantity;
        bom.BaseUnitId = data.BaseUnitId;
        var existing = bom.Lines.OrderBy(x => x.Position).ToList();
        for (var i = 0; i < data.Lines.Count; i++)
        {
            var input = data.Lines[i];
            if (i < existing.Count)
            {
                existing[i].ComponentItemId = input.ComponentItemId!.Value;
                existing[i].Quantity = input.Quantity!.Value;
                existing[i].UnitId = input.UnitId!.Value;
                existing[i].ChildBomId = input.ChildBomId;
            }
            else bom.Lines.Add(new BomLine { Id = Guid.NewGuid(), Position = i + 1,
                ComponentItemId = input.ComponentItemId!.Value, Quantity = input.Quantity!.Value,
                UnitId = input.UnitId!.Value, ChildBomId = input.ChildBomId });
        }
        db.Lines.RemoveRange(existing.Skip(data.Lines.Count));
        bom.Revision++;
        bom.UpdatedAtUtc = DateTime.UtcNow;
        await SaveAsync();
        return await GetAsync(id);
    }

    public async Task<BomDto> NewVersionAsync(Guid id, BomVersionWrite request)
    {
        var source = await LoadAsync(id);
        if (source.Status != BomStatus.Released) throw Conflict("Only a Released BOM can be versioned.");
        if (request.Version is null or < 1) throw Invalid("version", "Use a positive version number.");
        return await CreateAsync(new BomWrite(source.ProductId, source.Code, request.Version, source.BaseQuantity,
            source.BaseUnitId, source.Lines.OrderBy(x => x.Position)
                .Select(x => new BomLineWrite(x.ComponentItemId, x.Quantity, x.UnitId, x.ChildBomId)).ToList()));
    }

    public async Task<BomDto> ReleaseAsync(Guid id, BomTransition request, Guid actor)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var bom = await LoadTrackedAsync(id);
        await LockProductAsync(bom.ProductId);
        await db.Entry(bom).ReloadAsync();
        RequireDraft(bom);
        RequireRevision(bom, request.Revision);
        if (request.MakeDefault is null) throw Invalid("makeDefault", "Choose whether this is the default BOM.");
        await ValidateAsync(bom.ProductId, bom.Code, bom.Version, bom.BaseQuantity, bom.BaseUnitId,
            bom.Lines.OrderBy(x => x.Position).Select(x => new BomLineWrite(x.ComponentItemId, x.Quantity, x.UnitId, x.ChildBomId)).ToList(), id);
        if (request.MakeDefault.Value && await db.Boms.AnyAsync(x => x.ProductId == bom.ProductId && x.Status == BomStatus.Released && x.IsDefault))
            throw Conflict("A default Released BOM already exists for this product.");
        bom.Status = BomStatus.Released;
        bom.IsDefault = request.MakeDefault.Value;
        bom.Revision++;
        bom.UpdatedAtUtc = DateTime.UtcNow;
        db.BomAuditEvents.Add(new BomAuditEvent { Id = Guid.NewGuid(), BomId = bom.Id,
            Kind = "Released", ActorUserId = actor, OccurredAtUtc = bom.UpdatedAtUtc,
            SourceReference = $"{bom.Code}:{bom.Version}" });
        await SaveAsync();
        await transaction.CommitAsync();
        return await GetAsync(id);
    }

    public async Task<BomDto> ArchiveAsync(Guid id, BomTransition request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var bom = await LoadTrackedAsync(id);
        await LockProductAsync(bom.ProductId);
        await db.Entry(bom).ReloadAsync();
        if (bom.Status != BomStatus.Released) throw Conflict("Only a Released BOM can be archived.");
        RequireRevision(bom, request.Revision);
        bom.Status = BomStatus.Archived;
        bom.IsDefault = false;
        bom.Revision++;
        bom.UpdatedAtUtc = DateTime.UtcNow;
        await SaveAsync();
        await transaction.CommitAsync();
        return await GetAsync(id);
    }

    public async Task<BomCalculation> CalculateAsync(Guid id, decimal quantity)
    {
        BomRules.Quantity(quantity, "quantity");
        var root = await LoadAsync(id);
        if (root.Status == BomStatus.Draft) throw Conflict("Only Released or Archived BOMs can be calculated.");
        var totals = new Dictionary<(Guid ItemId, Guid UnitId), decimal>();
        var tree = await ExpandAsync(root, quantity, new HashSet<Guid>(), totals);
        var materials = new List<MaterialNeed>();
        foreach (var pair in totals.OrderBy(x => x.Key.ItemId))
        {
            var item = await catalog.ItemAsync(pair.Key.ItemId) ?? throw Conflict("A referenced item is unavailable.");
            var unit = await catalog.UnitAsync(pair.Key.UnitId) ?? throw Conflict("A referenced unit is unavailable.");
            materials.Add(new MaterialNeed(pair.Key.ItemId, item.Sku, pair.Value, pair.Key.UnitId, unit.Code));
        }
        return new(tree, materials);
    }

    private async Task<BomTreeNode> ExpandAsync(Bom bom, decimal quantity, HashSet<Guid> ancestors,
        Dictionary<(Guid ItemId, Guid UnitId), decimal> totals)
    {
        if (!ancestors.Add(bom.ProductId)) throw Conflict("A cyclic BOM dependency was detected.");
        try
        {
            var product = await catalog.ItemAsync(bom.ProductId) ?? throw Conflict("A referenced product is unavailable.");
            var unit = await catalog.UnitAsync(bom.BaseUnitId) ?? throw Conflict("A referenced unit is unavailable.");
            var lines = new List<BomTreeLine>();
            foreach (var line in bom.Lines.OrderBy(x => x.Position))
            {
                var item = await catalog.ItemAsync(line.ComponentItemId) ?? throw Conflict("A referenced component is unavailable.");
                var lineUnit = await catalog.UnitAsync(line.UnitId) ?? throw Conflict("A referenced unit is unavailable.");
                var needed = BomRules.Scale(quantity, bom.BaseQuantity, line.Quantity);
                BomTreeNode? child = null;
                if (line.ChildBomId.HasValue)
                {
                    var childBom = await LoadAsync(line.ChildBomId.Value);
                    child = await ExpandAsync(childBom, needed, ancestors, totals);
                }
                else
                {
                    var key = (line.ComponentItemId, line.UnitId);
                    try { totals[key] = checked(totals.GetValueOrDefault(key) + needed); }
                    catch (OverflowException) { throw Invalid("quantity", "Calculated quantity is too large."); }
                }
                lines.Add(new BomTreeLine(line.ComponentItemId, item.Sku, needed, line.UnitId, lineUnit.Code, child));
            }
            return new BomTreeNode(bom.Id, bom.ProductId, product.Sku, bom.Version, quantity, bom.BaseUnitId, unit.Code, lines);
        }
        finally { ancestors.Remove(bom.ProductId); }
    }

    private async Task<(Guid ProductId, string Code, int Version, decimal BaseQuantity, Guid BaseUnitId, List<BomLineWrite> Lines)>
        ValidateAsync(Guid? productId, string? code, int? version, decimal? baseQuantity, Guid? baseUnitId,
            IReadOnlyList<BomLineWrite>? lines, Guid? currentId)
    {
        if (productId is null || productId == Guid.Empty) throw Invalid("productId", "Choose a product.");
        var product = await catalog.ItemAsync(productId.Value);
        if (product is null || !product.IsActive || product.Kind is not (ItemKind.FinishedProduct or ItemKind.SemiFinished))
            throw Invalid("productId", "Choose an active FinishedProduct or SemiFinished item.");
        var normalized = CatalogRules.NormalizeCode(code, "code", 64);
        if (version is null or < 1) throw Invalid("version", "Use a positive version number.");
        if (!baseQuantity.HasValue) throw Invalid("baseQuantity", "Enter a base quantity.");
        BomRules.Quantity(baseQuantity.Value, "baseQuantity");
        if (baseUnitId != product.BaseUnitId) throw Invalid("baseUnitId", "Use the product's base unit; conversions are not defined.");
        if ((await catalog.UnitAsync(baseUnitId!.Value))?.IsActive != true)
            throw Invalid("baseUnitId", "Choose an active base unit.");
        if (lines is null || lines.Count == 0 || lines.Count > 200) throw Invalid("lines", "Enter 1–200 component lines.");
        var seen = new HashSet<Guid>();
        foreach (var line in lines)
        {
            if (line.ComponentItemId is null || line.ComponentItemId == Guid.Empty) throw Invalid("lines", "Choose a component on every line.");
            if (!seen.Add(line.ComponentItemId.Value)) throw Invalid("lines", "List each component once.");
            if (line.ComponentItemId == productId) throw Invalid("lines", "A product cannot contain itself.");
            var component = await catalog.ItemAsync(line.ComponentItemId.Value);
            if (component is null || !component.IsActive) throw Invalid("lines", "Choose existing active components.");
            if (!line.Quantity.HasValue) throw Invalid("lines", "Enter a quantity on every line.");
            BomRules.Quantity(line.Quantity.Value, "lines");
            if (line.UnitId != component.BaseUnitId) throw Invalid("lines", "Component unit must match its base unit.");
            if ((await catalog.UnitAsync(line.UnitId!.Value))?.IsActive != true)
                throw Invalid("lines", "Choose an active component unit.");
            if (line.ChildBomId.HasValue)
            {
                var child = await db.Boms.Include(x => x.Lines).AsNoTracking().FirstOrDefaultAsync(x => x.Id == line.ChildBomId.Value);
                if (child is null || child.Status != BomStatus.Released || child.ProductId != component.Id)
                    throw Invalid("lines", "Choose a Released BOM version of the selected component.");
                await EnsureAcyclicAsync(child, new HashSet<Guid> { productId.Value });
            }
        }
        if (currentId is null && await db.Boms.AnyAsync(x => x.ProductId == productId && x.Version == version))
            throw Conflict("This product already has the requested BOM version.");
        return (productId.Value, normalized, version.Value, baseQuantity.Value, baseUnitId!.Value, lines.ToList());
    }

    private async Task EnsureAcyclicAsync(Bom child, HashSet<Guid> ancestors)
    {
        if (!ancestors.Add(child.ProductId)) throw Invalid("lines", "A cyclic BOM dependency is not allowed.");
        try
        {
            foreach (var line in child.Lines.Where(x => x.ChildBomId.HasValue))
                await EnsureAcyclicAsync(await LoadAsync(line.ChildBomId!.Value), ancestors);
        }
        finally { ancestors.Remove(child.ProductId); }
    }

    private static List<BomLine> MakeLines(IReadOnlyList<BomLineWrite> lines) => lines.Select((x, i) => new BomLine
    {
        Id = Guid.NewGuid(), Position = i + 1, ComponentItemId = x.ComponentItemId!.Value,
        Quantity = x.Quantity!.Value, UnitId = x.UnitId!.Value, ChildBomId = x.ChildBomId
    }).ToList();

    private async Task<Bom> LoadAsync(Guid id) => await db.Boms.AsNoTracking().Include(x => x.Lines)
        .FirstOrDefaultAsync(x => x.Id == id) ?? throw new BomException(404, "BOM not found.");
    private async Task<Bom> LoadTrackedAsync(Guid id) => await db.Boms.Include(x => x.Lines)
        .FirstOrDefaultAsync(x => x.Id == id) ?? throw new BomException(404, "BOM not found.");

    private async Task<BomDto> ToDtoAsync(Bom bom)
    {
        var product = await catalog.ItemAsync(bom.ProductId) ?? throw Conflict("A referenced product is unavailable.");
        var unit = await catalog.UnitAsync(bom.BaseUnitId) ?? throw Conflict("A referenced unit is unavailable.");
        var lines = new List<BomLineDto>();
        foreach (var line in bom.Lines.OrderBy(x => x.Position))
        {
            var item = await catalog.ItemAsync(line.ComponentItemId) ?? throw Conflict("A referenced component is unavailable.");
            var lineUnit = await catalog.UnitAsync(line.UnitId) ?? throw Conflict("A referenced unit is unavailable.");
            lines.Add(new BomLineDto(line.Id, line.Position, item.Id, item.Sku, line.Quantity, line.UnitId, lineUnit.Code, line.ChildBomId));
        }
        return new BomDto(bom.Id, bom.ProductId, product.Sku, bom.Code, bom.Version, bom.BaseQuantity, bom.BaseUnitId,
            unit.Code, bom.Status, bom.IsDefault, bom.Revision, bom.CreatedAtUtc, bom.UpdatedAtUtc, lines);
    }

    private async Task LockProductAsync(Guid productId) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({productId.ToString()}, 0))");

    private async Task SaveAsync()
    {
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { throw Conflict("The BOM changed. Reload it and retry."); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { throw Conflict("BOM code/version, product/version or default Released BOM already exists."); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        { throw Conflict("A referenced item, unit or BOM is unavailable."); }
    }

    private static void RequireDraft(Bom bom)
    {
        if (bom.Status != BomStatus.Draft) throw Conflict("Only Draft BOMs can be edited or Released.");
    }
    private static void RequireRevision(Bom bom, long? revision)
    {
        if (!revision.HasValue || revision < 1) throw Invalid("revision", "Provide the current revision.");
        if (bom.Revision != revision) throw Conflict("The BOM changed. Reload it and retry.");
    }
    private static BomException Invalid(string field, string message) =>
        new(400, "Validation failed.", new Dictionary<string, string[]> { [field] = [message] });
    private static BomException Conflict(string title) => new(409, title);
}
