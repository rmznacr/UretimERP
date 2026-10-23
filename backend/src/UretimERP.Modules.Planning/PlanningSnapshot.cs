using Microsoft.EntityFrameworkCore;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Inventory;
using UretimERP.Modules.Manufacturing;
using UretimERP.Modules.ProductionOrders;
using UretimERP.Modules.Procurement;
using UretimERP.Modules.Sales;

namespace UretimERP.Modules.Planning;

public sealed record PlanItem(Guid Id, string Sku, ItemKind Kind, Guid UnitId, string UnitCode, bool Active);
public sealed record PlanWarehouse(Guid Id, string Code, bool Active);
public sealed record PlanSupplier(Guid ItemId, Guid SupplierId, string SupplierCode);
public sealed record PlanBom(Guid Id, Guid ProductId, string Code, int Version, decimal BaseQuantity,
    Guid UnitId, BomStatus Status, bool IsDefault);
public sealed record PlanBomLine(Guid BomId, int Position, Guid ItemId, decimal Quantity, Guid UnitId, Guid? ChildBomId);
public sealed record PlanBalance(Guid ItemId, Guid WarehouseId, decimal OnHand, decimal Reserved);
public sealed record PlanReservation(Guid Id, Guid ItemId, Guid WarehouseId, decimal Remaining,
    ReservationStatus Status, string? SourceReference);
public sealed record PlanSalesLine(Guid OrderId, string OrderNumber, Guid LineId, Guid ItemId, Guid UnitId,
    Guid WarehouseId, DateOnly? DueDate, decimal Quantity, decimal Allocated, decimal Shipped,
    SalesStatus Status);
public sealed record PlanSalesAllocation(Guid LineId, Guid InventoryReservationId, decimal Quantity,
    decimal Consumed, bool Released);
public sealed record PlanPurchaseLine(Guid OrderId, string OrderNumber, Guid LineId, Guid ItemId, Guid UnitId,
    Guid WarehouseId, DateOnly? ExpectedDate, decimal Quantity, decimal Received, PurchaseStatus Status);
public sealed record PlanProduction(Guid Id, string Number, Guid ItemId, Guid UnitId, Guid SourceWarehouseId,
    Guid TargetWarehouseId, Guid BomId, decimal BomBaseQuantity, decimal Planned, decimal Produced,
    DateOnly? StartDate, DateOnly? EndDate, ProductionStatus Status);
public sealed record PlanProductionMaterial(Guid OrderId, Guid ItemId, Guid UnitId, decimal QuantityPerBom);
public sealed record PlanProductionReservation(Guid OrderId, Guid ItemId, Guid InventoryReservationId);
public sealed record PlanPolicy(Guid ItemId, int? PurchaseLeadDays, int? ProductionLeadDays, Guid? PreferredSupplierId);

public sealed record PlanningSnapshot(IReadOnlyList<PlanItem> Items, IReadOnlyList<PlanWarehouse> Warehouses,
    IReadOnlyList<PlanSupplier> Suppliers, IReadOnlyList<PlanBom> Boms, IReadOnlyList<PlanBomLine> BomLines,
    IReadOnlyList<PlanBalance> Balances, IReadOnlyList<PlanReservation> Reservations,
    IReadOnlyList<PlanSalesLine> SalesLines, IReadOnlyList<PlanSalesAllocation> SalesAllocations,
    IReadOnlyList<PlanPurchaseLine> PurchaseLines, IReadOnlyList<PlanProduction> ProductionOrders,
    IReadOnlyList<PlanProductionMaterial> ProductionMaterials,
    IReadOnlyList<PlanProductionReservation> ProductionReservations, IReadOnlyList<PlanPolicy> Policies);

