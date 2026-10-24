using System.Runtime.CompilerServices;
using System.Threading.Channels;
using AspireMcpServer.Model;

namespace AspireMcpServer;

/// <summary>
/// <see cref="IAppModelProvider"/> backed by plain in-memory data.
/// Intended for tests, samples and offline agents where no running Aspire AppHost is available.
/// Resources and logs are pushed in by the caller via <see cref="AddOrUpdate"/>, <see cref="Remove"/> and <see cref="AppendLog"/>.
/// All members are thread-safe.
/// </summary>
public sealed class InMemoryAppModelProvider : IAppModelProvider
{
    private readonly string _applicationName;
    private readonly TimeProvider _timeProvider;
    private readonly object _gate = new();
    private readonly Dictionary<string, ResourceSnapshot> _resources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _logs = new(StringComparer.Ordinal);
    private readonly List<Channel<ResourceSnapshot>> _watchers = [];

    /// <summary>
    /// Creates an empty provider for an application.
    /// </summary>
    /// <param name="applicationName">AppHost application name reported in snapshots.</param>
    /// <param name="timeProvider">Clock used for <see cref="AppModelSnapshot.CapturedAt"/>. Defaults to <see cref="TimeProvider.System"/>.</param>
    public InMemoryAppModelProvider(string applicationName, TimeProvider? timeProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationName);

        _applicationName = applicationName;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Inserts a resource, or replaces the existing one with the same <see cref="ResourceSnapshot.Name"/> (ordinal comparison).
    /// The snapshot is then published to every active <see cref="WatchAsync"/> stream.
    /// </summary>
    /// <param name="snapshot">Resource state to store.</param>
    public void AddOrUpdate(ResourceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshot.Name);

        lock (_gate)
        {
            _resources[snapshot.Name] = snapshot;

            foreach (var watcher in _watchers)
            {
                // Unbounded channels only refuse writes after completion, and watchers are completed only after removal under the same lock.
                watcher.Writer.TryWrite(snapshot);
            }
        }
    }

    /// <summary>
    /// Removes a resource and any log lines recorded for it.
    /// </summary>
    /// <param name="name">Resource name.</param>
    /// <returns><c>true</c> when a resource was removed; <c>false</c> when no resource had that name.</returns>
    public bool Remove(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        lock (_gate)
        {
            _logs.Remove(name);
            return _resources.Remove(name);
        }
    }

    /// <summary>
    /// Appends a log line to a resource. Lines are kept in arrival order and returned by <see cref="GetLogsAsync"/>.
    /// Lines may be appended before the resource itself is added; they become visible once it exists.
    /// </summary>
    /// <param name="resourceName">Resource name.</param>
    /// <param name="line">Log line, without a trailing newline.</param>
    public void AppendLog(string resourceName, string line)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);
        ArgumentNullException.ThrowIfNull(line);

        lock (_gate)
        {
            if (!_logs.TryGetValue(resourceName, out var lines))
            {
                lines = [];
                _logs[resourceName] = lines;
            }

            lines.Add(line);
        }
    }

    /// <inheritdoc />
    public Task<AppModelSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            var resources = _resources.Values
                .OrderBy(r => r.Name, StringComparer.Ordinal)
                .ToList();

            return Task.FromResult(new AppModelSnapshot(_applicationName, _timeProvider.GetUtcNow(), resources));
        }
    }

    /// <inheritdoc />
    public Task<ResourceSnapshot?> GetResourceAsync(string resourceName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            _resources.TryGetValue(resourceName, out var snapshot);
            return Task.FromResult(snapshot);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Arguments are validated when this method is called, not when the sequence is enumerated.
    /// Returns an empty sequence when the resource is unknown. The lines are copied when enumeration starts, so later appends are not included.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="resourceName"/> is <c>null</c>, empty or whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLines"/> is zero or negative.</exception>
    public IAsyncEnumerable<string> GetLogsAsync(
        string resourceName,
        int maxLines,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLines);

        return GetLogsCoreAsync(resourceName, maxLines, cancellationToken);
    }

    private async IAsyncEnumerable<string> GetLogsCoreAsync(
        string resourceName,
        int maxLines,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string[] lines;
        lock (_gate)
        {
            if (!_resources.ContainsKey(resourceName) || !_logs.TryGetValue(resourceName, out var all))
            {
                lines = [];
            }
            else
            {
                var skip = Math.Max(0, all.Count - maxLines);
                lines = all.GetRange(skip, all.Count - skip).ToArray();
            }
        }

        // Copied under the lock; yielding happens outside it so the consumer never runs while the lock is held.
        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return line;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Each enumeration gets its own unbounded channel, so every watcher receives every update made while it is subscribed.
    /// Subscription starts when enumeration begins, so updates made before the first <c>MoveNextAsync</c> are not delivered.
    /// The stream completes without error when <paramref name="cancellationToken"/> is cancelled.
    /// </remarks>
    public async IAsyncEnumerable<ResourceSnapshot> WatchAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var channel = Channel.CreateUnbounded<ResourceSnapshot>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });

        lock (_gate)
        {
            _watchers.Add(channel);
        }

        try
        {
            while (true)
            {
                bool open;
                try
                {
                    open = await channel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    open = false;
                }

                if (!open)
                {
                    yield break;
                }

                while (channel.Reader.TryRead(out var snapshot))
                {
                    yield return snapshot;
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _watchers.Remove(channel);
            }

            channel.Writer.TryComplete();
        }
    }
}
