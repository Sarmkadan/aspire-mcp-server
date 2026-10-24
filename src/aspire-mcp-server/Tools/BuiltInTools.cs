namespace AspireMcpServer.Tools;

/// <summary>
/// Registers the tools that ship with the server: the read-only app model tools, and the resource
/// command tools when <see cref="AspireMcpServerOptions.AllowMutations"/> is <c>true</c>.
/// </summary>
public static class BuiltInTools
{
    /// <summary>
    /// Names of the read-only tools that <see cref="RegisterAll"/> always registers.
    /// </summary>
    public static readonly IReadOnlyList<string> ReadOnlyToolNames =
    [
        ListResourcesTool.Name,
        GetResourceTool.Name,
        GetEndpointsTool.Name,
        GetLogsTool.Name,
    ];

    /// <summary>
    /// Names of the mutating tools that <see cref="RegisterAll"/> registers only when mutations are allowed.
    /// </summary>
    public static readonly IReadOnlyList<string> MutatingToolNames =
    [
        ResourceCommandTools.StartName,
        ResourceCommandTools.StopName,
        ResourceCommandTools.RestartName,
    ];

    /// <summary>
    /// Registers the built-in tools into <paramref name="registry"/>.
    /// Read-only tools are always registered. Mutating tools are registered only when
    /// <see cref="AspireMcpServerOptions.AllowMutations"/> is <c>true</c>.
    /// A tool whose name is already present in the registry is skipped rather than rejected, so the
    /// method can be called more than once against the same registry.
    /// </summary>
    /// <param name="registry">Registry to add the tools to.</param>
    /// <param name="appModel">Source of app model snapshots, resources and logs.</param>
    /// <param name="options">Server options. Supplies the mutation switch, the secret redaction patterns and the log line limit.</param>
    /// <param name="commander">Sends start, stop and restart commands. Required when mutations are allowed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/>, <paramref name="appModel"/> or <paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="AspireMcpServerOptions.AllowMutations"/> is <c>true</c> but <paramref name="commander"/> is <c>null</c>.
    /// Mutations require an <see cref="IResourceCommander"/>.
    /// </exception>
    public static void RegisterAll(
        IMcpToolRegistry registry,
        IAppModelProvider appModel,
        AspireMcpServerOptions options,
        IResourceCommander? commander = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(appModel);
        ArgumentNullException.ThrowIfNull(options);

        if (options.AllowMutations && commander is null)
        {
            throw new InvalidOperationException(
                "AllowMutations is true, but mutations require an IResourceCommander. Pass a commander to RegisterAll or set AllowMutations to false.");
        }

        var redactor = new SecretRedactor(options);

        RegisterIfAbsent(registry, ListResourcesTool.Create(appModel, redactor));
        RegisterIfAbsent(registry, GetResourceTool.Create(appModel, redactor));
        RegisterIfAbsent(registry, GetEndpointsTool.Create(appModel));
        RegisterIfAbsent(registry, GetLogsTool.Create(appModel, options));

        if (options.AllowMutations)
        {
            foreach (var descriptor in ResourceCommandTools.Create(commander!))
            {
                RegisterIfAbsent(registry, descriptor);
            }
        }
    }

    private static void RegisterIfAbsent(IMcpToolRegistry registry, McpToolDescriptor descriptor)
    {
        if (!registry.TryGet(descriptor.Name, out _))
        {
            registry.Register(descriptor);
        }
    }
}
