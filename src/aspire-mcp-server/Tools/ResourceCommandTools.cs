using System.Text.Json;

namespace AspireMcpServer.Tools;

/// <summary>
/// Mutating MCP tools that start, stop or restart one resource of the Aspire app model.
/// Registered only when <see cref="AspireMcpServerOptions.AllowMutations"/> is <c>true</c>.
/// </summary>
public static class ResourceCommandTools
{
    /// <summary>
    /// Tool name advertised via <c>tools/list</c> for starting a resource.
    /// </summary>
    public const string StartName = "start_resource";

    /// <summary>
    /// Tool name advertised via <c>tools/list</c> for stopping a resource.
    /// </summary>
    public const string StopName = "stop_resource";

    /// <summary>
    /// Tool name advertised via <c>tools/list</c> for restarting a resource.
    /// </summary>
    public const string RestartName = "restart_resource";

    /// <summary>
    /// Builds the three resource command descriptors.
    /// </summary>
    /// <param name="commander">Sends the commands to the running app.</param>
    /// <returns>Descriptors for <c>start_resource</c>, <c>stop_resource</c> and <c>restart_resource</c>, in that order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="commander"/> is <c>null</c>.</exception>
    public static IReadOnlyList<McpToolDescriptor> Create(IResourceCommander commander)
    {
        ArgumentNullException.ThrowIfNull(commander);

        return
        [
            CreateDescriptor(
                StartName,
                "Starts one stopped resource of the running Aspire app model by its AppHost name. "
                    + "Returns once Aspire has accepted the command, not once the resource is running.",
                "start",
                commander.StartAsync),
            CreateDescriptor(
                StopName,
                "Stops one running resource of the Aspire app model by its AppHost name. "
                    + "Returns once Aspire has accepted the command, not once the resource has stopped.",
                "stop",
                commander.StopAsync),
            CreateDescriptor(
                RestartName,
                "Restarts one resource of the Aspire app model by its AppHost name. "
                    + "Returns once Aspire has accepted the command, not once the resource is running again.",
                "restart",
                commander.RestartAsync),
        ];
    }

    private static McpToolDescriptor CreateDescriptor(
        string name,
        string description,
        string action,
        Func<string, CancellationToken, Task> command)
    {
        return new McpToolDescriptor(
            name,
            description,
            ToolSchemas.ResourceName,
            IsMutating: true,
            Handler: async (arguments, cancellationToken) =>
            {
                var resourceName = ToolSchemas.GetRequiredString(arguments, "resourceName");
                await command(resourceName, cancellationToken);

                return JsonSerializer.SerializeToElement(new
                {
                    resourceName,
                    action,
                    accepted = true,
                });
            });
    }
}
