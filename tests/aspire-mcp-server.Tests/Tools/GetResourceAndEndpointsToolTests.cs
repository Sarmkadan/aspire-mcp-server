using System.Text.Json;
using AspireMcpServer.Model;
using AspireMcpServer.Tools;

namespace AspireMcpServer.Tests.Tools;

public sealed class GetResourceAndEndpointsToolTests
{
    [Fact]
    public void GetResource_Descriptor_HasNameSchemaAndIsReadOnly()
    {
        var descriptor = GetResourceTool.Create(
            new InMemoryAppModelProvider("test-app"),
            new SecretRedactor(new AspireMcpServerOptions()));

        Assert.Equal("get_resource", descriptor.Name);
        Assert.False(descriptor.IsMutating);
        Assert.Equal(ToolSchemas.ResourceName.GetRawText(), descriptor.InputSchema.GetRawText());
    }

    [Fact]
    public async Task GetResource_KnownResource_ReturnsCamelCaseSnapshot()
    {
        var descriptor = GetResourceTool.Create(ProviderWithApi(), new SecretRedactor(new AspireMcpServerOptions()));

        var result = await descriptor.Handler(Args("""{"resourceName":"api"}"""), CancellationToken.None);

        Assert.Equal("api", result.GetProperty("name").GetString());
        Assert.Equal("Project", result.GetProperty("resourceType").GetString());
        Assert.Equal("Running", result.GetProperty("state").GetString());

        var endpoint = Assert.Single(result.GetProperty("endpoints").EnumerateArray());
        Assert.Equal("http", endpoint.GetProperty("name").GetString());
        Assert.Equal("http", endpoint.GetProperty("scheme").GetString());
        Assert.Equal("http://localhost:5000", endpoint.GetProperty("url").GetString());

        Assert.Equal(["db"], result.GetProperty("dependsOn").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(JsonValueKind.Object, result.GetProperty("environment").ValueKind);
    }

    [Fact]
    public async Task GetResource_SecretEnvironmentValue_IsRedacted()
    {
        var redactor = new SecretRedactor(new AspireMcpServerOptions { IncludeEnvironment = true });
        var descriptor = GetResourceTool.Create(ProviderWithApi(), redactor);

        var result = await descriptor.Handler(Args("""{"resourceName":"api"}"""), CancellationToken.None);

        var environment = result.GetProperty("environment");
        Assert.Equal("***", environment.GetProperty("API_KEY").GetString());
        Assert.Equal("8080", environment.GetProperty("PORT").GetString());
        Assert.DoesNotContain("abc123", result.GetRawText());
    }

    [Fact]
    public async Task GetResource_Unknown_ReturnsResourceNotFoundObject()
    {
        var descriptor = GetResourceTool.Create(ProviderWithApi(), new SecretRedactor(new AspireMcpServerOptions()));

        var result = await descriptor.Handler(Args("""{"resourceName":"ghost"}"""), CancellationToken.None);

        Assert.Equal("{\"error\":\"resource_not_found\",\"resourceName\":\"ghost\"}", result.GetRawText());
    }

    [Fact]
    public async Task GetResource_MissingName_ThrowsArgumentException()
    {
        var descriptor = GetResourceTool.Create(ProviderWithApi(), new SecretRedactor(new AspireMcpServerOptions()));

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => descriptor.Handler(Args("{}"), CancellationToken.None));

        Assert.Equal("resourceName", exception.ParamName);
    }

    [Fact]
    public async Task GetResource_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var provider = new TokenCapturingProvider();
        var descriptor = GetResourceTool.Create(provider, new SecretRedactor(new AspireMcpServerOptions()));

        await descriptor.Handler(Args("""{"resourceName":"api"}"""), cts.Token);

        Assert.Equal(cts.Token, provider.ReceivedToken);
    }

    [Fact]
    public async Task GetEndpoints_KnownResource_ReturnsNameAndEndpoints()
    {
        var descriptor = GetEndpointsTool.Create(ProviderWithApi());

        var result = await descriptor.Handler(Args("""{"resourceName":"api"}"""), CancellationToken.None);

        Assert.Equal("api", result.GetProperty("resourceName").GetString());

        var endpoint = Assert.Single(result.GetProperty("endpoints").EnumerateArray());
        Assert.Equal("http", endpoint.GetProperty("name").GetString());
        Assert.Equal("http", endpoint.GetProperty("scheme").GetString());
        Assert.Equal("http://localhost:5000", endpoint.GetProperty("url").GetString());
    }

    [Fact]
    public async Task GetEndpoints_UnallocatedEndpoint_OmitsUrl()
    {
        var provider = ProviderWith(ApiSnapshot([new ResourceEndpoint("https", "https", null)]));
        var descriptor = GetEndpointsTool.Create(provider);

        var result = await descriptor.Handler(Args("""{"resourceName":"api"}"""), CancellationToken.None);

        var endpoint = Assert.Single(result.GetProperty("endpoints").EnumerateArray());
        Assert.Equal("https", endpoint.GetProperty("name").GetString());
        Assert.False(endpoint.TryGetProperty("url", out _));
    }

    [Fact]
    public async Task GetEndpoints_Output_ContainsNoEnvironment()
    {
        var descriptor = GetEndpointsTool.Create(ProviderWithApi());

        var result = await descriptor.Handler(Args("""{"resourceName":"api"}"""), CancellationToken.None);

        Assert.False(result.TryGetProperty("environment", out _));
        Assert.DoesNotContain("environment", result.GetRawText());
        Assert.DoesNotContain("8080", result.GetRawText());
        Assert.DoesNotContain("abc123", result.GetRawText());
    }

    [Fact]
    public async Task GetEndpoints_Unknown_ReturnsResourceNotFoundObject()
    {
        var descriptor = GetEndpointsTool.Create(ProviderWithApi());

        var result = await descriptor.Handler(Args("""{"resourceName":"ghost"}"""), CancellationToken.None);

        Assert.Equal("{\"error\":\"resource_not_found\",\"resourceName\":\"ghost\"}", result.GetRawText());
    }

    [Fact]
    public void GetEndpoints_NullProvider_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => GetEndpointsTool.Create(null!));
    }

    private static JsonElement Args(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static ResourceSnapshot ApiSnapshot(IReadOnlyList<ResourceEndpoint> endpoints) => new(
        "api",
        "Project",
        "Running",
        endpoints,
        new Dictionary<string, string>
        {
            ["API_KEY"] = "abc123",
            ["PORT"] = "8080",
        },
        ["db"]);

    private static InMemoryAppModelProvider ProviderWith(ResourceSnapshot snapshot)
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(snapshot);
        return provider;
    }

    private static InMemoryAppModelProvider ProviderWithApi() =>
        ProviderWith(ApiSnapshot([new ResourceEndpoint("http", "http", "http://localhost:5000")]));

    private sealed class TokenCapturingProvider : IAppModelProvider
    {
        public CancellationToken ReceivedToken { get; private set; }

        public Task<ResourceSnapshot?> GetResourceAsync(string resourceName, CancellationToken cancellationToken = default)
        {
            ReceivedToken = cancellationToken;
            return Task.FromResult<ResourceSnapshot?>(ApiSnapshot([]));
        }

        public Task<AppModelSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<string> GetLogsAsync(string resourceName, int maxLines, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<ResourceSnapshot> WatchAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
