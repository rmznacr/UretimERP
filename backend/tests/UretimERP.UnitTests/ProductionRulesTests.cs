using UretimERP.Modules.ProductionOrders;

namespace UretimERP.UnitTests;

public class ProductionRulesTests
{
    [Fact]
    public void ScalingUsesExactCumulativeDecimalQuantities()
    {
        Assert.Equal(1.5m, ProductionRules.Scaled(1m, 3m, 2m));
        Assert.Equal(5m, ProductionRules.Scaled(1m, 10m, 2m));
        Assert.Equal(3.5m, ProductionRules.Scaled(1m, 10m, 2m) - ProductionRules.Scaled(1m, 3m, 2m));
    }

    [Fact]
    public void InvalidOrderNumberIsRejected() =>
        Assert.Throws<ProductionException>(() => ProductionRules.Number("bad number"));

    [Fact]
    public void SixDecimalRoundingIsDeterministic() =>
        Assert.Equal(0.333333m, ProductionRules.Scaled(1m, 1m, 3m));
}
