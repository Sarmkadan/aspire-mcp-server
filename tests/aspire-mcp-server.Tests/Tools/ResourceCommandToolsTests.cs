using System.Text.Json;
using AspireMcpServer.Tools;

namespace AspireMcpServer.Tests.Tools;

public sealed class ResourceCommandToolsTests
{
    [Fact]
    public void Create_ReturnsThreeMutatingDescriptorsInOrder()
    {
        var descriptors = ResourceCommandTools.Create(new NoOpResourceCommander());

        Assert.Equal(
            new[] { "start_resource", "stop_resource", "restart_resource" },
            descriptors.Select(d => d.Name));

        foreach (var descriptor in descriptors)
        {
            Assert.True(descriptor.IsMutating);
            Assert.Equal(ToolSchemas.ResourceName.GetRawText(), descriptor.InputSchema.GetRawText());
        }
    }

    [Theory]
    [InlineData("start_resource", "start")]
    [InlineData("stop_resource", "stop")]
    [InlineData("restart_resource", "restart")]
    public async Task Handler_CallsMatchingCommanderMethod(string toolName, string action)
    {
        var commander = new NoOpResourceCommander();
        var descriptor = Find(ResourceCommandTools.Create(commander), toolName);

        var result = await descriptor.Handler(Args("""{"resourceName":"api"}"""), CancellationToken.None);

        var call = Assert.Single(commander.Calls);
        Assert.Equal(action, call.Action);
        Assert.Equal("api", call.ResourceName);
        Assert.Equal("api", result.GetProperty("resourceName").GetString());
        Assert.Equal(action, result.GetProperty("action").GetString());
        Assert.True(result.GetProperty("accepted").GetBoolean());
    }

    [Fact]
    public async Task Handler_CommanderThrows_ExceptionPropagates()
    {
        var expected = new InvalidOperationException("commander failed");
        var descriptor = Find(ResourceCommandTools.Create(new ThrowingCommander(expected)), "stop_resource");

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(
            () => descriptor.Handler(Args("""{"resourceName":"api"}"""), CancellationToken.None));

        Assert.Same(expected, actual);
    }

    [Fact]
    public async Task Handler_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        var commander = new TokenCapturingCommander();
        var descriptors = ResourceCommandTools.Create(commander);

        foreach (var descriptor in descriptors)
        {
            await descriptor.Handler(Args("""{"resourceName":"api"}"""), cts.Token);
        }

        Assert.Equal(descriptors.Count, commander.Tokens.Count);
        Assert.All(commander.Tokens, token => Assert.Equal(cts.Token, token));
    }

    [Fact]
    public void Create_NullCommander_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ResourceCommandTools.Create(null!));
    }

    private static JsonElement Args(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static McpToolDescriptor Find(IReadOnlyList<McpToolDescriptor> descriptors, string name) =>
        descriptors.Single(d => d.Name == name);

    private sealed class ThrowingCommander(Exception exception) : IResourceCommander
    {
        public Task StartAsync(string resourceName, CancellationToken ct) => Task.FromException(exception);

        public Task StopAsync(string resourceName, CancellationToken ct) => Task.FromException(exception);

        public Task RestartAsync(string resourceName, CancellationToken ct) => Task.FromException(exception);
    }

    private sealed class TokenCapturingCommander : IResourceCommander
    {
        public List<CancellationToken> Tokens { get; } = [];

        public Task StartAsync(string resourceName, CancellationToken ct)
        {
            Tokens.Add(ct);
            return Task.CompletedTask;
        }

        public Task StopAsync(string resourceName, CancellationToken ct)
        {
            Tokens.Add(ct);
            return Task.CompletedTask;
        }

        public Task RestartAsync(string resourceName, CancellationToken ct)
        {
            Tokens.Add(ct);
            return Task.CompletedTask;
        }
    }
}
