using GitHubHub.Application.Projects;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace GitHubHub.Tests;
public sealed class ProjectLibraryTests
{
    [Fact]
    public async Task ActualCompletedDownloadsAreRegisteredAndMetadataFiltersPersist()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var file=Path.Combine(f.Paths.DataDirectory,"download.bin");await File.WriteAllBytesAsync(file,[1,2,3]);
        var row=new DownloadTask{FileName="download.bin",SourceUrl="https://github.com/test/repo/releases/download/v1.2.3/download.bin",TargetPath=file,Status=DownloadStatus.Pending};
        await f.Store.AddAsync([row],default);row.Status=DownloadStatus.Completed;await f.Store.SaveAsync(row,null,default);
        var library=ProjectFixtures.Library(f);await library.InitializeAsync();var first=Assert.Single(await library.ListAsync(new()));
        Assert.Equal(LocalProjectKind.DownloadedAsset,first.Project.Kind);Assert.Equal("v1.2.3",first.Project.LocalVersion);Assert.Equal(VersionEvidence.DownloadTag,first.Project.VersionEvidence);
        await library.SaveMetadataAsync(first.Id,new("Tools",["cli","C#"],"actual note",true,ProjectState.Active,true,12),default);
        var filtered=Assert.Single(await library.ListAsync(new("note","Tools","CLI",FavoritesOnly:true)));
        Assert.True(filtered.Project.ScheduledChecks);Assert.Equal(12,filtered.Project.CheckIntervalHours);
        Assert.Empty(await library.ListAsync(new(Kind:LocalProjectKind.Installed)));
        var fake=new DownloadTask{FileName="absent",SourceUrl="https://github.com/test/repo/releases/download/v2/no",TargetPath=Path.Combine(f.Paths.DataDirectory,"not-created"),Status=DownloadStatus.Pending};
        await f.Store.AddAsync([fake],default);fake.Status=DownloadStatus.Completed;await f.Store.SaveAsync(fake,null,default);
        Assert.Single(await library.ListAsync(new())); // A successful stub without a file cannot fabricate a local project.
    }
    [Fact]
    public async Task ForgetDoesNotDeleteFilesAndSuppressionPreventsAutomaticReappearance()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var file=Path.Combine(f.Paths.DataDirectory,"keep.bin");await File.WriteAllBytesAsync(file,[5]);
        var id=await InstallationFixtures.CompletedReleaseAsync(f,file);
        var confirm=new ProjectTestConfirmation(true);var library=ProjectFixtures.Library(f,confirm);await library.InitializeAsync();
        var project=Assert.Single(await library.ListAsync(new()));await library.ForgetAsync(project.Id,default);
        Assert.Equal(2,confirm.Reviews.Count);Assert.True(confirm.Reviews[1].RequireName);Assert.True(File.Exists(file));
        await new SqliteProjectStore(f.Factory).SynchronizeAsync(default);Assert.Empty(await library.ListAsync(new()));
        var op=Assert.Single(await new SqliteProjectStore(f.Factory).OperationsAsync(default));Assert.Equal(ProjectOperationKind.ForgetRecord,op.Kind);Assert.Null(op.LocalProjectId);
        Assert.Single((await f.Store.LoadAsync(default)).Tasks);
    }
    [Fact]
    public async Task SecondConfirmationDenialKeepsBothRecordAndFiles()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var dir=Path.Combine(f.Paths.DataDirectory,"project");Directory.CreateDirectory(dir);await File.WriteAllTextAsync(Path.Combine(dir,"user.txt"),"keep");
        var store=new SqliteProjectStore(f.Factory);var id=await store.ImportAsync(new LocalProject{Name="project",LocalPath=dir,AddedAtUtc=DateTime.UtcNow},default);
        var confirm=new ProjectTestConfirmation(true){RejectAt=2};var library=ProjectFixtures.Library(f,confirm);
        await library.RecycleAsync(id,default);Assert.True(Directory.Exists(dir));Assert.Single(await store.LoadAsync(default));
        Assert.Equal(ProjectOperationStatus.Cancelled,Assert.Single(await store.OperationsAsync(default)).Status);
    }
    [Fact]
    public async Task ActualFileCleanupMovesIntoSameVolumeBackupAndPreservesContent()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var dir=Path.Combine(f.Paths.DataDirectory,"project");Directory.CreateDirectory(dir);await File.WriteAllTextAsync(Path.Combine(dir,"user.txt"),"uncommitted data");
        var store=new SqliteProjectStore(f.Factory);var id=await store.ImportAsync(new LocalProject{Name="project",LocalPath=dir},default);
        await ProjectFixtures.Library(f).RecycleAsync(id,default);
        Assert.False(Directory.Exists(dir));Assert.Empty(await store.LoadAsync(default));
        var op=Assert.Single(await store.OperationsAsync(default));
        Assert.NotNull(op.ResultPath);Assert.Equal("uncommitted data",await File.ReadAllTextAsync(Path.Combine(op.ResultPath,"user.txt")));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(op.ResultPath)!,"restore-info.json")));
    }
    [Fact]
    public async Task MissingPathRelocationChecksHashAndDetectsDuplicates()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var original=Path.Combine(f.Paths.DataDirectory,"original.bin");await File.WriteAllBytesAsync(original,[1,2,3]);
        var store=new SqliteProjectStore(f.Factory);var fs=new ProjectFileSystem(f.Paths);
        var id=await store.ImportAsync(new LocalProject{Name="original",LocalPath=original,ContentSha256=await fs.HashAsync(original,default)},default);
        var relocated=Path.Combine(f.Paths.DataDirectory,"moved.bin");File.Move(original,relocated);
        var library=ProjectFixtures.Library(f);Assert.Single(await library.ListAsync(new(MissingOnly:true)));
        var wrong=Path.Combine(f.Paths.DataDirectory,"wrong.bin");await File.WriteAllBytesAsync(wrong,[9]);
        await Assert.ThrowsAsync<InvalidDataException>(()=>library.RelocateAsync(id,wrong,default));
        await library.RelocateAsync(id,relocated,default);Assert.Empty(await library.ListAsync(new(MissingOnly:true)));
        await Assert.ThrowsAsync<InvalidOperationException>(()=>store.ImportAsync(new LocalProject{Name="duplicate",LocalPath=relocated.ToUpperInvariant()},default));
        var consistency=await library.CheckConsistencyAsync(default);Assert.Empty(consistency.Issues);
    }
    [Fact]
    public async Task DatabaseReportsCorruptionOrDuplicateLogicalPathsWithoutMergingUserData()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var dir=Path.Combine(f.Paths.DataDirectory,"case");Directory.CreateDirectory(dir);
        await using(var db=f.Factory.CreateDbContext()){db.LocalProjects.AddRange(new LocalProject{Name="one",LocalPath=dir},new LocalProject{Name="two",LocalPath=dir.ToUpperInvariant()});await db.SaveChangesAsync();}
        var report=await ProjectFixtures.Library(f).CheckConsistencyAsync(default);
        Assert.Contains(report.Issues,x=>x.Contains("重复路径"));Assert.Equal(2,report.Projects);
    }
    [Fact]
    public async Task InstalledSoftwareFilesCannotBeMovedInsteadOfUninstalled()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var dir=Path.Combine(f.Paths.DataDirectory,"installed");Directory.CreateDirectory(dir);
        var store=new SqliteProjectStore(f.Factory);var id=await store.ImportAsync(new LocalProject{Name="installed",LocalPath=dir,Kind=LocalProjectKind.Installed},default);
        await Assert.ThrowsAsync<IOException>(()=>ProjectFixtures.Library(f).RecycleAsync(id,default));
        Assert.True(Directory.Exists(dir));Assert.Single(await store.LoadAsync(default));
    }
    [Fact]
    public async Task ConfigurationRestoreWritesNewDirectoryAndNeverOverwritesUserChanges()
    {
        await using var f=new DownloadFixture();var root=Path.Combine(f.Paths.DataDirectory,"application");Directory.CreateDirectory(root);
        var package=Path.Combine(f.Paths.DataDirectory,"old.msi");await File.WriteAllBytesAsync(package,[1,2,3]);
        var config=Path.Combine(root,"settings.json");await File.WriteAllTextAsync(config,"old settings");
        var fs=new ProjectFileSystem(f.Paths);var project=new LocalProject{Name="app",LocalPath=root,LocalVersion="v1",PackagePath=package,ContentSha256=await fs.HashAsync(package,default)};
        var backup=await fs.BackupAsync(project,["settings.json"],default);
        await File.WriteAllTextAsync(config,"new user settings");
        var target=Path.Combine(f.Paths.DataDirectory,"recovery");await fs.RestoreAsync(backup,target,default);
        Assert.Equal("old settings",await File.ReadAllTextAsync(Path.Combine(target,"configs","settings.json")));
        Assert.Equal("new user settings",await File.ReadAllTextAsync(config));
        Assert.Equal(new byte[]{1,2,3},await File.ReadAllBytesAsync(Path.Combine(target,"old-package","old.msi")));
        await Assert.ThrowsAsync<IOException>(()=>fs.RestoreAsync(backup,root,default));
        await File.WriteAllTextAsync(Path.Combine(backup.Path,"configs","settings.json"),"corrupt");
        await Assert.ThrowsAsync<InvalidDataException>(()=>fs.RestoreAsync(backup,Path.Combine(f.Paths.DataDirectory,"corrupt-recovery"),default));
        Assert.False(Directory.Exists(Path.Combine(f.Paths.DataDirectory,"corrupt-recovery")));
        await Assert.ThrowsAsync<InvalidDataException>(()=>fs.BackupAsync(project,["../outside"],default));
    }
}
