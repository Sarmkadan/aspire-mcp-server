using System.Text.Json;
using AspireMcpServer.Protocol;

namespace AspireMcpServer.Tests.Protocol;

public sealed class JsonRpcSerializerIdRecoveryTests
{
    [Fact]
    public void TryParseRequest_InvalidParamsWithNumericId_ReturnsId()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"tools/call\",\"params\":\"oops\"}",
            out var request,
            out var error,
            out var id);

        Assert.False(parsed);
        Assert.Null(request);
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, error!.Code);
        Assert.NotNull(id);
        Assert.Equal(7, id!.Value.GetInt32());
    }

    [Fact]
    public void TryParseRequest_MalformedJson_ReturnsNullId()
    {
        var parsed = JsonRpcSerializer.TryParseRequest("{not json}", out var request, out var error, out var id);

        Assert.False(parsed);
        Assert.Null(request);
        Assert.Equal(JsonRpcErrorCodes.ParseError, error!.Code);
        Assert.Null(id);
    }

    [Fact]
    public void TryParseRequest_ObjectId_ReturnsNullIdAndInvalidRequest()
    {
        var parsed = JsonRpcSerializer.TryParseRequest(
            "{\"jsonrpc\":\"2.0\",\"id\":{},\"method\":\"ping\"}",
            out var request,
            out var error,
            out var id);

        Assert.False(parsed);
        Assert.Null(request);
        Assert.Equal(JsonRpcErrorCodes.InvalidRequest, error!.Code);
        Assert.Null(id);
    }
}
