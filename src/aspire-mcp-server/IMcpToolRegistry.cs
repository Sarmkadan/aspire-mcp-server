using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.RegularExpressions;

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
/// <remarks>
/// The constructor validates its arguments and throws on the first violated rule. The same rules run on every
/// property set by a <c>with</c> expression, so a copy cannot bypass them. <c>InputSchema</c> is cloned on
/// assignment, so the descriptor owns its JSON and stays usable after the source <see cref="JsonDocument"/> is disposed.
/// <list type="bullet">
/// <item><description><c>Name</c> must not be null or whitespace and must match <c>^[a-z0-9_]{1,64}$</c>
/// (lowercase snake_case, the naming MCP clients such as Claude and Copilot accept).
/// Throws <see cref="ArgumentException"/>.</description></item>
/// <item><description><c>Description</c> must not be null or whitespace. Throws <see cref="ArgumentException"/>.</description></item>
/// <item><description><c>InputSchema</c> must be a JSON object. Throws <see cref="ArgumentException"/>, including when
/// the element belongs to an already disposed <see cref="JsonDocument"/>.</description></item>
/// <item><description><c>Handler</c> must not be null. Throws <see cref="ArgumentNullException"/>.</description></item>
/// </list>
/// </remarks>
public sealed partial record McpToolDescriptor
{
    [GeneratedRegex(@"^[a-z0-9_]{1,64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ValidNamePattern();

    /// <summary>
    /// Creates a validated tool descriptor.
    /// </summary>
    /// <param name="Name">Tool name, unique per server (e.g. <c>list_resources</c>).</param>
    /// <param name="Description">Human/LLM-readable description of what the tool does.</param>
    /// <param name="InputSchema">JSON Schema for the tool arguments.</param>
    /// <param name="IsMutating">Whether the tool changes app state. Mutating tools require <see cref="AspireMcpServerOptions.AllowMutations"/>.</param>
    /// <param name="Handler">Handler that executes the tool.</param>
    /// <exception cref="ArgumentException">A string or schema argument violates its rule (see remarks).</exception>
    /// <exception cref="ArgumentNullException"><paramref name="Handler"/> is null.</exception>
    public McpToolDescriptor(
        string Name,
        string Description,
        JsonElement InputSchema,
        bool IsMutating,
        McpToolHandler Handler)
    {
        _name = ValidateName(Name);
        _description = ValidateDescription(Description);
        _inputSchema = ValidateSchema(InputSchema);
        this.IsMutating = IsMutating;
        _handler = ValidateHandler(Handler);
    }

    private string _name;
    private string _description;
    private JsonElement _inputSchema;
    private McpToolHandler _handler;

    private static string ValidateName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Tool name must not be null or whitespace.", nameof(Name));
        }

        if (!ValidNamePattern().IsMatch(value))
        {
            throw new ArgumentException(
                $"Tool name '{value}' must match ^[a-z0-9_]{{1,64}}$ (lowercase snake_case, 1-64 characters).",
                nameof(Name));
        }

        return value;
    }

    private static string ValidateDescription(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Tool description must not be null or whitespace.", nameof(Description));
        }

        return value;
    }

    private static JsonElement ValidateSchema(JsonElement value)
    {
        try
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Tool input schema must be a JSON object.", nameof(InputSchema));
            }

            return value.Clone();
        }
        catch (ObjectDisposedException ex)
        {
            throw new ArgumentException("Tool input schema belongs to a disposed JsonDocument.", nameof(InputSchema), ex);
        }
    }

    private static McpToolHandler ValidateHandler(McpToolHandler value)
    {
        ArgumentNullException.ThrowIfNull(value, nameof(Handler));
        return value;
    }

    /// <summary>Tool name, unique per server (e.g. <c>list_resources</c>).</summary>
    public string Name
    {
        get => _name;
        init => _name = ValidateName(value);
    }

    /// <summary>Human/LLM-readable description of what the tool does.</summary>
    public string Description
    {
        get => _description;
        init => _description = ValidateDescription(value);
    }

    /// <summary>JSON Schema for the tool arguments.</summary>
    public JsonElement InputSchema
    {
        get => _inputSchema;
        init => _inputSchema = ValidateSchema(value);
    }

    /// <summary>Whether the tool changes app state. Mutating tools require <see cref="AspireMcpServerOptions.AllowMutations"/>.</summary>
    public bool IsMutating { get; init; }

    /// <summary>Handler that executes the tool.</summary>
    public McpToolHandler Handler
    {
        get => _handler;
        init => _handler = ValidateHandler(value);
    }

    /// <summary>
    /// Deconstructs the descriptor into its positional components.
    /// </summary>
    public void Deconstruct(
        out string Name,
        out string Description,
        out JsonElement InputSchema,
        out bool IsMutating,
        out McpToolHandler Handler)
    {
        Name = this.Name;
        Description = this.Description;
        InputSchema = this.InputSchema;
        IsMutating = this.IsMutating;
        Handler = this.Handler;
    }
}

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
    /// <param name="name">Tool name. Must not be null or whitespace.</param>
    /// <param name="descriptor">The descriptor when found.</param>
    /// <returns><c>true</c> when the tool exists.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>null</c>, empty or whitespace.</exception>
    bool TryGet(string name, [NotNullWhen(true)] out McpToolDescriptor? descriptor);

    /// <summary>
    /// All registered tools in registration order.
    /// </summary>
    IReadOnlyCollection<McpToolDescriptor> Tools { get; }
}
