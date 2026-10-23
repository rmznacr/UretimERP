namespace UretimERP.Modules.Inventory;

public static class InventoryRules
{
    public const decimal MaxQuantity = 99999999999999.999999m;

    public static decimal Positive(decimal? quantity, string field = "quantity")
    {
        if (!quantity.HasValue || quantity <= 0 || quantity > MaxQuantity || decimal.Round(quantity.Value, 6) != quantity)
            throw Invalid(field, "Use a positive quantity with at most six decimal places.");
        return quantity.Value;
    }

    public static decimal Signed(decimal? quantity)
    {
        if (!quantity.HasValue || quantity == 0 || quantity > MaxQuantity || quantity < -MaxQuantity || decimal.Round(quantity.Value, 6) != quantity)
            throw Invalid("quantity", "Use a nonzero signed quantity with at most six decimal places.");
        return quantity.Value;
    }

    public static void Apply(StockBalance balance, decimal onHandDelta, decimal reservedDelta)
    {
        decimal onHand, reserved;
        try { onHand = checked(balance.OnHand + onHandDelta); reserved = checked(balance.Reserved + reservedDelta); }
        catch (OverflowException) { throw Invalid("quantity", "Resulting balance is too large."); }
        if (onHand < 0) throw Conflict("Insufficient physical stock.");
        if (reserved < 0) throw Conflict("Reservation amount is inconsistent.");
        if (onHand < reserved) throw Conflict("Insufficient available stock.");
        if (onHand > MaxQuantity || reserved > MaxQuantity) throw Invalid("quantity", "Resulting balance is too large.");
        balance.OnHand = onHand;
        balance.Reserved = reserved;
        balance.UpdatedAtUtc = DateTime.UtcNow;
    }

    public static (int Page, int PageSize) Paging(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100 || page - 1 > int.MaxValue / pageSize)
            throw Invalid("page", "Use page >= 1 and pageSize 1–100.");
        return (page, pageSize);
    }

    public static string Key(string? value)
    {
        var key = value?.Trim() ?? "";
        if (key.Length is < 8 or > 100 || key.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.')))
            throw Invalid("idempotencyKey", "Use 8–100 ASCII letters, digits, hyphen, underscore or dot.");
        return key;
    }

    public static string? Text(string? value, string field, int maxLength, bool required = false)
    {
        var text = value?.Trim();
        if ((required && string.IsNullOrWhiteSpace(text)) || text?.Length > maxLength)
            throw Invalid(field, required ? $"Enter 1–{maxLength} characters." : $"Use at most {maxLength} characters.");
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    public static InventoryException Invalid(string field, string message) => new(400, "Validation failed.",
        new Dictionary<string, string[]> { [field] = [message] });
    public static InventoryException Conflict(string message) => new(409, message);
}
