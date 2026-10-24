using AspireMcpServer.Protocol;
using AspireMcpServer.Transport;

namespace AspireMcpServer.Tests;

public sealed class StdioTransportTests
{
    private const string _pingResponse = "{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{}}\n";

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

    private static StdioTransport CreateTransport(TextReader input, TextWriter output)
    {
        var dispatcher = new McpRequestDispatcher(new McpToolRegistry(), new AspireMcpServerOptions());
        return new StdioTransport(dispatcher, input, output);
    }
}
