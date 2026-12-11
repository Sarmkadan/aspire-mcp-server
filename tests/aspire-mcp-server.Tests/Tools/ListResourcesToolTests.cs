using System.Text.Json;
using AspireMcpServer.Model;
using AspireMcpServer.Tools;

namespace AspireMcpServer.Tests.Tools;

public sealed class ListResourcesToolTests
{
    [Fact]
    public void Create_Descriptor_HasExpectedNameAndIsNotMutating()
    {
        var descriptor = ListResourcesTool.Create(
            new InMemoryAppModelProvider("test-app"),
            new SecretRedactor(new AspireMcpServerOptions()));

        Assert.Equal("list_resources", descriptor.Name);
        Assert.False(descriptor.IsMutating);
    }

    [Fact]
    public async Task Handler_TwoResources_ReturnsBothInAppModelSnapshotShape()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(new ResourceSnapshot(
            "postgres",
            "Container",
            "Running",
            [],
            new Dictionary<string, string>(),
            []));
        provider.AddOrUpdate(new ResourceSnapshot(
            "api",
            "Project",
            "Running",
            [new ResourceEndpoint("http", "http", "http://localhost:5000")],
            new Dictionary<string, string>(),
            ["postgres"]));
        var descriptor = ListResourcesTool.Create(provider, new SecretRedactor(new AspireMcpServerOptions()));

        var result = await descriptor.Handler(EmptyArguments(), CancellationToken.None);

        Assert.Equal("test-app", result.GetProperty("applicationName").GetString());
        Assert.Equal(
            ["applicationName", "capturedAt", "resources"],
            PropertyNames(result));

        var resources = result.GetProperty("resources");
        Assert.Equal(2, resources.GetArrayLength());

        var api = resources[0];
        Assert.Equal("api", api.GetProperty("name").GetString());
        Assert.Equal(
            ["name", "resourceType", "state", "endpoints", "environment", "dependsOn"],
            PropertyNames(api));

        var endpoint = api.GetProperty("endpoints")[0];
        Assert.Equal(["name", "scheme", "url"], PropertyNames(endpoint));
        Assert.Equal("http://localhost:5000", endpoint.GetProperty("url").GetString());
        Assert.Equal("postgres", api.GetProperty("dependsOn")[0].GetString());

        Assert.Equal("postgres", resources[1].GetProperty("name").GetString());
    }

    [Fact]
    public async Task Handler_ResourceWithSecretEnv_ReturnsRedactedValue()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(new ResourceSnapshot(
            "api",
            "Project",
            "Running",
            [],
            new Dictionary<string, string>
            {
                ["DB_PASSWORD"] = "hunter2",
                ["PORT"] = "8080",
            },
            []));
        var descriptor = ListResourcesTool.Create(
            provider,
            new SecretRedactor(new AspireMcpServerOptions { IncludeEnvironment = true }));

        var result = await descriptor.Handler(EmptyArguments(), CancellationToken.None);

        var environment = result.GetProperty("resources")[0].GetProperty("environment");
        Assert.Equal("***", environment.GetProperty("DB_PASSWORD").GetString());
        Assert.Equal("8080", environment.GetProperty("PORT").GetString());
        Assert.DoesNotContain("hunter2", result.GetRawText());
    }

    [Fact]
    public async Task Handler_DefaultOptions_OmitsEnvironmentValues()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(new ResourceSnapshot(
            "api",
            "Project",
            "Running",
            [],
            new Dictionary<string, string>
            {
                ["DB_PASSWORD"] = "hunter2",
                ["PORT"] = "8080",
            },
            []));
        var descriptor = ListResourcesTool.Create(provider, new SecretRedactor(new AspireMcpServerOptions()));

        var result = await descriptor.Handler(EmptyArguments(), CancellationToken.None);

        var environment = result.GetProperty("resources")[0].GetProperty("environment");
        Assert.Equal(JsonValueKind.Object, environment.ValueKind);
        Assert.Empty(environment.EnumerateObject());
        Assert.DoesNotContain("8080", result.GetRawText());
        Assert.DoesNotContain("hunter2", result.GetRawText());
    }

    [Fact]
    public async Task Handler_EmptyAppModel_ReturnsEmptyResourcesArray()
    {
        var descriptor = ListResourcesTool.Create(
            new InMemoryAppModelProvider("test-app"),
            new SecretRedactor(new AspireMcpServerOptions()));

        var result = await descriptor.Handler(EmptyArguments(), CancellationToken.None);

        var resources = result.GetProperty("resources");
        Assert.Equal(JsonValueKind.Array, resources.ValueKind);
        Assert.Equal(0, resources.GetArrayLength());
    }

    [Fact]
    public async Task Handler_CancelledToken_ThrowsOperationCanceledException()
    {
        var descriptor = ListResourcesTool.Create(
            new CancellationAwareAppModelProvider(),
            new SecretRedactor(new AspireMcpServerOptions()));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => descriptor.Handler(EmptyArguments(), cts.Token));
    }

    private static JsonElement EmptyArguments() => JsonSerializer.SerializeToElement(new { });

    private static List<string> PropertyNames(JsonElement element) =>
        element.EnumerateObject().Select(property => property.Name).ToList();

    /// <summary>
    /// Fake provider that, like the real providers, rejects work once its token is cancelled.
    /// </summary>
    private sealed class CancellationAwareAppModelProvider : IAppModelProvider
    {
        public Task<AppModelSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return Task.FromResult(new AppModelSnapshot("test-app", DateTimeOffset.UnixEpoch, []));
        }

        public Task<ResourceSnapshot?> GetResourceAsync(string resourceName, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<string> GetLogsAsync(string resourceName, int maxLines, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<ResourceSnapshot> WatchAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
