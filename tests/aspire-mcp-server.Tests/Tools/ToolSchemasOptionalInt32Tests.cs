using System.Globalization;
using System.Text.Json;
using AspireMcpServer.Tools;

namespace AspireMcpServer.Tests.Tools;

public sealed class ToolSchemasOptionalInt32Tests
{
    [Theory]
    [InlineData("5", 5)]
    [InlineData("5.0", 5)]
    [InlineData("5.000", 5)]
    [InlineData("1e2", 100)]
    [InlineData("-3", -3)]
    [InlineData("2147483647", 2147483647)]
    [InlineData("2147483647.0", 2147483647)]
    public void GetOptionalInt32_IntegralForms_ReturnValue(string raw, int expected)
    {
        var arguments = Arguments(Object(raw));

        var result = ToolSchemas.GetOptionalInt32(arguments, "maxLines");

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("0.1")]
    [InlineData("1e-1")]
    public void GetOptionalInt32_Fractional_Throws(string raw)
    {
        var arguments = Arguments(Object(raw));

        var exception = Assert.Throws<ArgumentException>(
            () => ToolSchemas.GetOptionalInt32(arguments, "maxLines"));

        Assert.Equal("maxLines", exception.ParamName);
        Assert.Contains("whole number", exception.Message);
    }

    [Theory]
    [InlineData("2147483648")]
    [InlineData("-2147483649")]
    [InlineData("1e400")]
    public void GetOptionalInt32_OutOfRange_Throws(string raw)
    {
        var arguments = Arguments(Object(raw));

        var exception = Assert.Throws<ArgumentException>(
            () => ToolSchemas.GetOptionalInt32(arguments, "maxLines"));

        Assert.Equal("maxLines", exception.ParamName);
        Assert.Contains("32-bit integer", exception.Message);
    }

    [Theory]
    [InlineData("\"5\"", "String")]
    [InlineData("true", "True")]
    [InlineData("[]", "Array")]
    [InlineData("{}", "Object")]
    public void GetOptionalInt32_WrongKind_ThrowsNamingKindWithoutValue(string raw, string expectedKind)
    {
        var arguments = Arguments(Object(raw));

        var exception = Assert.Throws<ArgumentException>(
            () => ToolSchemas.GetOptionalInt32(arguments, "maxLines"));

        Assert.Equal("maxLines", exception.ParamName);
        Assert.Contains("must be an integer", exception.Message);
        Assert.Contains(expectedKind, exception.Message);
        Assert.DoesNotContain("5", exception.Message);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"maxLines\":null}")]
    [InlineData("[5]")]
    [InlineData("5")]
    public void GetOptionalInt32_AbsentOrNull_ReturnsNull(string json)
    {
        var arguments = Arguments(json);

        var result = ToolSchemas.GetOptionalInt32(arguments, "maxLines");

        Assert.Null(result);
    }

    [Fact]
    public void GetOptionalInt32_UnderCommaDecimalCulture_StillParses()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var arguments = Arguments(Object("5.0"));

            var result = ToolSchemas.GetOptionalInt32(arguments, "maxLines");

            Assert.Equal(5, result);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    private static string Object(string rawValue) => $"{{\"maxLines\":{rawValue}}}";

    private static JsonElement Arguments(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
