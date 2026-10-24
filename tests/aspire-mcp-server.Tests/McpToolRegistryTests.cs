using System.Collections.Concurrent;
using System.Text.Json;
using AspireMcpServer;

namespace AspireMcpServer.Tests;

public sealed class McpToolRegistryTests
{
    private static readonly McpToolHandler _noOpHandler =
        (_, _) => Task.FromResult(JsonDocument.Parse("{}").RootElement.Clone());

    [Fact]
    public void Register_NewTool_AppearsInTools()
    {
        var registry = new McpToolRegistry();
        var descriptor = CreateDescriptor("list_resources");

        registry.Register(descriptor);

        Assert.Contains(descriptor, registry.Tools);
    }

    [Fact]
    public void Register_DuplicateName_ThrowsInvalidOperationException()
    {
        var registry = new McpToolRegistry();
        registry.Register(CreateDescriptor("list_resources"));

        var ex = Assert.Throws<InvalidOperationException>(
            () => registry.Register(CreateDescriptor("list_resources")));

        Assert.Contains("list_resources", ex.Message);
        Assert.Single(registry.Tools);
    }

    [Fact]
    public void Register_Null_ThrowsArgumentNullException()
    {
        var registry = new McpToolRegistry();

        Assert.Throws<ArgumentNullException>(() => registry.Register(null!));
        Assert.Empty(registry.Tools);
    }

    [Fact]
    public void TryGet_KnownName_ReturnsDescriptor()
    {
        var registry = new McpToolRegistry();
        var descriptor = CreateDescriptor("get_logs");
        registry.Register(descriptor);

        var found = registry.TryGet("get_logs", out var result);

        Assert.True(found);
        Assert.Same(descriptor, result);
    }

    [Fact]
    public void TryGet_UnknownName_ReturnsFalseAndNull()
    {
        var registry = new McpToolRegistry();
        registry.Register(CreateDescriptor("get_logs"));

        var found = registry.TryGet("missing_tool", out var result);

        Assert.False(found);
        Assert.Null(result);
    }

    [Fact]
    public void Tools_MultipleRegistrations_PreservesRegistrationOrder()
    {
        var registry = new McpToolRegistry();
        string[] names = ["zeta", "alpha", "mike", "bravo", "yankee"];

        foreach (var name in names)
        {
            registry.Register(CreateDescriptor(name));
        }

        Assert.Equal(names, registry.Tools.Select(t => t.Name));
    }

    [Fact]
    public void Register_ConcurrentCalls_AllToolsRegistered()
    {
        var registry = new McpToolRegistry();
        const int count = 100;
        var errors = new ConcurrentBag<Exception>();

        Parallel.For(0, count, i =>
        {
            try
            {
                registry.Register(CreateDescriptor($"tool_{i}"));
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        });

        Assert.Empty(errors);
        Assert.Equal(count, registry.Tools.Count);
        Assert.Equal(count, registry.Tools.Select(t => t.Name).Distinct().Count());
        for (var i = 0; i < count; i++)
        {
            Assert.True(registry.TryGet($"tool_{i}", out _));
        }
    }

    private static McpToolDescriptor CreateDescriptor(string name) =>
        new(
            Name: name,
            Description: $"Test tool {name}",
            InputSchema: JsonDocument.Parse("{}").RootElement.Clone(),
            IsMutating: false,
            Handler: _noOpHandler);
}
