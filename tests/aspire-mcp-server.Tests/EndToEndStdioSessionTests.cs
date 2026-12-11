using System.IO.Pipelines;
using System.Text.Json;
using AspireMcpServer.Model;
using AspireMcpServer.Tools;
using AspireMcpServer.Transport;

namespace AspireMcpServer.Tests;

public sealed class EndToEndStdioSessionTests
{
    private static readonly TimeSpan _ioTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Session_InitializeHandshake_ReturnsServerInfoAndToolsCapability()
    {
        await using var session = await Session.StartAsync();

        await session.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"claude-desktop","version":"1.0.0"}}}""");

        using var init = await session.ReceiveAsync();
        var result = init.RootElement.GetProperty("result");
        Assert.Equal("e2e", result.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.Equal("1.2.3", result.GetProperty("serverInfo").GetProperty("version").GetString());
        Assert.False(string.IsNullOrEmpty(result.GetProperty("protocolVersion").GetString()));
        Assert.True(result.GetProperty("capabilities").TryGetProperty("tools", out _));

        // The notification must produce no output, so the next line on the wire is the ping response.
        await session.SendAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        await session.SendAsync("""{"jsonrpc":"2.0","id":2,"method":"ping"}""");

        using var ping = await session.ReceiveAsync();
        Assert.Equal(2, ping.RootElement.GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Session_ToolsList_ContainsReadOnlyToolsOnly()
    {
        await using var session = await Session.StartAsync();

        await session.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""");

        using var response = await session.ReceiveAsync();
        var tools = response.RootElement.GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
        var names = tools.Select(t => t.GetProperty("name").GetString()).ToList();

        foreach (var readOnly in BuiltInTools.ReadOnlyToolNames)
        {
            Assert.Contains(readOnly, names);
        }

        foreach (var mutating in BuiltInTools.MutatingToolNames)
        {
            Assert.DoesNotContain(mutating, names);
        }

        foreach (var tool in tools)
        {
            Assert.Equal(JsonValueKind.Object, tool.GetProperty("inputSchema").ValueKind);
        }
    }

    [Fact]
    public async Task Session_ListResources_ReturnsSeededResourcesWithSecretRedacted()
    {
        await using var session = await Session.StartAsync();

        await session.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"list_resources","arguments":{}}}""");

        var raw = await session.ReceiveRawAsync();
        using var response = JsonDocument.Parse(raw);
        var result = response.RootElement.GetProperty("result");
        Assert.False(result.GetProperty("isError").GetBoolean());

        using var payload = JsonDocument.Parse(result.GetProperty("content")[0].GetProperty("text").GetString()!);
        Assert.Equal("shop-aspire", payload.RootElement.GetProperty("applicationName").GetString());
        Assert.Equal(2, payload.RootElement.GetProperty("resources").GetArrayLength());

        Assert.DoesNotContain("super-secret-value", raw);
    }

    [Fact]
    public async Task Session_GetLogs_RespectsMaxLines()
    {
        await using var session = await Session.StartAsync();

        await session.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"get_logs","arguments":{"resourceName":"api","maxLines":2}}}""");

        using var response = await session.ReceiveAsync();
        var text = response.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
        using var payload = JsonDocument.Parse(text);
        var lines = payload.RootElement.GetProperty("lines").EnumerateArray().Select(l => l.GetString()).ToList();

        Assert.Equal(["l4", "l5"], lines);
    }

    [Fact]
    public async Task Session_UnknownTool_ReturnsInvalidParamsError()
    {
        await using var session = await Session.StartAsync();

        await session.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"does_not_exist","arguments":{}}}""");

        using var response = await session.ReceiveAsync();
        Assert.Equal(-32602, response.RootElement.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task Session_StopResourceWithoutMutations_IsUnknownTool()
    {
        await using var session = await Session.StartAsync();

        await session.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"stop_resource","arguments":{"resourceName":"api"}}}""");

        using var response = await session.ReceiveAsync();
        Assert.Equal(-32602, response.RootElement.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task Session_WithMutations_StopResourceReachesCommander()
    {
        var commander = new NoOpResourceCommander();
        var options = CreateOptions();
        options.AllowMutations = true;
        await using var session = await Session.StartAsync(options, commander);

        await session.SendAsync("""{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"stop_resource","arguments":{"resourceName":"api"}}}""");

        using var response = await session.ReceiveAsync();
        Assert.False(response.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.Equal([("stop", "api")], commander.Calls);
    }

    [Fact]
    public async Task Session_MalformedLine_GetsParseErrorAndSessionContinues()
    {
        await using var session = await Session.StartAsync();

        await session.SendAsync("{oops");
        await session.SendAsync("""{"jsonrpc":"2.0","id":9,"method":"ping"}""");

        using var parseError = await session.ReceiveAsync();
        Assert.Equal(-32700, parseError.RootElement.GetProperty("error").GetProperty("code").GetInt32());

        using var ping = await session.ReceiveAsync();
        Assert.Equal(9, ping.RootElement.GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Session_ClientClosesInput_ServerStopsCleanly()
    {
        await using var session = await Session.StartAsync();

        await session.CloseInputAsync();

        await session.Server.StopAsync().WaitAsync(_ioTimeout);
        Assert.False(session.Server.IsStarted);
    }

    [Fact]
    public async Task Session_StopAsyncWhileIdle_EndsTransport()
    {
        await using var session = await Session.StartAsync();

        // No input is sent, so the transport is blocked on a read when StopAsync is called.
        await session.Server.StopAsync().WaitAsync(_ioTimeout);

        Assert.False(session.Server.IsStarted);
    }

    private static AspireMcpServerOptions CreateOptions() => new()
    {
        ServerName = "e2e",
        ServerVersion = "1.2.3",
        IncludeEnvironment = true,
    };

    private static InMemoryAppModelProvider CreateSeededProvider()
    {
        var provider = new InMemoryAppModelProvider("shop-aspire");

        provider.AddOrUpdate(new ResourceSnapshot(
            Name: "api",
            ResourceType: "Project",
            State: "Running",
            Endpoints: [new ResourceEndpoint("http", "http", "http://localhost:5000")],
            Environment: new Dictionary<string, string>
            {
                ["PORT"] = "8080",
                ["API_KEY"] = "super-secret-value",
            },
            DependsOn: ["db"]));

        provider.AddOrUpdate(new ResourceSnapshot(
            Name: "db",
            ResourceType: "Container",
            State: "Running",
            Endpoints: [],
            Environment: new Dictionary<string, string>(),
            DependsOn: []));

        for (var i = 1; i <= 5; i++)
        {
            provider.AppendLog("api", $"l{i}");
        }

        return provider;
    }

    /// <summary>
    /// Plays a client against a real <see cref="AspireMcpServer"/> over in-memory pipes, using the same
    /// line-delimited framing as the console transport.
    /// </summary>
    private sealed class Session : IAsyncDisposable
    {
        private readonly Pipe _clientToServer;
        private readonly Pipe _serverToClient;
        private readonly StreamWriter _clientWriter;
        private readonly StreamReader _clientReader;

        private Session(AspireMcpServer server, Pipe clientToServer, Pipe serverToClient)
        {
            Server = server;
            _clientToServer = clientToServer;
            _serverToClient = serverToClient;
            _clientWriter = new StreamWriter(clientToServer.Writer.AsStream()) { AutoFlush = true };
            _clientReader = new StreamReader(serverToClient.Reader.AsStream());
        }

        public AspireMcpServer Server { get; }

        public static async Task<Session> StartAsync(AspireMcpServerOptions? options = null, IResourceCommander? commander = null)
        {
            var clientToServer = new Pipe();
            var serverToClient = new Pipe();
            var serverReader = new StreamReader(clientToServer.Reader.AsStream());
            var serverWriter = new StreamWriter(serverToClient.Writer.AsStream()) { AutoFlush = true };

            var server = new AspireMcpServer(
                CreateSeededProvider(),
                new McpToolRegistry(),
                options ?? CreateOptions(),
                commander,
                dispatcher => new StdioTransport(dispatcher, serverReader, serverWriter));

            await server.StartAsync().WaitAsync(_ioTimeout);

            return new Session(server, clientToServer, serverToClient);
        }

        public async Task SendAsync(string jsonLine)
        {
            await _clientWriter.WriteAsync(jsonLine + "\n").WaitAsync(_ioTimeout);
            await _clientWriter.FlushAsync().WaitAsync(_ioTimeout);
        }

        public async Task<string> ReceiveRawAsync()
        {
            var line = await _clientReader.ReadLineAsync().WaitAsync(_ioTimeout);
            Assert.NotNull(line);
            return line;
        }

        public async Task<JsonDocument> ReceiveAsync()
        {
            var line = await ReceiveRawAsync();
            return JsonDocument.Parse(line);
        }

        public async Task CloseInputAsync()
        {
            await _clientToServer.Writer.CompleteAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await _clientToServer.Writer.CompleteAsync();
            await Server.DisposeAsync();
            await _serverToClient.Writer.CompleteAsync();
            _clientWriter.Dispose();
            _clientReader.Dispose();
        }
    }
}
