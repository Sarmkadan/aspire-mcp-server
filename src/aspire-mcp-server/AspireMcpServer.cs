using AspireMcpServer.Tools;

namespace AspireMcpServer;

/// <summary>
/// Default <see cref="IAspireMcpServer"/> implementation.
/// Wires an <see cref="IAppModelProvider"/> to a set of built-in MCP tools
/// (<c>list_resources</c>, <c>get_resource</c>, <c>get_logs</c>, <c>get_endpoints</c>,
/// and, when mutations are allowed, <c>start_resource</c>, <c>stop_resource</c>, <c>restart_resource</c>)
/// and serves them over the configured transport.
/// </summary>
/// <remarks>
/// A server runs through a single lifecycle: <see cref="StartAsync"/> once, then <see cref="StopAsync"/>
/// or <see cref="DisposeAsync"/>. A stopped server cannot be started again; create a new instance instead.
/// State transitions are serialized, so concurrent calls to the lifecycle methods are safe.
/// </remarks>
public sealed class AspireMcpServer : IAspireMcpServer
{
    private readonly IAppModelProvider _appModel;
    private readonly IResourceCommander? _commander;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Lock _gate = new();

    private bool _started;
    private bool _stopped;
    private int _disposed;

    /// <summary>
    /// Creates a server bound to the given app model provider.
    /// </summary>
    /// <param name="appModel">Source of resource snapshots and logs.</param>
    /// <param name="tools">Tool registry. Built-in tools are added to it on <see cref="StartAsync"/>.</param>
    /// <param name="options">Server options.</param>
    /// <param name="commander">
    /// Sends start, stop and restart commands to resources. Required when <see cref="AspireMcpServerOptions.AllowMutations"/>
    /// is <c>true</c>; otherwise it is not used.
    /// </param>
    public AspireMcpServer(
        IAppModelProvider appModel,
        IMcpToolRegistry tools,
        AspireMcpServerOptions options,
        IResourceCommander? commander = null)
    {
        ArgumentNullException.ThrowIfNull(appModel);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(options);

        _appModel = appModel;
        _commander = commander;
        Tools = tools;
        Options = options;
    }

    /// <inheritdoc />
    public AspireMcpServerOptions Options { get; }

    /// <inheritdoc />
    public IMcpToolRegistry Tools { get; }

    /// <summary>
    /// <c>true</c> between a successful <see cref="StartAsync"/> and the next <see cref="StopAsync"/> or dispose.
    /// </summary>
    public bool IsStarted
    {
        get
        {
            lock (_gate)
            {
                return _started && !_stopped;
            }
        }
    }

    /// <summary>
    /// Token that is canceled when the server stops. In-flight tool calls observe it so they can be aborted.
    /// </summary>
    internal CancellationToken ShutdownToken => _shutdown.Token;

    /// <summary>
    /// Registers the built-in tools and marks the server as started.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token checked before the server starts.</param>
    /// <returns>A completed task once the server is started.</returns>
    /// <exception cref="ObjectDisposedException">The server has been disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The server is already started, has been stopped, or mutations are allowed without an <see cref="IResourceCommander"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);

            if (_stopped)
            {
                throw new InvalidOperationException("The server has been stopped and cannot be started again. Create a new instance.");
            }

            if (_started)
            {
                throw new InvalidOperationException("The server is already started.");
            }

            BuiltInTools.RegisterAll(Tools, _appModel, Options, _commander);

            // TODO transport: bind stdio or the Streamable HTTP endpoint here once a transport class exists.
            _started = true;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Marks the server as stopped and cancels <see cref="ShutdownToken"/>, aborting in-flight calls.
    /// Does nothing when the server is not started.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token. Stopping is synchronous, so it is not observed.</param>
    /// <returns>A completed task once the server is stopped.</returns>
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_started || _stopped)
            {
                return Task.CompletedTask;
            }

            _stopped = true;
            _shutdown.Cancel();
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Stops the server if it is running and releases its resources. Safe to call more than once.
    /// </summary>
    /// <returns>A task that completes when the server has been disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await StopAsync().ConfigureAwait(false);
        _shutdown.Dispose();
    }
}
