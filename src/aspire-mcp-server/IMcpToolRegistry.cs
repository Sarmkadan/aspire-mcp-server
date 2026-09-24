using System.Text.Json;

namespace AspireMcpServer;

/// <summary>
/// Handler invoked when an MCP client calls a tool.
/// </summary>
/// <param name="arguments">Tool arguments as sent by the client, validated against the tool's input schema.</param>
/// <param name="cancellationToken">Cancellation token.</param>
/// <returns>JSON result returned to the client.</returns>
public delegate Task<JsonElement> McpToolHandler(JsonElement arguments, CancellationToken cancellationToken);

/// <summary>
/// Describes a tool exposed over MCP.
/// </summary>
/// <param name="Name">Tool name, unique per server (e.g. <c>list_resources</c>).</param>
/// <param name="Description">Human/LLM-readable description of what the tool does.</param>
/// <param name="InputSchema">JSON Schema for the tool arguments.</param>
/// <param name="IsMutating">Whether the tool changes app state. Mutating tools require <see cref="AspireMcpServerOptions.AllowMutations"/>.</param>
/// <param name="Handler">Handler that executes the tool.</param>
public sealed record McpToolDescriptor(
    string Name,
    string Description,
    JsonElement InputSchema,
    bool IsMutating,
    McpToolHandler Handler);

/// <summary>
/// Registry of tools the server advertises via <c>tools/list</c> and dispatches via <c>tools/call</c>.
/// </summary>
public interface IMcpToolRegistry
{
    /// <summary>
    /// Registers a tool. Throws when a tool with the same name is already registered.
    /// </summary>
    /// <param name="descriptor">Tool descriptor.</param>
    void Register(McpToolDescriptor descriptor);

    /// <summary>
    /// Attempts to find a registered tool by name.
    /// </summary>
    /// <param name="name">Tool name.</param>
    /// <param name="descriptor">The descriptor when found.</param>
    /// <returns><c>true</c> when the tool exists.</returns>
    bool TryGet(string name, out McpToolDescriptor? descriptor);

    /// <summary>
    /// All registered tools in registration order.
    /// </summary>
    IReadOnlyCollection<McpToolDescriptor> Tools { get; }
}
