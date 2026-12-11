using System.Text.Json;
using AspireMcpServer;

namespace AspireMcpServer.Tests;

public sealed class McpToolDescriptorGuardTests
{
    private static readonly McpToolHandler _noOpHandler =
        (_, _) => Task.FromResult(JsonDocument.Parse("{}").RootElement.Clone());

    public static TheoryData<string?> InvalidNames => new()
    {
        null,
        "",
        "   ",
        "List Resources",
        "ListResources",
        "get-logs",
        new string('a', 65),
    };

    public static TheoryData<string> NonObjectSchemas => new()
    {
        "[]",
        "\"schema\"",
        "null",
        "42",
    };

    [Fact]
    public void Constructor_ValidSnakeCaseName_Succeeds()
    {
        var descriptor = CreateDescriptor(name: "list_resources");

        Assert.Equal("list_resources", descriptor.Name);
    }

    [Fact]
    public void Constructor_MaximumLengthName_Succeeds()
    {
        var name = new string('a', 64);

        var descriptor = CreateDescriptor(name: name);

        Assert.Equal(name, descriptor.Name);
    }

    [Theory]
    [MemberData(nameof(InvalidNames))]
    public void Constructor_InvalidName_ThrowsArgumentExceptionForName(string? name)
    {
        var ex = Assert.Throws<ArgumentException>(() => CreateDescriptor(name: name));

        Assert.Equal("Name", ex.ParamName);
    }

    [Fact]
    public void Constructor_NullHandler_ThrowsArgumentNullExceptionForHandler()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => new McpToolDescriptor(
            Name: "list_resources",
            Description: "Test tool",
            InputSchema: JsonDocument.Parse("{}").RootElement.Clone(),
            IsMutating: false,
            Handler: null!));

        Assert.Equal("Handler", ex.ParamName);
    }

    [Theory]
    [MemberData(nameof(NonObjectSchemas))]
    public void Constructor_NonObjectSchema_ThrowsArgumentExceptionForInputSchema(string json)
    {
        var schema = JsonDocument.Parse(json).RootElement.Clone();

        var ex = Assert.Throws<ArgumentException>(() => CreateDescriptor(schema: schema));

        Assert.Equal("InputSchema", ex.ParamName);
    }

    [Fact]
    public void Constructor_DefaultSchema_ThrowsArgumentExceptionForInputSchema()
    {
        var ex = Assert.Throws<ArgumentException>(() => CreateDescriptor(schema: default(JsonElement)));

        Assert.Equal("InputSchema", ex.ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_BlankDescription_ThrowsArgumentExceptionForDescription(string? description)
    {
        var ex = Assert.Throws<ArgumentException>(() => CreateDescriptor(description: description));

        Assert.Equal("Description", ex.ParamName);
    }

    [Fact]
    public void With_InvalidName_ThrowsArgumentException()
    {
        var valid = CreateDescriptor();

        var ex = Assert.Throws<ArgumentException>(() => valid with { Name = "Bad Name" });

        Assert.Equal("Name", ex.ParamName);
    }

    [Fact]
    public void With_WhitespaceDescription_ThrowsArgumentException()
    {
        var valid = CreateDescriptor();

        var ex = Assert.Throws<ArgumentException>(() => valid with { Description = "   " });

        Assert.Equal("Description", ex.ParamName);
    }

    [Fact]
    public void With_NullHandler_ThrowsArgumentNullException()
    {
        var valid = CreateDescriptor();

        var ex = Assert.Throws<ArgumentNullException>(() => valid with { Handler = null! });

        Assert.Equal("Handler", ex.ParamName);
    }

    [Fact]
    public void With_DefaultSchema_ThrowsArgumentException()
    {
        var valid = CreateDescriptor();

        var ex = Assert.Throws<ArgumentException>(() => valid with { InputSchema = default });

        Assert.Equal("InputSchema", ex.ParamName);
    }

    [Fact]
    public void With_ValidName_ReturnsCopyWithNewName()
    {
        var original = CreateDescriptor(name: "list_resources");

        var copy = original with { Name = "other_tool" };

        Assert.Equal("other_tool", copy.Name);
        Assert.Equal("list_resources", original.Name);
    }

    [Fact]
    public void Constructor_SchemaFromDocumentDisposedLater_RemainsUsable()
    {
        McpToolDescriptor descriptor;
        using (var document = JsonDocument.Parse("{\"type\":\"object\"}"))
        {
            descriptor = CreateDescriptor(schema: document.RootElement);
        }

        Assert.Equal("object", descriptor.InputSchema.GetProperty("type").GetString());
    }

    [Fact]
    public void Constructor_SchemaFromAlreadyDisposedDocument_ThrowsArgumentException()
    {
        JsonElement root;
        using (var document = JsonDocument.Parse("{\"type\":\"object\"}"))
        {
            root = document.RootElement;
        }

        var ex = Assert.Throws<ArgumentException>(() => CreateDescriptor(schema: root));

        Assert.Equal("InputSchema", ex.ParamName);
    }

    private static McpToolDescriptor CreateDescriptor(
        string? name = "list_resources",
        string? description = "Test tool",
        JsonElement? schema = null,
        McpToolHandler? handler = null) =>
        new(
            Name: name!,
            Description: description!,
            InputSchema: schema ?? JsonDocument.Parse("{}").RootElement.Clone(),
            IsMutating: false,
            Handler: handler ?? _noOpHandler);
}
