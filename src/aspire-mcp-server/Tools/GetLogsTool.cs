using System.Text.Json;

namespace AspireMcpServer.Tools;

/// <summary>
/// Read-only MCP tool that returns the most recent log lines of one resource of the Aspire app model.
/// </summary>
public static class GetLogsTool
{
    /// <summary>
    /// Tool name advertised via <c>tools/list</c>.
    /// </summary>
    public const string Name = "get_logs";

    /// <summary>
    /// Builds the <c>get_logs</c> descriptor.
    /// </summary>
    /// <param name="appModel">Source of the resource log lines.</param>
    /// <param name="options">Supplies <see cref="AspireMcpServerOptions.MaxLogLines"/>, the hard upper bound on returned lines.</param>
    /// <returns>A non-mutating tool descriptor that takes a <c>resourceName</c> and an optional <c>maxLines</c> argument.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="appModel"/> or <paramref name="options"/> is <c>null</c>.</exception>
    public static McpToolDescriptor Create(IAppModelProvider appModel, AspireMcpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(appModel);
        ArgumentNullException.ThrowIfNull(options);

        return new McpToolDescriptor(
            Name,
            "Returns the most recent log lines of one resource of the running Aspire app model, oldest first. "
                + "The number of lines is capped by the server's configured maximum; the response reports the "
                + "effective limit and whether the requested limit was truncated.",
            ToolSchemas.ResourceLogs,
            IsMutating: false,
            Handler: async (arguments, cancellationToken) =>
            {
                var resourceName = ToolSchemas.GetRequiredString(arguments, "resourceName");
                var requested = ToolSchemas.GetOptionalInt32(arguments, "maxLines");

                // Never let a client exceed the server-wide limit, and never ask for fewer than one line.
                var maxLines = requested is null
                    ? options.MaxLogLines
                    : Math.Min(Math.Max(requested.Value, 1), options.MaxLogLines);

                var lines = new List<string>();
                await foreach (var line in appModel.GetLogsAsync(resourceName, maxLines, cancellationToken))
                {
                    lines.Add(line);
                }

                return McpJson.ToElement(new LogsResult(
                    resourceName,
                    maxLines,
                    lines,
                    Truncated: requested is not null && requested.Value > options.MaxLogLines));
            });
    }
}

/// <summary>
/// Payload returned by the <c>get_logs</c> tool.
/// </summary>
/// <param name="ResourceName">Name of the resource the lines belong to.</param>
/// <param name="MaxLines">Effective line limit applied to this call, after clamping.</param>
/// <param name="Lines">Log lines, oldest first.</param>
/// <param name="Truncated">Whether the client requested more lines than <see cref="AspireMcpServerOptions.MaxLogLines"/> allows.</param>
internal sealed record LogsResult(string ResourceName, int MaxLines, IReadOnlyList<string> Lines, bool Truncated);
