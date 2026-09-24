namespace AspireMcpServer;

/// <summary>
/// An MCP server bound to a running Aspire application.
/// Lifetime is owned by the AppHost: the server starts after the app model is built
/// and stops when the application shuts down.
/// </summary>
public interface IAspireMcpServer : IAsyncDisposable
{
    /// <summary>
    /// Options the server was configured with.
    /// </summary>
    AspireMcpServerOptions Options { get; }

    /// <summary>
    /// Tools currently exposed by the server.
    /// </summary>
    IMcpToolRegistry Tools { get; }

    /// <summary>
    /// Starts listening on the configured transport and completes the MCP <c>initialize</c> handshake
    /// for incoming clients.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops accepting connections and drains in-flight tool calls.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token; when triggered, in-flight calls are aborted.</param>
    Task StopAsync(CancellationToken cancellationToken = default);
}
