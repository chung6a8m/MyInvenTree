namespace MyInvenTree.Api.Compatibility;

// Pinned common/currency.py default choice vocabulary. No currency exchange,
// pricing or settings mutation is enabled by exposing these display choices.
internal static class CompatibilityCurrencyCatalog
{
    public static IReadOnlyList<(string Code, string Name)> DefaultChoices { get; } =
        Array.AsReadOnly(new (string Code, string Name)[]
        {
            ("AUD", "Australian Dollar"), ("CAD", "Canadian Dollar"),
            ("CNY", "Chinese Yuan"), ("EUR", "Euro"),
            ("GBP", "British Pound"), ("JPY", "Japanese Yen"),
            ("NZD", "New Zealand Dollar"), ("USD", "US Dollar")
        });
}
