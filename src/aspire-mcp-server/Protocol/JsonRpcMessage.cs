using System.Buffers;
using System.Text;
using System.Text.Json;

namespace AspireMcpServer.Protocol;

/// <summary>
/// A JSON-RPC 2.0 request or notification.
/// </summary>
/// <param name="Id">
/// The request identifier. <c>null</c> means the message is a notification and must not be answered.
/// A JSON <c>null</c> identifier is preserved as a <see cref="JsonElement"/> of kind <see cref="JsonValueKind.Null"/>.
/// </param>
/// <param name="Method">The method name being invoked.</param>
/// <param name="Params">The structured parameters (object or array), or <c>null</c> when omitted.</param>
public sealed record JsonRpcRequest(JsonElement? Id, string Method, JsonElement? Params);

/// <summary>
/// The <c>error</c> member of a JSON-RPC 2.0 response.
/// </summary>
/// <param name="Code">The numeric error code. See <see cref="JsonRpcErrorCodes"/>.</param>
/// <param name="Message">A short, human-readable description of the error.</param>
/// <param name="Data">Optional additional information about the error, or <c>null</c> when omitted.</param>
public sealed record JsonRpcError(int Code, string Message, JsonElement? Data = null);

/// <summary>
/// A JSON-RPC 2.0 response. Exactly one of <see cref="Result"/> or <see cref="Error"/> is emitted by
/// <see cref="JsonRpcSerializer.Serialize"/>; <see cref="Error"/> takes precedence when both are set.
/// </summary>
/// <param name="Id">The identifier of the request being answered, or <c>null</c> when it could not be determined.</param>
/// <param name="Result">The successful result payload, or <c>null</c> when <paramref name="Error"/> is set.</param>
/// <param name="Error">The error payload, or <c>null</c> on success.</param>
public sealed record JsonRpcResponse(JsonElement? Id, JsonElement? Result, JsonRpcError? Error)
{
    /// <summary>
    /// Creates a successful response carrying <paramref name="result"/>.
    /// </summary>
    /// <param name="id">The identifier of the request being answered.</param>
    /// <param name="result">The result payload.</param>
    /// <returns>A response with <see cref="Result"/> set and no <see cref="Error"/>.</returns>
    public static JsonRpcResponse Success(JsonElement? id, JsonElement result) =>
        new(id, result, null);

    /// <summary>
    /// Creates an error response with the given code and message.
    /// </summary>
    /// <param name="id">The identifier of the request being answered, or <c>null</c> when unknown.</param>
    /// <param name="code">The numeric error code. See <see cref="JsonRpcErrorCodes"/>.</param>
    /// <param name="message">A short, human-readable description of the error.</param>
    /// <returns>A response with <see cref="Error"/> set and no <see cref="Result"/>.</returns>
    public static JsonRpcResponse Failure(JsonElement? id, int code, string message) =>
        new(id, null, new JsonRpcError(code, message));
}

/// <summary>
/// Standard JSON-RPC 2.0 error codes.
/// </summary>
public static class JsonRpcErrorCodes
{
    /// <summary>Invalid JSON was received.</summary>
    public const int ParseError = -32700;

    /// <summary>The JSON sent is not a valid request object.</summary>
    public const int InvalidRequest = -32600;

    /// <summary>The method does not exist or is not available.</summary>
    public const int MethodNotFound = -32601;

    /// <summary>Invalid method parameters.</summary>
    public const int InvalidParams = -32602;

    /// <summary>Internal JSON-RPC error.</summary>
    public const int InternalError = -32603;
}

/// <summary>
/// Reads JSON-RPC 2.0 requests and writes JSON-RPC 2.0 responses using <c>System.Text.Json</c>.
/// </summary>
public static class JsonRpcSerializer
{
    private const string Version = "2.0";

    /// <summary>
    /// Parses and validates a single JSON-RPC 2.0 request.
    /// </summary>
    /// <param name="json">The raw JSON text of one message.</param>
    /// <param name="request">The parsed request when the method returns <c>true</c>; otherwise <c>null</c>.</param>
    /// <param name="error">
    /// The error to return to the client when the method returns <c>false</c>; otherwise <c>null</c>.
    /// The code is <see cref="JsonRpcErrorCodes.ParseError"/> for malformed JSON and
    /// <see cref="JsonRpcErrorCodes.InvalidRequest"/> for a well-formed but invalid request.
    /// </param>
    /// <returns><c>true</c> when the message is a valid request; otherwise <c>false</c>.</returns>
    public static bool TryParseRequest(string json, out JsonRpcRequest? request, out JsonRpcError? error) =>
        TryParseRequest(json, out request, out error, out _);

