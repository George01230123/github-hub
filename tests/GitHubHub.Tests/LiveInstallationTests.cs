using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;
using GitHubHub.Application.Installations;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure;
using GitHubHub.Infrastructure.Installations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;
public sealed class LiveInstallationTests(ITestOutputHelper output)
{
    [LiveGitHubFact]
    [Trait("Category","Live")]
    public async Task RealReleasePortableArchiveExtractsAndLinksLibraryWithoutExecutingAnyProgram()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        using var provider=new ServiceCollection().AddInfrastructure().AddSingleton<ISecureTokenStore,GitHubHub.Infrastructure.GitHub.AnonymousTokenStore>().BuildServiceProvider();
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(2));var token=deadline.Token;
        var api=provider.GetRequiredService<IGitHubClient>();
        var release=Assert.Single((await api.GetReleasesAsync("sharkdp","fd",pageSize:1,cancellationToken:token)).Items);
        var asset=release.Assets.First(x=>x.Name.EndsWith("x86_64-pc-windows-msvc.zip",StringComparison.Ordinal)&&x.Size<16*1024*1024);
        var queue=f.CreateQueue(provider.GetRequiredService<IDownloadTransfer>());
        await queue.EnqueueAsync([asset],f.Storage.DefaultDirectory,token);
        DownloadItem item;
        do{await Task.Delay(100,token);item=(await queue.GetSnapshotAsync()).Tasks.Single();}
        while(item.Status is DownloadStatus.Running or DownloadStatus.Pending or DownloadStatus.Verifying or DownloadStatus.RetryWaiting);
        Assert.True(item.Status==DownloadStatus.Completed,item.Error);
        var store=new SqliteInstallationStore(f.Factory);var executor=new NeverExecuteInstaller();var confirmation=new TestInstallConfirmation(true);
        var manager=new InstallationManager(store,provider.GetRequiredService<IPackageInspector>(),provider.GetRequiredService<IArchiveExtractor>(),executor,confirmation,new InstallationWorkspace(f.Paths),f.Errors);
        await manager.InitializeAsync(token);var package=await manager.InspectAsync(item.Id,token);
        Assert.Equal(PackageKind.PortableZip,package.Kind);
        var installed=await manager.InstallAsync(item.Id,package,Path.Combine(f.Paths.DataDirectory,"portable-fd"),token);
        Assert.Equal(InstallationStatus.Extracted,installed!.Status);Assert.Equal(0,executor.Calls);Assert.Equal(1,confirmation.Calls);
        var state=await manager.LoadAsync(token);var project=Assert.Single(state.Projects,x=>x.Id==installed.LocalProjectId);
        Assert.Equal(release.TagName,project.Version);Assert.Equal(installed.LocalProjectId,project.Id);
        var executable=Assert.Single(Directory.GetFiles(project.LocalPath,"fd.exe",SearchOption.AllDirectories));
        Assert.True(new FileInfo(executable).Length>0);
        Assert.Contains("ZoneId=3",await File.ReadAllTextAsync(executable+":Zone.Identifier",token));
        output.WriteLine($"UTC={DateTimeOffset.UtcNow:O}\nSource={asset.DownloadUrl}\nActual downloaded bytes={item.DownloadedBytes}\nSHA256={item.Sha256}\nType={package.Kind}; files={package.EntryCount}; expanded bytes={package.ExpandedBytes}\nManifest={installed.ManifestSha256}\nHistory={state.History.Count}; projects={state.Projects.Count}; version={project.Version}; executed programs={executor.Calls}");
    }
}
