namespace AspireMcpServer.Model;

/// <summary>
/// Immutable, serialization-friendly view of a single Aspire resource at a point in time.
/// This is what MCP clients receive; it deliberately does not reference Aspire hosting types.
/// </summary>
/// <param name="Name">Resource name as declared in the AppHost.</param>
/// <param name="ResourceType">Aspire resource type (e.g. <c>Project</c>, <c>Container</c>, <c>Executable</c>).</param>
/// <param name="State">Current lifecycle state (e.g. <c>Running</c>, <c>Starting</c>, <c>Exited</c>) or <c>null</c> when unknown.</param>
/// <param name="Endpoints">Public endpoints exposed by the resource.</param>
/// <param name="Environment">Environment variables (secrets redacted). Empty unless enabled in options.</param>
/// <param name="DependsOn">Names of resources this resource waits for.</param>
public sealed record ResourceSnapshot(
    string Name,
    string ResourceType,
    string? State,
    IReadOnlyList<ResourceEndpoint> Endpoints,
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyList<string> DependsOn);

/// <summary>
/// A network endpoint exposed by a resource.
/// </summary>
/// <param name="Name">Endpoint name (e.g. <c>http</c>, <c>https</c>).</param>
/// <param name="Scheme">URI scheme.</param>
/// <param name="Url">Fully resolved URL, or <c>null</c> when the endpoint is not yet allocated.</param>
public sealed record ResourceEndpoint(string Name, string Scheme, string? Url);

/// <summary>
/// Snapshot of the whole distributed application.
/// </summary>
/// <param name="ApplicationName">AppHost application name.</param>
/// <param name="CapturedAt">UTC timestamp of the snapshot.</param>
/// <param name="Resources">All resources in the app model.</param>
public sealed record AppModelSnapshot(
    string ApplicationName,
    DateTimeOffset CapturedAt,
    IReadOnlyList<ResourceSnapshot> Resources);
