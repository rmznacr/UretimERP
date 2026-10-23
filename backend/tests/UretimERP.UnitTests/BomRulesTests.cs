using UretimERP.Modules.Manufacturing;

namespace UretimERP.UnitTests;

public class BomRulesTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.0000001")]
    public void QuantityRejectsInvalidAmounts(string value) =>
        Assert.Throws<BomException>(() => BomRules.Quantity(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), "quantity"));

    [Fact]
    public void ScaleUsesExactDecimalArithmetic()
    {
        Assert.Equal(0.375m, BomRules.Scale(3m, 2m, 0.25m));
        Assert.Equal(1.25m, BomRules.Scale(5m, 2m, 0.5m));
    }
}
