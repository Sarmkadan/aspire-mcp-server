using System.Text;
using AspireMcpServer.Protocol;
using AspireMcpServer.Tools;
using AspireMcpServer.Transport;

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

    [Fact]
    public async Task DisposeAsync_TransportFaulted_DoesNotThrow()
    {
        var writer = new FaultingWriter();
        var server = CreateServerWithStreams(new BlockingReader(_pingLine), writer);
        await server.StartAsync();
        await writer.Hit.WaitAsync(TimeSpan.FromSeconds(5));

        await server.DisposeAsync();

        Assert.False(server.IsStarted);
    }

    [Fact]
    public async Task StopAsync_TransportFaulted_DoesNotThrowAndExposesTransportError()
    {
        var writer = new FaultingWriter();
        await using var server = CreateServerWithStreams(new BlockingReader(_pingLine), writer);
        await server.StartAsync();
        await writer.Hit.WaitAsync(TimeSpan.FromSeconds(5));

        await server.StopAsync();

        var error = Assert.IsType<IOException>(server.TransportError);
        Assert.Equal("Broken pipe", error.Message);
        Assert.False(server.IsStarted);
    }

    [Fact]
    public async Task StopAsync_CallerTokenCanceledWhileWaiting_ThrowsThenSecondStopWaits()
    {
        await using var server = CreateServerWithStreams(new BlockingReader(), TextWriter.Null);
        await server.StartAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        // Whether the wait completes or is canceled depends on timing; any other exception is a failure.
        var ex = await Record.ExceptionAsync(() => server.StopAsync(cts.Token));
        Assert.True(ex is null or OperationCanceledException, $"Unexpected exception: {ex}");
        Assert.False(server.IsStarted);

        await server.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Null(server.TransportError);
    }

    [Fact]
    public async Task TransportError_CleanShutdown_IsNull()
    {
        await using var server = CreateServerWithStreams(new BlockingReader(), TextWriter.Null);
        await server.StartAsync();

        await server.StopAsync();

        Assert.Null(server.TransportError);
    }

    private const string _pingLine = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n";

    private static AspireMcpServer CreateServer(
        out McpToolRegistry tools,
        AspireMcpServerOptions options,
        IResourceCommander? commander = null)
    {
        tools = new McpToolRegistry();
        return new AspireMcpServer(new InMemoryAppModelProvider("test"), tools, options, commander);
    }

    private static AspireMcpServer CreateServerWithStreams(TextReader reader, TextWriter writer)
    {
        return new AspireMcpServer(
            new InMemoryAppModelProvider("test"),
            new McpToolRegistry(),
            new AspireMcpServerOptions(),
            commander: null,
            dispatcher => new StdioTransport(dispatcher, reader, writer));
    }

    /// <summary>Returns <paramref name="firstChunk"/> once, then never completes a read and ignores cancellation.</summary>
    private sealed class BlockingReader(string? firstChunk = null) : TextReader
    {
        private string? _pending = firstChunk;

        public override Task<int> ReadAsync(char[] buffer, int index, int count)
        {
            if (_pending is { } chunk)
            {
                _pending = null;
                chunk.CopyTo(0, buffer, index, chunk.Length);
                return Task.FromResult(chunk.Length);
            }

            return new TaskCompletionSource<int>().Task;
        }
    }

    /// <summary>Fails every write with an <see cref="IOException"/> the way a closed pipe does.</summary>
    private sealed class FaultingWriter : TextWriter
    {
        private readonly TaskCompletionSource _hit = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Hit => _hit.Task;

        public override Encoding Encoding => Encoding.UTF8;

        public override Task WriteAsync(string? value)
        {
            _hit.TrySetResult();
            throw new IOException("Broken pipe");
        }
    }
}
