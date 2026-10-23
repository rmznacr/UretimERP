using UretimERP.Modules.Inventory;

namespace UretimERP.Modules.ProductionOrders;

public static class ProductionRules
{
    public static decimal Quantity(decimal? value, string field = "quantity") => InventoryRules.Positive(value, field);

    public static string Number(string? value)
    {
        var number = value?.Trim().ToUpperInvariant() ?? "";
        if (number.Length is < 3 or > 64 || number.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.')))
            throw Invalid("number", "Use 3–64 letters, digits, hyphen, underscore or dot.");
        return number;
    }

    public static decimal Scaled(decimal quantityPerBom, decimal producedQuantity, decimal baseQuantity)
    {
        try
        {
            var value = decimal.Round(checked(quantityPerBom * producedQuantity / baseQuantity), 6, MidpointRounding.AwayFromZero);
            if (value > InventoryRules.MaxQuantity) throw Invalid("quantity", "Material requirement is too large.");
            return value;
        }
        catch (OverflowException) { throw Invalid("quantity", "Material requirement is too large."); }
    }

    public static ProductionException Invalid(string field, string message) => new(400, "Validation failed.",
        new Dictionary<string, string[]> { [field] = [message] });
    public static ProductionException Conflict(string message) => new(409, message);
}
