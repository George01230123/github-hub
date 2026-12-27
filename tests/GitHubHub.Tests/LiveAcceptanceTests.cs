using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure;
using GitHubHub.Infrastructure.GitHub;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;
public sealed class LiveAcceptanceTests(ITestOutputHelper output)
{
    [LiveGitHubFact][Trait("Category","Live")]
    public async Task TenActualGitHubFilesAreEnqueuedTogetherAndDownloadedWithRealBytes()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();using var services=new ServiceCollection().AddInfrastructure().AddSingleton<ISecureTokenStore,AnonymousTokenStore>().BuildServiceProvider();
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(3));var token=deadline.Token;var api=services.GetRequiredService<IGitHubClient>();var factory=services.GetRequiredService<IDownloadSourceFactory>();
        var details=await api.GetRepositoryAsync("cli","cli",token);var contents=await api.GetContentsAsync("cli","cli",reference:details.DefaultBranch,cancellationToken:token);
        var files=contents.Items.Where(x=>x.Type=="file"&&x.Size is >0 and <262144).Take(10).ToArray();Assert.Equal(10,files.Length);
        var sources=new List<DownloadSource>();foreach(var file in files)sources.Add(await factory.RepositoryAsync(DownloadKind.RepositoryFile,"cli/cli",details.DefaultBranch,file.Path,0,cancellationToken:token));
        var queue=f.CreateQueue(services.GetRequiredService<IDownloadTransfer>());var count=await queue.EnqueueSourcesAsync(sources,f.Storage.DefaultDirectory,cancellationToken:token);Assert.Equal(10,count);Assert.Equal(10,(await queue.GetSnapshotAsync()).Tasks.Count);
        DownloadQueueSnapshot state;
        do{await Task.Delay(100,token);state=await queue.GetSnapshotAsync();}while(state.Tasks.Any(x=>x.Status is DownloadStatus.Running or DownloadStatus.Pending or DownloadStatus.Verifying or DownloadStatus.RetryWaiting));
        Assert.Equal(10,state.Tasks.Count);Assert.All(state.Tasks,x=>Assert.True(x.Status==DownloadStatus.Completed,x.Error));Assert.Equal(10,state.History.Count(x=>x.Succeeded));
        foreach(var item in state.Tasks){Assert.Equal(item.DownloadedBytes,new FileInfo(item.TargetPath).Length);Assert.NotNull(item.Sha256);output.WriteLine($"{item.SourceUrl}; bytes={item.DownloadedBytes}; SHA256={item.Sha256}");}
        output.WriteLine($"UTC={DateTimeOffset.UtcNow:O}; enqueued in one call=10; real completed=10; max concurrency={state.MaxConcurrency}; installed/executed=0.");
    }
}
