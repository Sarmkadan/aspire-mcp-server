using System.Text.Json;
using AspireMcpServer.Protocol;

namespace AspireMcpServer.Tests.Protocol;

public sealed class McpRequestDispatcherTests
{
    private const string _echoSchema = """
        {
          "type": "object",
          "properties": {
            "resourceName": { "type": "string" }
          },
          "required": ["resourceName"],
          "additionalProperties": false
        }
        """;

    [Fact]
    public async Task DispatchAsync_Initialize_ReturnsServerNameAndVersionFromOptions()
    {
        var dispatcher = CreateDispatcher(new McpToolRegistry(), new AspireMcpServerOptions
        {
            ServerName = "test-srv",
            ServerVersion = "9.9.9",
        });

        var response = await dispatcher.DispatchAsync(Request("initialize"), CancellationToken.None);

        Assert.NotNull(response);
        Assert.Null(response.Error);
        var serverInfo = response.Result!.Value.GetProperty("serverInfo");
        Assert.Equal("test-srv", serverInfo.GetProperty("name").GetString());
        Assert.Equal("9.9.9", serverInfo.GetProperty("version").GetString());
    }

    [Fact]
    public async Task DispatchAsync_InitializedNotification_ReturnsNull()
    {
        var dispatcher = CreateDispatcher(new McpToolRegistry());

        var response = await dispatcher.DispatchAsync(Request("notifications/initialized"), CancellationToken.None);

        Assert.Null(response);
    }

    [Fact]
    public async Task DispatchAsync_ToolsList_ReturnsRegisteredToolsWithInputSchema()
    {
        var registry = new McpToolRegistry();
        registry.Register(CreateTool("list_resources", _echoSchema));
        registry.Register(CreateTool("get_logs", _echoSchema));
        var dispatcher = CreateDispatcher(registry);

        var response = await dispatcher.DispatchAsync(Request("tools/list"), CancellationToken.None);

        Assert.NotNull(response);
        Assert.Null(response.Error);
        var tools = response.Result!.Value.GetProperty("tools").EnumerateArray().ToArray();
        Assert.Equal(["list_resources", "get_logs"], tools.Select(t => t.GetProperty("name").GetString()));
        Assert.Equal("Test tool list_resources", tools[0].GetProperty("description").GetString());
        var inputSchema = tools[0].GetProperty("inputSchema");
        Assert.Equal("object", inputSchema.GetProperty("type").GetString());
        Assert.Equal("string", inputSchema.GetProperty("properties").GetProperty("resourceName").GetProperty("type").GetString());
    }

