namespace AspireMcpServer;

/// <summary>
/// <see cref="IResourceCommander"/> that does nothing except record each call.
/// Intended for tests of the mutating tools, which need a commander without a running Aspire app.
/// </summary>
public sealed class NoOpResourceCommander : IResourceCommander
{
    private readonly object _gate = new();
    private readonly List<(string Action, string ResourceName)> _calls = [];

    /// <summary>
    /// Every command received so far, oldest first. The returned list is a snapshot.
    /// </summary>
    public IReadOnlyList<(string Action, string ResourceName)> Calls
    {
        get
        {
            lock (_gate)
            {
                return _calls.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public Task StartAsync(string resourceName, CancellationToken ct)
    {
        Record("start", resourceName);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(string resourceName, CancellationToken ct)
    {
        Record("stop", resourceName);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task RestartAsync(string resourceName, CancellationToken ct)
    {
        Record("restart", resourceName);
        return Task.CompletedTask;
    }

    private void Record(string action, string resourceName)
    {
        lock (_gate)
        {
            _calls.Add((action, resourceName));
        }
    }
}
