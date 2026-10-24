using AspireMcpServer.Model;

namespace AspireMcpServer.Tools;

/// <summary>
/// Read-only MCP tool that returns every resource in the Aspire app model.
/// </summary>
public static class ListResourcesTool
{
    /// <summary>
    /// Tool name advertised via <c>tools/list</c>.
    /// </summary>
    public const string Name = "list_resources";

    /// <summary>
    /// Builds the <c>list_resources</c> descriptor.
    /// </summary>
    /// <param name="appModel">Source of the app model snapshot.</param>
    /// <param name="redactor">Redacts secret environment values before the snapshot is returned.</param>
    /// <returns>A non-mutating tool descriptor that takes no arguments.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="appModel"/> or <paramref name="redactor"/> is <c>null</c>.</exception>
    public static McpToolDescriptor Create(IAppModelProvider appModel, SecretRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(appModel);
        ArgumentNullException.ThrowIfNull(redactor);

        return new McpToolDescriptor(
            Name,
            "Returns all resources in the running Aspire app model. For each resource: name, type, "
                + "current state, endpoints (name, scheme, URL) and dependencies (resources it waits for). "
                + "Environment variables are included only when enabled, with secret values redacted.",
            ToolSchemas.Empty,
            IsMutating: false,
            Handler: async (_, cancellationToken) =>
            {
                var snapshot = await appModel.GetSnapshotAsync(cancellationToken);

                var redacted = snapshot with
                {
                    Resources = snapshot.Resources.Select(resource => redactor.Redact(resource)).ToList(),
                };

                return McpJson.ToElement(redacted);
            });
    }
}
