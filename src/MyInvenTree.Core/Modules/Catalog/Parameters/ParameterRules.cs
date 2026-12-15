using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using MyInvenTree.Core.Modules.Catalog.Parts;

namespace MyInvenTree.Core.Modules.Catalog.Parameters;

public sealed class ParameterValidation(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

public sealed record ParameterDefinition(string Name, string Description, string Units,
    string Choices, bool Checkbox, int UniqueMode, bool Enabled);
public sealed record ParameterValue(string Data, decimal? DataNumeric);

/// <summary>
/// Part-only parameter policy. Values and numeric projections are exact decimals,
/// not floating point. Only the explicitly listed physical-unit spellings are
/// supported; this is not a replacement for the whole Pint registry.
/// </summary>
public static class ParameterRules
{
    public const string ModelType = "part.part";
    public const int NameLength = 100, DescriptionLength = 250, UnitsLength = 25,
        ChoicesLength = 5000, ValueLength = 500, NoteLength = 500;
    public const decimal NumericRelativeTolerance = 0.000000001m;
    private static readonly BigInteger MaxCoefficient = (BigInteger.One << 96) - 1;
    private static readonly Regex Number = new(
        @"\A(?<number>[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?)\s*(?<unit>\S.*)?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex Numeric = new(
        @"\A(?<sign>[+-]?)(?<whole>[0-9]*)(?:\.(?<fraction>[0-9]*))?(?:[eE](?<exponent>[+-]?[0-9]+))?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    // Factor = 10^Power in the indicated dimension. Case matters: e.g. mL is
    // not ML. No custom units, offset units or inferred engineering aliases.
    private static readonly Dictionary<string, (string Dimension, int Power)> Units = new(StringComparer.Ordinal)
    {
        ["m"] = ("length", 0), ["cm"] = ("length", -2), ["mm"] = ("length", -3),
        ["kg"] = ("mass", 0), ["g"] = ("mass", -3), ["mg"] = ("mass", -6),
        ["L"] = ("volume", 0), ["mL"] = ("volume", -3),
        ["s"] = ("time", 0), ["A"] = ("current", 0), ["V"] = ("voltage", 0),
        ["ohm"] = ("resistance", 0), ["R"] = ("resistance", 0),
        ["F"] = ("capacitance", 0), ["µF"] = ("capacitance", -6),
        ["Hz"] = ("frequency", 0), ["W"] = ("power", 0),
        ["m/s"] = ("speed", 0), ["kg/m^3"] = ("density", 0)
    };

    public static bool IsPartModel(string? model) => model is "part" or ModelType;
    public static bool IsSupportedUnit(string unit) => unit.Length == 0 || Units.ContainsKey(unit);

    public static string Text(string? value, string field, int max, bool allowBlank = true)
    {
        if (value is null) throw new ParameterValidation(field, "This field may not be null.");
        var result = value.Trim();
        if (!PartRules.ValidText(result, max))
            throw new ParameterValidation(field, $"Invalid string or more than {max} characters.");
        if (!allowBlank && result.Length == 0)
            throw new ParameterValidation(field, "This field may not be blank.");
        return result;
    }

    public static string[] SplitChoices(string choices) => choices.Split(',',
        StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public static ParameterDefinition ValidateTemplate(ParameterDefinition definition)
    {
        var d = definition with
        {
            Name = Text(definition.Name, "name", NameLength, false),
            Description = Text(definition.Description, "description", DescriptionLength),
            Units = Text(definition.Units, "units", UnitsLength),
            Choices = Text(definition.Choices, "choices", ChoicesLength)
        };
        if (d.UniqueMode is < 0 or > 2) throw new ParameterValidation("unique", "Invalid choice.");
        if (d.Checkbox && d.Units.Length > 0)
            throw new ParameterValidation("units", "Checkbox parameters cannot have units");
        if (d.Checkbox && d.Choices.Length > 0)
            throw new ParameterValidation("choices", "Checkbox parameters cannot have choices");
        if (!IsSupportedUnit(d.Units))
            throw new ParameterValidation("units", "Physical unit is not supported in Task 13.");
        var choices = SplitChoices(d.Choices);
        if (choices.Distinct(StringComparer.Ordinal).Count() != choices.Length)
            throw new ParameterValidation("choices", "Choices must be unique");
        return d;
    }

    /// <summary>Validate and project a manual value or category default. Blank
    /// defaults (including copied defaults) are explicitly permitted; manual
    /// values are not. The caller owns template enablement and authorization.</summary>
    public static ParameterValue ValidateValue(ParameterDefinition definition, string? raw,
        bool categoryDefault = false)
    {
        var field = categoryDefault ? "default_value" : "data";
        var data = Text(raw, field, ValueLength, categoryDefault);
        if (data.Length == 0) return new(data, null);
        var choices = SplitChoices(definition.Choices);
        if (choices.Length != 0 && !choices.Contains(data, StringComparer.Ordinal))
            throw new ParameterValidation(field, "Invalid choice for parameter value");
        if (definition.Checkbox)
        {
            var value = data.ToLowerInvariant();
            if (value is "true" or "1" or "yes" or "y" or "on" or "t" or "ok")
                return new("True", 1m);
            if (value is "false" or "0" or "no" or "n" or "off" or "f")
                return new("False", 0m);
            throw new ParameterValidation(field, "Must be a valid boolean.");
        }
        if (definition.Units.Length != 0)
        {
            if (!TryConvert(data, definition.Units, out var converted))
                throw new ParameterValidation(field, "Invalid physical value or incompatible units.");
            return new(data, converted);
        }
        var numeric = Number.Match(data);
        if (numeric.Success && !numeric.Groups["unit"].Success)
        {
            if (!TryExactDecimal(numeric.Groups["number"].Value, 0, out var result))
                throw new ParameterValidation(field, "Numeric value is outside the supported decimal range.");
            return new(data, result);
        }
        if (data.ToLowerInvariant() is "nan" or "+nan" or "-nan" or "inf" or "+inf" or "-inf"
            or "infinity" or "+infinity" or "-infinity")
            throw new ParameterValidation(field, "Numeric value must be finite.");
        return new(data, null);
    }

    public static bool TryConvert(string value, string target, out decimal result)
    {
        result = 0;
        if (value.Length > ValueLength || !Units.TryGetValue(target, out var destination)) return false;
        var match = Number.Match(value.Trim());
        if (!match.Success) return false;
        var unit = match.Groups["unit"].Value.Trim();
        var source = destination;
        if (unit.Length > 0 && (!Units.TryGetValue(unit, out source) || source.Dimension != destination.Dimension))
            return false;
        return TryExactDecimal(match.Groups["number"].Value, source.Power - destination.Power, out result);
    }

    // decimal.TryParse may silently round a 29+ digit coefficient or underflow
    // nonzero input to zero. Parse the exact decimal coefficient and exponent,
    // normalize trailing zeroes and reject anything not exactly representable.
    private static bool TryExactDecimal(string text, int shift, out decimal value)
    {
        value = 0;
        var match = Numeric.Match(text);
        if (!match.Success) return false;
        var whole = match.Groups["whole"].Value;
        var fraction = match.Groups["fraction"].Value;
        if (whole.Length + fraction.Length == 0) return false;
        var exponent = 0;
        if (match.Groups["exponent"].Success &&
            (!int.TryParse(match.Groups["exponent"].Value, NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out exponent) || exponent is < -1000 or > 1000)) return false;
        var coefficient = BigInteger.Parse(whole + fraction, CultureInfo.InvariantCulture);
        if (coefficient.IsZero) return true;
        var scale = fraction.Length - exponent - shift;
        while (scale > 0 && coefficient % 10 == 0) { coefficient /= 10; --scale; }
        if (scale < 0)
        {
            if (scale < -28) return false;
            coefficient *= BigInteger.Pow(10, -scale);
            scale = 0;
        }
        if (scale > 28 || coefficient > MaxCoefficient) return false;
        var mask = new BigInteger(uint.MaxValue);
        value = new decimal(unchecked((int)(uint)(coefficient & mask)),
            unchecked((int)(uint)((coefficient >> 32) & mask)),
            unchecked((int)(uint)((coefficient >> 64) & mask)),
            match.Groups["sign"].Value == "-", (byte)scale);
        return true;
    }

    private static (BigInteger Coefficient, int Scale) Parts(decimal value)
    {
        var bits = decimal.GetBits(value);
        var coefficient = new BigInteger((uint)bits[0]) |
            (new BigInteger((uint)bits[1]) << 32) | (new BigInteger((uint)bits[2]) << 64);
        return (bits[3] < 0 ? -coefficient : coefficient, (bits[3] >> 16) & 0xff);
    }

    /// <summary>Source-backed inclusive candidate-relative range. Zero is
    /// exact; BigInteger arithmetic avoids overflow and tiny-value underflow
    /// when computing abs(candidate) * 1e-9 or subtracting opposite signs.</summary>
    public static bool NumericDuplicate(decimal candidate, decimal existing)
    {
        var (a, aScale) = Parts(candidate);
        var (b, bScale) = Parts(existing);
        var scale = Math.Max(aScale, bScale);
        a *= BigInteger.Pow(10, scale - aScale);
        b *= BigInteger.Pow(10, scale - bScale);
        return BigInteger.Abs(a - b) * 1_000_000_000 <= BigInteger.Abs(a);
    }

    // The database-generated lower(data) key is authoritative for text
    // uniqueness. The caller must compare it in the same transaction and use
    // the catalog write lock; neither mode is a global unique index on all rows.
    public static bool RequiresUniqueValue(ParameterDefinition definition) => definition.UniqueMode is 1 or 2;
}
