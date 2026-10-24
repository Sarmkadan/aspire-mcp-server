using AspireMcpServer.Tools;

namespace AspireMcpServer.Tests;

public sealed class AspireMcpServerTests
{
    [Fact]
    public async Task StartAsync_ReadOnlyOptions_RegistersReadOnlyToolsOnly()
    {
        await using var server = CreateServer(out var tools, new AspireMcpServerOptions());

        await server.StartAsync();

        Assert.True(server.IsStarted);
        Assert.Equal(BuiltInTools.ReadOnlyToolNames.OrderBy(n => n), tools.Tools.Select(t => t.Name).OrderBy(n => n));
    }

    [Fact]
    public async Task StartAsync_AllowMutationsWithCommander_RegistersMutatingTools()
    {
        var options = new AspireMcpServerOptions { AllowMutations = true };
        await using var server = CreateServer(out var tools, options, new NoOpResourceCommander());

        await server.StartAsync();

        var names = tools.Tools.Select(t => t.Name).ToHashSet();
        foreach (var name in BuiltInTools.MutatingToolNames)
        {
            Assert.Contains(name, names);
        }
    }

    [Fact]
    public async Task StartAsync_AllowMutationsWithoutCommander_ThrowsAndStaysStopped()
    {
        var options = new AspireMcpServerOptions { AllowMutations = true };
        await using var server = CreateServer(out _, options);

        await Assert.ThrowsAsync<InvalidOperationException>(() => server.StartAsync());
        Assert.False(server.IsStarted);
    }

    [Fact]
    public async Task StartAsync_CalledTwice_ThrowsInvalidOperation()
    {
        await using var server = CreateServer(out _, new AspireMcpServerOptions());
        await server.StartAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => server.StartAsync());
        Assert.True(server.IsStarted);
    }

    [Fact]
    public async Task StartAsync_AfterStop_ThrowsInvalidOperation()
    {
        await using var server = CreateServer(out _, new AspireMcpServerOptions());
        await server.StartAsync();
        await server.StopAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => server.StartAsync());
        Assert.False(server.IsStarted);
    }

    [Fact]
    public async Task StartAsync_AfterDispose_ThrowsObjectDisposed()
    {
        var server = CreateServer(out _, new AspireMcpServerOptions());
        await server.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => server.StartAsync());
    }

    [Fact]
    public async Task StartAsync_HttpTransport_ThrowsNotSupportedAndStaysStopped()
    {
        var tools = new McpToolRegistry();
        await using var server = new AspireMcpServer(
            new InMemoryAppModelProvider("test"),
            tools,
            new AspireMcpServerOptions { Transport = McpTransport.Http });

        await Assert.ThrowsAsync<NotSupportedException>(() => server.StartAsync());
        Assert.False(server.IsStarted);
        Assert.Empty(tools.Tools);
    }

    [Fact]
    public async Task StopAsync_NotStarted_DoesNothing()
    {
        await using var server = CreateServer(out _, new AspireMcpServerOptions());

        await server.StopAsync();

        Assert.False(server.IsStarted);
        Assert.False(server.ShutdownToken.IsCancellationRequested);
    }

    [Fact]
    public async Task StopAsync_Started_MarksStoppedAndCancelsShutdownToken()
    {
        await using var server = CreateServer(out _, new AspireMcpServerOptions());
        await server.StartAsync();
        var token = server.ShutdownToken;

        await server.StopAsync();

        Assert.False(server.IsStarted);
        Assert.True(token.IsCancellationRequested);
    }

    [Fact]
    public async Task DisposeAsync_Started_StopsServer()
    {
        var server = CreateServer(out _, new AspireMcpServerOptions());
        await server.StartAsync();
        var token = server.ShutdownToken;

        await server.DisposeAsync();

        Assert.False(server.IsStarted);
        Assert.True(token.IsCancellationRequested);
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_DoesNotThrow()
    {
        var server = CreateServer(out _, new AspireMcpServerOptions());

        await server.DisposeAsync();
        await server.DisposeAsync();
    }

    private static AspireMcpServer CreateServer(
        out McpToolRegistry tools,
        AspireMcpServerOptions options,
        IResourceCommander? commander = null)
    {
        tools = new McpToolRegistry();
        return new AspireMcpServer(new InMemoryAppModelProvider("test"), tools, options, commander);
    }
}
