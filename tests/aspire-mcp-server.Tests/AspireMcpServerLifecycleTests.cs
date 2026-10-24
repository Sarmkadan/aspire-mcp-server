using AspireMcpServer.Transport;

namespace AspireMcpServer.Tests;

public sealed class AspireMcpServerLifecycleTests
{
    [Theory]
    [InlineData("appModel")]
    [InlineData("tools")]
    [InlineData("options")]
    public void Constructor_NullArguments_ThrowArgumentNullException(string parameterName)
    {
        IAppModelProvider? appModel = parameterName == "appModel" ? null : new InMemoryAppModelProvider("test");
        IMcpToolRegistry? tools = parameterName == "tools" ? null : new McpToolRegistry();
        AspireMcpServerOptions? options = parameterName == "options" ? null : new AspireMcpServerOptions();

        var ex = Assert.Throws<ArgumentNullException>(() => new AspireMcpServer(appModel!, tools!, options!));

        Assert.Equal(parameterName, ex.ParamName);
    }

    [Fact]
    public async Task StartAsync_ReadOnlyOptions_RegistersOnlyReadOnlyTools()
    {
        await using var server = CreateServer(out var tools, new AspireMcpServerOptions());

        await server.StartAsync();

        var names = tools.Tools.Select(t => t.Name).ToHashSet();
        Assert.Contains("list_resources", names);
        Assert.Contains("get_resource", names);
        Assert.Contains("get_endpoints", names);
        Assert.Contains("get_logs", names);
        Assert.DoesNotContain("start_resource", names);
    }

    [Fact]
    public async Task StartAsync_AllowMutationsWithCommander_RegistersMutatingTools()
    {
        var options = new AspireMcpServerOptions { AllowMutations = true };
        await using var server = CreateServer(out var tools, options, new NoOpResourceCommander());

        await server.StartAsync();

        var names = tools.Tools.Select(t => t.Name).ToHashSet();
        Assert.Contains("start_resource", names);
        Assert.Contains("stop_resource", names);
        Assert.Contains("restart_resource", names);
    }

    [Fact]
    public async Task StartAsync_AllowMutationsWithoutCommander_ThrowsInvalidOperationException()
    {
        var options = new AspireMcpServerOptions { AllowMutations = true };
        await using var server = CreateServer(out _, options);

        await Assert.ThrowsAsync<InvalidOperationException>(() => server.StartAsync());

        Assert.False(server.IsStarted);
    }

    [Fact]
    public async Task StartAsync_CalledTwice_ThrowsInvalidOperationException()
    {
        await using var server = CreateServer(out _, new AspireMcpServerOptions());
        await server.StartAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => server.StartAsync());

        Assert.True(server.IsStarted);
    }

    [Fact]
    public async Task StopAsync_BeforeStart_DoesNotThrow()
    {
        await using var server = CreateServer(out _, new AspireMcpServerOptions());

        await server.StopAsync();

        Assert.False(server.IsStarted);
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_IsIdempotent()
    {
        var server = CreateServer(out _, new AspireMcpServerOptions());
        await server.StartAsync();

        await server.DisposeAsync();
        await server.DisposeAsync();

        Assert.False(server.IsStarted);
    }

    [Fact]
    public async Task StartAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        var server = CreateServer(out _, new AspireMcpServerOptions());
        await server.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => server.StartAsync());
    }

    private static AspireMcpServer CreateServer(
        out McpToolRegistry tools,
        AspireMcpServerOptions options,
        IResourceCommander? commander = null)
    {
        tools = new McpToolRegistry();

        // Input ends immediately, so the transport loop finishes on its own and never touches the console.
        return new AspireMcpServer(
            new InMemoryAppModelProvider("test"),
            tools,
            options,
            commander,
            static dispatcher => new StdioTransport(dispatcher, TextReader.Null, TextWriter.Null));
    }
}
