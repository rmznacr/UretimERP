using UretimERP.Modules.Sales;

namespace UretimERP.UnitTests;

public class SalesRulesTests
{
    [Fact]
    public void NumberAndCurrencyNormalizeAndRejectInvalidInput()
    {
        Assert.Equal("SO-123", SalesRules.Number(" so-123 "));
        Assert.Equal("TRY", SalesRules.Currency(" try "));
        Assert.Throws<SalesException>(() => SalesRules.Number("bad number"));
        Assert.Throws<SalesException>(() => SalesRules.Currency("T1Y"));
    }

    [Fact]
    public void PricesAndTotalsKeepDecimalPrecision()
    {
        Assert.Equal(1.2345m, SalesRules.Price(1.2345m));
        Assert.Equal(3.7035m, SalesRules.Total(3m, 1.2345m));
        Assert.Throws<SalesException>(() => SalesRules.Price(-1m));
        Assert.Throws<SalesException>(() => SalesRules.Price(1.23456m));
    }
}
