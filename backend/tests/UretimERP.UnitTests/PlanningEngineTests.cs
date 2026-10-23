using System.Text.Json;
using Xunit.Abstractions;
using UretimERP.Modules.Catalog;
using UretimERP.Modules.Inventory;
using UretimERP.Modules.Manufacturing;
using UretimERP.Modules.Planning;
using UretimERP.Modules.ProductionOrders;
using UretimERP.Modules.Procurement;
using UretimERP.Modules.Sales;

namespace UretimERP.UnitTests;

public class PlanningEngineTests(ITestOutputHelper output)
{
    private static readonly DateOnly Start = new(2026, 11, 1);
    private static readonly DateOnly End = new(2026, 11, 10);
    private static readonly Guid Unit = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Warehouse = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Finished = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Semi = Guid.Parse("00000000-0000-0000-0000-000000000004");
    private static readonly Guid Raw = Guid.Parse("00000000-0000-0000-0000-000000000005");
    private static readonly Guid FinishedBom = Guid.Parse("00000000-0000-0000-0000-000000000006");
    private static readonly Guid SemiBom = Guid.Parse("00000000-0000-0000-0000-000000000007");

    private static PlanningSnapshot Base() => new(
        [new(Finished, "FIN", ItemKind.FinishedProduct, Unit, "EA", true),
            new(Semi, "SEMI", ItemKind.SemiFinished, Unit, "EA", true),
            new(Raw, "RAW", ItemKind.RawMaterial, Unit, "EA", true)],
        [new(Warehouse, "MAIN", true)], [],
        [new(FinishedBom, Finished, "B-FIN", 1, 1, Unit, BomStatus.Released, true),
            new(SemiBom, Semi, "B-SEMI", 2, 1, Unit, BomStatus.Released, true)],
        [new(FinishedBom, 1, Semi, 2, Unit, SemiBom), new(SemiBom, 1, Raw, 3, Unit, null)],
        [], [], [], [], [], [], [], [],
        [new(Finished, null, 2, null), new(Semi, null, 1, null), new(Raw, 5, null, null)]);

    [Fact]
    public void AvailableStockAndSalesReservationAreNotDoubleCounted()
    {
        var order = Guid.NewGuid(); var line = Guid.NewGuid(); var reservation = Guid.NewGuid();
        var source = Base() with
        {
            Balances = [new(Finished, Warehouse, 10, 4)],
            Reservations = [new(reservation, Finished, Warehouse, 4, ReservationStatus.Active, $"SO:{order:N}:{line:N}")],
            SalesLines = [new(order, "SO-1", line, Finished, Unit, Warehouse, Start.AddDays(2), 10, 4, 0, SalesStatus.Confirmed)],
            SalesAllocations = [new(line, reservation, 4, 0, false)]
        };
        var result = PlanningEngine.Calculate(source, Start, End);
        Assert.Empty(result.Recommendations);
        var bucket = result.Buckets.Single(x => x.ItemId == Finished && x.Date == Start.AddDays(2));
        Assert.Equal(10, bucket.GrossRequirements);
        Assert.Equal(4, bucket.CoveredByReservations);
        Assert.Equal(6, bucket.AvailableInventory);
        Assert.Equal(0, bucket.NetRequirements);
    }

    [Fact]
    public void MultiLevelDemandUsesSemiStockAndAggregatesRawPegging()
    {
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        var source = Base() with
        {
            Balances = [new(Semi, Warehouse, 2, 0)],
            SalesLines = [new(first, "SO-A", Guid.NewGuid(), Finished, Unit, Warehouse, Start.AddDays(5), 2, 0, 0, SalesStatus.Confirmed),
                new(second, "SO-B", Guid.NewGuid(), Finished, Unit, Warehouse, Start.AddDays(5), 1, 0, 0, SalesStatus.Confirmed)]
        };
        var result = PlanningEngine.Calculate(source, Start, End);
        var finished = Assert.Single(result.Recommendations, x => x.ItemId == Finished);
        Assert.Equal(3, finished.Quantity);
        Assert.Equal(Start.AddDays(3), finished.ReleaseDate);
        var semi = Assert.Single(result.Recommendations, x => x.ItemId == Semi);
        Assert.Equal(4, semi.Quantity); // 6 needed, 2 in stock
        Assert.Equal(SemiBom, semi.BomId);
        var raw = Assert.Single(result.Recommendations, x => x.ItemId == Raw);
        Assert.Equal(12, raw.Quantity);
        var pegs = JsonSerializer.Deserialize<PlanningPeg[]>(raw.PeggingJson)!;
        Assert.Contains(pegs, x => x.Reference == "SO-A" && x.Path.Contains("FIN -> SEMI -> RAW"));
        Assert.Contains(pegs, x => x.Reference == "SO-B" && x.Path.Contains("FIN -> SEMI -> RAW"));
        Assert.Equal(12, pegs.Sum(x => x.Quantity));
        Assert.Contains(result.Warnings, x => x.Code == "LateRelease" && x.ItemId == Raw);
    }