    /// <summary>
    /// Parses and validates a single JSON-RPC 2.0 request, and recovers its identifier even when validation fails.
    /// </summary>
    /// <param name="json">The raw JSON text of one message.</param>
    /// <param name="request">The parsed request when the method returns <c>true</c>; otherwise <c>null</c>.</param>
    /// <param name="error">
    /// The error to return to the client when the method returns <c>false</c>; otherwise <c>null</c>.
    /// The code is <see cref="JsonRpcErrorCodes.ParseError"/> for malformed JSON and
    /// <see cref="JsonRpcErrorCodes.InvalidRequest"/> for a well-formed but invalid request.
    /// </param>
    /// <param name="id">
    /// A clone of the message's <c>id</c> when it is a string, number, or <c>null</c>, even if the method returns
    /// <c>false</c> for another reason, so the error response can echo it. <c>null</c> when the message is not a JSON
    /// object, the <c>id</c> is absent, the <c>id</c> is an object or array, or the JSON is malformed.
    /// </param>
    /// <returns><c>true</c> when the message is a valid request; otherwise <c>false</c>.</returns>
    public static bool TryParseRequest(string json, out JsonRpcRequest? request, out JsonRpcError? error, out JsonElement? id)
    {
        request = null;
        error = null;
        id = null;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            error = new JsonRpcError(JsonRpcErrorCodes.ParseError, "Parse error: invalid JSON.");
            return false;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = Invalid("Request must be a JSON object.");
                return false;
            }

            if (root.TryGetProperty("id", out var recoveredId)
                && recoveredId.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.Null)
            {
                id = recoveredId.Clone();
            }

            if (!root.TryGetProperty("jsonrpc", out var versionElement)
                || versionElement.ValueKind != JsonValueKind.String
                || versionElement.GetString() != Version)
            {
                error = Invalid("Field 'jsonrpc' must be \"2.0\".");
                return false;
            }

            var method = root.TryGetProperty("method", out var methodElement) && methodElement.ValueKind == JsonValueKind.String
                ? methodElement.GetString()
                : null;
            if (string.IsNullOrEmpty(method))
            {
                error = Invalid("Field 'method' must be a non-empty string.");
                return false;
            }

            JsonElement? requestId = null;
            if (root.TryGetProperty("id", out var idElement))
            {
                if (idElement.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.Null))
                {
                    error = Invalid("Field 'id' must be a string, number, or null.");
                    return false;
                }

                requestId = idElement.Clone();
            }

            JsonElement? parameters = null;
            if (root.TryGetProperty("params", out var paramsElement))
            {
                if (paramsElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                {
                    error = Invalid("Field 'params' must be an object or an array.");
                    return false;
                }

                parameters = paramsElement.Clone();
            }

            request = new JsonRpcRequest(requestId, method, parameters);
            return true;
        }
    }

    /// <summary>
    /// Serializes a response to compact JSON text.
    /// </summary>
    /// <remarks>
    /// Produces <c>{"jsonrpc":"2.0","id":...,"result":...}</c> on success or
    /// <c>{"jsonrpc":"2.0","id":...,"error":{"code":...,"message":...}}</c> on failure.
    /// A missing <paramref name="response"/> <c>Id</c> is written as <c>null</c>.
    /// </remarks>
    /// <param name="response">The response to serialize.</param>
    /// <returns>The UTF-8 JSON text of the response.</returns>
    public static string Serialize(JsonRpcResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("jsonrpc", Version);

            writer.WritePropertyName("id");
            WriteElementOrNull(writer, response.Id);

            if (response.Error is { } error)
            {
                writer.WritePropertyName("error");
                writer.WriteStartObject();
                writer.WriteNumber("code", error.Code);
                writer.WriteString("message", error.Message);
                if (error.Data is { ValueKind: not JsonValueKind.Undefined } data)
                {
                    writer.WritePropertyName("data");
                    data.WriteTo(writer);
                }

                writer.WriteEndObject();
            }
            else
            {
                writer.WritePropertyName("result");
                WriteElementOrNull(writer, response.Result);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static JsonRpcError Invalid(string message) =>
        new(JsonRpcErrorCodes.InvalidRequest, message);

    private static void WriteElementOrNull(Utf8JsonWriter writer, JsonElement? element)
    {
        if (element is { ValueKind: not JsonValueKind.Undefined } value)
        {
            value.WriteTo(writer);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}
