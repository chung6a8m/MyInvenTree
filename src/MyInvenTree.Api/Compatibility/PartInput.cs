using System.Globalization;
using System.Text.Json;
using MyInvenTree.Core.Modules.Catalog.Categories;
using MyInvenTree.Core.Modules.Catalog.Parts;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Api.Compatibility;

internal sealed class PartValidation(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

internal static class PartInput
{
    public const int MaxBodyBytes = 16384;
    public static readonly string[] EditableFields =
    [
        "name", "description", "IPN", "revision", "units", "keywords", "link", "category",
        "active", "assembly", "component", "purchaseable", "salable", "testable", "trackable",
        "virtual", "consumable", "is_template", "locked", "default_expiry", "minimum_stock", "maximum_stock"
    ];
    public static async Task<Dictionary<string, JsonElement>> Read(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength is > MaxBodyBytes) throw new PartValidation("non_field_errors", "Request body is too large.");
        var bytes = new byte[MaxBodyBytes + 1];
        var length = 0;
        while (length < bytes.Length)
        {
            var n = await request.Body.ReadAsync(bytes.AsMemory(length), ct);
            if (n == 0) break;
            length += n;
        }
        if (length > MaxBodyBytes) throw new PartValidation("non_field_errors", "Request body is too large.");
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (length == 0) return result;
        if (!request.HasJsonContentType()) throw new PartValidation("non_field_errors", "Expected JSON.");
        using var doc = JsonDocument.Parse(bytes.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 16 });
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new PartValidation("non_field_errors", "Expected a JSON object.");
        foreach (var field in doc.RootElement.EnumerateObject())
            if (!result.TryAdd(field.Name, field.Value.Clone()))
                throw new PartValidation("non_field_errors", "Duplicate field.");
        return result;
    }

    public static bool TryBool(string? value, out bool result)
    {
        result = value?.ToLowerInvariant() is "true" or "1" or "yes" or "y" or "on" or "t" or "ok";
        return result || value?.ToLowerInvariant() is "false" or "0" or "no" or "n" or "off" or "f";
    }
    public static bool Bool(JsonElement value, string key)
    {
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) return value.GetBoolean();
        if (value.ValueKind == JsonValueKind.String && TryBool(value.GetString(), out var parsed)) return parsed;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number is 0 or 1)
            return number == 1;
        throw new PartValidation(key, "Must be a valid boolean.");
    }
    public static bool TryId(string? value, out long id) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id) && CategoryRules.IsValidId(id);
    private static long? Category(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var id) && CategoryRules.IsValidId(id)) return id;
        if (value.ValueKind == JsonValueKind.String && TryId(value.GetString(), out id)) return id;
        throw new PartValidation("category", "Invalid choice");
    }
    private static string? Text(JsonElement value, string key, int max, bool nullable)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            if (nullable) return null;
            throw new PartValidation(key, "This field may not be null.");
        }
        if (value.ValueKind != JsonValueKind.String) throw new PartValidation(key, "Not a valid string.");
        var text = value.GetString()!.Trim();
        if (!PartRules.ValidText(text, max)) throw new PartValidation(key, $"Invalid string or more than {max} characters.");
        return text;
    }
    private static string? NumericText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.String => value.GetString(),
        _ => null
    };
    private static long Expiry(JsonElement value)
    {
        if (!long.TryParse(NumericText(value), NumberStyles.None, CultureInfo.InvariantCulture, out var result) ||
            result < 0 || result > CategoryRules.MaxId)
            throw new PartValidation("default_expiry", "A non-negative safe integer is required.");
        return result;
    }
    private static decimal Threshold(JsonElement value, string key)
    {
        if (!decimal.TryParse(NumericText(value), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var amount) || !PartRules.ValidThreshold(amount))
            throw new PartValidation(key, "A non-negative decimal with at most 19 digits and 6 decimal places is required.");
        return amount;
    }

    public static void Apply(CatalogPart part, Dictionary<string, JsonElement> input, bool creating, PartSettings settings)
    {
        if (creating && !input.ContainsKey("name")) throw new PartValidation("name", "This field is required.");
        foreach (var (key, value) in input)
        {
            switch (key)
            {
                case "name": part.Name = Text(value, key, 100, false)!; break;
                case "description": part.Description = Text(value, key, 250, false)!; break;
                case "IPN":
                    var ipn = Text(value, key, 100, false);
                    if (!creating && !settings.AllowEditIpn && ipn != part.InternalPartNumber)
                        throw new PartValidation(key, "Editing IPN is disabled.");
                    part.InternalPartNumber = ipn; break;
                case "revision":
                    var revision = Text(value, key, 100, true);
                    if (!settings.EnableRevision && revision != part.Revision)
                        throw new PartValidation(key, "Part revisions are disabled.");
                    part.Revision = revision; break;
                case "units":
                    var units = Text(value, key, 20, true);
                    if (!PartRules.ValidUnit(units)) throw new PartValidation(key, "Physical unit is not supported in Task 12.");
                    part.Units = units; break;
                case "keywords": part.Keywords = Text(value, key, 250, true); break;
                case "link":
                    var link = Text(value, key, 2000, true);
                    if (!PartRules.ValidLink(link)) throw new PartValidation(key, "Enter a valid URL.");
                    part.Link = link; break;
                case "category": part.CategoryId = Category(value); break;
                case "active": part.Active = Bool(value, key); break;
                case "assembly": part.Assembly = Bool(value, key); break;
                case "component": part.Component = Bool(value, key); break;
                case "purchaseable": part.Purchaseable = Bool(value, key); break;
                case "salable": part.Salable = Bool(value, key); break;
                case "testable": part.Testable = Bool(value, key); break;
                case "trackable": part.Trackable = Bool(value, key); break;
                case "virtual": part.Virtual = Bool(value, key); break;
                case "consumable": part.Consumable = Bool(value, key); break;
                case "is_template": part.IsTemplate = Bool(value, key); break;
                case "locked":
                    var locked = Bool(value, key);
                    if (!settings.EnableLocking && locked != part.Locked)
                        throw new PartValidation(key, "Part locking is disabled.");
                    part.Locked = locked; break;
                case "default_expiry": part.DefaultExpiry = Expiry(value); break;
                case "minimum_stock": part.MinimumStock = Threshold(value, key); break;
                case "maximum_stock": part.MaximumStock = Threshold(value, key); break;
                case "copy_category_parameters" when creating: _ = Bool(value, key); break;
                // Explicit absent relation defaults only. No effectful payload is accepted.
                case "default_location" or "responsible" or "revision_of" or "variant_of" when value.ValueKind == JsonValueKind.Null: break;
                default: throw new PartValidation(key, "This field is not supported in Task 12.");
            }
        }
        if (string.IsNullOrWhiteSpace(part.Name)) throw new PartValidation("name", "This field may not be blank.");
        if (!PartRules.ValidIpn(part.InternalPartNumber, settings.IpnRegex))
            throw new PartValidation("IPN", "IPN does not match the configured pattern.");
    }
}
