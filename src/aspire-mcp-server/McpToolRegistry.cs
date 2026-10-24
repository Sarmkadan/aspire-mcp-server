namespace AspireMcpServer;

/// <summary>
/// Default in-memory <see cref="IMcpToolRegistry"/>. Tool names are matched with ordinal comparison.
/// All members are thread-safe.
/// </summary>
public sealed class McpToolRegistry : IMcpToolRegistry
{
    private readonly Dictionary<string, McpToolDescriptor> _byName = new(StringComparer.Ordinal);
    private readonly List<McpToolDescriptor> _ordered = [];
    private readonly Lock _gate = new();

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">A tool with the same name is already registered.</exception>
    public void Register(McpToolDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        lock (_gate)
        {
            if (_byName.ContainsKey(descriptor.Name))
            {
                throw new InvalidOperationException($"A tool named '{descriptor.Name}' is already registered.");
            }

            _byName.Add(descriptor.Name, descriptor);
            _ordered.Add(descriptor);
        }
    }

    /// <inheritdoc />
    public bool TryGet(string name, out McpToolDescriptor? descriptor)
    {
        ArgumentNullException.ThrowIfNull(name);

        lock (_gate)
        {
            if (_byName.TryGetValue(name, out var found))
            {
                descriptor = found;
                return true;
            }

            descriptor = null;
            return false;
        }
    }

    /// <inheritdoc />
    /// <remarks>Returns a snapshot taken at call time; later registrations are not reflected in it.</remarks>
    public IReadOnlyCollection<McpToolDescriptor> Tools
    {
        get
        {
            lock (_gate)
            {
                return _ordered.ToArray();
            }
        }
    }
}
