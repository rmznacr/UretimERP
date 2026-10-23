using System.Text.Json;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Manufacturing;
using UretimERP.Modules.ProductionOrders;
using UretimERP.Modules.Procurement;
using UretimERP.Modules.Sales;

namespace UretimERP.Modules.Planning;

public sealed record PlanningComputation(IReadOnlyList<PlanningBucket> Buckets,
    IReadOnlyList<PlanningRecommendation> Recommendations, IReadOnlyList<PlanningWarning> Warnings);

public static class PlanningEngine
{
    private const string Version = "M7-1";
    public static string AlgorithmVersion => Version;
    private sealed record Key(Guid ItemId, Guid WarehouseId);
    private sealed record DateKey(Guid ItemId, Guid WarehouseId, DateOnly Date);
    private sealed record Demand(Key Key, DateOnly Date, decimal Quantity, decimal Covered,
        Guid? BomOverrideId, IReadOnlyList<PlanningPeg> Pegging);
    private sealed record Shortage(decimal Quantity, Guid? BomOverrideId, IReadOnlyList<PlanningPeg> Pegging);

    public static PlanningComputation Calculate(PlanningSnapshot snapshot, DateOnly start, DateOnly end)
    {
        if (end < start || end.DayNumber - start.DayNumber > 365)
            throw Invalid("endDate", "Use an inclusive planning horizon of 1–366 calendar days.");
        var items = snapshot.Items.ToDictionary(x => x.Id);
        var warehouses = snapshot.Warehouses.ToDictionary(x => x.Id);
        var policies = snapshot.Policies.ToDictionary(x => x.ItemId);
        var reservations = snapshot.Reservations.ToDictionary(x => x.Id);
        var boms = snapshot.Boms.ToDictionary(x => x.Id);
        var defaults = snapshot.Boms.Where(x => x.Status == BomStatus.Released && x.IsDefault)
            .GroupBy(x => x.ProductId).ToDictionary(x => x.Key, x => x.Single());
        var bomLines = snapshot.BomLines.GroupBy(x => x.BomId).ToDictionary(x => x.Key,
            x => x.OrderBy(y => y.Position).ToArray());
        var warnings = new List<PlanningWarning>();
        var demands = new Dictionary<Key, List<Demand>>();
        var scheduled = new Dictionary<DateKey, decimal>();
        var opening = snapshot.Balances.ToDictionary(x => new Key(x.ItemId, x.WarehouseId), x => x.OnHand - x.Reserved);
        var buckets = new List<PlanningBucket>();
        var recommendations = new List<PlanningRecommendation>();
        var releases = new Dictionary<DateKey, decimal>();

        PlanItem ValidItem(Guid id, Guid unitId)
        {
            if (!items.TryGetValue(id, out var item) || !item.Active || item.UnitId != unitId)
                throw new PlanningException(409, "Planning source refers to an inactive, missing or unit-mismatched item.");
            return item;
        }
        PlanWarehouse ValidWarehouse(Guid id)
        {
            if (!warehouses.TryGetValue(id, out var warehouse) || !warehouse.Active)
                throw new PlanningException(409, "Planning source refers to an inactive or missing warehouse.");
            return warehouse;
        }
        DateOnly Due(DateOnly? date, string missingCode, string overdueCode, Guid sourceId, Guid itemId)
        {
            if (!date.HasValue)
            {
                Warn(missingCode, "Source date is missing; demand is placed at the planning start.", itemId, sourceId, start);
                return start;
            }
            if (date.Value < start)
            {
                Warn(overdueCode, $"Source date {date.Value:yyyy-MM-dd} is overdue; it is projected at the planning start.", itemId, sourceId, date);
                return start;
            }
            return date.Value;
        }
        void Warn(string code, string message, Guid? itemId = null, Guid? sourceId = null, DateOnly? date = null) =>
            warnings.Add(new PlanningWarning { Id = Guid.NewGuid(), Code = code, Message = message,
                ItemId = itemId, SourceId = sourceId, Date = date });
        void AddDemand(Demand demand)
        {
            if (demand.Date > end) return;
            if (!demands.TryGetValue(demand.Key, out var list)) demands[demand.Key] = list = [];
            list.Add(demand);
        }
        void AddScheduled(Guid itemId, Guid warehouseId, DateOnly date, decimal amount)
        {
            if (date > end || amount <= 0) return;
            var key = new DateKey(itemId, warehouseId, date);
            scheduled[key] = scheduled.GetValueOrDefault(key) + amount;
        }

        foreach (var line in snapshot.SalesLines)
        {
            var item = ValidItem(line.ItemId, line.UnitId);
            ValidWarehouse(line.WarehouseId);
            var remaining = line.Quantity - line.Shipped;
            var covered = line.Allocated - line.Shipped;
            if (remaining < 0 || covered < 0 || covered > remaining)
                throw new PlanningException(409, "Sales demand quantities are inconsistent.");
            var allocations = snapshot.SalesAllocations.Where(x => x.LineId == line.LineId && !x.Released).ToArray();
            decimal reservationTotal = 0;
            foreach (var allocation in allocations)
            {
                var allocationRemaining = allocation.Quantity - allocation.Consumed;
                if (allocationRemaining == 0) continue;
                if (!reservations.TryGetValue(allocation.InventoryReservationId, out var reservation) ||
                    reservation.Status != UretimERP.Modules.Inventory.ReservationStatus.Active ||
                    reservation.Remaining != allocationRemaining || reservation.ItemId != line.ItemId ||
                    reservation.WarehouseId != line.WarehouseId ||
                    reservation.SourceReference != $"SO:{line.OrderId:N}:{line.LineId:N}")
                    throw new PlanningException(409, "Sales allocation and Inventory reservation disagree.");
                reservationTotal += allocationRemaining;
            }
            if (reservationTotal != covered)
                throw new PlanningException(409, "Sales allocation and Inventory reservation totals disagree.");
            if (remaining == 0) continue;
            var date = Due(line.DueDate, "MissingSalesDueDate", "OverdueSalesDemand", line.OrderId, line.ItemId);
            var peg = new PlanningPeg("SalesOrder", line.OrderNumber, line.LineId, remaining - covered,
                $"{line.OrderNumber} -> {item.Sku}");
            AddDemand(new Demand(new Key(item.Id, line.WarehouseId), date, remaining, covered, null, [peg]));
        }

        foreach (var line in snapshot.PurchaseLines)
        {
            ValidItem(line.ItemId, line.UnitId); ValidWarehouse(line.WarehouseId);
            var remaining = line.Quantity - line.Received;
            if (remaining <= 0) continue;
            if (!line.ExpectedDate.HasValue)
            {
                Warn("MissingPurchaseDate", $"{line.OrderNumber} has no expected delivery date; its receipt is excluded.",
                    line.ItemId, line.OrderId);
                continue;
            }
            AddScheduled(line.ItemId, line.WarehouseId,
                Due(line.ExpectedDate, "MissingPurchaseDate", "OverduePurchase", line.OrderId, line.ItemId), remaining);
        }

        foreach (var order in snapshot.ProductionOrders)
        {
            ValidItem(order.ItemId, order.UnitId);
            ValidWarehouse(order.SourceWarehouseId); ValidWarehouse(order.TargetWarehouseId);
            if (order.BomBaseQuantity <= 0 || order.Planned < order.Produced)
                throw new PlanningException(409, "Production order quantities are inconsistent.");
            var remaining = order.Planned - order.Produced;
            if (remaining <= 0) continue;
            if (order.EndDate.HasValue)
                AddScheduled(order.ItemId, order.TargetWarehouseId,
                    Due(order.EndDate, "MissingProductionEnd", "OverdueProduction", order.Id, order.ItemId), remaining);
            else Warn("MissingProductionEnd", $"{order.Number} has no planned completion; its output is excluded.",
                order.ItemId, order.Id);
            var materialDate = Due(order.StartDate, "MissingProductionStart", "OverdueProductionStart", order.Id, order.ItemId);
            foreach (var material in snapshot.ProductionMaterials.Where(x => x.OrderId == order.Id))
            {
                var item = ValidItem(material.ItemId, material.UnitId);
                var gross = Round6(material.QuantityPerBom * remaining / order.BomBaseQuantity);
                decimal covered = 0;
                foreach (var link in snapshot.ProductionReservations.Where(x => x.OrderId == order.Id && x.ItemId == material.ItemId))
                {
                    if (!reservations.TryGetValue(link.InventoryReservationId, out var reservation) ||
                        reservation.Status != UretimERP.Modules.Inventory.ReservationStatus.Active ||
                        reservation.ItemId != material.ItemId || reservation.WarehouseId != order.SourceWarehouseId ||
                        reservation.SourceReference != $"WO:{order.Id:N}")
                        throw new PlanningException(409, "Production material reservation and Inventory disagree.");
                    covered += reservation.Remaining;
                }
                if (covered > gross)
                    throw new PlanningException(409, "Production reservation exceeds remaining material demand.");
                if (gross > 0)
                    AddDemand(new Demand(new Key(item.Id, order.SourceWarehouseId), materialDate, gross, covered,
                        null, [new PlanningPeg("ProductionOrder", order.Number, order.Id, gross - covered,
                            $"{order.Number} -> {item.Sku}")]));
            }
        }

        var depth = new Dictionary<Guid, int>();
        int ItemDepth(Guid itemId, HashSet<Guid> path)
        {
            if (depth.TryGetValue(itemId, out var existing)) return existing;
            if (!path.Add(itemId)) throw new PlanningException(409, "BOM cycle detected during planning.");
            var result = defaults.TryGetValue(itemId, out var bom) ? BomDepth(bom, path) : 0;
            path.Remove(itemId);
            depth[itemId] = result;
            return result;
        }
        int BomDepth(PlanBom bom, HashSet<Guid> path)
        {
            var result = 0;
            foreach (var line in bomLines.GetValueOrDefault(bom.Id) ?? [])
            {
                var item = ValidItem(line.ItemId, line.UnitId);
                if (line.ChildBomId.HasValue)
                {
                    if (!boms.TryGetValue(line.ChildBomId.Value, out var child) || child.ProductId != item.Id ||
                        child.Status is not (BomStatus.Released or BomStatus.Archived))
                        throw new PlanningException(409, "BOM child revision is invalid for planning.");
                    if (!path.Add(item.Id)) throw new PlanningException(409, "BOM cycle detected during planning.");
                    result = Math.Max(result, 1 + BomDepth(child, path));
                    path.Remove(item.Id);
                }
                else result = Math.Max(result, 1 + ItemDepth(item.Id, path));
            }
            return result;
        }
        foreach (var item in snapshot.Items.Where(x => x.Active)) ItemDepth(item.Id, []);

        foreach (var item in snapshot.Items.Where(x => x.Active).OrderByDescending(x => depth[x.Id]).ThenBy(x => x.Sku))
        {
            var warehouseIds = opening.Keys.Where(x => x.ItemId == item.Id).Select(x => x.WarehouseId)
                .Concat(scheduled.Keys.Where(x => x.ItemId == item.Id).Select(x => x.WarehouseId))
                .Concat(demands.Keys.Where(x => x.ItemId == item.Id).Select(x => x.WarehouseId))
                .Distinct().OrderBy(x => x).ToArray();
            foreach (var warehouseId in warehouseIds)
            {
                var warehouse = ValidWarehouse(warehouseId);
                var key = new Key(item.Id, warehouseId);
                var projected = opening.GetValueOrDefault(key);
                for (var date = start; date <= end; date = date.AddDays(1))
                {
                    var dateKey = new DateKey(item.Id, warehouseId, date);
                    var available = projected;
                    var receipt = scheduled.GetValueOrDefault(dateKey);
                    projected += receipt;
                    var current = demands.GetValueOrDefault(key)?.Where(x => x.Date == date)
                        .OrderBy(x => x.BomOverrideId).ThenBy(x => x.Pegging.FirstOrDefault()?.Reference)
                        .ToArray() ?? [];
                    var gross = current.Sum(x => x.Quantity);
                    var covered = current.Sum(x => x.Covered);
                    var shortages = new List<Shortage>();
                    foreach (var demand in current)
                    {
                        var uncovered = demand.Quantity - demand.Covered;
                        var used = Math.Min(Math.Max(0, projected), uncovered);
                        projected -= used;
                        var shortage = uncovered - used;
                        if (shortage > 0)
                        {
                            var fraction = shortage / uncovered;
                            var pegs = demand.Pegging.Select(x => x with { Quantity = Round6(x.Quantity * fraction) }).ToArray();
                            shortages.Add(new Shortage(shortage, demand.BomOverrideId, pegs));
                        }
                    }
                    var net = shortages.Sum(x => x.Quantity);
                    decimal planned = 0;
                    foreach (var group in shortages.GroupBy(x => x.BomOverrideId).OrderBy(x => x.Key))
                    {
                        var quantity = group.Sum(x => x.Quantity);
                        if (quantity <= 0) continue;
                        PlanBom? bom = null;
                        if (item.Kind is ItemKind.FinishedProduct or ItemKind.SemiFinished)
                        {
                            bom = group.Key.HasValue && boms.TryGetValue(group.Key.Value, out var explicitBom)
                                ? explicitBom : defaults.GetValueOrDefault(item.Id);
                            if (bom is null || bom.ProductId != item.Id ||
                                (group.Key.HasValue ? bom.Status is not (BomStatus.Released or BomStatus.Archived)
                                    : bom.Status != BomStatus.Released))
                            {
                                Warn("MissingBom", $"{item.Sku} has no usable Released BOM revision.", item.Id, null, date);
                                continue;
                            }
                            if (bom.UnitId != item.UnitId || bom.BaseQuantity <= 0)
                                throw new PlanningException(409, "BOM base quantity or unit is invalid for planning.");
                        }
                        var policy = policies.GetValueOrDefault(item.Id);
                        var lead = bom is null ? policy?.PurchaseLeadDays : policy?.ProductionLeadDays;
                        if (!lead.HasValue)
                        {
                            Warn("MissingLeadTime", $"{item.Sku} has no {(bom is null ? "purchase" : "production")} lead time; no dated recommendation was created.",
                                item.Id, null, date);
                            continue;
                        }
                        var release = date.AddDays(-lead.Value);
                        if (release < start)
                            Warn("LateRelease", $"{item.Sku} should be released on {release:yyyy-MM-dd}, before the planning start.",
                                item.Id, null, release);
                        var groupPegs = group.SelectMany(x => x.Pegging)
                            .GroupBy(x => new { x.SourceType, x.Reference, x.SourceId, x.Path })
                            .OrderBy(x => x.Key.Reference).ThenBy(x => x.Key.Path)
                            .Select(x => new PlanningPeg(x.Key.SourceType, x.Key.Reference, x.Key.SourceId,
                                x.Sum(y => y.Quantity), x.Key.Path)).ToArray();
                        PlanSupplier? supplier = null;
                        if (bom is null)
                        {
                            var options = snapshot.Suppliers.Where(x => x.ItemId == item.Id).OrderBy(x => x.SupplierCode).ToArray();
                            supplier = options.FirstOrDefault(x => x.SupplierId == policy?.PreferredSupplierId) ?? options.FirstOrDefault();
                            if (supplier is null) Warn("MissingSupplier", $"{item.Sku} has no active linked supplier.", item.Id, null, date);
                        }
                        recommendations.Add(new PlanningRecommendation
                        {
                            Id = Guid.NewGuid(), Kind = bom is null ? "Purchase" : "Production", ItemId = item.Id,
                            Sku = item.Sku, WarehouseId = warehouseId, WarehouseCode = warehouse.Code,
                            UnitId = item.UnitId, UnitCode = item.UnitCode, Quantity = quantity,
                            NeedDate = date, ReleaseDate = release, BomId = bom?.Id, BomCode = bom?.Code,
                            BomVersion = bom?.Version, SupplierId = supplier?.SupplierId, SupplierCode = supplier?.SupplierCode,
                            Reason = "Uncovered demand after free inventory and dated confirmed receipts.",
                            PeggingJson = JsonSerializer.Serialize(groupPegs)
                        });
                        planned += quantity;
                        if (release >= start && release <= end)
                        {
                            var releaseKey = new DateKey(item.Id, warehouseId, release);
                            releases[releaseKey] = releases.GetValueOrDefault(releaseKey) + quantity;
                        }
                        if (bom is not null)
                        {
                            foreach (var component in bomLines.GetValueOrDefault(bom.Id) ?? [])
                            {
                                var child = ValidItem(component.ItemId, component.UnitId);
                                var needed = Round6(quantity * component.Quantity / bom.BaseQuantity);
                                if (needed <= 0) continue;
                                var componentPegs = DistributePegs(groupPegs, needed, child.Sku);
                                AddDemand(new Demand(new Key(child.Id, warehouseId), release < start ? start : release,
                                    needed, 0, component.ChildBomId, componentPegs));
                            }
                        }
                    }
                    projected -= net - planned;
                    buckets.Add(new PlanningBucket { Id = Guid.NewGuid(), ItemId = item.Id, Sku = item.Sku,
                        WarehouseId = warehouseId, WarehouseCode = warehouse.Code, UnitId = item.UnitId,
                        UnitCode = item.UnitCode, Date = date, GrossRequirements = gross,
                        CoveredByReservations = covered, AvailableInventory = available,
                        ScheduledReceipts = receipt, NetRequirements = net,
                        PlannedOrderReceipts = planned, ProjectedAvailable = projected });
                }
            }
        }
        foreach (var bucket in buckets)
            bucket.PlannedOrderReleases = releases.GetValueOrDefault(new DateKey(bucket.ItemId, bucket.WarehouseId, bucket.Date));
        return new PlanningComputation(buckets.OrderBy(x => x.Sku).ThenBy(x => x.WarehouseCode).ThenBy(x => x.Date).ToArray(),
            recommendations.OrderBy(x => x.NeedDate).ThenBy(x => x.Sku).ThenBy(x => x.WarehouseCode).ThenBy(x => x.BomVersion).ToArray(),
            warnings.OrderBy(x => x.Code).ThenBy(x => x.ItemId).ThenBy(x => x.Date).ToArray());
    }

    private static PlanningPeg[] DistributePegs(IReadOnlyList<PlanningPeg> pegs, decimal total, string childSku)
    {
        if (pegs.Count == 0) return [];
        var weights = pegs.Sum(x => x.Quantity);
        var remaining = total;
        var result = new PlanningPeg[pegs.Count];
        for (var index = 0; index < pegs.Count; index++)
        {
            var amount = index == pegs.Count - 1 ? remaining : Round6(total * pegs[index].Quantity / weights);
            remaining -= amount;
            result[index] = pegs[index] with { Quantity = amount, Path = $"{pegs[index].Path} -> {childSku}" };
        }
        return result;
    }
    private static decimal Round6(decimal value) => decimal.Round(value, 6, MidpointRounding.AwayFromZero);
    private static PlanningException Invalid(string field, string message) => new(400, "Validation failed.",
        new Dictionary<string, string[]> { [field] = [message] });
}