    [Fact]
    public async Task DispatchAsync_ToolsCall_KnownTool_WrapsResultAsTextContent()
    {
        var registry = new McpToolRegistry();
        registry.Register(CreateTool("probe", handler: (_, _) => Task.FromResult(Json("""{"ok":true}"""))));
        var dispatcher = CreateDispatcher(registry);

        var response = await dispatcher.DispatchAsync(
            Request("tools/call", """{"name":"probe","arguments":{}}"""),
            CancellationToken.None);

        Assert.NotNull(response);
        Assert.Null(response.Error);
        var result = response.Result!.Value;
        Assert.False(result.GetProperty("isError").GetBoolean());
        var content = result.GetProperty("content").EnumerateArray().ToArray();
        Assert.Single(content);
        Assert.Equal("text", content[0].GetProperty("type").GetString());
        var text = content[0].GetProperty("text").GetString();
        Assert.True(Json(text!).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task DispatchAsync_ToolsCall_UnknownTool_ReturnsInvalidParamsError()
    {
        var dispatcher = CreateDispatcher(new McpToolRegistry());

        var response = await dispatcher.DispatchAsync(
            Request("tools/call", """{"name":"missing_tool"}"""),
            CancellationToken.None);

        Assert.NotNull(response);
        Assert.Null(response.Result);
        Assert.NotNull(response.Error);
        Assert.Equal(JsonRpcErrorCodes.InvalidParams, response.Error.Code);
        Assert.Contains("missing_tool", response.Error.Message);
    }

    [Fact]
    public async Task DispatchAsync_UnknownMethod_ReturnsMethodNotFound()
    {
        var dispatcher = CreateDispatcher(new McpToolRegistry());

        var response = await dispatcher.DispatchAsync(Request("resources/unknown"), CancellationToken.None);

        Assert.NotNull(response);
        Assert.Null(response.Result);
        Assert.NotNull(response.Error);
        Assert.Equal(JsonRpcErrorCodes.MethodNotFound, response.Error.Code);
    }

    [Fact]
    public async Task DispatchAsync_ToolsCall_HandlerThrows_ReturnsIsErrorTrueNotJsonRpcError()
    {
        var registry = new McpToolRegistry();
        registry.Register(CreateTool(
            "explode",
            handler: (_, _) => throw new InvalidOperationException("boom")));
        var dispatcher = CreateDispatcher(registry);

        var response = await dispatcher.DispatchAsync(
            Request("tools/call", """{"name":"explode"}"""),
            CancellationToken.None);

        Assert.NotNull(response);
        Assert.Null(response.Error);
        var result = response.Result!.Value;
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Equal("boom", result.GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task DispatchAsync_ToolsCall_PassesArgumentsToHandler()
    {
        JsonElement? received = null;
        var registry = new McpToolRegistry();
        registry.Register(CreateTool(
            "echo_args",
            handler: (arguments, _) =>
            {
                received = arguments.Clone();
                return Task.FromResult(Json("{}"));
            }));
        var dispatcher = CreateDispatcher(registry);

        await dispatcher.DispatchAsync(
            Request("tools/call", """{"name":"echo_args","arguments":{"resourceName":"api","maxLines":25}}"""),
            CancellationToken.None);

        Assert.NotNull(received);
        Assert.Equal("api", received.Value.GetProperty("resourceName").GetString());
        Assert.Equal(25, received.Value.GetProperty("maxLines").GetInt32());
    }

    [Fact]
    public async Task DispatchAsync_UnknownMethodNotification_ReturnsNull()
    {
        var dispatcher = CreateDispatcher(new McpToolRegistry());

        var response = await dispatcher.DispatchAsync(Notification("notifications/cancelled"), CancellationToken.None);

        Assert.Null(response);
    }

    [Fact]
    public async Task DispatchAsync_PingNotification_ReturnsNull()
    {
        var dispatcher = CreateDispatcher(new McpToolRegistry());

        var response = await dispatcher.DispatchAsync(Notification("ping"), CancellationToken.None);

        Assert.Null(response);
    }

    [Fact]
    public async Task DispatchAsync_ToolsCallNotification_InvokesHandlerAndReturnsNull()
    {
        var invoked = false;
        var registry = new McpToolRegistry();
        registry.Register(CreateTool(
            "probe",
            handler: (_, _) =>
            {
                invoked = true;
                return Task.FromResult(Json("{}"));
            }));
        var dispatcher = CreateDispatcher(registry);

        var response = await dispatcher.DispatchAsync(
            Notification("tools/call", """{"name":"probe","arguments":{}}"""),
            CancellationToken.None);

        Assert.True(invoked);
        Assert.Null(response);
    }

    [Fact]
    public async Task DispatchAsync_JsonNullId_StillAnswered()
    {
        var dispatcher = CreateDispatcher(new McpToolRegistry());
        var request = new JsonRpcRequest(Id: Json("null"), Method: "ping", Params: null);

        var response = await dispatcher.DispatchAsync(request, CancellationToken.None);

        Assert.NotNull(response);
        Assert.Null(response.Error);
        Assert.True(response.Id.HasValue);
        Assert.Equal(JsonValueKind.Null, response.Id.Value.ValueKind);
    }

    private static McpRequestDispatcher CreateDispatcher(IMcpToolRegistry registry, AspireMcpServerOptions? options = null) =>
        new(registry, options ?? new AspireMcpServerOptions());

    private static JsonRpcRequest Request(string method, string? paramsJson = null) =>
        new(Id: Json("1"), Method: method, Params: paramsJson is null ? null : Json(paramsJson));

    private static JsonRpcRequest Notification(string method, string? paramsJson = null) =>
        new(Id: null, Method: method, Params: paramsJson is null ? null : Json(paramsJson));

    private static McpToolDescriptor CreateTool(string name, string? schema = null, McpToolHandler? handler = null) =>
        new(
            Name: name,
            Description: $"Test tool {name}",
            InputSchema: Json(schema ?? """{"type":"object"}"""),
            IsMutating: false,
            Handler: handler ?? ((_, _) => Task.FromResult(Json("{}"))));

    private static JsonElement Json(string json) => JsonSerializer.Deserialize<JsonElement>(json);
}
