using GitHubHub.Core.Entities;
using Xunit;
using GitHubHub.Application.Downloads;

namespace GitHubHub.Tests;

public sealed class DownloadLifecycleTests
{
    [Fact]
    public async Task PauseAllIncludesPendingJobsAndResumeAllRespectsConcurrency()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transfer = new StubTransfer
        {
            Run = async (_, _, token) => { await finish.Task.WaitAsync(token); return new(10); }
        };
        var queue = fixture.CreateQueue(transfer, concurrency: 2);
        await queue.EnqueueAsync(Enumerable.Range(1, 5).Select(x => DownloadFixture.Asset(x, $"file{x}.bin")).ToArray(), fixture.Storage.DefaultDirectory);
        await DownloadFixture.WaitAsync(queue, s => s.Tasks.Count(x => x.Status == DownloadStatus.Running) == 2);
        await queue.PauseAllAsync();
        var paused = await queue.GetSnapshotAsync();
        Assert.All(paused.Tasks, x => Assert.Equal(DownloadStatus.Paused, x.Status));
        Assert.Empty(paused.History);
        await queue.ResumeAllAsync();
        finish.SetResult();
        var done = await DownloadFixture.WaitAsync(queue, s => s.Tasks.All(x => x.Status == DownloadStatus.Completed));
        Assert.Equal(5, done.History.Count);
    }

    [Fact]
    public async Task GracefulShutdownPersistsAllUnfinishedTasksAsPaused()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        var transfer = new StubTransfer
        {
            Run = async (_, progress, token) =>
            {
                await progress(new(2, 10, "\"etag\"", DateTime.UnixEpoch, 4, "test"));
                await Task.Delay(Timeout.Infinite, token);
                return new(10);
            }
        };
        var queue = fixture.CreateQueue(transfer, concurrency: 1);
        await queue.EnqueueAsync([DownloadFixture.Asset(1), DownloadFixture.Asset(2, "other.bin")], fixture.Storage.DefaultDirectory);
        await DownloadFixture.WaitAsync(queue, s => s.Tasks.Any(x => x.DownloadedBytes == 2));
        await queue.StopAsync();
        var state = await fixture.Store.LoadAsync(CancellationToken.None);
        Assert.All(state.Tasks, x => Assert.Equal(DownloadStatus.Paused, x.Status));
        Assert.Empty(state.History);
        Assert.Contains(state.Tasks, x => x.EntityTag == "\"etag\"" && x.DownloadedBytes == 2);
        var reopened = fixture.CreateQueue(new StubTransfer());
        await reopened.InitializeAsync();
        Assert.Equal(2, (await reopened.GetSnapshotAsync()).Tasks.Count);
        await reopened.ResumeAllAsync();
        await DownloadFixture.WaitAsync(reopened, s => s.Tasks.All(x => x.Status == DownloadStatus.Completed));
    }
}
