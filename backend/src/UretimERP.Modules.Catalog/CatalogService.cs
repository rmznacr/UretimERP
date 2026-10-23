using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace UretimERP.Modules.Catalog;

public sealed class CatalogService(CatalogDbContext db)
{
    public async Task<PageDto<UnitDto>> ListUnitsAsync(string? search, bool? active, int page, int pageSize)
    {
        (page, pageSize) = CatalogRules.Paging(page, pageSize);
        var query = db.Units.AsNoTracking().AsQueryable();
        if (active.HasValue) query = query.Where(x => x.IsActive == active.Value);
        var term = Search(search);
        if (term is not null) query = query.Where(x => EF.Functions.ILike(x.Code, $"%{term}%") || EF.Functions.ILike(x.Name, $"%{term}%"));
        var total = await query.CountAsync();
        var rows = await query.OrderBy(x => x.Code).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(ToDto).ToList(), total, page, pageSize);
    }

    public async Task<UnitDto> GetUnitAsync(Guid id) => ToDto(await db.Units.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
        ?? throw NotFound());

    public async Task<UnitDto> CreateUnitAsync(UnitWrite request)
    {
        var unit = new Unit
        {
            Id = Guid.NewGuid(), Code = CatalogRules.NormalizeCode(request.Code, "code", 32),
            Name = CatalogRules.RequiredText(request.Name, "name", 100),
            Symbol = CatalogRules.RequiredText(request.Symbol, "symbol", 16),
            IsActive = CatalogRules.RequiredActive(request.IsActive)
        };
        db.Units.Add(unit);
        await SaveAsync();
        return ToDto(unit);
    }

    public async Task<UnitDto> UpdateUnitAsync(Guid id, UnitWrite request)
    {
        var unit = await db.Units.FindAsync(id) ?? throw NotFound();
        unit.Code = CatalogRules.NormalizeCode(request.Code, "code", 32);
        unit.Name = CatalogRules.RequiredText(request.Name, "name", 100);
        unit.Symbol = CatalogRules.RequiredText(request.Symbol, "symbol", 16);
        unit.IsActive = CatalogRules.RequiredActive(request.IsActive);
        await SaveAsync();
        return ToDto(unit);
    }

    public async Task<PageDto<ItemDto>> ListItemsAsync(string? search, ItemKind? kind, bool? active, int page, int pageSize)
    {
        (page, pageSize) = CatalogRules.Paging(page, pageSize);
        if (kind.HasValue && !Enum.IsDefined(kind.Value)) throw CatalogRules.Invalid("kind", "Choose a valid item type.");
        var query = db.Items.AsNoTracking().AsQueryable();
        if (kind.HasValue) query = query.Where(x => x.Kind == kind.Value);
        if (active.HasValue) query = query.Where(x => x.IsActive == active.Value);
        var term = Search(search);
        if (term is not null) query = query.Where(x => EF.Functions.ILike(x.Sku, $"%{term}%") || EF.Functions.ILike(x.Name, $"%{term}%"));
        var total = await query.CountAsync();
        var rows = await query.Include(x => x.BaseUnit).Include(x => x.Suppliers)
            .OrderBy(x => x.Sku).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(ToDto).ToList(), total, page, pageSize);
    }

    public async Task<ItemDto> GetItemAsync(Guid id)
    {
        var item = await db.Items.AsNoTracking().Include(x => x.BaseUnit).Include(x => x.Suppliers)
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFound();
        return ToDto(item);
    }

    public async Task<ItemDto> CreateItemAsync(ItemWrite request, Guid actor)
    {
        var fields = await ValidateItemAsync(request);
        var item = new Item
        {
            Id = Guid.NewGuid(), Sku = fields.Sku, Name = fields.Name, Description = fields.Description,
            Kind = fields.Kind, BaseUnitId = fields.BaseUnitId, IsActive = fields.IsActive,
            Suppliers = fields.SupplierIds.Select(id => new ItemSupplier { SupplierId = id }).ToList()
        };
        db.Items.Add(item);
        db.ItemAuditEvents.Add(new ItemAuditEvent { Id = Guid.NewGuid(), ItemId = item.Id,
            Kind = "Created", ActorUserId = actor, OccurredAtUtc = DateTime.UtcNow,
            SourceReference = item.Sku });
        await SaveAsync();
        return await GetItemAsync(item.Id);
    }

    public async Task<ItemDto> UpdateItemAsync(Guid id, ItemWrite request, Guid actor)
    {
        var item = await db.Items.Include(x => x.Suppliers).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFound();
        var fields = await ValidateItemAsync(request, item.BaseUnitId);
        item.Sku = fields.Sku;
        item.Name = fields.Name;
        item.Description = fields.Description;
        item.Kind = fields.Kind;
        item.BaseUnitId = fields.BaseUnitId;
        item.IsActive = fields.IsActive;
        var requested = fields.SupplierIds.ToHashSet();
        db.ItemSuppliers.RemoveRange(item.Suppliers.Where(x => !requested.Contains(x.SupplierId)));
        var existing = item.Suppliers.Select(x => x.SupplierId).ToHashSet();
        foreach (var supplierId in requested.Except(existing)) item.Suppliers.Add(new ItemSupplier { ItemId = id, SupplierId = supplierId });
        db.ItemAuditEvents.Add(new ItemAuditEvent { Id = Guid.NewGuid(), ItemId = id,
            Kind = "Updated", ActorUserId = actor, OccurredAtUtc = DateTime.UtcNow,
            SourceReference = item.Sku });
        await SaveAsync();
        return await GetItemAsync(id);
    }

    public async Task<PageDto<WarehouseDto>> ListWarehousesAsync(string? search, bool? active, int page, int pageSize)
    {
        (page, pageSize) = CatalogRules.Paging(page, pageSize);
        var query = db.Warehouses.AsNoTracking().AsQueryable();
        if (active.HasValue) query = query.Where(x => x.IsActive == active.Value);
        var term = Search(search);
        if (term is not null) query = query.Where(x => EF.Functions.ILike(x.Code, $"%{term}%") || EF.Functions.ILike(x.Name, $"%{term}%"));
        var total = await query.CountAsync();
        var rows = await query.OrderBy(x => x.Code).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(ToDto).ToList(), total, page, pageSize);
    }

    public async Task<WarehouseDto> GetWarehouseAsync(Guid id) => ToDto(await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
        ?? throw NotFound());

    public async Task<WarehouseDto> CreateWarehouseAsync(WarehouseWrite request)
    {
        var warehouse = new Warehouse
        {
            Id = Guid.NewGuid(), Code = CatalogRules.NormalizeCode(request.Code, "code", 32),
            Name = CatalogRules.RequiredText(request.Name, "name", 200),
            Description = CatalogRules.OptionalText(request.Description, "description", 1000),
            IsActive = CatalogRules.RequiredActive(request.IsActive)
        };
        db.Warehouses.Add(warehouse);
        await SaveAsync();
        return ToDto(warehouse);
    }

    public async Task<WarehouseDto> UpdateWarehouseAsync(Guid id, WarehouseWrite request)
    {
        var warehouse = await db.Warehouses.FindAsync(id) ?? throw NotFound();
        warehouse.Code = CatalogRules.NormalizeCode(request.Code, "code", 32);
        warehouse.Name = CatalogRules.RequiredText(request.Name, "name", 200);
        warehouse.Description = CatalogRules.OptionalText(request.Description, "description", 1000);
        warehouse.IsActive = CatalogRules.RequiredActive(request.IsActive);
        await SaveAsync();
        return ToDto(warehouse);
    }

    public async Task<PageDto<SupplierDto>> ListSuppliersAsync(string? search, bool? active, int page, int pageSize)
    {
        (page, pageSize) = CatalogRules.Paging(page, pageSize);
        var query = db.Suppliers.AsNoTracking().AsQueryable();
        if (active.HasValue) query = query.Where(x => x.IsActive == active.Value);
        var term = Search(search);
        if (term is not null) query = query.Where(x => EF.Functions.ILike(x.Code, $"%{term}%") || EF.Functions.ILike(x.CompanyName, $"%{term}%"));
        var total = await query.CountAsync();
        var rows = await query.OrderBy(x => x.Code).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(ToDto).ToList(), total, page, pageSize);
    }

    public async Task<SupplierDto> GetSupplierAsync(Guid id) => ToDto(await db.Suppliers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
        ?? throw NotFound());

    public async Task<SupplierDto> CreateSupplierAsync(SupplierWrite request)
    {
        var supplier = new Supplier { Id = Guid.NewGuid() };
        Apply(supplier, request);
        db.Suppliers.Add(supplier);
        await SaveAsync();
        return ToDto(supplier);
    }

    public async Task<SupplierDto> UpdateSupplierAsync(Guid id, SupplierWrite request)
    {
        var supplier = await db.Suppliers.FindAsync(id) ?? throw NotFound();
        Apply(supplier, request);
        await SaveAsync();
        return ToDto(supplier);
    }

    private static void Apply(Supplier supplier, SupplierWrite request)
    {
        supplier.Code = CatalogRules.NormalizeCode(request.Code, "code", 32);
        supplier.CompanyName = CatalogRules.RequiredText(request.CompanyName, "companyName", 200);
        supplier.ContactName = CatalogRules.OptionalText(request.ContactName, "contactName", 200);
        supplier.Email = CatalogRules.Email(request.Email);
        supplier.Phone = CatalogRules.OptionalText(request.Phone, "phone", 50);
        supplier.IsActive = CatalogRules.RequiredActive(request.IsActive);
    }

    private async Task<(string Sku, string Name, string? Description, ItemKind Kind, Guid BaseUnitId, bool IsActive, IReadOnlyList<Guid> SupplierIds)>
        ValidateItemAsync(ItemWrite request, Guid? oldUnitId = null)
    {
        var sku = CatalogRules.NormalizeCode(request.Sku, "sku", 64);
        var name = CatalogRules.RequiredText(request.Name, "name", 200);
        var description = CatalogRules.OptionalText(request.Description, "description", 1000);
        if (!request.Kind.HasValue || !Enum.IsDefined(request.Kind.Value)) throw CatalogRules.Invalid("kind", "Choose a valid item type.");
        if (!request.BaseUnitId.HasValue || request.BaseUnitId == Guid.Empty) throw CatalogRules.Invalid("baseUnitId", "Choose a base unit.");
        var unit = await db.Units.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.BaseUnitId.Value);
        if (unit is null || (!unit.IsActive && oldUnitId != unit.Id)) throw CatalogRules.Invalid("baseUnitId", "Choose an active base unit.");
        var active = CatalogRules.RequiredActive(request.IsActive);
        var supplierIds = request.SupplierIds ?? [];
        if (supplierIds.Any(x => x == Guid.Empty) || supplierIds.Distinct().Count() != supplierIds.Count)
            throw CatalogRules.Invalid("supplierIds", "Choose each valid supplier once.");
        var count = await db.Suppliers.CountAsync(x => supplierIds.Contains(x.Id));
        if (count != supplierIds.Count) throw CatalogRules.Invalid("supplierIds", "One or more suppliers do not exist.");
        return (sku, name, description, request.Kind.Value, unit.Id, active, supplierIds);
    }

    private async Task SaveAsync()
    {
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { throw new CatalogException(409, "A record with this code already exists."); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        { throw new CatalogException(409, "A referenced record is unavailable."); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.CheckViolation })
        { throw new CatalogException(409, "A catalog record used by a BOM or inventory history cannot change its base unit or type."); }
    }

    private static string? Search(string? search)
    {
        var term = search?.Trim();
        if (term?.Length > 100) throw CatalogRules.Invalid("search", "Use at most 100 characters.");
        return string.IsNullOrEmpty(term) ? null : term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
    }

    private static CatalogException NotFound() => new(404, "Record not found.");
    private static UnitDto ToDto(Unit x) => new(x.Id, x.Code, x.Name, x.Symbol, x.IsActive);
    private static ItemDto ToDto(Item x) => new(x.Id, x.Sku, x.Name, x.Description, x.Kind,
        x.BaseUnitId, x.BaseUnit.Code, x.IsActive, x.Suppliers.Select(s => s.SupplierId).Order().ToList());
    private static WarehouseDto ToDto(Warehouse x) => new(x.Id, x.Code, x.Name, x.Description, x.IsActive);
    private static SupplierDto ToDto(Supplier x) => new(x.Id, x.Code, x.CompanyName, x.ContactName, x.Email, x.Phone, x.IsActive);
}
