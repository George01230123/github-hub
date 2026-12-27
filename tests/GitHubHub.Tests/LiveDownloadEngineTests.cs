using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure;
using GitHubHub.Infrastructure.Downloads;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;
public sealed class LiveDownloadEngineTests(ITestOutputHelper output)
{
    [LiveGitHubFact]
    [Trait("Category","Live")]
    public async Task PublicZipSingleFileAndShallowCloneUseRealGitHubAndPinnedCommit()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        using var services=new ServiceCollection().AddInfrastructure().AddSingleton<ISecureTokenStore,GitHubHub.Infrastructure.GitHub.AnonymousTokenStore>().BuildServiceProvider();
        var factory=services.GetRequiredService<IDownloadSourceFactory>();
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var sources=new List<DownloadSource>();
        foreach(var kind in new[]{DownloadKind.RepositoryZip,DownloadKind.RepositoryFile,DownloadKind.GitClone})
            sources.Add(await factory.RepositoryAsync(kind,"octocat/Hello-World","","README",1,cancellationToken:timeout.Token));
        var q=f.CreateQueue(services.GetRequiredService<IDownloadTransfer>());
        await q.EnqueueSourcesAsync(sources,f.Storage.DefaultDirectory);
        DownloadQueueSnapshot state;
        do{await Task.Delay(100,timeout.Token);state=await q.GetSnapshotAsync();}
        while(state.Tasks.Any(x=>x.Status is DownloadStatus.Running or DownloadStatus.Pending or DownloadStatus.Verifying or DownloadStatus.RetryWaiting));
        foreach(var item in state.Tasks)
        {
            Assert.True(item.Status==DownloadStatus.Completed,item.Error);
            Assert.NotNull(item.Sha256);Assert.True(item.DownloadedBytes>0);
            output.WriteLine($"{item.Kind}: {item.SourceUrl}; bytes={item.DownloadedBytes}; SHA256={item.Sha256}; {item.Verification}");
        }
        var zip=state.Tasks.Single(x=>x.Kind==DownloadKind.RepositoryZip);
        using(var archive=System.IO.Compression.ZipFile.OpenRead(zip.TargetPath))Assert.Contains(archive.Entries,x=>x.FullName.EndsWith("/README",StringComparison.Ordinal));
        var file=state.Tasks.Single(x=>x.Kind==DownloadKind.RepositoryFile);
        Assert.Contains("Hello World",await File.ReadAllTextAsync(file.TargetPath));
        var clone=state.Tasks.Single(x=>x.Kind==DownloadKind.GitClone);
        Assert.True(File.Exists(Path.Combine(clone.TargetPath,".git","shallow")));
        Assert.Equal(await File.ReadAllBytesAsync(file.TargetPath),await File.ReadAllBytesAsync(Path.Combine(clone.TargetPath,"README")));
        Assert.Equal(3,(await f.Store.LoadAsync(default)).History.Count);
        output.WriteLine($"UTC={DateTimeOffset.UtcNow:O}; pinned commit={sources[0].ExpectedCommit}; anonymous credentials");
    }
}
