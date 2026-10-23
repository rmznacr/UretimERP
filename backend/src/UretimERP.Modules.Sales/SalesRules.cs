using UretimERP.Modules.Catalog;
using UretimERP.Modules.Inventory;

namespace UretimERP.Modules.Sales;

public static class SalesRules
{
    public static string Number(string? value, string field = "number")
    {
        var result = value?.Trim().ToUpperInvariant() ?? "";
        if (result.Length is < 3 or > 64 || result.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.')))
            throw Invalid(field, "Use 3–64 letters, digits, hyphen, underscore or dot.");
        return result;
    }
    public static string Currency(string? value)
    {
        var result = value?.Trim().ToUpperInvariant() ?? "";
        if (result.Length != 3 || result.Any(ch => !char.IsAsciiLetter(ch)))
            throw Invalid("currency", "Use a three-letter currency code.");
        return result;
    }
    public static decimal Price(decimal? value)
    {
        if (value is null || value < 0 || value > 9999999999999999m || decimal.Round(value.Value, 4) != value)
            throw Invalid("unitPrice", "Use a non-negative price with at most four decimals.");
        return value.Value;
    }
    public static decimal Total(decimal quantity, decimal price)
    {
        try { return decimal.Round(checked(quantity * price), 4, MidpointRounding.AwayFromZero); }
        catch (OverflowException) { throw Invalid("unitPrice", "Line total is too large."); }
    }
    public static decimal Quantity(decimal? value) => InventoryRules.Positive(value);
    public static SalesException Invalid(string field, string message) => new(400, "Validation failed.",
        new Dictionary<string, string[]> { [field] = [message] });
    public static SalesException Conflict(string message) => new(409, message);
}
