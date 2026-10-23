using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Inventory;

namespace UretimERP.Modules.Sales;

public sealed class SalesService(SalesDbContext db, InventoryDbContext inventoryDb,
    InventoryService inventory, ICatalogLookup catalog)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    { Converters = { new JsonStringEnumConverter() } };

    public async Task<SalesPage<CustomerDto>> CustomersAsync(string? search, bool? active, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        var term = search?.Trim();
        if (term?.Length > 100) throw SalesRules.Invalid("search", "Use at most 100 characters.");
        var query = db.Customers.AsNoTracking().AsQueryable();
        if (active.HasValue) query = query.Where(x => x.IsActive == active);
        if (!string.IsNullOrEmpty(term)) query = query.Where(x => EF.Functions.ILike(x.Code, $"%{term}%") || EF.Functions.ILike(x.CompanyName, $"%{term}%"));
        var total = await query.CountAsync();
        var rows = await query.OrderBy(x => x.Code).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(ToCustomerDto).ToList(), total, page, pageSize);
    }
    public async Task<CustomerDto> CustomerAsync(Guid id) => ToCustomerDto(await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id)
        ?? throw new SalesException(404, "Customer not found."));
    public async Task<CustomerDto> CreateCustomerAsync(CustomerWrite request)
    {
        var data = ValidateCustomer(request);
        var customer = new Customer { Id = Guid.NewGuid(), Code = data.Code, CompanyName = data.Name,
            ContactName = data.Contact, Email = data.Email, Phone = data.Phone, IsActive = data.Active };
        db.Customers.Add(customer);
        await SaveCustomerAsync();
        return ToCustomerDto(customer);
    }
    public async Task<CustomerDto> UpdateCustomerAsync(Guid id, CustomerWrite request)
    {
        var customer = await db.Customers.FindAsync(id) ?? throw new SalesException(404, "Customer not found.");
        var data = ValidateCustomer(request);
        customer.Code = data.Code; customer.CompanyName = data.Name; customer.ContactName = data.Contact;
        customer.Email = data.Email; customer.Phone = data.Phone; customer.IsActive = data.Active;
        await SaveCustomerAsync();
        return ToCustomerDto(customer);
    }
    private async Task SaveCustomerAsync()
    {
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { throw SalesRules.Conflict("Customer code already exists."); }
    }
    private static (string Code, string Name, string? Contact, string? Email, string? Phone, bool Active) ValidateCustomer(CustomerWrite request)
    {
        var code = SalesRules.Number(request.Code, "code");
        if (code.Length > 32) throw SalesRules.Invalid("code", "Use at most 32 characters.");
        var name = request.CompanyName?.Trim() ?? "";
        if (name.Length is < 1 or > 200) throw SalesRules.Invalid("companyName", "Enter 1–200 characters.");
        var contact = Optional(request.ContactName, "contactName", 120);
        var email = Optional(request.Email, "email", 254);
        if (email is not null && !new EmailAddressAttribute().IsValid(email)) throw SalesRules.Invalid("email", "Enter a valid email.");
        var phone = Optional(request.Phone, "phone", 50);
        return (code, name, contact, email, phone,
            request.IsActive ?? throw SalesRules.Invalid("isActive", "Choose active or inactive."));
    }
    private static string? Optional(string? value, string field, int limit)
    {
        var text = value?.Trim();
        if (text?.Length > limit) throw SalesRules.Invalid(field, $"Use at most {limit} characters.");
        return string.IsNullOrEmpty(text) ? null : text;
    }
    private static CustomerDto ToCustomerDto(Customer x) => new(x.Id, x.Code, x.CompanyName,
        x.ContactName, x.Email, x.Phone, x.IsActive);

    public async Task<SalesPage<SalesDto>> ListAsync(SalesStatus? status, Guid? customerId, string? search, int page, int pageSize)
    {
        (page, pageSize) = InventoryRules.Paging(page, pageSize);
        if (status.HasValue && !Enum.IsDefined(status.Value)) throw SalesRules.Invalid("status", "Choose a valid status.");
        var term = search?.Trim();
        if (term?.Length > 100) throw SalesRules.Invalid("search", "Use at most 100 characters.");
        var query = db.Orders.AsNoTracking().AsQueryable();
        if (status.HasValue) query = query.Where(x => x.Status == status);
        if (customerId.HasValue) query = query.Where(x => x.CustomerId == customerId);
        if (!string.IsNullOrEmpty(term)) query = query.Where(x => EF.Functions.ILike(x.Number, $"%{term}%"));
        var total = await query.CountAsync();
        var rows = await query.Include(x => x.Lines).ThenInclude(x => x.Allocations).Include(x => x.Events).AsSplitQuery()
            .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(rows.Select(ToDto).ToList(), total, page, pageSize);
    }
    public async Task<SalesDto> GetAsync(Guid id) => ToDto(await LoadAsync(id));

    public Task<SalesDto> CreateAsync(SalesWrite request, Guid actor)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var number = SalesRules.Number(request.Number);
        var currency = SalesRules.Currency(request.Currency);
        var description = InventoryRules.Text(request.Description, "description", 500);
        if (request.CustomerId is null || request.CustomerId == Guid.Empty) throw SalesRules.Invalid("customerId", "Choose a customer.");
        if (request.WarehouseId is null || request.WarehouseId == Guid.Empty) throw SalesRules.Invalid("warehouseId", "Choose a warehouse.");
        if (request.OrderDate is null) throw SalesRules.Invalid("orderDate", "Choose an order date.");
        if (request.ExpectedDate < request.OrderDate) throw SalesRules.Invalid("expectedDate", "Expected date must follow order date.");
        if (request.Lines is null || request.Lines.Count is < 1 or > 100) throw SalesRules.Invalid("lines", "Use 1–100 lines.");
        var lines = request.Lines.Select((line, index) => new ValidLine(index + 1,
            line.ItemId is { } item && item != Guid.Empty ? item : throw SalesRules.Invalid("itemId", "Choose an item."),
            SalesRules.Quantity(line.Quantity),
            line.UnitId is { } unit && unit != Guid.Empty ? unit : throw SalesRules.Invalid("unitId", "Choose a unit."),
            SalesRules.Price(line.UnitPrice))).ToList();
        if (lines.Select(x => x.ItemId).Distinct().Count() != lines.Count)
            throw SalesRules.Invalid("lines", "An item may appear only once per order.");
        return ExecuteAsync("Created", key, new { number, request.CustomerId, request.WarehouseId,
            request.OrderDate, request.ExpectedDate, currency, description, lines }, actor, null, null,
            async _ =>
            {
                var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.CustomerId);
                if (customer?.IsActive != true) throw SalesRules.Invalid("customerId", "Choose an active customer.");
                var warehouse = await catalog.WarehouseAsync(request.WarehouseId.Value);
                if (warehouse?.IsActive != true) throw SalesRules.Invalid("warehouseId", "Choose an active warehouse.");
                var orderLines = new List<SalesLine>();
                foreach (var line in lines)
                {
                    var item = await catalog.ItemAsync(line.ItemId);
                    if (item?.IsActive != true || item.Kind != ItemKind.FinishedProduct)
                        throw SalesRules.Invalid("itemId", "Choose an active finished product.");
                    if (item.BaseUnitId != line.UnitId) throw SalesRules.Invalid("unitId", "Use the item's base unit.");
                    orderLines.Add(new SalesLine { Id = Guid.NewGuid(), Position = line.Position, ItemId = item.Id,
                        Sku = item.Sku, UnitId = item.BaseUnitId, UnitCode = item.BaseUnitCode,
                        Quantity = line.Quantity, UnitPrice = line.Price, LineTotal = SalesRules.Total(line.Quantity, line.Price) });
                }
                decimal total;
                try { total = checked(orderLines.Sum(x => x.LineTotal)); }
                catch (OverflowException) { throw SalesRules.Invalid("lines", "Order total is too large."); }
                var now = DateTime.UtcNow;
                var order = new SalesOrder { Id = Guid.NewGuid(), Number = number, CustomerId = customer.Id,
                    CustomerCode = customer.Code, CustomerName = customer.CompanyName, WarehouseId = warehouse.Id,
                    WarehouseCode = warehouse.Code, OrderDate = request.OrderDate.Value, ExpectedDate = request.ExpectedDate,
                    Currency = currency, TotalAmount = total, Description = description, CreatedByUserId = actor,
                    CreatedAtUtc = now, UpdatedAtUtc = now, Lines = orderLines };
                db.Orders.Add(order);
                return new Outcome(order, []);
            });
    }

    public Task<SalesDto> ConfirmAsync(Guid id, SalesTransition request, Guid actor) =>
        ExecuteAsync("Confirmed", InventoryRules.Key(request.IdempotencyKey), new { id }, actor, id, null,
            order =>
            {
                if (order!.Status != SalesStatus.Draft) throw SalesRules.Conflict("Only a Draft order can be confirmed.");
                order.Status = SalesStatus.Confirmed;
                order.UpdatedAtUtc = DateTime.UtcNow;
                return Task.FromResult(new Outcome(order, []));
            });

    public Task<SalesDto> AllocateAsync(Guid id, SalesAllocationWrite request, Guid actor)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var quantity = SalesRules.Quantity(request.Quantity);
        if (request.LineId is null || request.LineId == Guid.Empty) throw SalesRules.Invalid("lineId", "Choose an order line.");
        return ExecuteAsync("Allocated", key, new { id, request.LineId, quantity }, actor, id, null,
            async order =>
            {
                if (order!.Status is not (SalesStatus.Confirmed or SalesStatus.PartiallyShipped))
                    throw SalesRules.Conflict("Only a Confirmed or partially shipped order can allocate stock.");
                var line = order.Lines.SingleOrDefault(x => x.Id == request.LineId)
                    ?? throw SalesRules.Invalid("lineId", "Line does not belong to this order.");
                if (quantity > line.Quantity - line.AllocatedQuantity) throw SalesRules.Conflict("Allocation exceeds open demand.");
                await inventory.LockProductionBalancesAsync([(line.ItemId, order.WarehouseId)]);
                var result = await inventory.ReserveForSalesAsync(new ReservationWrite(DerivedKey(key, line.Id),
                    line.ItemId, order.WarehouseId, quantity, line.UnitId, "Sales allocation", Source(order, line)), actor);
                db.Allocations.Add(new SalesAllocation { Id = Guid.NewGuid(), SalesLineId = line.Id, Line = line,
                    InventoryReservationId = result.Reservation!.Id, Quantity = quantity, CreatedAtUtc = DateTime.UtcNow });
                line.AllocatedQuantity += quantity;
                order.UpdatedAtUtc = DateTime.UtcNow;
                return new Outcome(order, [result.Id]);
            });
    }

    public Task<SalesDto> ShipAsync(Guid id, SalesShipmentWrite request, Guid actor)
    {
        var key = InventoryRules.Key(request.IdempotencyKey);
        var reference = SalesRules.Number(request.Reference, "reference");
        if (request.Lines is null || request.Lines.Count is < 1 or > 100) throw SalesRules.Invalid("lines", "Use 1–100 shipment lines.");
        var lines = request.Lines.Select(x => new ShipmentLine(x.LineId, SalesRules.Quantity(x.Quantity))).ToList();
        if (lines.Any(x => x.Id == Guid.Empty) || lines.Select(x => x.Id).Distinct().Count() != lines.Count)
            throw SalesRules.Invalid("lines", "Choose distinct order lines.");
        return ExecuteAsync("Shipped", key, new { id, reference, lines }, actor, id, reference,
            async order =>
            {
                if (order!.Status is not (SalesStatus.Confirmed or SalesStatus.PartiallyShipped))
                    throw SalesRules.Conflict("Only a Confirmed or partially shipped order can ship.");
                var selected = new List<(SalesLine Line, decimal Quantity)>();
                foreach (var line in lines)
                {
                    var own = order.Lines.SingleOrDefault(x => x.Id == line.Id)
                        ?? throw SalesRules.Invalid("lines", "Shipment line does not belong to this order.");
                    if (line.Quantity > own.AllocatedQuantity - own.ShippedQuantity)
                        throw SalesRules.Conflict("Shipment exceeds this order's unconsumed allocation.");
                    selected.Add((own, line.Quantity));
                }
                await inventory.LockProductionBalancesAsync(selected.Select(x => (x.Line.ItemId, order.WarehouseId)));
                var operations = new List<Guid>();
                foreach (var (line, quantity) in selected.OrderBy(x => x.Line.ItemId))
                {
                    var remaining = quantity;
                    foreach (var allocation in line.Allocations.Where(x => !x.Released && x.ConsumedQuantity < x.Quantity)
                        .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id))
                    {
                        if (remaining == 0) break;
                        var amount = Math.Min(remaining, allocation.Quantity - allocation.ConsumedQuantity);
                        var result = await inventory.ConsumeForSalesAsync(allocation.InventoryReservationId,
                            new ReservationAction(DerivedKey(key, allocation.Id), amount, "Sales shipment"),
                            actor, Source(order, line));
                        operations.Add(result.Id);
                        allocation.ConsumedQuantity += amount;
                        remaining -= amount;
                    }
                    if (remaining != 0) throw SalesRules.Conflict("Sales allocation is inconsistent.");
                    line.ShippedQuantity += quantity;
                }
                order.Status = order.Lines.All(x => x.ShippedQuantity == x.Quantity)
                    ? SalesStatus.Shipped : SalesStatus.PartiallyShipped;
                order.UpdatedAtUtc = DateTime.UtcNow;
                return new Outcome(order, operations);
            });
    }

    public Task<SalesDto> CancelAsync(Guid id, SalesTransition request, Guid actor) =>
        ExecuteAsync("Cancelled", InventoryRules.Key(request.IdempotencyKey), new { id }, actor, id, null,
            async order =>
            {
                if (order!.Status is not (SalesStatus.Draft or SalesStatus.Confirmed) || order.Lines.Any(x => x.ShippedQuantity != 0))
                    throw SalesRules.Conflict("An order with shipments cannot be cancelled in M6.");
                await inventory.LockProductionBalancesAsync(order.Lines.Select(x => (x.ItemId, order.WarehouseId)));
                var operations = new List<Guid>();
                foreach (var line in order.Lines.OrderBy(x => x.ItemId))
                foreach (var allocation in line.Allocations.Where(x => !x.Released))
                {
                    var result = await inventory.ReleaseForSalesAsync(allocation.InventoryReservationId,
                        new ReservationAction(DerivedKey(request.IdempotencyKey!, allocation.Id), null,
                            "Sales order cancellation"), actor, Source(order, line));
                    operations.Add(result.Id);
                    allocation.Released = true;
                    line.AllocatedQuantity -= allocation.Quantity - allocation.ConsumedQuantity;
                }
                order.Status = SalesStatus.Cancelled;
                order.UpdatedAtUtc = DateTime.UtcNow;
                return new Outcome(order, operations);
            });

    private async Task<SalesDto> ExecuteAsync(string kind, string key, object payload, Guid actor, Guid? orderId,
        string? shipmentReference, Func<SalesOrder?, Task<Outcome>> action)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { kind, payload, actor }, JsonOptions))));
        await using var transaction = await inventoryDb.Database.BeginTransactionAsync();
        db.Database.SetDbConnection(inventoryDb.Database.GetDbConnection());
        await db.Database.UseTransactionAsync(transaction.GetDbTransaction());
        try
        {
            await LockAsync($"sales:key:{key}");
            var previous = await db.Events.AsNoTracking().FirstOrDefaultAsync(x => x.IdempotencyKey == key);
            if (previous is not null)
            {
                if (previous.RequestHash != hash) throw SalesRules.Conflict("Idempotency key was used with different data.");
                return JsonSerializer.Deserialize<SalesDto>(previous.ResultJson, JsonOptions)!;
            }
            SalesOrder? order = null;
            if (orderId.HasValue)
            {
                await LockAsync($"sales:order:{orderId.Value:N}");
                order = await LoadAsync(orderId.Value);
            }
            if (shipmentReference is not null && await db.Events.AnyAsync(x => x.ShipmentReference == shipmentReference))
                throw SalesRules.Conflict("Shipment reference already exists.");
            var outcome = await action(order);
            var current = outcome.Order;
            var evt = new SalesEvent { Id = Guid.NewGuid(), SalesOrderId = current.Id, Order = current,
                Kind = kind, IdempotencyKey = key, RequestHash = hash, ShipmentReference = shipmentReference,
                InventoryOperationIdsJson = JsonSerializer.Serialize(outcome.InventoryOperationIds), ActorUserId = actor,
                OccurredAtUtc = DateTime.UtcNow };
            db.Events.Add(evt);
            var result = ToDto(current);
            evt.ResultJson = JsonSerializer.Serialize(result, JsonOptions);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            { throw SalesRules.Conflict("Order number, shipment reference or idempotency key already exists."); }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation })
            { throw SalesRules.Conflict("A sales constraint or referenced record changed."); }
            await transaction.CommitAsync();
            return result;
        }
        finally { await db.Database.UseTransactionAsync(null); }
    }
    private Task LockAsync(string key) => inventoryDb.Database.ExecuteSqlInterpolatedAsync(
        $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
    private async Task<SalesOrder> LoadAsync(Guid id) => await db.Orders.Include(x => x.Lines)
        .ThenInclude(x => x.Allocations).Include(x => x.Events).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id)
        ?? throw new SalesException(404, "Sales order not found.");
    private static SalesDto ToDto(SalesOrder order) => new(order.Id, order.Number, order.CustomerId,
        order.CustomerCode, order.CustomerName, order.OrderDate, order.ExpectedDate, order.WarehouseId,
        order.WarehouseCode, order.Currency, order.TotalAmount, order.Status, order.Description,
        order.CreatedByUserId, order.CreatedAtUtc, order.UpdatedAtUtc,
        order.Lines.OrderBy(x => x.Position).Select(x => new SalesLineDto(x.Id, x.Position, x.ItemId,
            x.Sku, x.UnitId, x.UnitCode, x.Quantity, x.AllocatedQuantity, x.ShippedQuantity,
            x.Quantity - x.AllocatedQuantity, x.Quantity - x.ShippedQuantity, x.UnitPrice, x.LineTotal,
            x.Allocations.OrderBy(a => a.CreatedAtUtc).Select(a => new SalesAllocationDto(a.Id,
                a.InventoryReservationId, a.Quantity, a.ConsumedQuantity, a.Released)).ToList())).ToList(),
        order.Events.OrderBy(x => x.OccurredAtUtc).ThenBy(x => x.Id).Select(x => new SalesEventDto(x.Id,
            x.Kind, x.OccurredAtUtc, x.ActorUserId, x.ShipmentReference,
            JsonSerializer.Deserialize<List<Guid>>(x.InventoryOperationIdsJson)!)).ToList());
    private static string Source(SalesOrder order, SalesLine line) => $"SO:{order.Id:N}:{line.Id:N}";
    private static string DerivedKey(string key, Guid id) => "sales-" + Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes($"{key}:{id:N}"))).ToLowerInvariant();
    private sealed record ValidLine(int Position, Guid ItemId, decimal Quantity, Guid UnitId, decimal Price);
    private sealed record ShipmentLine(Guid Id, decimal Quantity);
    private sealed record Outcome(SalesOrder Order, List<Guid> InventoryOperationIds);
}
