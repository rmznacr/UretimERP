using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using UretimERP.Modules.Catalog;

namespace UretimERP.Modules.Inventory;

public sealed class InventoryService(InventoryDbContext db, ICatalogLookup catalog)
{
    private static bool IsOrderSource(string? source) => source?.StartsWith("WO:", StringComparison.Ordinal) == true
        || source?.StartsWith("PO:", StringComparison.Ordinal) == true
        || source?.StartsWith("SO:", StringComparison.Ordinal) == true;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<InventoryPage<BalanceDto>> BalancesAsync(Guid? itemId, Guid? warehouseId, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        var query = db.Balances.AsNoTracking().AsQueryable();
        if (itemId.HasValue) query = query.Where(x => x.ItemId == itemId);
        if (warehouseId.HasValue) query = query.Where(x => x.WarehouseId == warehouseId);
        var total = await query.CountAsync();
        var rows = await query.OrderBy(x => x.ItemId).ThenBy(x => x.WarehouseId).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var result = new List<BalanceDto>();
        foreach (var row in rows) result.Add(await BalanceDtoAsync(row));
        return new(result, total, page, pageSize);
    }

    public async Task<InventoryPage<EntryDto>> EntriesAsync(Guid? itemId, Guid? warehouseId, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        var query = db.Entries.AsNoTracking().Include(x => x.Operation).AsQueryable();
        if (itemId.HasValue) query = query.Where(x => x.ItemId == itemId);
        if (warehouseId.HasValue) query = query.Where(x => x.WarehouseId == warehouseId);
        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(x => x.OccurredAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var result = new List<EntryDto>();
        foreach (var row in rows) result.Add(await EntryDtoAsync(row));
        return new(result, total, page, pageSize);
    }

    public async Task<InventoryPage<ReservationDto>> ReservationsAsync(Guid? itemId, Guid? warehouseId, ReservationStatus? status, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        if (status.HasValue && !Enum.IsDefined(status.Value)) throw InventoryRules.Invalid("status", "Choose a valid reservation status.");
        var query = db.Reservations.AsNoTracking().AsQueryable();
        if (itemId.HasValue) query = query.Where(x => x.ItemId == itemId);
        if (warehouseId.HasValue) query = query.Where(x => x.WarehouseId == warehouseId);
        if (status.HasValue) query = query.Where(x => x.Status == status);
        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var result = new List<ReservationDto>();
        foreach (var row in rows) result.Add(await ReservationDtoAsync(row));
        return new(result, total, page, pageSize);
    }

    public async Task<ReservationDto> ReservationAsync(Guid id) => await ReservationDtoAsync(
        await db.Reservations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
        ?? throw new InventoryException(404, "Reservation not found."));

    public async Task<OperationDto> OperationAsync(Guid id)
    {
        var operation = await db.Operations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new InventoryException(404, "Operation not found.");
        return JsonSerializer.Deserialize<OperationDto>(operation.ResultJson, JsonOptions)!;
    }

    // A coordinating application service may pre-lock every affected balance in one order
    // before composing several inventory postings in its shared PostgreSQL transaction.
    public async Task LockProductionBalancesAsync(IEnumerable<(Guid ItemId, Guid WarehouseId)> keys)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("A shared transaction is required.");
        await LockBalancesAsync(keys);
    }

    public Task<OperationDto> PostStockAsync(MovementKind kind, StockWrite request, Guid actor) =>
        PostStockCoreAsync(kind, request, actor, null);

    public Task<OperationDto> PostProductionReceiptAsync(StockWrite request, Guid actor) =>
        PostStockCoreAsync(MovementKind.Receipt, request, actor, "WO:");

    public Task<OperationDto> PostProcurementReceiptAsync(StockWrite request, Guid actor) =>
        PostStockCoreAsync(MovementKind.Receipt, request, actor, "PO:");

