using System.Text.Json;
using AspireMcpServer.Model;
using AspireMcpServer.Tools;

namespace AspireMcpServer.Tests.Tools;

public sealed class GetLogsToolTests
{
    [Fact]
    public async Task Handler_NoMaxLines_UsesOptionsMaxLogLines()
    {
        var options = new AspireMcpServerOptions { MaxLogLines = 3 };
        var provider = ProviderWithApi();
        for (var i = 1; i <= 5; i++)
        {
            provider.AppendLog("api", $"line {i}");
        }
        var descriptor = GetLogsTool.Create(provider, options);

        var result = await descriptor.Handler(
            JsonSerializer.SerializeToElement(new { resourceName = "api" }),
            CancellationToken.None);

        Assert.Equal(["line 3", "line 4", "line 5"], Lines(result));
        Assert.Equal(3, result.GetProperty("maxLines").GetInt32());
        Assert.False(result.GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public async Task Handler_MaxLinesAboveLimit_ClampsToOptionsMaxLogLinesAndFlagsTruncated()
    {
        var options = new AspireMcpServerOptions { MaxLogLines = 500 };
        var provider = ProviderWithApi();
        provider.AppendLog("api", "only line");
        var descriptor = GetLogsTool.Create(provider, options);

        var result = await descriptor.Handler(
            JsonSerializer.SerializeToElement(new { resourceName = "api", maxLines = 1000 }),
            CancellationToken.None);

        Assert.Equal(500, result.GetProperty("maxLines").GetInt32());
        Assert.True(result.GetProperty("truncated").GetBoolean());
        Assert.Equal(["only line"], Lines(result));
    }

    [Fact]
    public async Task Handler_MaxLinesWithinLimit_ReturnsRequestedCount()
    {
        var provider = ProviderWithApi();
        for (var i = 1; i <= 10; i++)
        {
            provider.AppendLog("api", $"line {i}");
        }
        var descriptor = GetLogsTool.Create(provider, new AspireMcpServerOptions());

        var result = await descriptor.Handler(
            JsonSerializer.SerializeToElement(new { resourceName = "api", maxLines = 7 }),
            CancellationToken.None);

        Assert.Equal(7, result.GetProperty("maxLines").GetInt32());
        Assert.False(result.GetProperty("truncated").GetBoolean());
        Assert.Equal(
            ["line 4", "line 5", "line 6", "line 7", "line 8", "line 9", "line 10"],
            Lines(result));
    }

    [Fact]
    public async Task Handler_UnknownResource_ReturnsEmptyLines()
    {
        var provider = ProviderWithApi();
        provider.AppendLog("api", "line 1");
        var descriptor = GetLogsTool.Create(provider, new AspireMcpServerOptions());

        var result = await descriptor.Handler(
            JsonSerializer.SerializeToElement(new { resourceName = "ghost", maxLines = 7 }),
            CancellationToken.None);

        Assert.Equal(JsonValueKind.Array, result.GetProperty("lines").ValueKind);
        Assert.Empty(Lines(result));
        Assert.Equal("ghost", result.GetProperty("resourceName").GetString());
    }

    [Fact]
    public async Task Handler_MissingResourceName_ThrowsArgumentException()
    {
        var descriptor = GetLogsTool.Create(ProviderWithApi(), new AspireMcpServerOptions());

        await Assert.ThrowsAsync<ArgumentException>(
            () => descriptor.Handler(
                JsonSerializer.SerializeToElement(new { maxLines = 7 }),
                CancellationToken.None));
    }

    [Fact]
    public async Task Handler_MaxLinesAsIntegralFloat_IsAccepted()
    {
        var provider = ProviderWithApi();
        for (var i = 1; i <= 5; i++)
        {
            provider.AppendLog("api", $"line {i}");
        }
        var descriptor = GetLogsTool.Create(provider, new AspireMcpServerOptions());
        using var arguments = JsonDocument.Parse("{\"resourceName\":\"api\",\"maxLines\":2.0}");

        var result = await descriptor.Handler(arguments.RootElement.Clone(), CancellationToken.None);

        Assert.Equal(2, result.GetProperty("maxLines").GetInt32());
        Assert.Equal(["line 4", "line 5"], Lines(result));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Handler_MaxLinesZeroOrNegative_ClampsToOne(int maxLines)
    {
        var provider = ProviderWithApi();
        provider.AppendLog("api", "first");
        provider.AppendLog("api", "last");
        var descriptor = GetLogsTool.Create(provider, new AspireMcpServerOptions());

        var result = await descriptor.Handler(
            JsonSerializer.SerializeToElement(new { resourceName = "api", maxLines }),
            CancellationToken.None);

        Assert.Equal(1, result.GetProperty("maxLines").GetInt32());
        Assert.False(result.GetProperty("truncated").GetBoolean());
        Assert.Equal(["last"], Lines(result));
    }

    private static InMemoryAppModelProvider ProviderWithApi()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(new ResourceSnapshot(
            "api",
            "Project",
            "Running",
            [],
            new Dictionary<string, string>(),
            []));
        return provider;
    }

    private static string[] Lines(JsonElement result) =>
        result.GetProperty("lines").EnumerateArray().Select(line => line.GetString()!).ToArray();
}
