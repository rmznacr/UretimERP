using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Inventory;
using UretimERP.Modules.Manufacturing;

namespace UretimERP.Modules.ProductionOrders;

public sealed class ProductionOrderService(ProductionOrderDbContext db, InventoryDbContext inventoryDb,
    InventoryService inventory, BomService boms, ICatalogLookup catalog)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    { Converters = { new JsonStringEnumConverter() } };

    public async Task<ProductionPage> ListAsync(ProductionStatus? status, Guid? productId, string? search, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        if (status.HasValue && !Enum.IsDefined(status.Value)) throw ProductionRules.Invalid("status", "Choose a valid status.");
        var term = search?.Trim();
        if (term?.Length > 100) throw ProductionRules.Invalid("search", "Use at most 100 characters.");
        var query = db.Orders.AsNoTracking().AsQueryable();
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);
        if (productId.HasValue) query = query.Where(x => x.ProductId == productId.Value);
        if (!string.IsNullOrEmpty(term))
        {
            var escaped = term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            query = query.Where(x => EF.Functions.ILike(x.Number, $"%{escaped}%"));
        }
        var total = await query.CountAsync();
        var rows = await query.Include(x => x.Materials).Include(x => x.Reservations).Include(x => x.Events)
            .AsSplitQuery().OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var result = new List<ProductionOrderDto>();
        foreach (var row in rows) result.Add(await ToDtoAsync(row));
        return new(result, total, page, pageSize);
    }

    public async Task<ProductionOrderDto> GetAsync(Guid id) => await ToDtoAsync(await LoadAsync(id));

    public Task<ProductionOrderDto> CreateAsync(ProductionOrderWrite request, Guid actor)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var number = ProductionRules.Number(request.Number);
        var quantity = ProductionRules.Quantity(request.PlannedQuantity, "plannedQuantity");
        var description = InventoryRules.Text(request.Description, "description", 500);
        if (request.ProductId is null || request.ProductId == Guid.Empty)
            throw ProductionRules.Invalid("productId", "Choose a product.");
        if (request.BomId is null || request.BomId == Guid.Empty) throw ProductionRules.Invalid("bomId", "Choose a Released BOM.");
        if (request.SourceWarehouseId is null || request.SourceWarehouseId == Guid.Empty)
            throw ProductionRules.Invalid("sourceWarehouseId", "Choose a source warehouse.");
        if (request.TargetWarehouseId is null || request.TargetWarehouseId == Guid.Empty)
            throw ProductionRules.Invalid("targetWarehouseId", "Choose a target warehouse.");
        if (request.PlannedStartUtc?.Kind is not (null or DateTimeKind.Utc) || request.PlannedEndUtc?.Kind is not (null or DateTimeKind.Utc))
            throw ProductionRules.Invalid("plannedStartUtc", "Use UTC timestamps.");
        if (request.PlannedStartUtc > request.PlannedEndUtc)
            throw ProductionRules.Invalid("plannedEndUtc", "End must follow start.");
        return ExecuteAsync("Created", key, new { number, request.ProductId, request.BomId, quantity,
            request.SourceWarehouseId, request.TargetWarehouseId, request.PlannedStartUtc, request.PlannedEndUtc, description }, actor, null,
            async _ =>
            {
                var bom = await boms.GetAsync(request.BomId.Value);
                if (bom.Status != BomStatus.Released || bom.ProductId != request.ProductId)
                    throw ProductionRules.Invalid("bomId", "Choose a Released BOM for this product.");
                var item = await catalog.ItemAsync(request.ProductId!.Value);
                if (item is null || !item.IsActive || item.Kind is not (ItemKind.FinishedProduct or ItemKind.SemiFinished))
                    throw ProductionRules.Invalid("productId", "Choose an active finished or semi-finished product.");
                if (item.BaseUnitId != bom.BaseUnitId) throw ProductionRules.Conflict("Product base unit differs from the BOM snapshot.");
                var source = await catalog.WarehouseAsync(request.SourceWarehouseId.Value);
                var target = await catalog.WarehouseAsync(request.TargetWarehouseId.Value);
                if (source?.IsActive != true) throw ProductionRules.Invalid("sourceWarehouseId", "Choose an active source warehouse.");
                if (target?.IsActive != true) throw ProductionRules.Invalid("targetWarehouseId", "Choose an active target warehouse.");
                var now = DateTime.UtcNow;
                var order = new ProductionOrder { Id = Guid.NewGuid(), Number = number, ProductId = item.Id,
                    ProductSku = item.Sku, ProductUnitId = item.BaseUnitId, ProductUnitCode = item.BaseUnitCode,
                    BomId = bom.Id, BomCode = bom.Code, BomVersion = bom.Version, BomBaseQuantity = bom.BaseQuantity,
                    PlannedQuantity = quantity, SourceWarehouseId = source.Id, SourceWarehouseCode = source.Code,
                    TargetWarehouseId = target.Id, TargetWarehouseCode = target.Code, PlannedStartUtc = request.PlannedStartUtc,
                    PlannedEndUtc = request.PlannedEndUtc, Description = description, CreatedByUserId = actor,
                    CreatedAtUtc = now, UpdatedAtUtc = now,
                    Materials = bom.Lines.OrderBy(x => x.Position).Select(x => new ProductionMaterial { Id = Guid.NewGuid(),
                        Position = x.Position, ItemId = x.ComponentItemId, Sku = x.ComponentSku, UnitId = x.UnitId,
                        UnitCode = x.UnitCode, QuantityPerBom = x.Quantity }).ToList() };
                foreach (var group in Groups(order))
                    if (ProductionRules.Scaled(group.QuantityPerBom, quantity, bom.BaseQuantity) == 0)
                        throw ProductionRules.Invalid("plannedQuantity", "Planned quantity is too small for a material at six-decimal precision.");
                db.Orders.Add(order);
                return new Outcome(order, null, []);
            });
    }

    public Task<ProductionOrderDto> ReleaseAsync(Guid id, ProductionTransition request, Guid actor) =>
        ExecuteAsync("Released", InventoryRules.Key(request.IdempotencyKey), new { id }, actor, id,
            async order =>
            {
                if (order!.Status != ProductionStatus.Draft) throw ProductionRules.Conflict("Only a Draft order can be released.");
                var groups = Groups(order).ToList();
                await inventory.LockProductionBalancesAsync(groups.Select(x => (x.ItemId, order.SourceWarehouseId)));
                var operations = new List<Guid>();
                foreach (var group in groups)
                {
                    var amount = ProductionRules.Scaled(group.QuantityPerBom, order.PlannedQuantity, order.BomBaseQuantity);
                    var result = await inventory.ReserveForProductionAsync(new ReservationWrite(
                        DerivedKey(request.IdempotencyKey!, "reserve", group.ItemId), group.ItemId, order.SourceWarehouseId,
                        amount, group.UnitId, "Production order release", Source(order)), actor);
                    operations.Add(result.Id);
                    db.Reservations.Add(new ProductionReservation { Id = Guid.NewGuid(), ProductionOrderId = order.Id, Order = order, ItemId = group.ItemId,
                        UnitId = group.UnitId, RequiredQuantity = amount, InventoryReservationId = result.Reservation!.Id });
                }
                order.Status = ProductionStatus.Released;
                order.UpdatedAtUtc = DateTime.UtcNow;
                return new Outcome(order, null, operations);
            });

    public Task<ProductionOrderDto> StartAsync(Guid id, ProductionTransition request, Guid actor) =>
        ExecuteAsync("Started", InventoryRules.Key(request.IdempotencyKey), new { id }, actor, id,
            order =>
            {
                if (order!.Status != ProductionStatus.Released) throw ProductionRules.Conflict("Only a Released order can start.");
                order.Status = ProductionStatus.InProgress;
                order.ActualStartUtc = DateTime.UtcNow;
                order.UpdatedAtUtc = order.ActualStartUtc.Value;
                return Task.FromResult(new Outcome(order, null, new List<Guid>()));
            });

    public Task<ProductionOrderDto> RecordOutputAsync(Guid id, ProductionResultWrite request, Guid actor)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var quantity = ProductionRules.Quantity(request.Quantity);
        return ExecuteAsync("Produced", key, new { id, quantity }, actor, id,
            async order =>
            {
                if (order!.Status != ProductionStatus.InProgress) throw ProductionRules.Conflict("Only an InProgress order can record output.");
                decimal newTotal;
                try { newTotal = checked(order.ProducedQuantity + quantity); }
                catch (OverflowException) { throw ProductionRules.Invalid("quantity", "Output quantity is too large."); }
                if (newTotal > order.PlannedQuantity) throw ProductionRules.Conflict("Output exceeds the planned quantity.");
                var groups = Groups(order).ToList();
                await inventory.LockProductionBalancesAsync(groups.Select(x => (x.ItemId, order.SourceWarehouseId))
                    .Append((order.ProductId, order.TargetWarehouseId)));
                var operations = new List<Guid>();
                foreach (var group in groups)
                {
                    var consumed = ProductionRules.Scaled(group.QuantityPerBom, order.ProducedQuantity, order.BomBaseQuantity);
                    var required = ProductionRules.Scaled(group.QuantityPerBom, newTotal, order.BomBaseQuantity);
                    var delta = required - consumed;
                    if (delta == 0) continue;
                    var reservation = order.Reservations.SingleOrDefault(x => x.ItemId == group.ItemId)
                        ?? throw ProductionRules.Conflict("Production reservation is missing.");
                    var result = await inventory.ConsumeForProductionAsync(reservation.InventoryReservationId,
                        new ReservationAction(DerivedKey(key, "consume", group.ItemId), delta, "Production material consumption"),
                        actor, Source(order));
                    operations.Add(result.Id);
                }
                var receipt = await inventory.PostProductionReceiptAsync(
                    new StockWrite(DerivedKey(key, "output", order.ProductId), order.ProductId, order.TargetWarehouseId,
                        quantity, order.ProductUnitId, "Production output", Source(order)), actor);
                operations.Add(receipt.Id);
                order.ProducedQuantity = newTotal;
                order.UpdatedAtUtc = DateTime.UtcNow;
                if (newTotal == order.PlannedQuantity)
                {
                    order.Status = ProductionStatus.Completed;
                    order.ActualEndUtc = order.UpdatedAtUtc;
                }
                return new Outcome(order, quantity, operations);
            });
    }

    public Task<ProductionOrderDto> CancelAsync(Guid id, ProductionTransition request, Guid actor) =>
        ExecuteAsync("Cancelled", InventoryRules.Key(request.IdempotencyKey), new { id }, actor, id,
            async order =>
            {
                if (order!.Status is not (ProductionStatus.Draft or ProductionStatus.Released or ProductionStatus.InProgress))
                    throw ProductionRules.Conflict("This order cannot be cancelled.");
                if (order.ProducedQuantity != 0) throw ProductionRules.Conflict("An order with partial output cannot be cancelled in M5.");
                var operations = new List<Guid>();
                if (order.Reservations.Count > 0)
                {
                    await inventory.LockProductionBalancesAsync(order.Reservations.Select(x => (x.ItemId, order.SourceWarehouseId)));
                    foreach (var reservation in order.Reservations.OrderBy(x => x.ItemId))
                    {
                        var result = await inventory.ReleaseForProductionAsync(reservation.InventoryReservationId,
                            new ReservationAction(DerivedKey(request.IdempotencyKey!, "release", reservation.ItemId), null,
                                "Production order cancellation"), actor, Source(order));
                        operations.Add(result.Id);
                    }
                }
                order.Status = ProductionStatus.Cancelled;
                order.UpdatedAtUtc = DateTime.UtcNow;
                if (order.ActualStartUtc.HasValue) order.ActualEndUtc = order.UpdatedAtUtc;
                return new Outcome(order, null, operations);
            });

    private async Task<ProductionOrderDto> ExecuteAsync(string kind, string key, object payload, Guid actor, Guid? orderId,
        Func<ProductionOrder?, Task<Outcome>> action)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { kind, payload, actor }, JsonOptions))));
        await using var transaction = await inventoryDb.Database.BeginTransactionAsync();
        db.Database.SetDbConnection(inventoryDb.Database.GetDbConnection());
        await db.Database.UseTransactionAsync(transaction.GetDbTransaction());
        try
        {
            await LockAsync($"production:key:{key}");
            var previous = await db.Events.AsNoTracking().FirstOrDefaultAsync(x => x.IdempotencyKey == key);
            if (previous is not null)
            {
                if (previous.RequestHash != hash) throw ProductionRules.Conflict("Idempotency key was used with different operation data.");
                return JsonSerializer.Deserialize<ProductionOrderDto>(previous.ResultJson, JsonOptions)!;
            }
            ProductionOrder? order = null;
            if (orderId.HasValue)
            {
                await LockAsync($"production:order:{orderId.Value:N}");
                order = await LoadAsync(orderId.Value);
            }
            var outcome = await action(order);
            var current = outcome.Order;
            var eventRecord = new ProductionEvent { Id = Guid.NewGuid(), ProductionOrderId = current.Id, Order = current,
                Kind = kind, IdempotencyKey = key, RequestHash = hash, ActorUserId = actor,
                OccurredAtUtc = DateTime.UtcNow, OutputQuantity = outcome.OutputQuantity,
                InventoryOperationIdsJson = JsonSerializer.Serialize(outcome.InventoryOperationIds), ResultJson = "{}" };
            db.Events.Add(eventRecord);
            var result = await ToDtoAsync(current);
            eventRecord.ResultJson = JsonSerializer.Serialize(result, JsonOptions);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            { throw ProductionRules.Conflict("Order number or idempotency key already exists."); }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation })
            { throw ProductionRules.Conflict("A production constraint or referenced record changed."); }
            await transaction.CommitAsync();
            return result;
        }
        finally { await db.Database.UseTransactionAsync(null); }
    }

    private Task LockAsync(string key) =>
        inventoryDb.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");

    private async Task<ProductionOrder> LoadAsync(Guid id) =>
        await db.Orders.Include(x => x.Materials).Include(x => x.Reservations).Include(x => x.Events).AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id) ?? throw new ProductionException(404, "Production order not found.");

    private async Task<ProductionOrderDto> ToDtoAsync(ProductionOrder order)
    {
        var materials = order.Materials.OrderBy(x => x.Position)
            .Select(x => new ProductionMaterialDto(x.Position, x.ItemId, x.Sku, x.UnitId, x.UnitCode, x.QuantityPerBom)).ToList();
        var requirements = new List<ProductionRequirementDto>();
        foreach (var group in Groups(order))
        {
            var required = ProductionRules.Scaled(group.QuantityPerBom, order.PlannedQuantity, order.BomBaseQuantity);
            var page = await inventory.BalancesAsync(group.ItemId, order.SourceWarehouseId, 1, 1);
            var available = page.Items.Count == 0 ? 0 : page.Items[0].Available;
            var reservation = order.Reservations.FirstOrDefault(x => x.ItemId == group.ItemId);
            var secured = reservation is not null && order.Status is ProductionStatus.Released or ProductionStatus.InProgress or ProductionStatus.Completed;
            requirements.Add(new(group.ItemId, group.Sku, group.UnitId, group.UnitCode, required,
                available, secured || available >= required, reservation?.InventoryReservationId));
        }
        var events = order.Events.OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Id).Select(x => new ProductionEventDto(
            x.Id, x.Kind, x.IdempotencyKey, x.OccurredAtUtc, x.ActorUserId, x.OutputQuantity,
            JsonSerializer.Deserialize<List<Guid>>(x.InventoryOperationIdsJson)!)).ToList();
        return new ProductionOrderDto(order.Id, order.Number, order.ProductId, order.ProductSku, order.ProductUnitId,
            order.ProductUnitCode, order.BomId, order.BomCode, order.BomVersion, order.BomBaseQuantity,
            order.PlannedQuantity, order.ProducedQuantity, order.PlannedQuantity - order.ProducedQuantity,
            order.SourceWarehouseId, order.SourceWarehouseCode, order.TargetWarehouseId, order.TargetWarehouseCode,
            order.PlannedStartUtc, order.PlannedEndUtc, order.ActualStartUtc, order.ActualEndUtc, order.Status,
            order.Description, order.CreatedByUserId, order.CreatedAtUtc, order.UpdatedAtUtc, materials, requirements, events);
    }

    private static IEnumerable<MaterialGroup> Groups(ProductionOrder order) => order.Materials
        .GroupBy(x => (x.ItemId, x.UnitId)).OrderBy(x => x.Key.ItemId)
        .Select(x => new MaterialGroup(x.Key.ItemId, x.Key.UnitId, x.First().Sku, x.First().UnitCode,
            x.Sum(line => line.QuantityPerBom)));

    private static string Source(ProductionOrder order) => $"WO:{order.Id:N}";
    private static string DerivedKey(string key, string action, Guid itemId) =>
        "po-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{key}:{action}:{itemId:N}"))).ToLowerInvariant();

    private sealed record MaterialGroup(Guid ItemId, Guid UnitId, string Sku, string UnitCode, decimal QuantityPerBom);
    private sealed record Outcome(ProductionOrder Order, decimal? OutputQuantity, List<Guid> InventoryOperationIds);
}