    private Task<OperationDto> PostStockCoreAsync(MovementKind kind, StockWrite request, Guid actor, string? ownerPrefix)
    {
        if (kind is not (MovementKind.OpeningBalance or MovementKind.Receipt or MovementKind.Issue or MovementKind.Adjustment))
            throw InventoryRules.Invalid("kind", "Unsupported movement kind.");
        var key = InventoryRules.Key(request.IdempotencyKey);
        var amount = kind == MovementKind.Adjustment ? InventoryRules.Signed(request.Quantity) : InventoryRules.Positive(request.Quantity);
        var reason = InventoryRules.Text(request.Reason, "reason", 500, kind == MovementKind.Adjustment);
        var source = InventoryRules.Text(request.SourceReference, "sourceReference", 100);
        if (ownerPrefix is null ? IsOrderSource(source) : source?.StartsWith(ownerPrefix, StringComparison.Ordinal) != true)
            throw InventoryRules.Invalid("sourceReference", "Order references are managed by their order.");
        return ExecuteAsync(kind.ToString(), key, new { kind, request.ItemId, request.WarehouseId, amount, request.UnitId, reason, source }, actor,
            async operation =>
            {
                var item = await ValidateItemAsync(request.ItemId, request.UnitId);
                var warehouse = await ValidateWarehouseAsync(request.WarehouseId);
                await LockBalancesAsync([(item.Id, warehouse.Id)]);
                var balance = await GetBalanceAsync(item.Id, warehouse.Id);
                if (kind == MovementKind.OpeningBalance && await db.Entries.AnyAsync(x => x.ItemId == item.Id && x.WarehouseId == warehouse.Id))
                    throw InventoryRules.Conflict("Opening balance already exists for this item and warehouse.");
                var delta = kind == MovementKind.Issue ? -amount : amount;
                InventoryRules.Apply(balance, delta, 0);
                operation.Entries.Add(NewEntry(operation, 1, item.Id, warehouse.Id, item.BaseUnitId, kind, delta, actor, reason, source));
                return await ResultAsync(operation, [balance], null);
            });
    }

