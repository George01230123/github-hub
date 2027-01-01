using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Downloads;
using GitHubHub.Infrastructure.Downloads;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GitHubHub.Tests;

internal sealed class InlineDispatcher : IUiDispatcher { public void Post(Action action) => action(); }
internal sealed class TestDownloadQueue : IDownloadQueue
{
    public event Action<DownloadQueueSnapshot>? Changed { add { } remove { } }
    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public DownloadQueueSnapshot Snapshot { get; set; } = new(0, [], [], 3);
    public Task<DownloadQueueSnapshot> GetSnapshotAsync() => Task.FromResult(Snapshot);
    public Task<int> EnqueueAsync(IReadOnlyList<ReleaseAssetInfo> assets, string directory, CancellationToken cancellationToken = default) => Task.FromResult(assets.Count);
    public Task PauseAsync(long id) => Task.CompletedTask;
    public Task ResumeAsync(long id, bool restart = false) => Task.CompletedTask;
    public Task PauseAllAsync() => Task.CompletedTask;
    public Task ResumeAllAsync() => Task.CompletedTask;
    public Task<int> EnqueueSourcesAsync(IReadOnlyList<DownloadSource> sources, string directory, bool start = true, CancellationToken cancellationToken = default) => Task.FromResult(sources.Count);
    public Task CancelAsync(long id) => Task.CompletedTask;
    public Task DeleteAsync(long id) => Task.CompletedTask;
    public Task SetPriorityAsync(long id, int priority) => Task.CompletedTask;
    public Task SetConcurrencyAsync(int maximum) => Task.CompletedTask;
    public Task StopAsync() => Task.CompletedTask;
}
internal sealed class TestDownloadPaths : IAppPaths
{
    public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), "GitHubHub.Tests", Guid.NewGuid().ToString("N"));
    public string DatabasePath => Path.Combine(DataDirectory, "test.db");
    public string LogDirectory => Path.Combine(DataDirectory, "logs");
}
internal sealed class StubDownloadStorage : IDownloadStorage
{
    public string DefaultDirectory => Path.Combine(Path.GetTempPath(), "GitHubHub.Tests", "downloads");
    public Task<string> AllocateAsync(string directory, string fileName, IReadOnlyCollection<string> reservedPaths, CancellationToken cancellationToken) => Task.FromResult(Path.Combine(directory, fileName));
    public Task<long> GetPartialLengthAsync(string targetPath) => Task.FromResult(0L);
    public Task ResetPartialAsync(string targetPath) => Task.CompletedTask;
}
internal sealed class TestDbFactory(DbContextOptions<HubDbContext> options) : IDbContextFactory<HubDbContext>
{
    public HubDbContext CreateDbContext() => new(options);
}
internal sealed class StubTransfer : IDownloadTransfer
{
    public Func<TransferRequest, Func<TransferProgress, Task>, CancellationToken, Task<TransferResult>> Run { get; set; }
        = (_, _, _) => Task.FromResult(new TransferResult(10));
    public Task<TransferResult> DownloadAsync(TransferRequest request, Func<TransferProgress, Task> progress, CancellationToken cancellationToken) => Run(request, progress, cancellationToken);
}
internal sealed class DownloadFixture : IAsyncDisposable
{
    public TestDownloadPaths Paths { get; } = new();
    public TestDbFactory Factory { get; }
    public SqliteDownloadStore Store { get; }
    public DownloadStorage Storage { get; }
    public DownloadSessionLock Lease { get; }
    public RecordingErrors Errors { get; } = new();
    private readonly List<DownloadQueueService> queues = [];
    public DownloadFixture()
    {
        Directory.CreateDirectory(Paths.DataDirectory);
        Factory = new(new DbContextOptionsBuilder<HubDbContext>().UseSqlite($"Data Source={Paths.DatabasePath};Foreign Keys=True;Pooling=False").Options);
        Store = new(Factory); Storage = new(Paths); Lease = new(Paths);
    }
    public async Task MigrateAsync()
    {
        await using var db = Factory.CreateDbContext();
        await db.Database.MigrateAsync();
    }
    public DownloadQueueService CreateQueue(IDownloadTransfer transfer, int concurrency = 2)
    {
        var queue = new DownloadQueueService(Store, transfer, Storage, Lease, Errors, new(concurrency));
        queues.Add(queue);
        return queue;
    }
    public static ReleaseAssetInfo Asset(long id = 1, string name = "asset.bin", long size = 10) =>
        new(id, name, size, $"https://github.com/test/repo/releases/download/v1/{id}-{name}", 0);
    public static async Task<DownloadQueueSnapshot> WaitAsync(IDownloadQueue queue, Func<DownloadQueueSnapshot, bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (true)
        {
            timeout.Token.ThrowIfCancellationRequested();
            var snapshot = await queue.GetSnapshotAsync();
            if (predicate(snapshot)) return snapshot;
            await Task.Delay(20, timeout.Token);
        }
    }
    public async ValueTask DisposeAsync()
    {
        foreach (var queue in queues) { await queue.StopAsync(); queue.Dispose(); }
        Lease.Dispose();
        // Each fixture owns a non-pooled database. Other parallel fixtures may still be active.
        var allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "GitHubHub.Tests")) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(Paths.DataDirectory).StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Unsafe test cleanup path");
        foreach (var file in Directory.EnumerateFiles(Paths.DataDirectory, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(Paths.DataDirectory, recursive: true);
    }
}
