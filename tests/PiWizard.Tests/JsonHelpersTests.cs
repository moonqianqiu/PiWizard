using System.Text.Json.Nodes;
using PiWizard.Core;

namespace PiWizard.Tests;

public class JsonHelpersTests
{
    private static JsonObject Parse(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void Long_returns_null_for_out_of_range_numbers_instead_of_throwing_or_clamping()
    {
        var hugeDecimal = new JsonObject { ["x"] = JsonValue.Create(decimal.MaxValue) };
        Assert.Null(J.Long(hugeDecimal, "x"));

        Assert.Null(J.Long(Parse("""{"x": 1e40}"""), "x"));
        Assert.Null(J.Long(Parse("""{"x": 999999999999999999999999999999}"""), "x"));
        Assert.Null(J.Long(Parse("""{"x": -1e40}"""), "x"));
        Assert.Null(J.Long(new JsonObject { ["x"] = JsonValue.Create(1.0e40) }, "x"));
    }

    [Fact]
    public void Decimal_returns_null_for_out_of_range_or_non_finite_numbers()
    {
        Assert.Null(J.Decimal(new JsonObject { ["x"] = JsonValue.Create(1.0e40) }, "x"));
        Assert.Null(J.Decimal(new JsonObject { ["x"] = JsonValue.Create(double.NaN) }, "x"));
        Assert.Null(J.Decimal(new JsonObject { ["x"] = JsonValue.Create(double.PositiveInfinity) }, "x"));
        Assert.Null(J.Decimal(Parse("""{"x": 1e400}"""), "x"));
    }

    [Fact]
    public void Long_and_Decimal_keep_normal_conversions()
    {
        Assert.Equal(123L, J.Long(Parse("""{"x": 123}"""), "x"));
        Assert.Equal(123L, J.Long(Parse("""{"x": "123"}"""), "x"));
        Assert.Equal(2L, J.Long(new JsonObject { ["x"] = JsonValue.Create(2.9m) }, "x"));
        Assert.Equal(2L, J.Long(new JsonObject { ["x"] = JsonValue.Create(2.9) }, "x"));
        Assert.Equal(1.25m, J.Decimal(Parse("""{"x": "1.25"}"""), "x"));
        Assert.Equal(1.25m, J.Decimal(Parse("""{"x": 1.25}"""), "x"));
        Assert.Null(J.Long(Parse("""{"x": true}"""), "x"));
        Assert.Null(J.Decimal(Parse("""{"x": true}"""), "x"));
    }

    [Fact]
    public void Long_accepts_long_MaxValue_and_rejects_above()
    {
        Assert.Equal(long.MaxValue, J.Long(new JsonObject { ["x"] = JsonValue.Create(long.MaxValue) }, "x"));
        Assert.Equal(long.MinValue, J.Long(new JsonObject { ["x"] = JsonValue.Create(long.MinValue) }, "x"));
        Assert.Null(J.Long(new JsonObject { ["x"] = JsonValue.Create(decimal.One * (long.MaxValue) + 1m) }, "x"));
    }
}