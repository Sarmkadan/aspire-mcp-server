using System.Text.Json;
using AspireMcpServer.Tools;

namespace AspireMcpServer.Tests.Tools;

public sealed class ToolSchemasRequiredStringTests
{
    [Fact]
    public void GetRequiredString_ValidValue_ReturnsItUnchanged()
    {
        var arguments = JsonSerializer.SerializeToElement(new { resourceName = " api " });

        var result = ToolSchemas.GetRequiredString(arguments, "resourceName");

        Assert.Equal(" api ", result);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void GetRequiredString_BlankValue_Throws(string value)
    {
        var arguments = JsonSerializer.SerializeToElement(new { resourceName = value });

        var exception = Assert.Throws<ArgumentException>(
            () => ToolSchemas.GetRequiredString(arguments, "resourceName"));

        Assert.Equal("resourceName", exception.ParamName);
        Assert.Contains("empty or whitespace", exception.Message);
    }

    [Fact]
    public void GetRequiredString_257Characters_Throws()
    {
        var arguments = JsonSerializer.SerializeToElement(new { resourceName = new string('a', 257) });

        var exception = Assert.Throws<ArgumentException>(
            () => ToolSchemas.GetRequiredString(arguments, "resourceName"));

        Assert.Equal("resourceName", exception.ParamName);
    }

    [Fact]
    public void GetRequiredString_256Characters_Succeeds()
    {
        var value = new string('a', 256);
        var arguments = JsonSerializer.SerializeToElement(new { resourceName = value });

        var result = ToolSchemas.GetRequiredString(arguments, "resourceName");

        Assert.Equal(value, result);
    }

    [Fact]
    public void GetRequiredString_ControlCharacter_ThrowsWithoutEchoingValue()
    {
        var arguments = JsonSerializer.SerializeToElement(new { resourceName = "a\nb" });

        var exception = Assert.Throws<ArgumentException>(
            () => ToolSchemas.GetRequiredString(arguments, "resourceName"));

        Assert.Equal("resourceName", exception.ParamName);
        Assert.Contains("control characters", exception.Message);
        Assert.DoesNotContain("a\nb", exception.Message);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"resourceName":null}""")]
    [InlineData("""{"resourceName":5}""")]
    [InlineData("[]")]
    public void GetRequiredString_MissingOrWrongKind_Throws(string json)
    {
        using var document = JsonDocument.Parse(json);

        var exception = Assert.Throws<ArgumentException>(
            () => ToolSchemas.GetRequiredString(document.RootElement, "resourceName"));

        Assert.Equal("resourceName", exception.ParamName);
    }

    [Fact]
    public void ResourceNameSchema_DeclaresLengthBounds()
    {
        var resourceName = ToolSchemas.ResourceName
            .GetProperty("properties")
            .GetProperty("resourceName");

        Assert.Equal(1, resourceName.GetProperty("minLength").GetInt32());
        Assert.Equal(ToolSchemas.MaxStringArgumentLength, resourceName.GetProperty("maxLength").GetInt32());
    }

    [Fact]
    public async Task StopResource_BlankName_DoesNotReachCommander()
    {
        var commander = new NoOpResourceCommander();
        var stop = ResourceCommandTools.Create(commander).Single(t => t.Name == ResourceCommandTools.StopName);
        var arguments = JsonSerializer.SerializeToElement(new { resourceName = "  " });

        await Assert.ThrowsAsync<ArgumentException>(
            () => stop.Handler(arguments, CancellationToken.None));

        Assert.Empty(commander.Calls);
    }
}
