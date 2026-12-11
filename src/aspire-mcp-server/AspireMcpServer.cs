using AspireMcpServer.Protocol;
using AspireMcpServer.Tools;
using AspireMcpServer.Transport;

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
    private readonly Func<McpRequestDispatcher, StdioTransport> _createTransport;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Lock _gate = new();

    private bool _started;
    private bool _stopped;
    private int _disposed;
    private StdioTransport? _transport;
    private Task? _transportTask;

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
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> violates a rule of <see cref="AspireMcpServerOptionsValidator"/>, such as an empty
    /// <see cref="AspireMcpServerOptions.SecretKeyPatterns"/>, a <see cref="AspireMcpServerOptions.MaxLogLines"/> outside its
    /// range, an undefined <see cref="AspireMcpServerOptions.Transport"/>, or a non-SemVer <see cref="AspireMcpServerOptions.ServerVersion"/>.
    /// The message lists every violation. A null or relative <see cref="AspireMcpServerOptions.HttpPath"/> is rejected
    /// when the transport is <see cref="McpTransport.Http"/>.
    /// </exception>
    public AspireMcpServer(
        IAppModelProvider appModel,
        IMcpToolRegistry tools,
        AspireMcpServerOptions options,
        IResourceCommander? commander = null)
        : this(appModel, tools, options, commander, StdioTransport.ForConsole)
    {
    }

    /// <summary>
    /// Creates a server whose transport is produced by <paramref name="createTransport"/>. Tests use this to avoid
    /// binding to the process console.
    /// </summary>
    internal AspireMcpServer(
        IAppModelProvider appModel,
        IMcpToolRegistry tools,
        AspireMcpServerOptions options,
        IResourceCommander? commander,
        Func<McpRequestDispatcher, StdioTransport> createTransport)
    {
        ArgumentNullException.ThrowIfNull(appModel);
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(createTransport);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLogLines);

        if (string.IsNullOrWhiteSpace(options.ServerName))
        {
            throw new ArgumentException("Server name must not be null or whitespace.", nameof(options));
        }

        if (options.Transport == McpTransport.Http && (options.HttpPath is null || !options.HttpPath.StartsWith('/')))
        {
            throw new ArgumentException($"HTTP path '{options.HttpPath}' must start with '/'.", nameof(options));
        }

        var failures = AspireMcpServerOptionsValidator.Validate(options);
        if (failures.Count > 0)
        {
            throw new ArgumentException("Invalid server options: " + string.Join(" ", failures), nameof(options));
        }

        _appModel = appModel;
        _commander = commander;
        _createTransport = createTransport;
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
    /// The exception that made the transport loop fail, or <c>null</c> while the loop is running or ended without an error.
    /// A failure is recorded here instead of being rethrown from <see cref="StopAsync"/> or <see cref="DisposeAsync"/>.
    /// </summary>
    public Exception? TransportError { get; private set; }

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
    /// <exception cref="NotSupportedException">
    /// <see cref="AspireMcpServerOptions.Transport"/> is <see cref="McpTransport.Http"/>, which is not implemented yet.
    /// The server stays stopped and no tools are registered.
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

            if (Options.Transport != McpTransport.Stdio)
            {
                throw new NotSupportedException($"Transport '{Options.Transport}' is not implemented yet. Only {nameof(McpTransport.Stdio)} is supported.");
            }

            BuiltInTools.RegisterAll(Tools, _appModel, Options, _commander);

            var transport = _createTransport(new McpRequestDispatcher(Tools, Options));
            _transport = transport;
            _transportTask = Task.Run(() => transport.RunAsync(ShutdownToken));
            _started = true;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Marks the server as stopped, cancels <see cref="ShutdownToken"/> to abort in-flight calls, and waits for the
    /// transport loop to finish. Does nothing when the server is not started.
    /// </summary>
    /// <remarks>
    /// A failure of the transport loop does not throw; it is stored in <see cref="TransportError"/>. Every call after
    /// the first still waits for the same transport loop, so a call whose wait was canceled can be retried.
    /// </remarks>
    /// <param name="cancellationToken">
    /// Cancellation token for the wait. Stopping the transport happens regardless; canceling this token only stops the wait.
    /// </param>
    /// <returns>A task that completes once the transport has stopped.</returns>
    /// <exception cref="ObjectDisposedException">The server has been disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled while the transport is still running.</exception>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        await StopCoreAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task StopCoreAsync(CancellationToken cancellationToken)
    {
        Task transportTask;
        lock (_gate)
        {
            if (!_started)
            {
                return;
            }

            if (!_stopped)
            {
                _stopped = true;
                _shutdown.Cancel();
            }

            transportTask = _transportTask!;
        }

        try
        {
            await transportTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && !transportTask.IsCompleted)
        {
            // The caller stopped waiting; the transport is still shutting down and a later call waits for it.
            throw;
        }
        catch (Exception ex) when (transportTask.IsFaulted)
        {
            TransportError = ex;
        }
    }

    /// <summary>
    /// Stops the server if it is running and releases its resources. Safe to call more than once.
    /// </summary>
    /// <remarks>
    /// Waits at most five seconds for the transport loop. If it has not stopped by then, the transport is disposed anyway.
    /// This method never throws: a transport failure is stored in <see cref="TransportError"/>, and errors while
    /// disposing the transport's streams are ignored.
    /// </remarks>
    /// <returns>A task that completes when the server has been disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Task? transportTask;
        lock (_gate)
        {
            if (_started && !_stopped)
            {
                _stopped = true;
                _shutdown.Cancel();
            }

            transportTask = _transportTask;
        }

        try
        {
            if (transportTask is not null)
            {
                await transportTask.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
        }
        catch (TimeoutException)
        {
            // The transport did not stop in time; it is disposed below and may still be running.
        }
        catch (Exception ex)
        {
            TransportError = ex;
        }
        finally
        {
            try
            {
                if (_transport is not null)
                {
                    await _transport.DisposeAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                // Flushing a closed output pipe while disposing must not fail shutdown.
            }
            finally
            {
                _shutdown.Dispose();
            }
        }
    }
}
