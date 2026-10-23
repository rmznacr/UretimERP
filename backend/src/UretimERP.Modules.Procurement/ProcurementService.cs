using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Inventory;

namespace UretimERP.Modules.Procurement;

public sealed class ProcurementService(ProcurementDbContext db, InventoryDbContext inventoryDb,
    InventoryService inventory, ICatalogLookup catalog)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    { Converters = { new JsonStringEnumConverter() } };

    public async Task<PurchasePage> ListAsync(PurchaseStatus? status, Guid? supplierId, string? search, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        if (status.HasValue && !Enum.IsDefined(status.Value)) throw ProcurementRules.Invalid("status", "Choose a valid status.");
        var term = search?.Trim();
        if (term?.Length > 100) throw ProcurementRules.Invalid("search", "Use at most 100 characters.");
        var query = db.Orders.AsNoTracking().AsQueryable();
        if (status.HasValue) query = query.Where(x => x.Status == status);
        if (supplierId.HasValue) query = query.Where(x => x.SupplierId == supplierId);
        if (!string.IsNullOrEmpty(term)) query = query.Where(x => EF.Functions.ILike(x.Number, $"%{term}%"));
        var total = await query.CountAsync();
        var rows = await query.Include(x => x.Lines).Include(x => x.Events).AsSplitQuery()
            .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(ToDto).ToList(), total, page, pageSize);
    }

    public async Task<PurchaseDto> GetAsync(Guid id) => ToDto(await LoadAsync(id));

    public Task<PurchaseDto> CreateAsync(PurchaseWrite request, Guid actor)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var number = ProcurementRules.Number(request.Number);
        var currency = ProcurementRules.Currency(request.Currency);
        var description = InventoryRules.Text(request.Description, "description", 500);
        if (request.SupplierId is null || request.SupplierId == Guid.Empty) throw ProcurementRules.Invalid("supplierId", "Choose a supplier.");
        if (request.WarehouseId is null || request.WarehouseId == Guid.Empty) throw ProcurementRules.Invalid("warehouseId", "Choose a warehouse.");
        if (request.OrderDate is null) throw ProcurementRules.Invalid("orderDate", "Choose an order date.");
        if (request.ExpectedDate < request.OrderDate) throw ProcurementRules.Invalid("expectedDate", "Expected date must follow order date.");
        if (request.Lines is null || request.Lines.Count is < 1 or > 100) throw ProcurementRules.Invalid("lines", "Use 1–100 lines.");
        var lines = request.Lines.Select((line, index) => new ValidLine(index + 1,
            line.ItemId is { } item && item != Guid.Empty ? item : throw ProcurementRules.Invalid("itemId", "Choose an item."),
            ProcurementRules.Quantity(line.Quantity),
            line.UnitId is { } unit && unit != Guid.Empty ? unit : throw ProcurementRules.Invalid("unitId", "Choose a unit."),
            ProcurementRules.Price(line.UnitPrice))).ToList();
        if (lines.Select(x => x.ItemId).Distinct().Count() != lines.Count)
            throw ProcurementRules.Invalid("lines", "An item may appear only once per order.");
        return ExecuteAsync("Created", key, new { number, request.SupplierId, request.WarehouseId,
            request.OrderDate, request.ExpectedDate, currency, description, lines }, actor, null, null,
            async _ =>
            {
                var supplier = await catalog.SupplierAsync(request.SupplierId.Value);
                if (supplier?.IsActive != true) throw ProcurementRules.Invalid("supplierId", "Choose an active supplier.");
                var warehouse = await catalog.WarehouseAsync(request.WarehouseId.Value);
                if (warehouse?.IsActive != true) throw ProcurementRules.Invalid("warehouseId", "Choose an active warehouse.");
                var orderLines = new List<PurchaseLine>();
                foreach (var line in lines)
                {
                    var item = await catalog.ItemAsync(line.ItemId);
                    if (item?.IsActive != true) throw ProcurementRules.Invalid("itemId", "Choose an active item.");
                    if (item.BaseUnitId != line.UnitId) throw ProcurementRules.Invalid("unitId", "Use the item's base unit.");
                    if (!await catalog.SupplierOffersItemAsync(supplier.Id, item.Id))
                        throw ProcurementRules.Invalid("itemId", "Supplier is not linked to this item.");
                    orderLines.Add(new PurchaseLine { Id = Guid.NewGuid(), Position = line.Position, ItemId = item.Id,
                        Sku = item.Sku, UnitId = item.BaseUnitId, UnitCode = item.BaseUnitCode,
                        Quantity = line.Quantity, UnitPrice = line.Price, LineTotal = ProcurementRules.Total(line.Quantity, line.Price) });
                }
                decimal total;
                try { total = checked(orderLines.Sum(x => x.LineTotal)); }
                catch (OverflowException) { throw ProcurementRules.Invalid("lines", "Order total is too large."); }
                var now = DateTime.UtcNow;
                var order = new PurchaseOrder { Id = Guid.NewGuid(), Number = number, SupplierId = supplier.Id,
                    SupplierCode = supplier.Code, SupplierName = supplier.CompanyName, WarehouseId = warehouse.Id,
                    WarehouseCode = warehouse.Code, OrderDate = request.OrderDate.Value, ExpectedDate = request.ExpectedDate,
                    Currency = currency, TotalAmount = total, Description = description, CreatedByUserId = actor,
                    CreatedAtUtc = now, UpdatedAtUtc = now, Lines = orderLines };
                db.Orders.Add(order);
                return new Outcome(order, []);
            });
    }

    public Task<PurchaseDto> ConfirmAsync(Guid id, PurchaseTransition request, Guid actor) =>
        ExecuteAsync("Confirmed", InventoryRules.Key(request.IdempotencyKey), new { id }, actor, id, null,
            order =>
            {
                if (order!.Status != PurchaseStatus.Draft) throw ProcurementRules.Conflict("Only a Draft order can be confirmed.");
                order.Status = PurchaseStatus.Confirmed;
                order.UpdatedAtUtc = DateTime.UtcNow;
                return Task.FromResult(new Outcome(order, []));
            });

    public Task<PurchaseDto> ReceiveAsync(Guid id, PurchaseReceiptWrite request, Guid actor)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var reference = ProcurementRules.Number(request.Reference, "reference");
        if (request.Lines is null || request.Lines.Count is < 1 or > 100) throw ProcurementRules.Invalid("lines", "Use 1–100 receipt lines.");
        var lines = request.Lines.Select(x => new ReceiptLine(x.LineId, ProcurementRules.Quantity(x.Quantity))).ToList();
        if (lines.Any(x => x.Id == Guid.Empty) || lines.Select(x => x.Id).Distinct().Count() != lines.Count)
            throw ProcurementRules.Invalid("lines", "Choose distinct order lines.");
        return ExecuteAsync("Received", key, new { id, reference, lines }, actor, id, reference,
            async order =>
            {
                if (order!.Status is not (PurchaseStatus.Confirmed or PurchaseStatus.PartiallyReceived))
                    throw ProcurementRules.Conflict("Only a Confirmed or partially received order can receive stock.");
                var selected = new List<(PurchaseLine Line, decimal Quantity)>();
                foreach (var line in lines)
                {
                    var own = order.Lines.SingleOrDefault(x => x.Id == line.Id)
                        ?? throw ProcurementRules.Invalid("lines", "Receipt line does not belong to this order.");
                    if (line.Quantity > own.Quantity - own.ReceivedQuantity)
                        throw ProcurementRules.Conflict("Receipt exceeds the remaining order quantity.");
                    selected.Add((own, line.Quantity));
                }
                await inventory.LockProductionBalancesAsync(selected.Select(x => (x.Line.ItemId, order.WarehouseId)));
                var operations = new List<Guid>();
                foreach (var (line, quantity) in selected.OrderBy(x => x.Line.ItemId))
                {
                    var result = await inventory.PostProcurementReceiptAsync(new StockWrite(
                        DerivedKey(key, line.Id), line.ItemId, order.WarehouseId, quantity, line.UnitId,
                        "Purchase receipt", $"PO:{order.Id:N}:{reference}"), actor);
                    operations.Add(result.Id);
                    line.ReceivedQuantity += quantity;
                }
                order.Status = order.Lines.All(x => x.ReceivedQuantity == x.Quantity)
                    ? PurchaseStatus.Received : PurchaseStatus.PartiallyReceived;
                order.UpdatedAtUtc = DateTime.UtcNow;
                return new Outcome(order, operations);
            });
    }

    public Task<PurchaseDto> CancelAsync(Guid id, PurchaseTransition request, Guid actor) =>
        ExecuteAsync("Cancelled", InventoryRules.Key(request.IdempotencyKey), new { id }, actor, id, null,
            order =>
            {
                if (order!.Status is not (PurchaseStatus.Draft or PurchaseStatus.Confirmed) ||
                    order.Lines.Any(x => x.ReceivedQuantity != 0))
                    throw ProcurementRules.Conflict("An order with receipts cannot be cancelled in M6.");
                order.Status = PurchaseStatus.Cancelled;
                order.UpdatedAtUtc = DateTime.UtcNow;
                return Task.FromResult(new Outcome(order, []));
            });

    private async Task<PurchaseDto> ExecuteAsync(string kind, string key, object payload, Guid actor, Guid? orderId,
        string? receiptReference, Func<PurchaseOrder?, Task<Outcome>> action)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { kind, payload, actor }, JsonOptions))));
        await using var transaction = await inventoryDb.Database.BeginTransactionAsync();
        db.Database.SetDbConnection(inventoryDb.Database.GetDbConnection());
        await db.Database.UseTransactionAsync(transaction.GetDbTransaction());
        try
        {
            await LockAsync($"procurement:key:{key}");
            var previous = await db.Events.AsNoTracking().FirstOrDefaultAsync(x => x.IdempotencyKey == key);
            if (previous is not null)
            {
                if (previous.RequestHash != hash) throw ProcurementRules.Conflict("Idempotency key was used with different data.");
                return JsonSerializer.Deserialize<PurchaseDto>(previous.ResultJson, JsonOptions)!;
            }
            PurchaseOrder? order = null;
            if (orderId.HasValue)
            {
                await LockAsync($"procurement:order:{orderId.Value:N}");
                order = await LoadAsync(orderId.Value);
            }
            if (receiptReference is not null && await db.Events.AnyAsync(x => x.ReceiptReference == receiptReference))
                throw ProcurementRules.Conflict("Receipt reference already exists.");
            var outcome = await action(order);
            var current = outcome.Order;
            var evt = new PurchaseEvent { Id = Guid.NewGuid(), PurchaseOrderId = current.Id, Order = current,
                Kind = kind, IdempotencyKey = key, RequestHash = hash, ReceiptReference = receiptReference,
                InventoryOperationIdsJson = JsonSerializer.Serialize(outcome.InventoryOperationIds), ActorUserId = actor,
                OccurredAtUtc = DateTime.UtcNow };
            db.Events.Add(evt);
            var result = ToDto(current);
            evt.ResultJson = JsonSerializer.Serialize(result, JsonOptions);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            { throw ProcurementRules.Conflict("Order number, receipt reference or idempotency key already exists."); }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation })
            { throw ProcurementRules.Conflict("A procurement constraint or referenced record changed."); }
            await transaction.CommitAsync();
            return result;
        }
        finally { await db.Database.UseTransactionAsync(null); }
    }

    private Task LockAsync(string key) => inventoryDb.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
    private async Task<PurchaseOrder> LoadAsync(Guid id) => await db.Orders
        .Include(x => x.Lines).Include(x => x.Events).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id)
        ?? throw new ProcurementException(404, "Purchase order not found.");

    private static PurchaseDto ToDto(PurchaseOrder order) => new(order.Id, order.Number, order.SupplierId,
        order.SupplierCode, order.SupplierName, order.OrderDate, order.ExpectedDate, order.WarehouseId,
        order.WarehouseCode, order.Currency, order.TotalAmount, order.Status, order.Description,
        order.CreatedByUserId, order.CreatedAtUtc, order.UpdatedAtUtc,
        order.Lines.OrderBy(x => x.Position).Select(x => new PurchaseLineDto(x.Id, x.Position, x.ItemId,
            x.Sku, x.UnitId, x.UnitCode, x.Quantity, x.ReceivedQuantity, x.Quantity - x.ReceivedQuantity,
            x.UnitPrice, x.LineTotal)).ToList(),
        order.Events.OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Id).Select(x => new PurchaseEventDto(
            x.Id, x.Kind, x.OccurredAtUtc, x.ActorUserId, x.ReceiptReference,
            JsonSerializer.Deserialize<List<Guid>>(x.InventoryOperationIdsJson)!)).ToList());

    private static string DerivedKey(string key, Guid lineId) => "purchase-" + Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes($"{key}:{lineId:N}"))).ToLowerInvariant();
    private sealed record ValidLine(int Position, Guid ItemId, decimal Quantity, Guid UnitId, decimal Price);
    private sealed record ReceiptLine(Guid Id, decimal Quantity);
    private sealed record Outcome(PurchaseOrder Order, List<Guid> InventoryOperationIds);
}