    [Fact]
    public void ScheduledReceiptAppliesOnlyOnDueDateAndMissingBomWarns()
    {
        var source = Base() with
        {
            SalesLines = [new(Guid.NewGuid(), "SO-1", Guid.NewGuid(), Finished, Unit, Warehouse,
                Start.AddDays(2), 4, 0, 0, SalesStatus.Confirmed)],
            PurchaseLines = [new(Guid.NewGuid(), "PO-1", Guid.NewGuid(), Raw, Unit, Warehouse,
                Start.AddDays(5), 12, 0, PurchaseStatus.Confirmed)]
        };
        var result = PlanningEngine.Calculate(source, Start, End);
        var raw = result.Recommendations.Single(x => x.ItemId == Raw);
        Assert.Equal(24, raw.Quantity); // 4 finished × 2 semi × 3 raw; receipt arrives later
        var due = result.Buckets.Single(x => x.ItemId == Raw && x.Date == Start.AddDays(5));
        Assert.Equal(12, due.ScheduledReceipts);
        var noBom = source with { Boms = [], BomLines = [] };
        var missing = PlanningEngine.Calculate(noBom, Start, End);
        Assert.Contains(missing.Warnings, x => x.Code == "MissingBom" && x.ItemId == Finished);
        Assert.Empty(missing.Recommendations);
    }

    [Fact]
    public void OpenProductionReservationDoesNotCreateSecondMaterialDemand()
    {
        var order = Guid.NewGuid(); var reservation = Guid.NewGuid();
        var source = Base() with
        {
            Balances = [new(Raw, Warehouse, 10, 6)],
            Reservations = [new(reservation, Raw, Warehouse, 6, ReservationStatus.Active, $"WO:{order:N}")],
            ProductionOrders = [new(order, "WO-1", Finished, Unit, Warehouse, Warehouse, FinishedBom,
                1, 2, 0, Start.AddDays(1), Start.AddDays(4), ProductionStatus.Released)],
            ProductionMaterials = [new(order, Raw, Unit, 3)],
            ProductionReservations = [new(order, Raw, reservation)]
        };
        var result = PlanningEngine.Calculate(source, Start, End);
        Assert.Empty(result.Recommendations);
        var material = result.Buckets.Single(x => x.ItemId == Raw && x.Date == Start.AddDays(1));
        Assert.Equal(6, material.GrossRequirements);
        Assert.Equal(6, material.CoveredByReservations);
        Assert.Equal(0, material.NetRequirements);
        var output = result.Buckets.Single(x => x.ItemId == Finished && x.Date == Start.AddDays(4));
        Assert.Equal(2, output.ScheduledReceipts);
    }

    [Fact]
    public void StockAndOnTimePurchaseCoverDemandWithoutNewProposal()
    {
        var source = Base() with
        {
            Balances = [new(Finished, Warehouse, 5, 0)],
            SalesLines = [new(Guid.NewGuid(), "SO-COVER", Guid.NewGuid(), Finished, Unit, Warehouse,
                Start.AddDays(4), 4, 0, 0, SalesStatus.Confirmed)],
            PurchaseLines = [new(Guid.NewGuid(), "PO-ON-TIME", Guid.NewGuid(), Raw, Unit, Warehouse,
                Start.AddDays(2), 4, 0, PurchaseStatus.Confirmed)]
        };
        var result = PlanningEngine.Calculate(source, Start, End);
        Assert.Empty(result.Recommendations);
        Assert.Equal(4, result.Buckets.Single(x => x.ItemId == Raw && x.Date == Start.AddDays(2)).ScheduledReceipts);
    }

    [Fact]
    public void OverdueAndUndatedReceiptsAreExplainedRatherThanSilentlyAvailable()
    {
        var source = Base() with
        {
            PurchaseLines = [new(Guid.NewGuid(), "PO-LATE", Guid.NewGuid(), Raw, Unit, Warehouse,
                Start.AddDays(-1), 2, 0, PurchaseStatus.Confirmed),
                new(Guid.NewGuid(), "PO-UNKNOWN", Guid.NewGuid(), Raw, Unit, Warehouse,
                    null, 20, 0, PurchaseStatus.Confirmed)],
            SalesLines = [new(Guid.NewGuid(), "SO-RAW", Guid.NewGuid(), Raw, Unit, Warehouse,
                Start.AddDays(1), 3, 0, 0, SalesStatus.Confirmed)]
        };
        var result = PlanningEngine.Calculate(source, Start, End);
        Assert.Equal(2, result.Buckets.Single(x => x.ItemId == Raw && x.Date == Start).ScheduledReceipts);
        Assert.Equal(1, Assert.Single(result.Recommendations).Quantity);
        Assert.Contains(result.Warnings, x => x.Code == "OverduePurchase");
        Assert.Contains(result.Warnings, x => x.Code == "MissingPurchaseDate");
    }

