using System.Text.Json;
using AspireMcpServer.Tools;

namespace AspireMcpServer.Tests.Tools;

public sealed class BuiltInToolsTests
{
    [Theory]
    [InlineData("registry")]
    [InlineData("appModel")]
    [InlineData("options")]
    public void RegisterAll_NullArguments_Throw(string nullArgument)
    {
        var registry = new McpToolRegistry();
        var appModel = new InMemoryAppModelProvider("test-app");
        var options = new AspireMcpServerOptions();

        var exception = Assert.Throws<ArgumentNullException>(() => BuiltInTools.RegisterAll(
            nullArgument == "registry" ? null! : registry,
            nullArgument == "appModel" ? null! : appModel,
            nullArgument == "options" ? null! : options));

        Assert.Equal(nullArgument, exception.ParamName);
    }

    [Fact]
    public void RegisterAll_ReadOnly_RegistersExactlyReadOnlyNames()
    {
        var registry = new McpToolRegistry();

        BuiltInTools.RegisterAll(registry, new InMemoryAppModelProvider("test-app"), new AspireMcpServerOptions());

        var names = RegisteredNames(registry);
        Assert.Equal(Sorted(BuiltInTools.ReadOnlyToolNames), names);
        foreach (var mutating in BuiltInTools.MutatingToolNames)
        {
            Assert.DoesNotContain(mutating, names);
        }
    }

    [Fact]
    public void RegisterAll_WithMutations_RegistersBothNameLists()
    {
        var registry = new McpToolRegistry();
        var options = new AspireMcpServerOptions { AllowMutations = true };

        BuiltInTools.RegisterAll(
            registry,
            new InMemoryAppModelProvider("test-app"),
            options,
            new NoOpResourceCommander());

        var expected = BuiltInTools.ReadOnlyToolNames.Concat(BuiltInTools.MutatingToolNames);
        Assert.Equal(Sorted(expected), RegisteredNames(registry));
    }

    [Fact]
    public void RegisterAll_MutationsWithoutCommander_ThrowsAndRegistersNothing()
    {
        var registry = new McpToolRegistry();
        var options = new AspireMcpServerOptions { AllowMutations = true };

        Assert.Throws<InvalidOperationException>(() =>
            BuiltInTools.RegisterAll(registry, new InMemoryAppModelProvider("test-app"), options));

        Assert.Empty(registry.Tools);
    }

    [Fact]
    public void RegisterAll_CalledTwice_DoesNotDuplicate()
    {
        var registry = new McpToolRegistry();
        var appModel = new InMemoryAppModelProvider("test-app");
        var commander = new NoOpResourceCommander();
        var options = new AspireMcpServerOptions { AllowMutations = true };

        BuiltInTools.RegisterAll(registry, appModel, options, commander);
        BuiltInTools.RegisterAll(registry, appModel, options, commander);

        var expected = BuiltInTools.ReadOnlyToolNames.Concat(BuiltInTools.MutatingToolNames);
        Assert.Equal(Sorted(expected), RegisteredNames(registry));
    }

    [Fact]
    public void RegisterAll_PreRegisteredCustomTool_IsKept()
    {
        var registry = new McpToolRegistry();
        var custom = new McpToolDescriptor(
            "get_logs",
            "Custom logs tool registered before the built-ins.",
            ToolSchemas.Empty,
            IsMutating: false,
            Handler: (_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { custom = true })));
        registry.Register(custom);

        BuiltInTools.RegisterAll(registry, new InMemoryAppModelProvider("test-app"), new AspireMcpServerOptions());

        Assert.True(registry.TryGet("get_logs", out var found));
        Assert.Same(custom, found);
    }

    private static string[] RegisteredNames(IMcpToolRegistry registry) =>
        Sorted(registry.Tools.Select(t => t.Name));

    private static string[] Sorted(IEnumerable<string> names) =>
        names.Order(StringComparer.Ordinal).ToArray();
}
