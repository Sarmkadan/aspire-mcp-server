using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using AspireMcpServer.Protocol;
using AspireMcpServer.Transport;

namespace AspireMcpServer.Tests;

public sealed class StdioTransportTests
{
    private const string _pingResponse = "{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{}}\n";
    private static readonly TimeSpan _runTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task RunAsync_PingRequest_WritesResponseLine()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(new StringReader("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n"), output);

        await transport.RunAsync(CancellationToken.None);

        Assert.Equal(_pingResponse, output.ToString());
    }

    [Fact]
    public async Task RunAsync_Notification_WritesNothing()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task RunAsync_UnknownNotification_WritesNothing()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/cancelled\"}\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task RunAsync_BlankLinesAndMultipleRequests_WritesOneLinePerResponse()
    {
        var input = new StringReader(
            "\n" +
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n" +
            "   \n" +
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n");
        var output = new StringWriter();
        await using var transport = CreateTransport(input, output);

        await transport.RunAsync(CancellationToken.None);

        Assert.Equal(_pingResponse + _pingResponse, output.ToString());
    }

    [Fact]
    public async Task RunAsync_MalformedJson_WritesParseErrorWithNullId()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(new StringReader("{not json}\n"), output);

        await transport.RunAsync(CancellationToken.None);

        Assert.Equal(
            "{\"jsonrpc\":\"2.0\",\"id\":null,\"error\":{\"code\":-32700,\"message\":\"Parse error: invalid JSON.\"}}\n",
            output.ToString());
    }

    [Fact]
    public async Task RunAsync_EndOfInput_ReturnsWithoutOutput()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(new StringReader(string.Empty), output);

        await transport.RunAsync(CancellationToken.None);

        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task RunAsync_Canceled_ReturnsWithoutThrowing()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(new StringReader("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n"), output);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await transport.RunAsync(cts.Token);

        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task RunAsync_InitializeRequest_WritesInitializeResult()
    {
        var options = new AspireMcpServerOptions();
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}\n"),
            output,
            options);

        await transport.RunAsync(CancellationToken.None);

        var lines = ParseOutputLines(output.ToString());
        var response = Assert.Single(lines).RootElement;
        Assert.Equal(1, response.GetProperty("id").GetInt32());
        Assert.Equal(options.ServerName, response.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString());
    }

    [Fact]
    public async Task RunAsync_InitializedNotification_WritesNothing()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        Assert.Empty(output.ToString());
    }

    [Fact]
    public async Task RunAsync_ToolsCallEcho_ReturnsArgumentsInTextContent()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"echo\",\"arguments\":{\"message\":\"hi\",\"count\":3}}}\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        var response = Assert.Single(ParseOutputLines(output.ToString())).RootElement;
        Assert.Equal(2, response.GetProperty("id").GetInt32());
        var result = response.GetProperty("result");
        Assert.False(result.GetProperty("isError").GetBoolean());
        var content = Assert.Single(result.GetProperty("content").EnumerateArray());
        Assert.Equal("text", content.GetProperty("type").GetString());
        using var echoed = JsonDocument.Parse(content.GetProperty("text").GetString()!);
        Assert.Equal("hi", echoed.RootElement.GetProperty("message").GetString());
        Assert.Equal(3, echoed.RootElement.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task RunAsync_MalformedJsonLine_WritesParseErrorAndContinues()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{not json}\n{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"ping\"}\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        var lines = ParseOutputLines(output.ToString());
        Assert.Equal(2, lines.Count);
        var parseError = lines[0].RootElement;
        Assert.Equal(JsonRpcErrorCodes.ParseError, parseError.GetProperty("error").GetProperty("code").GetInt32());
        var pingResult = lines[1].RootElement;
        Assert.Equal(7, pingResult.GetProperty("id").GetInt32());
        Assert.True(pingResult.TryGetProperty("result", out _));
    }

    [Fact]
    public async Task RunAsync_BlankLines_AreIgnored()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("\n   \n\t\n{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"ping\"}\n\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        var lines = ParseOutputLines(output.ToString());
        var response = Assert.Single(lines).RootElement;
        Assert.Equal(3, response.GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task RunAsync_Eof_CompletesWithoutException()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n"),
            output);

        var exception = await Record.ExceptionAsync(() => transport.RunAsync(CancellationToken.None).WaitAsync(_runTimeout));

        Assert.Null(exception);
        Assert.Single(ParseOutputLines(output.ToString()));
    }

    [Fact]
    public async Task RunAsync_CancelledToken_CompletesWithoutThrowing()
    {
        // The pipe never receives data, so the read blocks until the token stops the loop.
        var pipe = new Pipe();
        using var input = new StreamReader(pipe.Reader.AsStream());
        var output = new StringWriter();
        await using var transport = CreateTransport(input, output);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        try
        {
            var exception = await Record.ExceptionAsync(() => transport.RunAsync(cts.Token).WaitAsync(_runTimeout));

            Assert.Null(exception);
            Assert.Empty(output.ToString());
        }
        finally
        {
            await pipe.Writer.CompleteAsync();
        }
    }

    [Fact]
    public async Task RunAsync_InvalidRequestWithId_EchoesId()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"tools/call\",\"params\":\"oops\"}\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        var response = Assert.Single(ParseOutputLines(output.ToString())).RootElement;
        Assert.Equal(7, response.GetProperty("id").GetInt32());
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task RunAsync_InvalidRequestWithStringId_EchoesId()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"1.0\",\"id\":\"abc\",\"method\":\"ping\"}\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        var response = Assert.Single(ParseOutputLines(output.ToString())).RootElement;
        Assert.Equal("abc", response.GetProperty("id").GetString());
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task RunAsync_DispatcherThrows_WritesInternalErrorAndContinues()
    {
        var output = new StringWriter();
        var dispatcher = new McpRequestDispatcher(new ThrowingToolRegistry(), new AspireMcpServerOptions());
        await using var transport = new StdioTransport(
            dispatcher,
            new StringReader(
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}\n" +
                "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        var lines = ParseOutputLines(output.ToString());
        Assert.Equal(2, lines.Count);
        var failed = lines[0].RootElement;
        Assert.Equal(1, failed.GetProperty("id").GetInt32());
        var error = failed.GetProperty("error");
        Assert.Equal(JsonRpcErrorCodes.InternalError, error.GetProperty("code").GetInt32());
        Assert.DoesNotContain("boom", error.GetProperty("message").GetString(), StringComparison.OrdinalIgnoreCase);
        var pong = lines[1].RootElement;
        Assert.Equal(2, pong.GetProperty("id").GetInt32());
        Assert.True(pong.TryGetProperty("result", out _));
    }

    [Fact]
    public async Task ForStreams_NonAsciiRequest_RoundTripsAsUtf8()
    {
        const string resourceName = "zażółć-🚀";
        var request = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"echo\",\"arguments\":{\"resourceName\":\"zażółć-🚀\"}}}\n";
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(request));
        using var output = new MemoryStream();
        await using var transport = StdioTransport.ForStreams(CreateEchoDispatcher(), input, output);

        await transport.RunAsync(CancellationToken.None);

        var response = Assert.Single(ParseOutputLines(Encoding.UTF8.GetString(output.ToArray()))).RootElement;
        var content = Assert.Single(response.GetProperty("result").GetProperty("content").EnumerateArray());
        using var echoed = JsonDocument.Parse(content.GetProperty("text").GetString()!);
        Assert.Equal(resourceName, echoed.RootElement.GetProperty("resourceName").GetString());
    }

    [Fact]
    public async Task ForStreams_Output_HasNoByteOrderMark()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n"));
        using var output = new MemoryStream();
        await using var transport = StdioTransport.ForStreams(CreateEchoDispatcher(), input, output);

        await transport.RunAsync(CancellationToken.None);

        var bytes = output.ToArray();
        Assert.NotEmpty(bytes);
        Assert.Equal((byte)'{', bytes[0]);
    }

    [Fact]
    public async Task ForStreams_Output_UsesLfOnly()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}\n"));
        using var output = new MemoryStream();
        await using var transport = StdioTransport.ForStreams(CreateEchoDispatcher(), input, output);

        await transport.RunAsync(CancellationToken.None);

        var bytes = output.ToArray();
        Assert.Equal(2, bytes.Count(b => b == (byte)'\n'));
        Assert.DoesNotContain((byte)'\r', bytes);
    }

    [Fact]
    public async Task ForStreams_Dispose_LeavesStreamsOpen()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n"));
        using var output = new MemoryStream();
        var transport = StdioTransport.ForStreams(CreateEchoDispatcher(), input, output);
        await transport.RunAsync(CancellationToken.None);

        await transport.DisposeAsync();

        Assert.True(input.CanRead);
        Assert.True(output.CanWrite);
    }

    [Theory]
    [InlineData("dispatcher")]
    [InlineData("input")]
    [InlineData("output")]
    public void ForStreams_NullArguments_Throw(string nullParameter)
    {
        McpRequestDispatcher? dispatcher = nullParameter == "dispatcher" ? null : CreateEchoDispatcher();
        using var input = new MemoryStream();
        using var output = new MemoryStream();
        Stream? inputStream = nullParameter == "input" ? null : input;
        Stream? outputStream = nullParameter == "output" ? null : output;

        var exception = Assert.Throws<ArgumentNullException>(() => StdioTransport.ForStreams(dispatcher!, inputStream!, outputStream!));

        Assert.Equal(nullParameter, exception.ParamName);
    }

    [Fact]
    public async Task RunAsync_OversizedLine_WritesInvalidRequestAndContinues()
    {
        var output = new StringWriter();
        await using var transport = CreateLimitedTransport(
            new StringReader(new string('x', 5000) + "\n{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n"),
            output,
            maxMessageChars: 1024);

        await transport.RunAsync(CancellationToken.None);

        var lines = ParseOutputLines(output.ToString());
        Assert.Equal(2, lines.Count);
        var rejected = lines[0].RootElement;
        Assert.Equal(JsonValueKind.Null, rejected.GetProperty("id").ValueKind);
        var error = rejected.GetProperty("error");
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, error.GetProperty("code").GetInt32());
        Assert.Contains("1024", error.GetProperty("message").GetString());
        var pingResult = lines[1].RootElement;
        Assert.Equal(1, pingResult.GetProperty("id").GetInt32());
        Assert.True(pingResult.TryGetProperty("result", out _));
    }

    [Fact]
    public async Task RunAsync_LineExactlyAtLimit_IsProcessed()
    {
        const string request = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}";
        var padded = request.Insert(request.Length - 1, new string(' ', 1024 - request.Length));
        Assert.Equal(1024, padded.Length);
        var output = new StringWriter();
        await using var transport = CreateLimitedTransport(new StringReader(padded + "\n"), output, maxMessageChars: 1024);

        await transport.RunAsync(CancellationToken.None);

        Assert.Equal(_pingResponse, output.ToString());
    }

    [Fact]
    public async Task RunAsync_CrLfLineEndings_AreAccepted()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\r\n{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\r\n"),
            output);

        await transport.RunAsync(CancellationToken.None);

        Assert.Equal(_pingResponse + _pingResponse, output.ToString());
    }

    [Fact]
    public async Task RunAsync_LastLineWithoutNewline_IsProcessed()
    {
        var output = new StringWriter();
        await using var transport = CreateTransport(
            new StringReader("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}"),
            output);

        await transport.RunAsync(CancellationToken.None);

        Assert.Equal(_pingResponse, output.ToString());
    }

    [Fact]
    public async Task RunAsync_OversizedLineWithoutNewlineAtEof_WritesSingleError()
    {
        var output = new StringWriter();
        await using var transport = CreateLimitedTransport(new StringReader(new string('x', 5000)), output, maxMessageChars: 1024);

        await transport.RunAsync(CancellationToken.None);

        var response = Assert.Single(ParseOutputLines(output.ToString())).RootElement;
        Assert.Equal(JsonValueKind.Null, response.GetProperty("id").ValueKind);
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, response.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public void Constructor_MaxMessageCharsBelowMinimum_Throws()
    {
        var registry = new McpToolRegistry();
        var dispatcher = new McpRequestDispatcher(registry, new AspireMcpServerOptions());

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new StdioTransport(dispatcher, new StringReader(string.Empty), new StringWriter(), maxMessageChars: 1023));
    }

    private static McpRequestDispatcher CreateEchoDispatcher()
    {
        var registry = new McpToolRegistry();
        registry.Register(CreateEchoTool());
        return new McpRequestDispatcher(registry, new AspireMcpServerOptions());
    }

    private static StdioTransport CreateTransport(TextReader input, TextWriter output, AspireMcpServerOptions? options = null)
    {
        var registry = new McpToolRegistry();
        registry.Register(CreateEchoTool());
        var dispatcher = new McpRequestDispatcher(registry, options ?? new AspireMcpServerOptions());
        return new StdioTransport(dispatcher, input, output);
    }

    private static StdioTransport CreateLimitedTransport(TextReader input, TextWriter output, int maxMessageChars)
    {
        var registry = new McpToolRegistry();
        registry.Register(CreateEchoTool());
        var dispatcher = new McpRequestDispatcher(registry, new AspireMcpServerOptions());
        return new StdioTransport(dispatcher, input, output, maxMessageChars);
    }

    private static McpToolDescriptor CreateEchoTool() => new(
        "echo",
        "Returns the arguments it was called with.",
        JsonDocument.Parse("""{"type":"object","additionalProperties":true}""").RootElement.Clone(),
        IsMutating: false,
        Handler: (arguments, _) => Task.FromResult(arguments.Clone()));

    private sealed class ThrowingToolRegistry : IMcpToolRegistry
    {
        public void Register(McpToolDescriptor descriptor) => throw new NotSupportedException();

        public bool TryGet(string name, [NotNullWhen(true)] out McpToolDescriptor? descriptor)
        {
            descriptor = null;
            return false;
        }

        public IReadOnlyCollection<McpToolDescriptor> Tools =>
            throw new InvalidOperationException("boom secret");
    }

    private static List<JsonDocument> ParseOutputLines(string output)
    {
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonDocument.Parse(line))
            .ToList();

        foreach (var line in lines)
        {
            Assert.Equal("2.0", line.RootElement.GetProperty("jsonrpc").GetString());
        }

        return lines;
    }
}
