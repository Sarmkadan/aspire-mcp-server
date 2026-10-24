using System.Globalization;
using System.Text.Json;
using AspireMcpServer.Model;

namespace AspireMcpServer.Tests.Model;

public sealed class ResourceSnapshotSerializationTests
{
    private static readonly DateTimeOffset _capturedAt = new(2026, 10, 24, 12, 30, 45, TimeSpan.FromHours(2));

    [Fact]
    public void Serialize_ResourceSnapshot_UsesCamelCasePropertyNames()
    {
        var resource = CreateApiResource();

        var json = JsonSerializer.Serialize(resource, McpJson.Options);

        Assert.Contains("\"resourceType\"", json);
        Assert.Contains("\"dependsOn\"", json);
        Assert.DoesNotContain("\"ResourceType\"", json);
        Assert.DoesNotContain("\"DependsOn\"", json);
    }

    [Fact]
    public void Serialize_EndpointWithNullUrl_OmitsOrNullsUrlConsistently()
    {
        var allocated = new ResourceEndpoint("http", "http", "http://localhost:5000");
        var unallocated = new ResourceEndpoint("https", "https", null);

        using var allocatedDoc = JsonDocument.Parse(JsonSerializer.Serialize(allocated, McpJson.Options));
        using var unallocatedDoc = JsonDocument.Parse(JsonSerializer.Serialize(unallocated, McpJson.Options));

        Assert.Equal("http://localhost:5000", allocatedDoc.RootElement.GetProperty("url").GetString());
        Assert.False(unallocatedDoc.RootElement.TryGetProperty("url", out _));
        Assert.Equal("https", unallocatedDoc.RootElement.GetProperty("name").GetString());

        var roundTripped = JsonSerializer.Deserialize<ResourceEndpoint>(
            JsonSerializer.Serialize(unallocated, McpJson.Options),
            McpJson.Options);

        Assert.Null(roundTripped!.Url);
        Assert.Equal(unallocated, roundTripped);
    }

    [Fact]
    public void Serialize_AppModelSnapshot_CapturedAtIsIso8601WithOffset()
    {
        var snapshot = new AppModelSnapshot("shop", _capturedAt, []);

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(snapshot, McpJson.Options));
        var capturedAt = doc.RootElement.GetProperty("capturedAt").GetString();

        Assert.Equal("2026-10-24T12:30:45+02:00", capturedAt);
        Assert.Equal(_capturedAt, DateTimeOffset.Parse(capturedAt!, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void RoundTrip_AppModelSnapshot_PreservesAllFields()
    {
        var original = new AppModelSnapshot(
            "shop",
            _capturedAt,
            [
                CreateApiResource(),
                new ResourceSnapshot(
                    "cache",
                    "Container",
                    null,
                    [new ResourceEndpoint("tcp", "tcp", null)],
                    new Dictionary<string, string>(),
                    []),
            ]);

        var json = JsonSerializer.Serialize(original, McpJson.Options);
        var actual = JsonSerializer.Deserialize<AppModelSnapshot>(json, McpJson.Options);

        Assert.NotNull(actual);
        Assert.Equal(original.ApplicationName, actual.ApplicationName);
        Assert.Equal(original.CapturedAt, actual.CapturedAt);
        Assert.Equal(original.CapturedAt.Offset, actual.CapturedAt.Offset);
        Assert.Equal(original.Resources.Count, actual.Resources.Count);

        for (var i = 0; i < original.Resources.Count; i++)
        {
            AssertResourceEqual(original.Resources[i], actual.Resources[i]);
        }
    }

    [Fact]
    public void Serialize_EmptyCollections_ProducesEmptyArraysNotNull()
    {
        var resource = new ResourceSnapshot("worker", "Executable", "Running", [], new Dictionary<string, string>(), []);
        var snapshot = new AppModelSnapshot("shop", _capturedAt, [resource]);

        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(snapshot, McpJson.Options));
        var resourceElement = doc.RootElement.GetProperty("resources")[0];

        Assert.Equal(JsonValueKind.Array, resourceElement.GetProperty("endpoints").ValueKind);
        Assert.Equal(0, resourceElement.GetProperty("endpoints").GetArrayLength());
        Assert.Equal(JsonValueKind.Object, resourceElement.GetProperty("environment").ValueKind);
        Assert.Empty(resourceElement.GetProperty("environment").EnumerateObject());
        Assert.Equal(JsonValueKind.Array, resourceElement.GetProperty("dependsOn").ValueKind);
        Assert.Equal(0, resourceElement.GetProperty("dependsOn").GetArrayLength());

        var emptySnapshot = JsonSerializer.Serialize(new AppModelSnapshot("shop", _capturedAt, []), McpJson.Options);
        using var emptyDoc = JsonDocument.Parse(emptySnapshot);

        Assert.Equal(JsonValueKind.Array, emptyDoc.RootElement.GetProperty("resources").ValueKind);
        Assert.Equal(0, emptyDoc.RootElement.GetProperty("resources").GetArrayLength());
    }

    [Fact]
    public void ModelAssembly_DoesNotReferenceAspireHosting()
    {
        var referenced = typeof(ResourceSnapshot).Assembly.GetReferencedAssemblies();

        var aspireReferences = referenced
            .Select(static assembly => assembly.Name)
            .Where(static name => name is not null && name.StartsWith("Aspire.", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(aspireReferences);
    }

    private static ResourceSnapshot CreateApiResource() =>
        new(
            "api",
            "Project",
            "Running",
            [
                new ResourceEndpoint("http", "http", "http://localhost:5000"),
                new ResourceEndpoint("https", "https", null),
            ],
            new Dictionary<string, string>
            {
                ["ASPNETCORE_URLS"] = "http://localhost:5000",
                ["ORDERS_ENABLED"] = "true",
            },
            ["postgres", "cache"]);

    private static void AssertResourceEqual(ResourceSnapshot expected, ResourceSnapshot actual)
    {
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.ResourceType, actual.ResourceType);
        Assert.Equal(expected.State, actual.State);
        Assert.Equal(expected.Endpoints, actual.Endpoints);
        Assert.Equal(expected.DependsOn, actual.DependsOn);
        Assert.Equal(
            expected.Environment.OrderBy(pair => pair.Key, StringComparer.Ordinal),
            actual.Environment.OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }
}
