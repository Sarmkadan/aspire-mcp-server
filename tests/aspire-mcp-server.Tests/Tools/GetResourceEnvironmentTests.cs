using System.Text.Json;
using AspireMcpServer.Model;
using AspireMcpServer.Tools;

namespace AspireMcpServer.Tests.Tools;

public sealed class GetResourceEnvironmentTests
{
    [Fact]
    public async Task Handler_DefaultOptions_ReturnsEmptyEnvironment()
    {
        var descriptor = GetResourceTool.Create(ProviderWithApi(), new SecretRedactor(new AspireMcpServerOptions()));

        var result = await descriptor.Handler(ResourceArguments(), CancellationToken.None);

        var environment = result.GetProperty("environment");
        Assert.Equal(JsonValueKind.Object, environment.ValueKind);
        Assert.Empty(environment.EnumerateObject());
        Assert.DoesNotContain("8080", result.GetRawText());
        Assert.DoesNotContain("hunter2", result.GetRawText());
    }

    [Fact]
    public async Task Handler_IncludeEnvironmentTrue_ReturnsRedactedEnvironment()
    {
        var options = new AspireMcpServerOptions { IncludeEnvironment = true };
        var descriptor = GetResourceTool.Create(ProviderWithApi(), new SecretRedactor(options));

        var result = await descriptor.Handler(ResourceArguments(), CancellationToken.None);

        var environment = result.GetProperty("environment");
        Assert.Equal("8080", environment.GetProperty("PORT").GetString());
        Assert.Equal("***", environment.GetProperty("DB_PASSWORD").GetString());
        Assert.DoesNotContain("hunter2", result.GetRawText());
    }

    private static InMemoryAppModelProvider ProviderWithApi()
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

        return provider;
    }

    private static JsonElement ResourceArguments() =>
        JsonSerializer.SerializeToElement(new { resourceName = "api" });
}
