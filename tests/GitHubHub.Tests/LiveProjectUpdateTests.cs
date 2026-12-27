using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Downloads;
using GitHubHub.Application.Installations;
using GitHubHub.Application.Projects;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure;
using GitHubHub.Infrastructure.GitHub;
using GitHubHub.Infrastructure.Installations;
using GitHubHub.Infrastructure.Projects;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;
public sealed class LiveProjectUpdateTests(ITestOutputHelper output)
{
    private static InstallationManager Installations(DownloadFixture f,ServiceProvider provider)=>new(new SqliteInstallationStore(f.Factory),provider.GetRequiredService<IPackageInspector>(),
        provider.GetRequiredService<IArchiveExtractor>(),new NeverExecuteInstaller(),new TestInstallConfirmation(false),new InstallationWorkspace(f.Paths),f.Errors);
    private static async Task<DownloadItem> Wait(IDownloadQueue queue,string source,CancellationToken token)
    {
        while(true)
        {
            token.ThrowIfCancellationRequested();var row=(await queue.GetSnapshotAsync()).Tasks.First(x=>x.SourceUrl==source);
            if(row.Status is DownloadStatus.Completed or DownloadStatus.Failed or DownloadStatus.Cancelled)return row;
            await Task.Delay(100,token);
        }
    }
    [LiveGitHubFact]
    [Trait("Category","Live")]
    public async Task RealLatestReleaseComparesWithActualOldDownloadAndBacksUpBeforeNewDownload()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        using var provider=new ServiceCollection().AddInfrastructure().AddSingleton<ISecureTokenStore,AnonymousTokenStore>().BuildServiceProvider();
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(3));var token=deadline.Token;var api=provider.GetRequiredService<IGitHubClient>();
        var latest=await api.GetLatestReleaseAsync("sharkdp","fd",token);Assert.NotNull(latest);
        var releases=await api.GetReleasesAsync("sharkdp","fd",pageSize:5,cancellationToken:token);
        var old=releases.Items.First(x=>!x.IsPrerelease&&!x.IsDraft&&ReleaseVersionComparer.Compare(latest.TagName,x.TagName)==ReleaseVersionOrder.Newer
            &&x.Assets.Any(a=>a.Name.EndsWith("x86_64-pc-windows-msvc.zip",StringComparison.Ordinal)&&a.Size<16*1024*1024));
        var oldAsset=old.Assets.First(a=>a.Name.EndsWith("x86_64-pc-windows-msvc.zip",StringComparison.Ordinal));
        var newAsset=latest.Assets.First(a=>a.Name.EndsWith("x86_64-pc-windows-msvc.zip",StringComparison.Ordinal)&&a.Size<16*1024*1024);
        var queue=f.CreateQueue(provider.GetRequiredService<IDownloadTransfer>());
        await queue.EnqueueAsync([oldAsset],f.Storage.DefaultDirectory,token);var oldTask=await Wait(queue,oldAsset.DownloadUrl,token);Assert.Equal(DownloadStatus.Completed,oldTask.Status);
        var store=new SqliteProjectStore(f.Factory);var project=Assert.Single(await store.LoadAsync(token));Assert.Equal(old.TagName,project.LocalVersion);Assert.Equal(VersionEvidence.DownloadTag,project.VersionEvidence);
        var filesystem=new ProjectFileSystem(f.Paths);
        var service=new ProjectUpdates(store,filesystem,ProjectFixtures.Git(f),api,queue,Installations(f,provider),new ProjectTestConfirmation(true),f.Errors);
        var check=await service.CheckReleaseAsync(project.Id,token);Assert.Equal(ProjectOperationStatus.UpdateAvailable,check.Status);Assert.Equal(latest.TagName,check.NewVersion);
        var prepared=await service.PrepareReleaseAsync(check.Id,newAsset.Id,[],f.Storage.DefaultDirectory,token);
        Assert.NotNull(prepared.BackupPath);Assert.True(File.Exists(Path.Combine(prepared.BackupPath,"old-package",oldAsset.Name)));
        var newTask=await Wait(queue,newAsset.DownloadUrl,token);Assert.Equal(DownloadStatus.Completed,newTask.Status);
        var ready=await service.RefreshOperationAsync(prepared.Id,token);Assert.Equal(ProjectOperationStatus.ReadyToInstall,ready.Status);
        Assert.True(File.Exists(oldTask.TargetPath));Assert.Equal(oldTask.Sha256,await filesystem.HashAsync(oldTask.TargetPath,token));
        Assert.Equal(old.TagName,(await store.GetAsync(project.Id,token)).LocalVersion);
        output.WriteLine($"UTC={DateTimeOffset.UtcNow:O}\nOfficial latest={latest.TagName}; old actual release={old.TagName}\nOld source={oldAsset.DownloadUrl}; bytes={oldTask.DownloadedBytes}; SHA256={oldTask.Sha256}\nNew source={newAsset.DownloadUrl}; bytes={newTask.DownloadedBytes}; SHA256={newTask.Sha256}\nBackup manifest={prepared.BackupSha256}; status={ready.Status}; installed/executed=0; old version retained.");
    }
    [LiveGitHubFact]
    [Trait("Category","Live")]
    public async Task RealGitHubFetchReadsActualRemoteWithoutChangingWorktree()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        using var provider=new ServiceCollection().AddInfrastructure().AddSingleton<ISecureTokenStore,AnonymousTokenStore>().BuildServiceProvider();
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(2));var token=deadline.Token;
        var source=await provider.GetRequiredService<IDownloadSourceFactory>().RepositoryAsync(DownloadKind.GitClone,"octocat/Hello-World","","",1,cancellationToken:token);
        var queue=f.CreateQueue(provider.GetRequiredService<IDownloadTransfer>());await queue.EnqueueSourcesAsync([source],f.Storage.DefaultDirectory,cancellationToken:token);
        var task=await Wait(queue,source.SourceUrl,token);Assert.True(task.Status==DownloadStatus.Completed,task.Error);
        var store=new SqliteProjectStore(f.Factory);var project=Assert.Single(await store.LoadAsync(token));
        var git=new LocalGitService(new AnonymousTokenStore(),new(),new SafeZipExtractor(new()),f.Paths);
        var old=await File.ReadAllBytesAsync(Path.Combine(task.TargetPath,"README"),token);
        var service=new ProjectUpdates(store,new ProjectFileSystem(f.Paths),git,provider.GetRequiredService<IGitHubClient>(),queue,Installations(f,provider),new ProjectTestConfirmation(false),f.Errors);
        var fetched=await service.FetchAsync(project.Id,token);
        Assert.Equal(source.ExpectedCommit,fetched.CommitSha);Assert.Equal(0,fetched.Ahead);Assert.Equal(0,fetched.Behind);
        Assert.Equal(old,await File.ReadAllBytesAsync(Path.Combine(task.TargetPath,"README"),token));
        Assert.Contains(await store.OperationsAsync(token),x=>x.Kind==ProjectOperationKind.FetchGit&&x.Status==ProjectOperationStatus.Completed);
        output.WriteLine($"UTC={DateTimeOffset.UtcNow:O}; remote={fetched.Remote}; branch={fetched.Branch}; HEAD={fetched.CommitSha}; tracking={fetched.TrackingSha}; clean={fetched.Clean}; worktree unchanged.");
    }
}
