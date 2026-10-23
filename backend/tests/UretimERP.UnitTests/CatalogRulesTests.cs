using UretimERP.Modules.Catalog;

namespace UretimERP.UnitTests;

public class CatalogRulesTests
{
    [Theory]
    [InlineData(" sku-01 ", "SKU-01")]
    [InlineData("kg", "KG")]
    public void CodesAreCanonicalized(string input, string expected) =>
        Assert.Equal(expected, CatalogRules.NormalizeCode(input, "code", 32));

    [Theory]
    [InlineData("bad code")]
    [InlineData("-bad")]
    [InlineData("")]
    public void InvalidCodesAreRejected(string input) =>
        Assert.Throws<CatalogException>(() => CatalogRules.NormalizeCode(input, "code", 32));

    [Fact]
    public void OversizedNameIsRejected() =>
        Assert.Throws<CatalogException>(() => CatalogRules.RequiredText(new string('x', 201), "name", 200));

    [Fact]
    public void InvalidEmailIsRejected() =>
        Assert.Throws<CatalogException>(() => CatalogRules.Email("not-an-email"));

    [Fact]
    public void PageSizeIsBounded() =>
        Assert.Throws<CatalogException>(() => CatalogRules.Paging(1, 101));

    [Fact]
    public void PageOffsetCannotOverflow() =>
        Assert.Throws<CatalogException>(() => CatalogRules.Paging(int.MaxValue, 100));
}
