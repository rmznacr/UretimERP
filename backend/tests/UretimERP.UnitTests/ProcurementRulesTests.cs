using UretimERP.Modules.Procurement;

namespace UretimERP.UnitTests;

public class ProcurementRulesTests
{
    [Fact]
    public void NumberAndCurrencyNormalize()
    {
        Assert.Equal("PO-001", ProcurementRules.Number(" po-001 "));
        Assert.Equal("TRY", ProcurementRules.Currency(" try "));
        Assert.Throws<ProcurementException>(() => ProcurementRules.Number("?"));
    }

    [Fact]
    public void PricesUseDecimalAndFourPlaceTotals()
    {
        Assert.Equal(3.7035m, ProcurementRules.Total(3m, ProcurementRules.Price(1.2345m)));
        Assert.Throws<ProcurementException>(() => ProcurementRules.Price(-1m));
        Assert.Throws<ProcurementException>(() => ProcurementRules.Price(1.00001m));
    }
}