    [Fact]
    public void WarehouseStocksNeverImplicitlyTransfer()
    {
        var otherWarehouse = Guid.NewGuid();
        var source = Base() with
        {
            Warehouses = [new(Warehouse, "MAIN", true), new(otherWarehouse, "OTHER", true)],
            Balances = [new(Finished, otherWarehouse, 100, 0)],
            SalesLines = [new(Guid.NewGuid(), "SO-MAIN", Guid.NewGuid(), Finished, Unit, Warehouse,
                Start.AddDays(5), 2, 0, 0, SalesStatus.Confirmed)]
        };
        var result = PlanningEngine.Calculate(source, Start, End);
        Assert.Equal(2, Assert.Single(result.Recommendations, x => x.ItemId == Finished).Quantity);
        Assert.DoesNotContain(result.Recommendations, x => x.WarehouseId == otherWarehouse);
    }

    [Fact]
    public void MissingLeadTimeWarnsAndInvalidUnitOrCycleFailsSafely()
    {
        var source = Base() with
        {
            SalesLines = [new(Guid.NewGuid(), "SO-1", Guid.NewGuid(), Finished, Unit, Warehouse,
                Start.AddDays(4), 1, 0, 0, SalesStatus.Confirmed)],
            Policies = []
        };
        var missing = PlanningEngine.Calculate(source, Start, End);
        Assert.Empty(missing.Recommendations);
        Assert.Contains(missing.Warnings, x => x.Code == "MissingLeadTime" && x.ItemId == Finished);
        var invalidUnit = source with { BomLines = [new(FinishedBom, 1, Semi, 2, Guid.NewGuid(), SemiBom)] };
        Assert.Equal(409, Assert.Throws<PlanningException>(() => PlanningEngine.Calculate(invalidUnit, Start, End)).StatusCode);
        var cycle = source with { BomLines = [new(FinishedBom, 1, Semi, 2, Unit, SemiBom),
            new(SemiBom, 1, Finished, 1, Unit, FinishedBom)] };
        Assert.Contains("cycle", Assert.Throws<PlanningException>(() => PlanningEngine.Calculate(cycle, Start, End)).Message,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HundredsOfItemsAndTwoLevelBomsAreMeasured()
    {
        const int count = 300;
        var items = new List<PlanItem>(); var boms = new List<PlanBom>(); var lines = new List<PlanBomLine>();
        var policies = new List<PlanPolicy>(); var sales = new List<PlanSalesLine>();
        for (var index = 0; index < count; index++)
        {
            var finished = Guid.NewGuid(); var semi = Guid.NewGuid(); var raw = Guid.NewGuid();
            var finalBom = Guid.NewGuid(); var semiBom = Guid.NewGuid();
            items.Add(new(finished, $"F-{index:D4}", ItemKind.FinishedProduct, Unit, "EA", true));
            items.Add(new(semi, $"S-{index:D4}", ItemKind.SemiFinished, Unit, "EA", true));
            items.Add(new(raw, $"R-{index:D4}", ItemKind.RawMaterial, Unit, "EA", true));
            boms.Add(new(finalBom, finished, $"BF-{index:D4}", 1, 1, Unit, BomStatus.Released, true));
            boms.Add(new(semiBom, semi, $"BS-{index:D4}", 1, 1, Unit, BomStatus.Released, true));
            lines.Add(new(finalBom, 1, semi, 2, Unit, semiBom));
            lines.Add(new(semiBom, 1, raw, 3, Unit, null));
            policies.Add(new(finished, null, 2, null)); policies.Add(new(semi, null, 1, null));
            policies.Add(new(raw, 5, null, null));
            sales.Add(new(Guid.NewGuid(), $"SO-{index:D4}", Guid.NewGuid(), finished, Unit, Warehouse,
                Start.AddDays(10), 1, 0, 0, SalesStatus.Confirmed));
        }
        var source = Base() with { Items = items, Boms = boms, BomLines = lines, Policies = policies, SalesLines = sales };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = PlanningEngine.Calculate(source, Start, Start.AddDays(30));
        watch.Stop();
        output.WriteLine($"M7 synthetic engine: {items.Count} items, {boms.Count} BOMs, {lines.Count} lines, " +
            $"{result.Buckets.Count} daily buckets, {result.Recommendations.Count} recommendations, {watch.ElapsedMilliseconds} ms");
        Assert.Equal(count * 3, result.Recommendations.Count);
        Assert.Equal(count * 3 * 31, result.Buckets.Count);
    }
}
