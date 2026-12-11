using System.Text.Json;
using System.Text.Json.Nodes;

namespace AspireMcpServer.Protocol;

/// <summary>
/// Routes MCP JSON-RPC requests to the server's handlers: <c>initialize</c>, <c>notifications/initialized</c>,
/// <c>ping</c>, <c>tools/list</c> and <c>tools/call</c>.
/// Transport-neutral: it takes a parsed <see cref="JsonRpcRequest"/> and returns the response to write back.
/// </summary>
public sealed class McpRequestDispatcher
{
    private const string _protocolVersion = "2025-03-26";

    private readonly IMcpToolRegistry _registry;
    private readonly AspireMcpServerOptions _options;

    /// <summary>
    /// Creates a dispatcher over the given tool registry.
    /// </summary>
    /// <param name="registry">Tools advertised by <c>tools/list</c> and invoked by <c>tools/call</c>.</param>
    /// <param name="options">Supplies the server name and version reported by <c>initialize</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> or <paramref name="options"/> is <c>null</c>.</exception>
    public McpRequestDispatcher(IMcpToolRegistry registry, AspireMcpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(options);

        _registry = registry;
        _options = options;
    }

    /// <summary>
    /// Handles one request and produces its response.
    /// </summary>
    /// <param name="request">The parsed request or notification.</param>
    /// <param name="ct">Cancellation token passed to tool handlers.</param>
    /// <returns>
    /// The response to send, or <c>null</c> when the request is a notification (its <see cref="JsonRpcRequest.Id"/>
    /// is <c>null</c>). Every notification yields <c>null</c>, including <c>tools/call</c>, whose handler still runs
    /// but whose result is discarded. A JSON <c>null</c> id is a request and is answered.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">A tool handler was canceled via <paramref name="ct"/>.</exception>
    public async Task<JsonRpcResponse?> DispatchAsync(JsonRpcRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Id is null)
        {
            if (request.Method == "tools/call")
            {
                await CallToolAsync(request, ct).ConfigureAwait(false);
            }

            return null;
        }

        switch (request.Method)
        {
            case "initialize":
                return JsonRpcResponse.Success(request.Id, Initialize());

            case "notifications/initialized":
                return null;

            case "ping":
                return JsonRpcResponse.Success(request.Id, ToElement(new JsonObject()));

            case "tools/list":
                return JsonRpcResponse.Success(request.Id, ListTools());

            case "tools/call":
                return await CallToolAsync(request, ct).ConfigureAwait(false);

            default:
                return JsonRpcResponse.Failure(
                    request.Id,
                    JsonRpcErrorCodes.MethodNotFound,
                    $"Method not found: {request.Method}");
        }
    }

    private JsonElement Initialize() => ToElement(new JsonObject
    {
        ["protocolVersion"] = _protocolVersion,
        ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
        ["serverInfo"] = new JsonObject
        {
            ["name"] = _options.ServerName,
            ["version"] = _options.ServerVersion,
        },
    });

    private JsonElement ListTools()
    {
        var tools = new JsonArray();
        foreach (var tool in _registry.Tools)
        {
            tools.Add(new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["inputSchema"] = JsonSerializer.SerializeToNode(tool.InputSchema),
            });
        }

        return ToElement(new JsonObject { ["tools"] = tools });
    }

    private async Task<JsonRpcResponse> CallToolAsync(JsonRpcRequest request, CancellationToken ct)
    {
        if (request.Params is not { ValueKind: JsonValueKind.Object } parameters
            || !parameters.TryGetProperty("name", out var nameElement)
            || nameElement.ValueKind != JsonValueKind.String
            || nameElement.GetString() is not { } name
            || string.IsNullOrWhiteSpace(name))
        {
            return JsonRpcResponse.Failure(
                request.Id,
                JsonRpcErrorCodes.InvalidParams,
                "tools/call requires a non-empty string 'name' parameter.");
        }

        var arguments = ToElement(new JsonObject());
        if (parameters.TryGetProperty("arguments", out var argumentsElement)
            && argumentsElement.ValueKind != JsonValueKind.Null)
        {
            if (argumentsElement.ValueKind != JsonValueKind.Object)
            {
                return JsonRpcResponse.Failure(
                    request.Id,
                    JsonRpcErrorCodes.InvalidParams,
                    "tools/call 'arguments' must be an object.");
            }

            arguments = argumentsElement;
        }

        if (!_registry.TryGet(name, out var tool) || tool is null)
        {
            return JsonRpcResponse.Failure(
                request.Id,
                JsonRpcErrorCodes.InvalidParams,
                $"Unknown tool: {name}");
        }

        try
        {
            var result = await tool.Handler(arguments, ct).ConfigureAwait(false);
            return JsonRpcResponse.Success(request.Id, ToolResult(result.GetRawText(), isError: false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return JsonRpcResponse.Success(request.Id, ToolResult(ex.Message, isError: true));
        }
    }

    /// <summary>
    /// Wraps tool output in the MCP <c>CallToolResult</c> shape with a single text content block.
    /// </summary>
    private static JsonElement ToolResult(string text, bool isError) => ToElement(new JsonObject
    {
        ["content"] = new JsonArray(new JsonObject
        {
            ["type"] = "text",
            ["text"] = text,
        }),
        ["isError"] = isError,
    });

    private static JsonElement ToElement(JsonNode node) => JsonSerializer.SerializeToElement(node);
}
