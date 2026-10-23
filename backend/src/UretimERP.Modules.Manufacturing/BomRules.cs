namespace UretimERP.Modules.Manufacturing;

public static class BomRules
{
    public const decimal MaxStoredQuantity = 99999999999999.999999m;

    public static decimal Quantity(decimal? value, string field)
    {
        if (!value.HasValue || value <= 0 || value > MaxStoredQuantity || decimal.Round(value.Value, 6) != value)
            throw new BomException(400, "Validation failed.", new Dictionary<string, string[]> { [field] = ["Use a positive quantity with at most six decimal places."] });
        return value.Value;
    }

    public static decimal Scale(decimal requested, decimal basis, decimal component)
    {
        try { return checked(requested / basis * component); }
        catch (OverflowException) { throw new BomException(400, "Calculated quantity is too large."); }
    }
}
