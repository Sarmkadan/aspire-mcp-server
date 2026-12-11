using System.Text.Json;
using AspireMcpServer.Protocol;

namespace AspireMcpServer.Tests.Protocol;

public sealed class JsonRpcSerializerTests
{
    public static IEnumerable<object[]> MalformedJsonInputs()
    {
        yield return new object[] { "{" };
        yield return new object[] { "not json" };
        yield return new object[] { "" };
        yield return new object[] { "{\"a\":}" };
        yield return new object[] { new string('[', 100) + new string(']', 100) };
    }

    [Fact]
    public void TryParseRequest_ValidRequestWithNumberId_ReturnsRequest()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}",
            out var request,
            out var error);

        Assert.True(parsed);
        Assert.NotNull(request);
        Assert.Null(error);
        Assert.Equal(1, request!.Id!.Value.GetInt32());
        Assert.Equal("ping", request.Method);
        Assert.Null(request.Params);
    }

    [Fact]
    public void TryParseRequest_StringId_IsPreserved()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"id\":\"abc\",\"method\":\"ping\"}",
            out var request,
            out var error);

        Assert.True(parsed);
        Assert.Null(error);
        Assert.Equal(JsonValueKind.String, request!.Id!.Value.ValueKind);
        Assert.Equal("abc", request.Id.Value.GetString());
    }

    [Fact]
    public void TryParseRequest_NoId_IsNotification()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}",
            out var request,
            out var error);

        Assert.True(parsed);
        Assert.Null(error);
        Assert.NotNull(request);
        Assert.Null(request!.Id);
        Assert.Equal("notifications/initialized", request.Method);
    }

    [Fact]
    public void TryParseRequest_NullId_IsPreservedAsNullElement()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"id\":null,\"method\":\"ping\"}",
            out var request,
            out var error);

        Assert.True(parsed);
        Assert.Null(error);
        Assert.NotNull(request!.Id);
        Assert.Equal(JsonValueKind.Null, request.Id!.Value.ValueKind);
    }

    [Fact]
    public void TryParseRequest_ObjectParams_AreClonedAndReadable()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"list\",\"n\":3}}",
            out var request,
            out var error);

        Assert.True(parsed);
        Assert.Null(error);
        Assert.NotNull(request!.Params);
        Assert.Equal(JsonValueKind.Object, request.Params!.Value.ValueKind);
        Assert.Equal("list", request.Params.Value.GetProperty("name").GetString());
        Assert.Equal(3, request.Params.Value.GetProperty("n").GetInt32());
    }

    [Fact]
    public void TryParseRequest_ArrayParams_Accepted()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"op\",\"params\":[1,\"two\"]}",
            out var request,
            out var error);

        Assert.True(parsed);
        Assert.Null(error);
        Assert.NotNull(request!.Params);
        Assert.Equal(JsonValueKind.Array, request.Params!.Value.ValueKind);
        Assert.Equal(2, request.Params.Value.GetArrayLength());
        Assert.Equal("two", request.Params.Value[1].GetString());
    }

    [Theory]
    [MemberData(nameof(MalformedJsonInputs))]
    public void TryParseRequest_MalformedJson_ReturnsParseError(string json)
    {
        var parsed = JsonRpcSerializer.TryParseRequest(json, out var request, out var error);

        Assert.False(parsed);
        Assert.Null(request);
        Assert.NotNull(error);
        Assert.Equal(JsonRpcErrorCodes.ParseError, error!.Code);
        Assert.Equal("Parse error: invalid JSON.", error.Message);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("1")]
    [InlineData("\"x\"")]
    [InlineData("null")]
    public void TryParseRequest_NonObjectRoot_ReturnsInvalidRequest(string json)
    {
        var parsed = JsonRpcSerializer.TryParseRequest(json, out var request, out var error);

        Assert.False(parsed);
        Assert.Null(request);
        Assert.NotNull(error);
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, error!.Code);
        Assert.Equal("Request must be a JSON object.", error.Message);
    }

    [Theory]
    [InlineData("{\"method\":\"ping\"}")]
    [InlineData("{\"jsonrpc\":\"1.0\",\"method\":\"ping\"}")]
    [InlineData("{\"jsonrpc\":2.0,\"method\":\"ping\"}")]
    [InlineData("{\"jsonrpc\":null,\"method\":\"ping\"}")]
    public void TryParseRequest_BadVersion_ReturnsInvalidRequest(string json)
    {
        var parsed = JsonRpcSerializer.TryParseRequest(json, out var request, out var error);

        Assert.False(parsed);
        Assert.Null(request);
        Assert.NotNull(error);
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, error!.Code);
        Assert.Equal("Field 'jsonrpc' must be \"2.0\".", error.Message);
    }

    [Theory]
    [InlineData("{\"jsonrpc\":\"2.0\"}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"method\":\"\"}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"method\":5}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"method\":null}")]
    public void TryParseRequest_BadMethod_ReturnsInvalidRequest(string json)
    {
        var parsed = JsonRpcSerializer.TryParseRequest(json, out var request, out var error);

        Assert.False(parsed);
        Assert.Null(request);
        Assert.NotNull(error);
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, error!.Code);
        Assert.Equal("Field 'method' must be a non-empty string.", error.Message);
    }

    [Theory]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":{},\"method\":\"ping\"}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":[],\"method\":\"ping\"}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":true,\"method\":\"ping\"}")]
    public void TryParseRequest_BadIdKind_ReturnsInvalidRequest(string json)
    {
        var parsed = JsonRpcSerializer.TryParseRequest(json, out var request, out var error);

        Assert.False(parsed);
        Assert.Null(request);
        Assert.NotNull(error);
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, error!.Code);
        Assert.Equal("Field 'id' must be a string, number, or null.", error.Message);
    }

    [Theory]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"params\":\"x\"}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"params\":1}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"params\":true}")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"params\":null}")]
    public void TryParseRequest_BadParamsKind_ReturnsInvalidRequest(string json)
    {
        var parsed = JsonRpcSerializer.TryParseRequest(json, out var request, out var error);

        Assert.False(parsed);
        Assert.Null(request);
        Assert.NotNull(error);
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, error!.Code);
        Assert.Equal("Field 'params' must be an object or an array.", error.Message);
    }

    [Fact]
    public void TryParseRequest_UnknownExtraProperties_AreIgnored()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"extra\":{\"x\":1},\"trace\":\"abc\"}",
            out var request,
            out var error);

        Assert.True(parsed);
        Assert.Null(error);
        Assert.Equal("ping", request!.Method);
        Assert.Equal(1, request.Id!.Value.GetInt32());
        Assert.Null(request.Params);
    }

    [Fact]
    public void TryParseRequest_UnicodeEscapedMethod_IsDecoded()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            """{"jsonrpc":"2.0","id":1,"method":"ping"}""",
            out var request,
            out var error);

        Assert.True(parsed);
        Assert.Null(error);
        Assert.Equal("ping", request!.Method);
    }

    [Fact]
    public void Serialize_Success_WritesExactJson()
    {
        var response = JsonRpcResponse.Success(Parse("1"), Parse("{}"));

        var json = JsonRpcSerializer.Serialize(response);

        Assert.Equal("{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{}}", json);
    }

    [Fact]
    public void Serialize_Failure_WritesExactJson()
    {
        var response = JsonRpcResponse.Failure(null, JsonRpcErrorCodes.MethodNotFound, "Method not found: x");

        var json = JsonRpcSerializer.Serialize(response);

        Assert.Equal(
            "{\"jsonrpc\":\"2.0\",\"id\":null,\"error\":{\"code\":-32601,\"message\":\"Method not found: x\"}}",
            json);
    }

    [Fact]
    public void Serialize_ErrorWithData_WritesData()
    {
        var error = new JsonRpcError(JsonRpcErrorCodes.InvalidParams, "Bad params", Parse("{\"field\":\"x\"}"));
        var response = new JsonRpcResponse(Parse("1"), null, error);

        var json = JsonRpcSerializer.Serialize(response);

        Assert.Equal(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"error\":{\"code\":-32602,\"message\":\"Bad params\",\"data\":{\"field\":\"x\"}}}",
            json);
    }

    [Fact]
    public void Serialize_BothResultAndError_ErrorWins()
    {
        var response = new JsonRpcResponse(
            Parse("1"),
            Parse("{\"ok\":true}"),
            new JsonRpcError(JsonRpcErrorCodes.InternalError, "boom"));

        var json = JsonRpcSerializer.Serialize(response);

        Assert.Equal(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"error\":{\"code\":-32603,\"message\":\"boom\"}}",
            json);
    }

    [Fact]
    public void Serialize_NullResultAndNoError_WritesNullResult()
    {
        var response = new JsonRpcResponse(Parse("1"), null, null);

        var json = JsonRpcSerializer.Serialize(response);

        Assert.Equal("{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":null}", json);
    }

    [Fact]
    public void Serialize_StringId_RoundTrips()
    {
        Assert.True(JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"id\":\"req-7\",\"method\":\"ping\"}",
            out var request,
            out _));

        var json = JsonRpcSerializer.Serialize(JsonRpcResponse.Success(request!.Id, Parse("{}")));

        Assert.Equal("{\"jsonrpc\":\"2.0\",\"id\":\"req-7\",\"result\":{}}", json);
    }

    [Fact]
    public void Serialize_Output_ContainsNoNewline()
    {
        var response = JsonRpcResponse.Failure(Parse("1"), JsonRpcErrorCodes.InternalError, "line1\nline2");

        var json = JsonRpcSerializer.Serialize(response);

        Assert.DoesNotContain('\n', json);
        Assert.DoesNotContain('\r', json);
        Assert.Contains("line1\\nline2", json);
    }

    [Fact]
    public void Serialize_NullResponse_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => JsonRpcSerializer.Serialize(null!));
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
