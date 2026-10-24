namespace AspireMcpServer;

/// <summary>
/// Sends lifecycle commands to resources of the running Aspire app model.
/// Implementations wrap Aspire's <c>ResourceCommandService</c>, which is the same path the dashboard
/// uses when a user clicks start, stop or restart. <see cref="IAppModelProvider"/> is read-only, so
/// mutating tools go through this seam instead.
/// </summary>
public interface IResourceCommander
{
    /// <summary>
    /// Starts a stopped resource.
    /// </summary>
    /// <param name="resourceName">Resource name as declared in the AppHost.</param>
    /// <param name="ct">Cancellation token.</param>
    Task StartAsync(string resourceName, CancellationToken ct);

    /// <summary>
    /// Stops a running resource.
    /// </summary>
    /// <param name="resourceName">Resource name as declared in the AppHost.</param>
    /// <param name="ct">Cancellation token.</param>
    Task StopAsync(string resourceName, CancellationToken ct);

    /// <summary>
    /// Restarts a resource by stopping it and starting it again.
    /// </summary>
    /// <param name="resourceName">Resource name as declared in the AppHost.</param>
    /// <param name="ct">Cancellation token.</param>
    Task RestartAsync(string resourceName, CancellationToken ct);
}
