using MyInvenTree.Core.Modules.Catalog.Parameters;
using Xunit;

namespace MyInvenTree.UnitTests;

public sealed class ParameterRulesTests
{
    private static ParameterDefinition Definition(string units = "", string choices = "", bool checkbox = false,
        int unique = 0) => new("Example", "", units, choices, checkbox, unique, true);

    [Fact]
    public void TemplateValidation_EnforcesFieldsAndExactChoiceIdentity()
    {
        Assert.Equal("Example", ParameterRules.ValidateTemplate(Definition(choices: "red, RED")).Name);
        Assert.Equal("choices", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateTemplate(Definition(choices: "red, red"))).Field);
        Assert.Equal("units", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateTemplate(Definition(units: "mm", checkbox: true))).Field);
        Assert.Equal("choices", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateTemplate(Definition(choices: "yes", checkbox: true))).Field);
        Assert.Equal("unique", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateTemplate(Definition(unique: 3))).Field);
        Assert.Equal("units", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateTemplate(Definition(units: "custom-unknown"))).Field);
        Assert.True(ParameterRules.IsPartModel("part"));
        Assert.True(ParameterRules.IsPartModel("part.part"));
        Assert.False(ParameterRules.IsPartModel("auth.user"));
    }

    [Fact]
    public void Values_PreserveRawTextAndValidateChoicesAndBlankDefaults()
    {
        var d = Definition(choices: "red,blue");
        Assert.Equal(new ParameterValue("red", null), ParameterRules.ValidateValue(d, "red"));
        Assert.Equal("data", Assert.Throws<ParameterValidation>(() => ParameterRules.ValidateValue(d, "Red")).Field);
        Assert.Equal("default_value", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateValue(d, "green", categoryDefault: true)).Field);
        Assert.Equal(new ParameterValue("", null), ParameterRules.ValidateValue(d, "", categoryDefault: true));
        Assert.Equal("data", Assert.Throws<ParameterValidation>(() => ParameterRules.ValidateValue(d, "")).Field);
        Assert.Equal(new ParameterValue("True", 1m), ParameterRules.ValidateValue(Definition(checkbox: true), "true"));
        Assert.Equal(new ParameterValue("False", 0m), ParameterRules.ValidateValue(Definition(checkbox: true), "off"));
        Assert.Equal("data", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateValue(Definition(checkbox: true), "maybe")).Field);
        Assert.Equal(new ParameterValue("3.50", 3.50m), ParameterRules.ValidateValue(Definition(), "3.50"));
    }

    [Fact]
    public void Units_ExactConversionsAndIncompatibleValues()
    {
        var d = Definition(units: "mm");
        Assert.Equal(new ParameterValue("10 mm", 10m), ParameterRules.ValidateValue(d, "10 mm"));
        Assert.Equal(new ParameterValue("1 cm", 10m), ParameterRules.ValidateValue(d, "1 cm"));
        Assert.Equal(new ParameterValue("1e-2 m", 10m), ParameterRules.ValidateValue(d, "1e-2 m"));
        Assert.Equal(new ParameterValue("10", 10m), ParameterRules.ValidateValue(d, "10"));
        Assert.False(ParameterRules.TryConvert("1 kg", "mm", out _));
        Assert.False(ParameterRules.TryConvert("1 CM", "mm", out _));
        Assert.False(ParameterRules.TryConvert("NaN mm", "mm", out _));
        Assert.False(ParameterRules.TryConvert("Infinity mm", "mm", out _));
        Assert.False(ParameterRules.TryConvert("10 unknown", "mm", out _));
        Assert.Equal("default_value", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateValue(d, "1 kg", categoryDefault: true)).Field);
    }

    [Fact]
    public void DecimalBoundary_RejectsOverflowUnderflowAndSilentRounding()
    {
        Assert.True(ParameterRules.TryConvert("79228162514264337593543950335 mm", "mm", out var max));
        Assert.Equal(decimal.MaxValue, max);
        Assert.False(ParameterRules.TryConvert("79228162514264337593543950336 mm", "mm", out _));
        Assert.True(ParameterRules.TryConvert("1e-28 mm", "mm", out var min));
        Assert.Equal(0.0000000000000000000000000001m, min);
        Assert.False(ParameterRules.TryConvert("1e-29 mm", "mm", out _));
        Assert.False(ParameterRules.TryConvert("0.12345678901234567890123456789 mm", "mm", out _));
        Assert.False(ParameterRules.TryConvert("79228162514264337593543950335 cm", "mm", out _));
        Assert.Equal("data", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateValue(Definition(), "1e-29")).Field);
        Assert.Equal("data", Assert.Throws<ParameterValidation>(() =>
            ParameterRules.ValidateValue(Definition(), "NaN")).Field);
    }

    [Fact]
    public void NumericUniqueness_InclusiveRelativeBoundaryZeroAndExtremeValues()
    {
        Assert.True(ParameterRules.NumericDuplicate(10m, 10.00000001m));
        Assert.True(ParameterRules.NumericDuplicate(10m, 9.99999999m));
        Assert.False(ParameterRules.NumericDuplicate(10m, 10.000000010000000001m));
        Assert.False(ParameterRules.NumericDuplicate(10m, 9.999999989999999999m));
        Assert.True(ParameterRules.NumericDuplicate(-10m, -10.00000001m));
        Assert.False(ParameterRules.NumericDuplicate(-10m, -10.000000010000000001m));
        Assert.True(ParameterRules.NumericDuplicate(0m, 0m));
        Assert.False(ParameterRules.NumericDuplicate(0m, 0.0000000000000000000000000001m));
        Assert.True(ParameterRules.NumericDuplicate(decimal.MaxValue, decimal.MaxValue - 1m));
        Assert.False(ParameterRules.NumericDuplicate(decimal.MaxValue, decimal.MinValue));
        Assert.False(ParameterRules.NumericDuplicate(0.0000000000000000000000000001m,
            0.0000000000000000000000000002m));
    }
}