    public Task<OperationDto> TransferAsync(TransferWrite request, Guid actor)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var amount = InventoryRules.Positive(request.Quantity);
        var reason = InventoryRules.Text(request.Reason, "reason", 500);
        var source = InventoryRules.Text(request.SourceReference, "sourceReference", 100);
        if (request.SourceWarehouseId == request.TargetWarehouseId) throw InventoryRules.Invalid("targetWarehouseId", "Choose a different target warehouse.");
        return ExecuteAsync("Transfer", key, new { request.ItemId, request.SourceWarehouseId, request.TargetWarehouseId, amount, request.UnitId, reason, source }, actor,
            async operation =>
            {
                var item = await ValidateItemAsync(request.ItemId, request.UnitId);
                var from = await ValidateWarehouseAsync(request.SourceWarehouseId);
                var to = await ValidateWarehouseAsync(request.TargetWarehouseId);
                await LockBalancesAsync([(item.Id, from.Id), (item.Id, to.Id)]);
                var sourceBalance = await GetBalanceAsync(item.Id, from.Id);
                var targetBalance = await GetBalanceAsync(item.Id, to.Id);
                InventoryRules.Apply(sourceBalance, -amount, 0);
                InventoryRules.Apply(targetBalance, amount, 0);
                operation.Entries.Add(NewEntry(operation, 1, item.Id, from.Id, item.BaseUnitId, MovementKind.TransferOut, -amount, actor, reason, source));
                operation.Entries.Add(NewEntry(operation, 2, item.Id, to.Id, item.BaseUnitId, MovementKind.TransferIn, amount, actor, reason, source));
                return await ResultAsync(operation, [sourceBalance, targetBalance], null);
            });
    }

    public Task<OperationDto> ReserveAsync(ReservationWrite request, Guid actor) => ReserveCoreAsync(request, actor, null);

    public Task<OperationDto> ReserveForProductionAsync(ReservationWrite request, Guid actor) => ReserveCoreAsync(request, actor, "WO:");

    public Task<OperationDto> ReserveForSalesAsync(ReservationWrite request, Guid actor) => ReserveCoreAsync(request, actor, "SO:");

    private Task<OperationDto> ReserveCoreAsync(ReservationWrite request, Guid actor, string? ownerPrefix)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var amount = InventoryRules.Positive(request.Quantity);
        var reason = InventoryRules.Text(request.Reason, "reason", 500);
        var source = InventoryRules.Text(request.SourceReference, "sourceReference", 100);
        if (ownerPrefix is null ? IsOrderSource(source) : source?.StartsWith(ownerPrefix, StringComparison.Ordinal) != true)
            throw InventoryRules.Invalid("sourceReference", "Order references are managed by their order.");
        return ExecuteAsync("Reserve", key, new { request.ItemId, request.WarehouseId, amount, request.UnitId, reason, source }, actor,
            async operation =>
            {
                var item = await ValidateItemAsync(request.ItemId, request.UnitId);
                var warehouse = await ValidateWarehouseAsync(request.WarehouseId);
                await LockBalancesAsync([(item.Id, warehouse.Id)]);
                var balance = await GetBalanceAsync(item.Id, warehouse.Id);
                InventoryRules.Apply(balance, 0, amount);
                var reservation = new StockReservation { Id = Guid.NewGuid(), ItemId = item.Id, WarehouseId = warehouse.Id,
                    UnitId = item.BaseUnitId, Quantity = amount, Remaining = amount, Status = ReservationStatus.Active,
                    ActorUserId = actor, SourceReference = source, CreatedAtUtc = operation.OccurredAtUtc, UpdatedAtUtc = operation.OccurredAtUtc };
                db.Reservations.Add(reservation);
                operation.ReservationId = reservation.Id;
                reservation.Events.Add(NewEvent(reservation, operation, "Created", amount, actor, reason));
                return await ResultAsync(operation, [balance], reservation);
            });
    }

    public Task<OperationDto> ReleaseReservationAsync(Guid id, ReservationAction request, Guid actor) =>
        ReleaseCoreAsync(id, request, actor, null);

    public Task<OperationDto> ReleaseForProductionAsync(Guid id, ReservationAction request, Guid actor, string sourceReference) =>
        ReleaseCoreAsync(id, request, actor, sourceReference);

    public Task<OperationDto> ReleaseForSalesAsync(Guid id, ReservationAction request, Guid actor, string sourceReference) =>
        ReleaseCoreAsync(id, request, actor, sourceReference);

    private Task<OperationDto> ReleaseCoreAsync(Guid id, ReservationAction request, Guid actor, string? expectedSource)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        if (request.Quantity is not null) throw InventoryRules.Invalid("quantity", "Release always applies to the full remaining quantity; omit quantity.");
        var reason = InventoryRules.Text(request.Reason, "reason", 500, true);
        return ExecuteAsync("ReleaseReservation", key, new { id, reason }, actor, async operation =>
        {
            var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new InventoryException(404, "Reservation not found.");
            RequireReservationOwner(reservation, expectedSource);
            await LockBalancesAsync([(reservation.ItemId, reservation.WarehouseId)]);
            reservation = await db.Reservations.FirstAsync(x => x.Id == id);
            if (reservation.Status != ReservationStatus.Active) throw InventoryRules.Conflict("Only an active reservation can be released.");
            var amount = reservation.Remaining;
            var balance = await GetBalanceAsync(reservation.ItemId, reservation.WarehouseId);
            InventoryRules.Apply(balance, 0, -amount);
            reservation.Remaining = 0;
            reservation.Status = ReservationStatus.Released;
            reservation.UpdatedAtUtc = operation.OccurredAtUtc;
            operation.ReservationId = id;
            db.ReservationEvents.Add(NewEvent(reservation, operation, "Released", -amount, actor, reason));
            return await ResultAsync(operation, [balance], reservation);
        });
    }

    public Task<OperationDto> ConsumeReservationAsync(Guid id, ReservationAction request, Guid actor) =>
        ConsumeCoreAsync(id, request, actor, null);

    public Task<OperationDto> ConsumeForProductionAsync(Guid id, ReservationAction request, Guid actor, string sourceReference) =>
        ConsumeCoreAsync(id, request, actor, sourceReference);

    public Task<OperationDto> ConsumeForSalesAsync(Guid id, ReservationAction request, Guid actor, string sourceReference) =>
        ConsumeCoreAsync(id, request, actor, sourceReference);

    private Task<OperationDto> ConsumeCoreAsync(Guid id, ReservationAction request, Guid actor, string? expectedSource)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var amount = InventoryRules.Positive(request.Quantity);
        var reason = InventoryRules.Text(request.Reason, "reason", 500);
        return ExecuteAsync("ConsumeReservation", key, new { id, amount, reason }, actor, async operation =>
        {
            var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new InventoryException(404, "Reservation not found.");
            RequireReservationOwner(reservation, expectedSource);
            await LockBalancesAsync([(reservation.ItemId, reservation.WarehouseId)]);
            reservation = await db.Reservations.FirstAsync(x => x.Id == id);
            if (reservation.Status != ReservationStatus.Active || amount > reservation.Remaining)
                throw InventoryRules.Conflict("Reservation has insufficient remaining quantity.");
            var balance = await GetBalanceAsync(reservation.ItemId, reservation.WarehouseId);
            InventoryRules.Apply(balance, -amount, -amount);
            reservation.Remaining -= amount;
            if (reservation.Remaining == 0) reservation.Status = ReservationStatus.Consumed;
            reservation.UpdatedAtUtc = operation.OccurredAtUtc;
            operation.ReservationId = id;
            operation.Entries.Add(NewEntry(operation, 1, reservation.ItemId, reservation.WarehouseId, reservation.UnitId,
                MovementKind.ReservationConsume, -amount, actor, reason, reservation.SourceReference));
            db.ReservationEvents.Add(NewEvent(reservation, operation, "Consumed", -amount, actor, reason));
            return await ResultAsync(operation, [balance], reservation);
        });
    }

    private static void RequireReservationOwner(StockReservation reservation, string? expectedSource)
    {
        if (expectedSource is null && IsOrderSource(reservation.SourceReference))
            throw InventoryRules.Conflict("Order reservations are managed by their order.");
        if (expectedSource is not null && reservation.SourceReference != expectedSource)
            throw InventoryRules.Conflict("Reservation does not belong to this production order.");
    }

    public Task<OperationDto> ReverseAsync(Guid targetId, ReversalWrite request, Guid actor)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var reason = InventoryRules.Text(request.Reason, "reason", 500, true)!;
        return ExecuteAsync("Reversal", key, new { targetId, reason }, actor, async operation =>
        {
            var target = await db.Operations.AsNoTracking().Include(x => x.Entries).FirstOrDefaultAsync(x => x.Id == targetId)
                ?? throw new InventoryException(404, "Operation not found.");
            if (target.Entries.Any(x => IsOrderSource(x.SourceReference)))
                throw InventoryRules.Conflict("Order stock movements are managed by their order.");
            if (target.Kind is "Reversal" or "Reserve" or "ReleaseReservation")
                throw InventoryRules.Conflict("This operation has no reversible stock movement.");
            await LockBalancesAsync(target.Entries.Select(x => (x.ItemId, x.WarehouseId)));
            if (await db.Operations.AnyAsync(x => x.ReversesOperationId == targetId))
                throw InventoryRules.Conflict("Operation was already reversed.");
            StockReservation? reservation = null;
            if (target.Kind == "ConsumeReservation")
            {
                reservation = await db.Reservations.FirstAsync(x => x.Id == target.ReservationId);
                if (reservation.Status == ReservationStatus.Released)
                    throw InventoryRules.Conflict("A released reservation cannot be reinstated by reversal.");
            }
            var balances = new List<StockBalance>();
            foreach (var entry in target.Entries.OrderBy(x => x.Sequence))
            {
                var balance = await GetBalanceAsync(entry.ItemId, entry.WarehouseId);
                var reversed = -entry.QuantityDelta;
                InventoryRules.Apply(balance, reversed, target.Kind == "ConsumeReservation" ? reversed : 0);
                balances.Add(balance);
                operation.Entries.Add(NewEntry(operation, entry.Sequence, entry.ItemId, entry.WarehouseId, entry.UnitId,
                    MovementKind.Reversal, reversed, actor, reason, entry.SourceReference, entry.Id));
            }
            if (reservation is not null)
            {
                var restored = -target.Entries.Single().QuantityDelta;
                reservation.Remaining += restored;
                reservation.Status = ReservationStatus.Active;
                reservation.UpdatedAtUtc = operation.OccurredAtUtc;
                operation.ReservationId = reservation.Id;
                db.ReservationEvents.Add(NewEvent(reservation, operation, "Reinstated", restored, actor, reason));
            }
            operation.ReversesOperationId = targetId;
            return await ResultAsync(operation, balances, reservation);
        });
    }

    private async Task<OperationDto> ExecuteAsync(string kind, string key, object payload, Guid actor,
        Func<InventoryOperation, Task<OperationDto>> execute)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { kind, payload, actor }, JsonOptions))));
        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync() : null;
        await LockAsync($"inventory:idempotency:{key}");
        var previous = await db.Operations.AsNoTracking().FirstOrDefaultAsync(x => x.IdempotencyKey == key);
        if (previous is not null)
        {
            if (previous.RequestHash != hash) throw InventoryRules.Conflict("Idempotency key was used with different operation data.");
            return JsonSerializer.Deserialize<OperationDto>(previous.ResultJson, JsonOptions)!;
        }
        var operation = new InventoryOperation { Id = Guid.NewGuid(), IdempotencyKey = key, RequestHash = hash,
            Kind = kind, ActorUserId = actor, OccurredAtUtc = DateTime.UtcNow };
        db.Operations.Add(operation);
        var result = await execute(operation);
        operation.ResultJson = JsonSerializer.Serialize(result, JsonOptions);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { throw InventoryRules.Conflict("Idempotency key or reversal was already used."); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation })
        { throw InventoryRules.Conflict("Inventory constraint or referenced record changed."); }
        if (transaction is not null) await transaction.CommitAsync();
        return result;
    }

    private async Task LockBalancesAsync(IEnumerable<(Guid ItemId, Guid WarehouseId)> keys)
    {
        foreach (var key in keys.Distinct().OrderBy(x => x.ItemId).ThenBy(x => x.WarehouseId))
            await LockAsync($"inventory:balance:{key.ItemId:N}:{key.WarehouseId:N}");
    }

    private async Task LockAsync(string key) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");

    private async Task<StockBalance> GetBalanceAsync(Guid itemId, Guid warehouseId)
    {
        var balance = await db.Balances.FindAsync(itemId, warehouseId);
        if (balance is not null) return balance;
        balance = new StockBalance { ItemId = itemId, WarehouseId = warehouseId, UpdatedAtUtc = DateTime.UtcNow };
        db.Balances.Add(balance);
        return balance;
    }

    private async Task<CatalogItemInfo> ValidateItemAsync(Guid? itemId, Guid? unitId)
    {
        if (itemId is null || itemId == Guid.Empty) throw InventoryRules.Invalid("itemId", "Choose an item.");
        var item = await catalog.ItemAsync(itemId.Value);
        if (item is null || !item.IsActive) throw InventoryRules.Invalid("itemId", "Choose an active item.");
        if (unitId != item.BaseUnitId || (await catalog.UnitAsync(item.BaseUnitId))?.IsActive != true)
            throw InventoryRules.Invalid("unitId", "Use the item's active base unit; conversion is not supported.");
        return item;
    }

    private async Task<CatalogWarehouseInfo> ValidateWarehouseAsync(Guid? id)
    {
        if (id is null || id == Guid.Empty) throw InventoryRules.Invalid("warehouseId", "Choose a warehouse.");
        var warehouse = await catalog.WarehouseAsync(id.Value);
        if (warehouse is null || !warehouse.IsActive) throw InventoryRules.Invalid("warehouseId", "Choose an active warehouse.");
        return warehouse;
    }

    private static StockEntry NewEntry(InventoryOperation operation, int sequence, Guid itemId, Guid warehouseId,
        Guid unitId, MovementKind kind, decimal delta, Guid actor, string? reason, string? source, Guid? reverses = null) =>
        new() { Id = Guid.NewGuid(), OperationId = operation.Id, Operation = operation, Sequence = sequence,
            ItemId = itemId, WarehouseId = warehouseId, UnitId = unitId, Kind = kind, QuantityDelta = delta,
            ActorUserId = actor, OccurredAtUtc = operation.OccurredAtUtc, Reason = reason, SourceReference = source,
            ReversesEntryId = reverses };

    private static ReservationEvent NewEvent(StockReservation reservation, InventoryOperation operation,
        string kind, decimal delta, Guid actor, string? reason) => new()
    {
        Id = Guid.NewGuid(), ReservationId = reservation.Id, Reservation = reservation, OperationId = operation.Id,
        Kind = kind, QuantityDelta = delta, OccurredAtUtc = operation.OccurredAtUtc, ActorUserId = actor, Reason = reason
    };

    private async Task<OperationDto> ResultAsync(InventoryOperation operation, IEnumerable<StockBalance> balances, StockReservation? reservation)
    {
        var entries = new List<EntryDto>();
        foreach (var entry in operation.Entries.OrderBy(x => x.Sequence)) entries.Add(await EntryDtoAsync(entry));
        var balanceDtos = new List<BalanceDto>();
        foreach (var balance in balances.DistinctBy(x => (x.ItemId, x.WarehouseId))) balanceDtos.Add(await BalanceDtoAsync(balance));
        return new OperationDto(operation.Id, operation.IdempotencyKey, operation.Kind, operation.OccurredAtUtc,
            operation.ActorUserId, operation.ReversesOperationId, entries, balanceDtos,
            reservation is null ? null : await ReservationDtoAsync(reservation));
    }

    private async Task<BalanceDto> BalanceDtoAsync(StockBalance balance)
    {
        var item = await catalog.ItemAsync(balance.ItemId) ?? throw InventoryRules.Conflict("Referenced item is unavailable.");
        var warehouse = await catalog.WarehouseAsync(balance.WarehouseId) ?? throw InventoryRules.Conflict("Referenced warehouse is unavailable.");
        return new BalanceDto(item.Id, item.Sku, warehouse.Id, warehouse.Code, item.BaseUnitId, item.BaseUnitCode,
            balance.OnHand, balance.Reserved, balance.OnHand - balance.Reserved);
    }

    private async Task<EntryDto> EntryDtoAsync(StockEntry entry)
    {
        var item = await catalog.ItemAsync(entry.ItemId) ?? throw InventoryRules.Conflict("Referenced item is unavailable.");
        var warehouse = await catalog.WarehouseAsync(entry.WarehouseId) ?? throw InventoryRules.Conflict("Referenced warehouse is unavailable.");
        var unit = await catalog.UnitAsync(entry.UnitId) ?? throw InventoryRules.Conflict("Referenced unit is unavailable.");
        return new EntryDto(entry.Id, entry.OperationId, entry.Operation.IdempotencyKey, entry.Sequence,
            item.Id, item.Sku, warehouse.Id, warehouse.Code, unit.Id, unit.Code, entry.Kind, entry.QuantityDelta,
            entry.OccurredAtUtc, entry.ActorUserId, entry.Reason, entry.SourceReference, entry.ReversesEntryId);
    }

    private async Task<ReservationDto> ReservationDtoAsync(StockReservation reservation)
    {
        var item = await catalog.ItemAsync(reservation.ItemId) ?? throw InventoryRules.Conflict("Referenced item is unavailable.");
        var warehouse = await catalog.WarehouseAsync(reservation.WarehouseId) ?? throw InventoryRules.Conflict("Referenced warehouse is unavailable.");
        var unit = await catalog.UnitAsync(reservation.UnitId) ?? throw InventoryRules.Conflict("Referenced unit is unavailable.");
        return new ReservationDto(reservation.Id, item.Id, item.Sku, warehouse.Id, warehouse.Code, unit.Id, unit.Code,
            reservation.Quantity, reservation.Remaining, reservation.Status, reservation.ActorUserId,
            reservation.SourceReference, reservation.CreatedAtUtc, reservation.UpdatedAtUtc);
    }
}
