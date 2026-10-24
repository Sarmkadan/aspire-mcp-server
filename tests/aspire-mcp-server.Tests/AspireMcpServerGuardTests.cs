using AspireMcpServer.Transport;

namespace AspireMcpServer.Tests;

public sealed class AspireMcpServerGuardTests
{
    [Fact]
    public void Constructor_MaxLogLinesZero_ThrowsArgumentOutOfRange()
    {
        var options = new AspireMcpServerOptions { MaxLogLines = 0 };

        Assert.Throws<ArgumentOutOfRangeException>(() => CreateServer(new McpToolRegistry(), options));
    }

    [Fact]
    public void Constructor_MaxLogLinesNegative_ThrowsArgumentOutOfRange()
    {
        var options = new AspireMcpServerOptions { MaxLogLines = -1 };

        Assert.Throws<ArgumentOutOfRangeException>(() => CreateServer(new McpToolRegistry(), options));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void Constructor_BlankServerName_ThrowsArgumentException(string serverName)
    {
        var options = new AspireMcpServerOptions { ServerName = serverName };

        Assert.Throws<ArgumentException>(() => CreateServer(new McpToolRegistry(), options));
    }

    [Fact]
    public void Constructor_HttpTransportWithRelativePath_ThrowsArgumentException()
    {
        var options = new AspireMcpServerOptions { Transport = McpTransport.Http, HttpPath = "mcp" };

        var ex = Assert.Throws<ArgumentException>(() => CreateServer(new McpToolRegistry(), options));

        Assert.Contains("must start with '/'", ex.Message);
    }

    [Fact]
    public async Task Constructor_StdioTransportWithRelativePath_DoesNotThrow()
    {
        // The path is only meaningful for HTTP, so stdio servers ignore it.
        var options = new AspireMcpServerOptions { Transport = McpTransport.Stdio, HttpPath = "mcp" };

        await using var _ = CreateServer(new McpToolRegistry(), options);
    }

    [Fact]
    public async Task StartAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        var server = CreateServer(new McpToolRegistry(), new AspireMcpServerOptions());
        await server.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => server.StartAsync());
    }

    [Fact]
    public async Task StopAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        var server = CreateServer(new McpToolRegistry(), new AspireMcpServerOptions());
        await server.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => server.StopAsync());
    }

    [Fact]
    public async Task StartAsync_AlreadyStarted_ThrowsInvalidOperationException()
    {
        await using var server = CreateServer(new McpToolRegistry(), new AspireMcpServerOptions());
        await server.StartAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => server.StartAsync());

        Assert.Contains("already started", ex.Message);
        Assert.True(server.IsStarted);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void TryGet_BlankName_ThrowsArgumentException(string name)
    {
        var registry = new McpToolRegistry();

        Assert.Throws<ArgumentException>(() => registry.TryGet(name, out _));
    }

    [Fact]
    public void TryGet_NullName_ThrowsArgumentException()
    {
        var registry = new McpToolRegistry();

        Assert.Throws<ArgumentException>(() => registry.TryGet(null!, out _));
    }

    private static AspireMcpServer CreateServer(IMcpToolRegistry tools, AspireMcpServerOptions options)
    {
        // Input ends immediately, so a started transport never touches the console.
        return new AspireMcpServer(
            new InMemoryAppModelProvider("test"),
            tools,
            options,
            commander: null,
            static dispatcher => new StdioTransport(dispatcher, TextReader.Null, TextWriter.Null));
    }
}
