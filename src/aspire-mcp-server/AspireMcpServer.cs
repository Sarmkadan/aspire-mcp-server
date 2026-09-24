namespace AspireMcpServer;

/// <summary>
/// Default <see cref="IAspireMcpServer"/> implementation.
/// Wires an <see cref="IAppModelProvider"/> to a set of built-in MCP tools
/// (<c>list_resources</c>, <c>get_resource</c>, <c>get_logs</c>, <c>get_endpoints</c>,
/// and, when mutations are allowed, <c>start_resource</c>, <c>stop_resource</c>, <c>restart_resource</c>)
/// and serves them over the configured transport.
/// </summary>
public sealed class AspireMcpServer : IAspireMcpServer
{
    private readonly IAppModelProvider _appModel;

    /// <summary>
    /// Creates a server bound to the given app model provider.
    /// </summary>
    /// <param name="appModel">Source of resource snapshots and logs.</param>
    /// <param name="tools">Tool registry. Built-in tools are added to it on <see cref="StartAsync"/>.</param>
    /// <param name="options">Server options.</param>
    public AspireMcpServer(IAppModelProvider appModel, IMcpToolRegistry tools, AspireMcpServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(appModel);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(options);

        _appModel = appModel;
        Tools = tools;
        Options = options;
    }

    /// <inheritdoc />
    public AspireMcpServerOptions Options { get; }

    /// <inheritdoc />
    public IMcpToolRegistry Tools { get; }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        _ = _appModel;
        throw new NotImplementedException("Transport bootstrap and built-in tool registration are not implemented yet.");
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException("Graceful shutdown is not implemented yet.");
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        throw new NotImplementedException("Dispose is not implemented yet.");
    }
}
