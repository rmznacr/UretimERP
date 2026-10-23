using UretimERP.Modules.Inventory;

namespace UretimERP.UnitTests;

public class InventoryRulesTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.0000001")]
    public void PositiveRejectsInvalidQuantity(string value) =>
        Assert.Throws<InventoryException>(() => InventoryRules.Positive(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void BalanceRulePreservesReservedStock()
    {
        var balance = new StockBalance { OnHand = 10m, Reserved = 6m };
        Assert.Throws<InventoryException>(() => InventoryRules.Apply(balance, -5m, 0));
        Assert.Equal(10m, balance.OnHand);
        InventoryRules.Apply(balance, -3m, -3m);
        Assert.Equal(7m, balance.OnHand);
        Assert.Equal(3m, balance.Reserved);
    }

    [Fact]
    public void IdempotencyKeyRequiresSafeBoundedCharacters() =>
        Assert.Throws<InventoryException>(() => InventoryRules.Key("bad key"));
}
