using System.Text.Json;
using AspireMcpServer.Model;

namespace AspireMcpServer.Tools;

/// <summary>
/// Read-only MCP tool that returns only the endpoints of a single resource in the Aspire app model.
/// </summary>
public static class GetEndpointsTool
{
    /// <summary>
    /// Tool name advertised via <c>tools/list</c>.
    /// </summary>
    public const string Name = "get_endpoints";

    /// <summary>
    /// Builds the <c>get_endpoints</c> descriptor.
    /// </summary>
    /// <param name="appModel">Source of the resource snapshot.</param>
    /// <returns>A non-mutating tool descriptor that takes a <c>resourceName</c> argument.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="appModel"/> is <c>null</c>.</exception>
    public static McpToolDescriptor Create(IAppModelProvider appModel)
    {
        ArgumentNullException.ThrowIfNull(appModel);

        return new McpToolDescriptor(
            Name,
            "Returns the endpoints of one resource of the running Aspire app model by its AppHost name: "
                + "for each endpoint its name, URI scheme and resolved URL. The URL is omitted when the endpoint "
                + "is not yet allocated. When no resource has that name, returns an error object instead of failing.",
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

                return McpJson.ToElement(new EndpointsResult(resource.Name, resource.Endpoints));
            });
    }
}

/// <summary>
/// Payload returned by the <c>get_endpoints</c> tool.
/// </summary>
/// <param name="ResourceName">Name of the resource the endpoints belong to.</param>
/// <param name="Endpoints">Endpoints exposed by the resource.</param>
internal sealed record EndpointsResult(string ResourceName, IReadOnlyList<ResourceEndpoint> Endpoints);