public sealed class PlanningSnapshotReader(CatalogDbContext catalog, BomDbContext boms,
    InventoryDbContext inventory, SalesDbContext sales, ProcurementDbContext procurement,
    ProductionOrderDbContext production, PlanningDbContext planning)
{
    public async Task<PlanningSnapshot> ReadAsync()
    {
        var items = (await catalog.Items.AsNoTracking().Include(x => x.BaseUnit).ToListAsync())
            .OrderBy(x => x.Id).Select(x => new PlanItem(x.Id, x.Sku, x.Kind, x.BaseUnitId, x.BaseUnit.Code, x.IsActive)).ToArray();
        var warehouses = (await catalog.Warehouses.AsNoTracking().ToListAsync())
            .OrderBy(x => x.Id).Select(x => new PlanWarehouse(x.Id, x.Code, x.IsActive)).ToArray();
        var supplierRows = await catalog.ItemSuppliers.AsNoTracking().Include(x => x.Supplier).ToListAsync();
        var suppliers = supplierRows.Where(x => x.Supplier.IsActive).OrderBy(x => x.ItemId).ThenBy(x => x.Supplier.Code)
            .Select(x => new PlanSupplier(x.ItemId, x.SupplierId, x.Supplier.Code)).ToArray();
        var bomRows = await boms.Boms.AsNoTracking().Include(x => x.Lines).ToListAsync();
        var bomData = bomRows.OrderBy(x => x.Id).Select(x => new PlanBom(x.Id, x.ProductId, x.Code,
            x.Version, x.BaseQuantity, x.BaseUnitId, x.Status, x.IsDefault)).ToArray();
        var bomLines = bomRows.SelectMany(x => x.Lines).OrderBy(x => x.BomId).ThenBy(x => x.Position)
            .Select(x => new PlanBomLine(x.BomId, x.Position, x.ComponentItemId, x.Quantity, x.UnitId, x.ChildBomId)).ToArray();
        var balances = (await inventory.Balances.AsNoTracking().ToListAsync()).OrderBy(x => x.ItemId).ThenBy(x => x.WarehouseId)
            .Select(x => new PlanBalance(x.ItemId, x.WarehouseId, x.OnHand, x.Reserved)).ToArray();
        var reservations = (await inventory.Reservations.AsNoTracking().ToListAsync()).OrderBy(x => x.Id)
            .Select(x => new PlanReservation(x.Id, x.ItemId, x.WarehouseId, x.Remaining, x.Status, x.SourceReference)).ToArray();
        var salesRows = await sales.Orders.AsNoTracking().Where(x => x.Status == SalesStatus.Confirmed || x.Status == SalesStatus.PartiallyShipped)
            .Include(x => x.Lines).ThenInclude(x => x.Allocations).AsSplitQuery().ToListAsync();
        var salesLines = salesRows.SelectMany(x => x.Lines.Select(line => new PlanSalesLine(x.Id, x.Number, line.Id,
            line.ItemId, line.UnitId, x.WarehouseId, x.ExpectedDate, line.Quantity, line.AllocatedQuantity,
            line.ShippedQuantity, x.Status))).OrderBy(x => x.OrderId).ThenBy(x => x.LineId).ToArray();
        var allocations = salesRows.SelectMany(x => x.Lines).SelectMany(x => x.Allocations)
            .OrderBy(x => x.Id).Select(x => new PlanSalesAllocation(x.SalesLineId, x.InventoryReservationId,
                x.Quantity, x.ConsumedQuantity, x.Released)).ToArray();
        var purchaseRows = await procurement.Orders.AsNoTracking()
            .Where(x => x.Status == PurchaseStatus.Confirmed || x.Status == PurchaseStatus.PartiallyReceived)
            .Include(x => x.Lines).AsSplitQuery().ToListAsync();
        var purchaseLines = purchaseRows.SelectMany(x => x.Lines.Select(line => new PlanPurchaseLine(x.Id,
            x.Number, line.Id, line.ItemId, line.UnitId, x.WarehouseId, x.ExpectedDate, line.Quantity,
            line.ReceivedQuantity, x.Status))).OrderBy(x => x.OrderId).ThenBy(x => x.LineId).ToArray();
        var productionRows = await production.Orders.AsNoTracking()
            .Where(x => x.Status == ProductionStatus.Released || x.Status == ProductionStatus.InProgress)
            .Include(x => x.Materials).Include(x => x.Reservations).AsSplitQuery().ToListAsync();
        var productionOrders = productionRows.OrderBy(x => x.Id).Select(x => new PlanProduction(x.Id,
            x.Number, x.ProductId, x.ProductUnitId, x.SourceWarehouseId, x.TargetWarehouseId, x.BomId,
            x.BomBaseQuantity, x.PlannedQuantity, x.ProducedQuantity,
            x.PlannedStartUtc.HasValue ? DateOnly.FromDateTime(x.PlannedStartUtc.Value) : null,
            x.PlannedEndUtc.HasValue ? DateOnly.FromDateTime(x.PlannedEndUtc.Value) : null, x.Status)).ToArray();
        var productionMaterials = productionRows.SelectMany(x => x.Materials).OrderBy(x => x.ProductionOrderId).ThenBy(x => x.Position)
            .Select(x => new PlanProductionMaterial(x.ProductionOrderId, x.ItemId, x.UnitId, x.QuantityPerBom)).ToArray();
        var productionReservations = productionRows.SelectMany(x => x.Reservations).OrderBy(x => x.ProductionOrderId).ThenBy(x => x.ItemId)
            .Select(x => new PlanProductionReservation(x.ProductionOrderId, x.ItemId, x.InventoryReservationId)).ToArray();
        var policies = (await planning.Policies.AsNoTracking().ToListAsync()).OrderBy(x => x.ItemId)
            .Select(x => new PlanPolicy(x.ItemId, x.PurchaseLeadDays, x.ProductionLeadDays, x.PreferredSupplierId)).ToArray();
        return new PlanningSnapshot(items, warehouses, suppliers, bomData, bomLines, balances, reservations,
            salesLines, allocations, purchaseLines, productionOrders, productionMaterials, productionReservations, policies);
    }
}
