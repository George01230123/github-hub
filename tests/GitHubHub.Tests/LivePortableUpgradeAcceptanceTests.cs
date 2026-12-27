using GitHubHub.Application.Abstractions;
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
public sealed class LivePortableUpgradeAcceptanceTests(ITestOutputHelper output)
{
    private static async Task<DownloadItem> Wait(IDownloadQueue queue,string source,CancellationToken token)
    {
        while(true){token.ThrowIfCancellationRequested();var row=(await queue.GetSnapshotAsync()).Tasks.First(x=>x.SourceUrl==source);if(row.Status is DownloadStatus.Completed or DownloadStatus.Failed or DownloadStatus.Cancelled)return row;await Task.Delay(100,token);}
    }
    [LiveGitHubFact][Trait("Category","Live")]
    public async Task ActualPublicPortableReleasesUpgradeAndRollbackWithoutOverwritingOldConfiguration()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();using var provider=new ServiceCollection().AddInfrastructure().AddSingleton<ISecureTokenStore,AnonymousTokenStore>().BuildServiceProvider();
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(3));var token=deadline.Token;var api=provider.GetRequiredService<IGitHubClient>();
        var latest=await api.GetLatestReleaseAsync("sharkdp","fd",token);Assert.NotNull(latest);
        var releases=await api.GetReleasesAsync("sharkdp","fd",pageSize:10,cancellationToken:token);
        var previous=releases.Items.First(x=>!x.IsDraft&&!x.IsPrerelease&&ReleaseVersionComparer.Compare(latest.TagName,x.TagName)==ReleaseVersionOrder.Newer&&x.Assets.Any(a=>a.Name.EndsWith("x86_64-pc-windows-msvc.zip",StringComparison.Ordinal)&&a.Size<16777216));
        var oldAsset=previous.Assets.First(x=>x.Name.EndsWith("x86_64-pc-windows-msvc.zip",StringComparison.Ordinal));var newAsset=latest.Assets.First(x=>x.Name.EndsWith("x86_64-pc-windows-msvc.zip",StringComparison.Ordinal));
        var queue=f.CreateQueue(provider.GetRequiredService<IDownloadTransfer>());await queue.EnqueueAsync([oldAsset],f.Storage.DefaultDirectory,token);var old=await Wait(queue,oldAsset.DownloadUrl,token);Assert.Equal(DownloadStatus.Completed,old.Status);
        var manager=new InstallationManager(new SqliteInstallationStore(f.Factory),provider.GetRequiredService<IPackageInspector>(),provider.GetRequiredService<IArchiveExtractor>(),new NeverExecuteInstaller(),new TestInstallConfirmation(true),new InstallationWorkspace(f.Paths),f.Errors);
        await manager.InitializeAsync(token);var inspection=await manager.InspectAsync(old.Id,token);Assert.Equal(PackageKind.PortableZip,inspection.Kind);
        var oldDirectory=Path.Combine(f.Paths.DataDirectory,"actual-portable-old");var record=await manager.InstallAsync(old.Id,inspection,oldDirectory,token);Assert.NotNull(record);Assert.Equal(InstallationStatus.Extracted,record.Status);Assert.NotNull(record.LocalProjectId);
        var config=Path.Combine(oldDirectory,"user-settings.json");await File.WriteAllTextAsync(config,"{\"user\":\"preserve\"}",token);
        var files=new ProjectFileSystem(f.Paths);var oldHash=await files.DirectoryHashAsync(oldDirectory,token);var configHash=await files.HashAsync(config,token);Assert.Equal(oldAsset.Size,old.DownloadedBytes);Assert.Equal(old.Sha256,await files.HashAsync(old.TargetPath,token));var store=new SqliteProjectStore(f.Factory);
        var updates=new ProjectUpdates(store,files,ProjectFixtures.Git(f),api,queue,manager,new ProjectTestConfirmation(true),f.Errors);
        var check=await updates.CheckReleaseAsync(record.LocalProjectId.Value,token);Assert.Equal(ProjectOperationStatus.UpdateAvailable,check.Status);
        var prepared=await updates.PrepareReleaseAsync(check.Id,newAsset.Id,["user-settings.json"],f.Storage.DefaultDirectory,token);Assert.NotNull(prepared.BackupPath);Assert.NotNull(prepared.BackupSha256);
        var restored=await files.RestoreAsync(new BackupReference(prepared.BackupPath!,prepared.BackupSha256!),Path.Combine(f.Paths.DataDirectory,"verified-backup-restore"),token);
        Assert.Equal(configHash,await files.HashAsync(Path.Combine(restored,"configs","user-settings.json"),token));
        Assert.Equal(old.Sha256,await files.HashAsync(Path.Combine(restored,"old-package",Path.GetFileName(old.TargetPath)),token));
        var downloaded=await Wait(queue,newAsset.DownloadUrl,token);Assert.Equal(DownloadStatus.Completed,downloaded.Status);Assert.Equal(newAsset.Size,downloaded.DownloadedBytes);Assert.Equal(downloaded.Sha256,await files.HashAsync(downloaded.TargetPath,token));
        var newDirectory=Path.Combine(f.Paths.DataDirectory,"actual-portable-new");await updates.InstallAsync(prepared.Id,newDirectory,token);
        var upgraded=await store.GetAsync(record.LocalProjectId.Value,token);Assert.Equal(latest.TagName,upgraded.LocalVersion);Assert.Equal(newDirectory,upgraded.LocalPath);Assert.True(Directory.EnumerateFiles(newDirectory,"fd.exe",SearchOption.AllDirectories).Any());
        var newHash=await files.DirectoryHashAsync(newDirectory,token);Assert.Equal(oldHash,await files.DirectoryHashAsync(oldDirectory,token));Assert.Equal("{\"user\":\"preserve\"}",await File.ReadAllTextAsync(config,token));
        await updates.RollbackPortableAsync(prepared.Id,token);var rolledBack=await store.GetAsync(record.LocalProjectId.Value,token);Assert.Equal(previous.TagName,rolledBack.LocalVersion);Assert.Equal(oldDirectory,rolledBack.LocalPath);Assert.True(Directory.Exists(newDirectory));
        Assert.Equal(old.TargetPath,rolledBack.PackagePath);Assert.Equal(old.Id,rolledBack.DownloadTaskId);Assert.Equal(old.Sha256,rolledBack.ContentSha256);
        Assert.Equal(oldHash,await files.DirectoryHashAsync(oldDirectory,token));Assert.Equal(newHash,await files.DirectoryHashAsync(newDirectory,token));
        Assert.Equal(configHash,await files.HashAsync(config,token));Assert.Equal(old.Sha256,await files.HashAsync(old.TargetPath,token));
        Assert.Empty(await store.DatabaseIssuesAsync(token));
        if(Environment.GetEnvironmentVariable("GITHUBHUB_ACCEPTANCE_EVIDENCE_DIRECTORY") is {} evidence)
        {
            Directory.CreateDirectory(evidence);
            var proof=new
            {
                schemaVersion=1,passed=true,utc=DateTimeOffset.UtcNow,repository="sharkdp/fd",
                previousRelease=new {id=previous.Id,tag=previous.TagName,assetId=oldAsset.Id,url=oldAsset.DownloadUrl,bytes=old.DownloadedBytes,sha256=old.Sha256},
                latestRelease=new {id=latest.Id,tag=latest.TagName,assetId=newAsset.Id,url=newAsset.DownloadUrl,bytes=downloaded.DownloadedBytes,sha256=downloaded.Sha256},
                projectId=record.LocalProjectId.Value,upgradedVersion=upgraded.LocalVersion,rolledBackVersion=rolledBack.LocalVersion,
                oldDirectorySha256=oldHash,newDirectorySha256=newHash,configSha256=configHash,backupManifestSha256=prepared.BackupSha256,
                backupRestoredToNewDirectoryAndVerified=true,oldAndNewDirectoriesUnchangedAfterRollback=true,originalDownloadAndPackageRegistrationRestored=true,
                sqliteIntegrity="ok",foreignKeyViolations=0,thirdPartyProgramsExecuted=0,
                scope="portable ZIP extraction and registration switch/rollback; not system installer rollback"
            };
            await File.WriteAllTextAsync(Path.Combine(evidence,"acceptance-portable-upgrade-result.json"),System.Text.Json.JsonSerializer.Serialize(proof,new System.Text.Json.JsonSerializerOptions{WriteIndented=true}),token);
        }
        output.WriteLine($"UTC={DateTimeOffset.UtcNow:O}; actual old={previous.TagName}; actual new={latest.TagName}; new portable extracted and registration upgraded; old directory/config retained; registration rollback verified; both versions retained; third-party programs executed=0; old source={oldAsset.DownloadUrl}; new source={newAsset.DownloadUrl}.");
    }
}
