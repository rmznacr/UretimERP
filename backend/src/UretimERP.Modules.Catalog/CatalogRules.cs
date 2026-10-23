using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace UretimERP.Modules.Catalog;

public static partial class CatalogRules
{
    [GeneratedRegex("^[A-Z0-9][A-Z0-9._-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    public static string NormalizeCode(string? value, string field, int maxLength)
    {
        var normalized = value?.Trim().ToUpperInvariant() ?? "";
        if (normalized.Length is < 1 || normalized.Length > maxLength || !CodePattern().IsMatch(normalized))
            throw Invalid(field, $"Use 1–{maxLength} letters, digits, dot, underscore or hyphen; start with a letter or digit.");
        return normalized;
    }

    public static string RequiredText(string? value, string field, int maxLength)
    {
        var text = value?.Trim() ?? "";
        if (text.Length is < 1 || text.Length > maxLength)
            throw Invalid(field, $"Enter 1–{maxLength} characters.");
        return text;
    }

    public static string? OptionalText(string? value, string field, int maxLength)
    {
        var text = value?.Trim();
        if (text?.Length > maxLength) throw Invalid(field, $"Use at most {maxLength} characters.");
        return string.IsNullOrEmpty(text) ? null : text;
    }

    public static string? Email(string? value)
    {
        var email = OptionalText(value, "email", 254);
        if (email is not null && !new EmailAddressAttribute().IsValid(email))
            throw Invalid("email", "Enter a valid email address.");
        return email;
    }

    public static bool RequiredActive(bool? value) => value ?? throw Invalid("isActive", "Choose an active state.");

    public static (int Page, int PageSize) Paging(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > 100 || page - 1 > int.MaxValue / pageSize)
            throw Invalid("page", "Page must be at least 1 and pageSize must be 1–100.");
        return (page, pageSize);
    }

    public static CatalogException Invalid(string field, string message) =>
        new(400, "Validation failed.", new Dictionary<string, string[]> { [field] = [message] });
}
