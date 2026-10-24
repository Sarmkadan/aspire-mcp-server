using System.Text.Json;
using System.Text.Json.Serialization;
using AspireMcpServer.Model;
using AspireMcpServer.Tools;

namespace AspireMcpServer;

/// <summary>
/// Source-generated JSON metadata for the transport-neutral model records.
/// Using generated metadata avoids reflection-based serialization at runtime.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppModelSnapshot))]
[JsonSerializable(typeof(ResourceSnapshot))]
[JsonSerializable(typeof(ResourceEndpoint))]
[JsonSerializable(typeof(IReadOnlyList<ResourceSnapshot>))]
[JsonSerializable(typeof(IReadOnlyList<string>))]
[JsonSerializable(typeof(IReadOnlyDictionary<string, string>))]
[JsonSerializable(typeof(EndpointsResult))]
[JsonSerializable(typeof(LogsResult))]
internal sealed partial class McpJsonSerializerContext : JsonSerializerContext
{
}

/// <summary>
/// JSON helpers shared by MCP tool handlers.
/// </summary>
public static class McpJson
{
    /// <summary>
    /// Serializer options: camelCase property names, null properties omitted, source-generated metadata.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        TypeInfoResolver = McpJsonSerializerContext.Default,
    };

    /// <summary>
    /// Serializes <paramref name="value"/> into a <see cref="JsonElement"/> for use as a tool result.
    /// </summary>
    /// <typeparam name="T">Type of the value to serialize.</typeparam>
    /// <param name="value">The value to serialize.</param>
    /// <returns>A <see cref="JsonElement"/> holding the serialized value.</returns>
    public static JsonElement ToElement<T>(T value) =>
        JsonSerializer.SerializeToElement(value, Options);
}
