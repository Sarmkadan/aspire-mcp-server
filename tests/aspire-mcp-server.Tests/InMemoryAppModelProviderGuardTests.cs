using AspireMcpServer.Model;

namespace AspireMcpServer.Tests;

public sealed class InMemoryAppModelProviderGuardTests
{
    public static TheoryData<string?> BlankStrings => new()
    {
        null,
        "",
        "   ",
    };

    [Theory]
    [MemberData(nameof(BlankStrings))]
    public void Constructor_BlankApplicationName_ThrowsArgumentException(string? applicationName)
    {
        var ex = Assert.ThrowsAny<ArgumentException>(() => new InMemoryAppModelProvider(applicationName!));

        Assert.Equal("applicationName", ex.ParamName);
    }

    [Fact]
    public void AddOrUpdate_NullSnapshot_ThrowsArgumentNullException()
    {
        var provider = CreateProvider();

        var ex = Assert.Throws<ArgumentNullException>(() => provider.AddOrUpdate(null!));

        Assert.Equal("snapshot", ex.ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankStrings))]
    public void AddOrUpdate_BlankSnapshotName_ThrowsArgumentException(string? name)
    {
        var provider = CreateProvider();

        Assert.ThrowsAny<ArgumentException>(() => provider.AddOrUpdate(CreateResource(name!)));
    }

    [Fact]
    public void AddOrUpdate_WhitespaceOnlySnapshotName_ThrowsArgumentException()
    {
        var provider = CreateProvider();

        Assert.Throws<ArgumentException>(() => provider.AddOrUpdate(CreateResource("   ")));
    }

    [Theory]
    [MemberData(nameof(BlankStrings))]
    public void Remove_BlankResourceName_ThrowsArgumentException(string? name)
    {
        var provider = CreateProvider();

        Assert.ThrowsAny<ArgumentException>(() => provider.Remove(name!));
    }

    [Theory]
    [MemberData(nameof(BlankStrings))]
    public void AppendLog_BlankResourceName_ThrowsArgumentException(string? name)
    {
        var provider = CreateProvider();

        Assert.ThrowsAny<ArgumentException>(() => provider.AppendLog(name!, "line"));
    }

    [Fact]
    public void AppendLog_NullLine_ThrowsArgumentNullException()
    {
        var provider = CreateProvider();

        var ex = Assert.Throws<ArgumentNullException>(() => provider.AppendLog("api", null!));

        Assert.Equal("line", ex.ParamName);
    }

    [Theory]
    [MemberData(nameof(BlankStrings))]
    public async Task GetResourceAsync_BlankResourceName_ThrowsArgumentException(string? name)
    {
        var provider = CreateProvider();

        await Assert.ThrowsAnyAsync<ArgumentException>(() => provider.GetResourceAsync(name!));
    }

    [Fact]
    public async Task GetResourceAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        var provider = CreateProvider();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => provider.GetResourceAsync("api", cts.Token));
    }

    [Fact]
    public async Task GetSnapshotAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        var provider = CreateProvider();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => provider.GetSnapshotAsync(cts.Token));
    }

    [Theory]
    [MemberData(nameof(BlankStrings))]
    public void GetLogsAsync_BlankResourceName_ThrowsArgumentExceptionBeforeEnumeration(string? name)
    {
        var provider = CreateProvider();

        Assert.ThrowsAny<ArgumentException>(() => provider.GetLogsAsync(name!, 10));
    }

    [Fact]
    public void GetLogsAsync_ZeroMaxLines_ThrowsSynchronouslyBeforeEnumeration()
    {
        var provider = CreateProvider();

        // Must throw from the call itself, not from MoveNextAsync, because GetLogsAsync is not an iterator.
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => provider.GetLogsAsync("api", 0));

        Assert.Equal("maxLines", ex.ParamName);
    }

    [Fact]
    public void GetLogsAsync_NegativeMaxLines_ThrowsArgumentOutOfRangeException()
    {
        var provider = CreateProvider();

        Assert.Throws<ArgumentOutOfRangeException>(() => provider.GetLogsAsync("api", -1));
    }

    private static InMemoryAppModelProvider CreateProvider() => new("test-app");

    private static ResourceSnapshot CreateResource(string name) =>
        new(name, "Project", "Running", [], new Dictionary<string, string>(), []);
}
