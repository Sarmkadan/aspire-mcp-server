using AspireMcpServer.Model;

namespace AspireMcpServer.Tests;

public sealed class InMemoryAppModelProviderTests
{
    [Fact]
    public async Task AddOrUpdate_SameName_ReplacesResource()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(Snapshot("api", "Starting"));
        var replacement = Snapshot("api", "Running");

        provider.AddOrUpdate(replacement);

        var stored = await provider.GetResourceAsync("api");
        Assert.Same(replacement, stored);
        var snapshot = await provider.GetSnapshotAsync();
        Assert.Single(snapshot.Resources);
    }

    [Fact]
    public async Task AddOrUpdate_NamesDifferingByCase_AreDistinct()
    {
        var provider = new InMemoryAppModelProvider("test-app");

        provider.AddOrUpdate(Snapshot("api", "Running"));
        provider.AddOrUpdate(Snapshot("API", "Exited"));

        var snapshot = await provider.GetSnapshotAsync();
        Assert.Equal(2, snapshot.Resources.Count);
        Assert.Equal("Running", (await provider.GetResourceAsync("api"))?.State);
        Assert.Equal("Exited", (await provider.GetResourceAsync("API"))?.State);
    }

    [Fact]
    public async Task GetSnapshotAsync_ReturnsApplicationNameAndInjectedTime()
    {
        var now = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var provider = new InMemoryAppModelProvider("test-app", new FixedTimeProvider(now));

        var snapshot = await provider.GetSnapshotAsync();

        Assert.Equal("test-app", snapshot.ApplicationName);
        Assert.Equal(now, snapshot.CapturedAt);
    }

    [Fact]
    public async Task GetSnapshotAsync_OrdersByOrdinalName()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(Snapshot("b"));
        provider.AddOrUpdate(Snapshot("a"));
        provider.AddOrUpdate(Snapshot("B"));

        var snapshot = await provider.GetSnapshotAsync();

        Assert.Equal(["B", "a", "b"], snapshot.Resources.Select(r => r.Name));
    }

    [Fact]
    public async Task GetSnapshotAsync_ResultIsDetachedFromLaterChanges()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(Snapshot("api"));
        var snapshot = await provider.GetSnapshotAsync();

        provider.AddOrUpdate(Snapshot("worker"));
        provider.Remove("api");

        Assert.Single(snapshot.Resources);
        Assert.Equal("api", snapshot.Resources[0].Name);
    }

    [Fact]
    public async Task GetResourceAsync_Unknown_ReturnsNull()
    {
        var provider = new InMemoryAppModelProvider("test-app");

        var result = await provider.GetResourceAsync("missing");

        Assert.Null(result);
    }

    [Fact]
    public async Task Remove_Existing_ReturnsTrueAndDropsLogs()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(Snapshot("api"));
        provider.AppendLog("api", "first");
        provider.AppendLog("api", "second");

        var removed = provider.Remove("api");
        provider.AddOrUpdate(Snapshot("api"));

        Assert.True(removed);
        Assert.Empty(await CollectAsync(provider.GetLogsAsync("api", 10)));
    }

    [Fact]
    public void Remove_Unknown_ReturnsFalse()
    {
        var provider = new InMemoryAppModelProvider("test-app");

        Assert.False(provider.Remove("missing"));
    }

    [Fact]
    public async Task GetLogsAsync_ReturnsTailOldestFirst()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(Snapshot("api"));
        for (var i = 1; i <= 5; i++)
        {
            provider.AppendLog("api", $"l{i}");
        }

        var lines = await CollectAsync(provider.GetLogsAsync("api", 2));

        Assert.Equal(["l4", "l5"], lines);
    }

    [Fact]
    public async Task GetLogsAsync_MaxLinesLargerThanCount_ReturnsAll()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(Snapshot("api"));
        provider.AppendLog("api", "l1");
        provider.AppendLog("api", "l2");

        var lines = await CollectAsync(provider.GetLogsAsync("api", 10));

        Assert.Equal(["l1", "l2"], lines);
    }

    [Fact]
    public async Task GetLogsAsync_UnknownResource_ReturnsEmpty()
    {
        var provider = new InMemoryAppModelProvider("test-app");

        var lines = await CollectAsync(provider.GetLogsAsync("missing", 10));

        Assert.Empty(lines);
    }

    [Fact]
    public async Task GetLogsAsync_LinesAppendedBeforeResourceExists_BecomeVisibleAfterAdd()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AppendLog("api", "early");
        var beforeAdd = await CollectAsync(provider.GetLogsAsync("api", 10));

        provider.AddOrUpdate(Snapshot("api"));
        var afterAdd = await CollectAsync(provider.GetLogsAsync("api", 10));

        Assert.Empty(beforeAdd);
        Assert.Equal(["early"], afterAdd);
    }

    [Fact]
    public async Task GetLogsAsync_AppendDuringEnumeration_NotIncluded()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(Snapshot("api"));
        provider.AppendLog("api", "l1");
        provider.AppendLog("api", "l2");

        var lines = new List<string>();
        await using var enumerator = provider.GetLogsAsync("api", 10).GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync());
        lines.Add(enumerator.Current);

        provider.AppendLog("api", "l3");
        while (await enumerator.MoveNextAsync())
        {
            lines.Add(enumerator.Current);
        }

        Assert.Equal(["l1", "l2"], lines);
    }

    [Fact]
    public async Task GetLogsAsync_CancelledMidEnumeration_Throws()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        provider.AddOrUpdate(Snapshot("api"));
        provider.AppendLog("api", "l1");
        provider.AppendLog("api", "l2");
        using var cts = new CancellationTokenSource();
        await using var enumerator = provider.GetLogsAsync("api", 10, cts.Token).GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync());

        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => enumerator.MoveNextAsync().AsTask());
    }

    [Fact]
    public async Task WatchAsync_UpdateAfterSubscription_IsDelivered()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        await using var enumerator = provider.WatchAsync().GetAsyncEnumerator();
        var next = enumerator.MoveNextAsync().AsTask();

        provider.AddOrUpdate(Snapshot("api"));

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal("api", enumerator.Current.Name);
    }

    [Fact]
    public async Task WatchAsync_UpdateBeforeFirstMoveNext_IsNotDelivered()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        await using var enumerator = provider.WatchAsync().GetAsyncEnumerator();

        provider.AddOrUpdate(Snapshot("first"));
        var next = enumerator.MoveNextAsync().AsTask();
        provider.AddOrUpdate(Snapshot("second"));

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal("second", enumerator.Current.Name);
    }

    [Fact]
    public async Task WatchAsync_TwoWatchers_BothReceiveAllUpdatesInOrder()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        await using var first = provider.WatchAsync().GetAsyncEnumerator();
        await using var second = provider.WatchAsync().GetAsyncEnumerator();
        var firstNext = first.MoveNextAsync().AsTask();
        var secondNext = second.MoveNextAsync().AsTask();

        provider.AddOrUpdate(Snapshot("a"));
        provider.AddOrUpdate(Snapshot("b"));
        provider.AddOrUpdate(Snapshot("c"));

        var firstNames = new List<string>();
        var secondNames = new List<string>();
        Assert.True(await firstNext.WaitAsync(TimeSpan.FromSeconds(5)));
        firstNames.Add(first.Current.Name);
        Assert.True(await secondNext.WaitAsync(TimeSpan.FromSeconds(5)));
        secondNames.Add(second.Current.Name);
        for (var i = 1; i < 3; i++)
        {
            Assert.True(await first.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            firstNames.Add(first.Current.Name);
            Assert.True(await second.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            secondNames.Add(second.Current.Name);
        }

        Assert.Equal(["a", "b", "c"], firstNames);
        Assert.Equal(["a", "b", "c"], secondNames);
    }

    [Fact]
    public async Task WatchAsync_Cancellation_CompletesWithoutException()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        using var cts = new CancellationTokenSource();
        await using var enumerator = provider.WatchAsync(cts.Token).GetAsyncEnumerator();
        var next = enumerator.MoveNextAsync().AsTask();

        cts.Cancel();

        Assert.False(await next.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task WatchAsync_AfterCancellation_ProviderStillAcceptsUpdatesAndNewWatchers()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        using var cts = new CancellationTokenSource();
        await using (var cancelled = provider.WatchAsync(cts.Token).GetAsyncEnumerator())
        {
            var next = cancelled.MoveNextAsync().AsTask();
            cts.Cancel();
            Assert.False(await next.WaitAsync(TimeSpan.FromSeconds(5)));
        }

        provider.AddOrUpdate(Snapshot("after-cancel"));

        await using var fresh = provider.WatchAsync().GetAsyncEnumerator();
        var freshNext = fresh.MoveNextAsync().AsTask();
        provider.AddOrUpdate(Snapshot("fresh"));
        Assert.True(await freshNext.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal("fresh", fresh.Current.Name);
    }

    [Fact]
    public async Task WatchAsync_EarlyDispose_Unsubscribes()
    {
        var provider = new InMemoryAppModelProvider("test-app");
        var disposed = provider.WatchAsync().GetAsyncEnumerator();
        var next = disposed.MoveNextAsync().AsTask();
        provider.AddOrUpdate(Snapshot("before-dispose"));
        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(5)));

        await disposed.DisposeAsync();
        provider.AddOrUpdate(Snapshot("after-dispose"));

        await using var fresh = provider.WatchAsync().GetAsyncEnumerator();
        var freshNext = fresh.MoveNextAsync().AsTask();
        provider.AddOrUpdate(Snapshot("fresh"));
        Assert.True(await freshNext.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal("fresh", fresh.Current.Name);
    }

    [Fact]
    public async Task ConcurrentAddOrUpdateAndWatch_DeliversEveryUpdateOnce()
    {
        const int writers = 4;
        const int updatesPerWriter = 250;
        var provider = new InMemoryAppModelProvider("test-app");
        await using var enumerator = provider.WatchAsync().GetAsyncEnumerator();
        var first = enumerator.MoveNextAsync().AsTask();

        var writerTasks = Enumerable.Range(0, writers)
            .Select(w => Task.Run(() =>
            {
                for (var i = 0; i < updatesPerWriter; i++)
                {
                    provider.AddOrUpdate(Snapshot("api", $"w{w}-{i}"));
                }
            }))
            .ToArray();

        var received = new List<string>();
        Assert.True(await first.WaitAsync(TimeSpan.FromSeconds(5)));
        received.Add(enumerator.Current.State!);
        while (received.Count < writers * updatesPerWriter)
        {
            Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
            received.Add(enumerator.Current.State!);
        }

        await Task.WhenAll(writerTasks).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(writers * updatesPerWriter, received.Count);
        Assert.Equal(writers * updatesPerWriter, received.ToHashSet().Count);
    }

    private static ResourceSnapshot Snapshot(string name, string? state = "Running") =>
        new(name, "Project", state, [], new Dictionary<string, string>(), []);

    private static async Task<List<string>> CollectAsync(IAsyncEnumerable<string> source)
    {
        var lines = new List<string>();
        await foreach (var line in source)
        {
            lines.Add(line);
        }

        return lines;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
