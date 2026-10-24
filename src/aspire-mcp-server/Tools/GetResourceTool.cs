using System.Text.Json;

namespace AspireMcpServer.Tools;

/// <summary>
/// Read-only MCP tool that returns a single resource of the Aspire app model by name.
/// </summary>
public static class GetResourceTool
{
    /// <summary>
    /// Tool name advertised via <c>tools/list</c>.
    /// </summary>
    public const string Name = "get_resource";

    /// <summary>
    /// Builds the <c>get_resource</c> descriptor.
    /// </summary>
    /// <param name="appModel">Source of the resource snapshot.</param>
    /// <param name="redactor">Redacts secret environment values before the snapshot is returned.</param>
    /// <returns>A non-mutating tool descriptor that takes a <c>resourceName</c> argument.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="appModel"/> or <paramref name="redactor"/> is <c>null</c>.</exception>
    public static McpToolDescriptor Create(IAppModelProvider appModel, SecretRedactor redactor)
    {
        ArgumentNullException.ThrowIfNull(appModel);
        ArgumentNullException.ThrowIfNull(redactor);

        return new McpToolDescriptor(
            Name,
            "Returns one resource of the running Aspire app model by its AppHost name: resource type, "
                + "current state, endpoints (name, scheme, URL) and dependencies (resources it waits for). "
                + "Environment variables are included only when enabled, with secret values redacted. "
                + "When no resource has that name, returns an error object instead of failing.",
            ToolSchemas.ResourceName,
            IsMutating: false,
            Handler: async (arguments, cancellationToken) =>
            {
                var resourceName = ToolSchemas.GetRequiredString(arguments, "resourceName");
                var resource = await appModel.GetResourceAsync(resourceName, cancellationToken);

                if (resource is null)
                {
                    return JsonSerializer.SerializeToElement(new
                    {
                        error = "resource_not_found",
                        resourceName,
                    });
                }

                return McpJson.ToElement(redactor.Redact(resource));
            });
    }
}
