using GitHubHub.Application.Downloads;
using GitHubHub.Application.ViewModels;
using GitHubHub.Core.Entities;
using Xunit;
using QueueTask = GitHubHub.Core.Entities.DownloadTask;

namespace GitHubHub.Tests;

public sealed class DownloadQueueTests
{
    [Fact]
    public async Task ConcurrencyLimitAndCompletionHistoryArePersisted()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = 0; var maximum = 0;
        var transfer = new StubTransfer
        {
            Run = async (_, progress, token) =>
            {
                var count = Interlocked.Increment(ref current);
                InterlockedExtensions.Max(ref maximum, count);
                try { await progress(new(3, 10, "\"v1\"", null, 100, "test")); await release.Task.WaitAsync(token); return new(10); }
                finally { Interlocked.Decrement(ref current); }
            }
        };
        var queue = fixture.CreateQueue(transfer, concurrency: 2);
        var count = await queue.EnqueueAsync(Enumerable.Range(1, 5).Select(x => DownloadFixture.Asset(x, $"asset{x}.bin")).ToArray(), fixture.Storage.DefaultDirectory);
        Assert.Equal(5, count);
        await DownloadFixture.WaitAsync(queue, s => s.Tasks.Count(x => x.Status == DownloadStatus.Running && x.DownloadedBytes == 3) == 2);
        Assert.Equal(2, Volatile.Read(ref maximum));
        release.SetResult();
        var complete = await DownloadFixture.WaitAsync(queue, s => s.Tasks.All(x => x.Status == DownloadStatus.Completed));
        Assert.Equal(5, complete.History.Count);
        Assert.All(complete.History, x => Assert.True(x.Succeeded));
        Assert.InRange(maximum, 1, 2);
        var persisted = await fixture.Store.LoadAsync(CancellationToken.None);
        Assert.Equal(5, persisted.History.Count);
        Assert.All(persisted.Tasks, x => Assert.Equal(DownloadStatus.Completed, x.Status));
    }

    [Fact]
    public async Task PauseResumeAndRestartKeepOneTaskAndDoNotInventHistoryOnPause()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        var attempts = 0;
        var transfer = new StubTransfer
        {
            Run = async (_, progress, token) =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                {
                    await progress(new(4, 10, "\"v1\"", DateTime.UnixEpoch, 4, "test"));
                    await Task.Delay(Timeout.Infinite, token);
                }
                return new(10);
            }
        };
        var queue = fixture.CreateQueue(transfer);
        await queue.EnqueueAsync([DownloadFixture.Asset()], fixture.Storage.DefaultDirectory);
        var running = await DownloadFixture.WaitAsync(queue, s => s.Tasks[0].DownloadedBytes == 4);
        var id = running.Tasks[0].Id;
        await queue.PauseAsync(id);
        var paused = await queue.GetSnapshotAsync();
        Assert.Equal(DownloadStatus.Paused, paused.Tasks[0].Status);
        Assert.Empty(paused.History);
        await queue.ResumeAsync(id);
        var done = await DownloadFixture.WaitAsync(queue, s => s.Tasks[0].Status == DownloadStatus.Completed);
        Assert.Single(done.Tasks);
        Assert.Single(done.History);
        Assert.Equal(2, attempts);
        Assert.Empty(fixture.Errors.Exceptions);
    }

    [Fact]
    public async Task FailedAttemptCanRetryAndBothAttemptsRemainInHistory()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        var transfer = new StubTransfer { Run = (_, _, _) => Task.FromException<TransferResult>(new TimeoutException("下载超时")) };
        var queue = fixture.CreateQueue(transfer);
        await queue.EnqueueAsync([DownloadFixture.Asset()], fixture.Storage.DefaultDirectory);
        var failed = await DownloadFixture.WaitAsync(queue, s => s.Tasks[0].Status == DownloadStatus.Failed);
        Assert.False(Assert.Single(failed.History).Succeeded);
        Assert.Contains("超时", failed.Tasks[0].Error);
        transfer.Run = (_, _, _) => Task.FromResult(new TransferResult(10));
        await queue.ResumeAsync(failed.Tasks[0].Id, restart: true);
        var done = await DownloadFixture.WaitAsync(queue, s => s.Tasks[0].Status == DownloadStatus.Completed);
        Assert.Equal(2, done.History.Count);
        Assert.Single(done.History, x => x.Succeeded);
    }

    [Fact]
    public async Task StartupRecoversInterruptedTasksAsPausedAndShutdownPersistsPause()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        var row = new QueueTask
        {
            FileName = "interrupted.bin",
            SourceUrl = DownloadFixture.Asset().DownloadUrl,
            TargetPath = Path.Combine(fixture.Storage.DefaultDirectory, "interrupted.bin"),
            Status = DownloadStatus.Running,
            TotalBytes = 10,
            DownloadedBytes = 4,
            EntityTag = "\"v1\"",
            CreatedAtUtc = DateTime.UtcNow
        };
        await fixture.Store.AddAsync([row], CancellationToken.None);
        var called = false;
        var transfer = new StubTransfer { Run = (_, _, _) => { called = true; return Task.FromResult(new TransferResult(10)); } };
        var queue = fixture.CreateQueue(transfer);
        await queue.InitializeAsync();
        Assert.Equal(DownloadStatus.Paused, (await queue.GetSnapshotAsync()).Tasks[0].Status);
        Assert.False(called);
        await queue.StopAsync();
        var reopened = fixture.CreateQueue(transfer);
        await reopened.InitializeAsync();
        Assert.Equal(DownloadStatus.Paused, (await reopened.GetSnapshotAsync()).Tasks[0].Status);
        await reopened.ResumeAllAsync();
        await DownloadFixture.WaitAsync(reopened, s => s.Tasks[0].Status == DownloadStatus.Completed);
    }

    [Fact]
    public async Task DuplicateAndSameNameResourcesAreHandledWithoutOverwriting()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        var queue = fixture.CreateQueue(new StubTransfer());
        var first = DownloadFixture.Asset(1, "same.bin");
        var second = DownloadFixture.Asset(2, "same.bin");
        Assert.Equal(2, await queue.EnqueueAsync([first, second], fixture.Storage.DefaultDirectory));
        Assert.Equal(0, await queue.EnqueueAsync([first], fixture.Storage.DefaultDirectory));
        var state = await queue.GetSnapshotAsync();
        Assert.Equal(2, state.Tasks.Select(x => x.TargetPath).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(state.Tasks, x => x.FileName == "same (1).bin");
    }

    [Fact]
    public async Task EntireInvalidBatchIsRejectedBeforePersistingAnyTasks()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        var queue = fixture.CreateQueue(new StubTransfer());
        await Assert.ThrowsAsync<ArgumentException>(() => queue.EnqueueAsync(
            [DownloadFixture.Asset(1), DownloadFixture.Asset(2, "../bad.bin")], fixture.Storage.DefaultDirectory));
        Assert.Empty((await fixture.Store.LoadAsync(CancellationToken.None)).Tasks);
    }

    [Fact]
    public async Task QueueViewModelUsesSnapshotProgressAndRealPort()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        var queue = fixture.CreateQueue(new StubTransfer());
        using var vm = new DownloadQueueViewModel(queue, fixture.Storage, new InlineDispatcher(), fixture.Errors);
        await vm.InitializeAsync();
        Assert.True(vm.IsReady);
        Assert.Equal(1, await vm.EnqueueAssetsAsync([DownloadFixture.Asset()]));
        await DownloadFixture.WaitAsync(queue, s => s.Tasks[0].Status == DownloadStatus.Completed);
        Assert.Equal(100, Assert.Single(vm.Tasks).Item.Percent);
        Assert.True(Assert.Single(vm.History).Succeeded);
    }
}

internal static class InterlockedExtensions
{
    public static void Max(ref int location, int value)
    {
        int current;
        do { current = Volatile.Read(ref location); if (current >= value) return; }
        while (Interlocked.CompareExchange(ref location, value, current) != current);
    }
}
