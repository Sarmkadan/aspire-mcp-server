using AspireMcpServer.Model;

namespace AspireMcpServer;

/// <summary>
/// Reads the live Aspire app model and projects it into transport-neutral snapshots.
/// Implementations wrap <c>DistributedApplicationModel</c> and <c>ResourceNotificationService</c>.
/// </summary>
public interface IAppModelProvider
{
    /// <summary>
    /// Captures the current state of every resource in the application.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A snapshot of the whole app model.</returns>
    Task<AppModelSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Captures the current state of a single resource.
    /// </summary>
    /// <param name="resourceName">Resource name as declared in the AppHost.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resource snapshot, or <c>null</c> when no resource with that name exists.</returns>
    Task<ResourceSnapshot?> GetResourceAsync(string resourceName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Streams the most recent log lines of a resource.
    /// </summary>
    /// <param name="resourceName">Resource name.</param>
    /// <param name="maxLines">Upper bound on the number of lines returned.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Log lines, oldest first.</returns>
    IAsyncEnumerable<string> GetLogsAsync(string resourceName, int maxLines, CancellationToken cancellationToken = default);

    /// <summary>
    /// Observes resource state changes as they happen.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that ends the stream.</param>
    /// <returns>An unbounded stream of resource snapshots emitted on every state transition.</returns>
    IAsyncEnumerable<ResourceSnapshot> WatchAsync(CancellationToken cancellationToken = default);
}
