using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Downloads;
using GitHubHub.Application.Installations;
using GitHubHub.Application.Projects;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Installations;
using GitHubHub.Infrastructure.Projects;
using Xunit;
namespace GitHubHub.Tests;
public sealed class ProjectUpdateTests
{
    internal sealed class QueuePort:IDownloadQueue
    {
        public int Enqueues;public DownloadQueueSnapshot State=new(0,[],[],2);
        public event Action<DownloadQueueSnapshot>? Changed{add{}remove{}}
        public Task InitializeAsync(CancellationToken cancellationToken=default)=>Task.CompletedTask;
        public Task<DownloadQueueSnapshot> GetSnapshotAsync()=>Task.FromResult(State);
        public Task<int> EnqueueAsync(IReadOnlyList<ReleaseAssetInfo> assets,string directory,CancellationToken cancellationToken=default)
        {Enqueues++;var a=assets[0];State=new(1,[new DownloadItem(99,a.Name,a.DownloadUrl,Path.Combine(directory,a.Name),DownloadStatus.Pending,0,a.Size,null,"unit-test queue boundary",0)],[],2);return Task.FromResult(1);}
        public Task<int> EnqueueSourcesAsync(IReadOnlyList<DownloadSource> sources,string directory,bool start=true,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
        public Task PauseAsync(long id)=>Task.CompletedTask;public Task ResumeAsync(long id,bool restart=false)=>Task.CompletedTask;
        public Task PauseAllAsync()=>Task.CompletedTask;public Task ResumeAllAsync()=>Task.CompletedTask;public Task StopAsync()=>Task.CompletedTask;
        public Task CancelAsync(long id)=>Task.CompletedTask;public Task DeleteAsync(long id)=>Task.CompletedTask;
        public Task SetPriorityAsync(long id,int priority)=>Task.CompletedTask;public Task SetConcurrencyAsync(int maximum)=>Task.CompletedTask;
    }
    private sealed class FailedInstallation:IInstallationManager
    {
        public string DefaultDirectory=>"";public int Calls;
        public Task InitializeAsync(CancellationToken token=default)=>Task.CompletedTask;
        public Task<IReadOnlyList<InstallCandidate>> CandidatesAsync(CancellationToken token=default)=>Task.FromResult<IReadOnlyList<InstallCandidate>>([]);
        public Task<InstallationSnapshot> LoadAsync(CancellationToken token=default)=>Task.FromResult(new InstallationSnapshot([],[]));
        public Task<PackageInspection> InspectAsync(long id,CancellationToken token)=>Task.FromResult(new PackageInspection(PackageKind.Msi,"HASH","test","2","test","test-only",false,null,0,0,"unit boundary"));
        public Task<Installation?> InstallAsync(long id,PackageInspection reviewed,string target,CancellationToken token, Action<string>? stage = null){Calls++;return Task.FromResult<Installation?>(new Installation{Id=777,Status=InstallationStatus.Failed,Detail="injected install failure"});}
        public Task RegisterInstalledDirectoryAsync(long id,string path,CancellationToken token)=>Task.CompletedTask;
        public Task WaitForIdleAsync()=>Task.CompletedTask;
    }
    private static TestGitHubClient Api()=>new(){Releases=(_,_)=>Task.FromResult(new ReleasePage([new ReleaseInfo(2,"v2","v2","notes from test HTTP boundary",false,false,DateTimeOffset.UtcNow,"https://github.com/test/repo/releases/tag/v2",[new(2,"new.zip",123,"https://github.com/test/repo/releases/download/v2/new.zip",1,"sha256:"+new string('a',64))])],1,false))};
    private static async Task<long> Project(DownloadFixture f,bool schedule=false)
    {
        var path=Path.Combine(f.Paths.DataDirectory,"old.zip");await File.WriteAllBytesAsync(path,[1,2,3]);
        return await new SqliteProjectStore(f.Factory).ImportAsync(new LocalProject{Name="old project",LocalPath=path,PackagePath=path,Kind=LocalProjectKind.DownloadedAsset,
            LocalVersion="v1",VersionEvidence=VersionEvidence.DownloadTag,RepositoryFullName="test/repo",SourceUrl="https://github.com/test/repo/releases/download/v1/old.zip",
            ContentSha256=await new ProjectFileSystem(f.Paths).HashAsync(path,default),ScheduledChecks=schedule,CheckIntervalHours=1},default);
    }
    private static ProjectUpdates Service(DownloadFixture f,QueuePort queue,IInstallationManager? install=null,TestGitHubClient? api=null,ProjectTestConfirmation? confirm=null)
        =>new(new SqliteProjectStore(f.Factory),new ProjectFileSystem(f.Paths),ProjectFixtures.Git(f),api??Api(),queue,install??new FailedInstallation(),confirm??new(true),f.Errors);
    [Fact]
    public async Task CheckIgnoreAndUnknownVersionsNeverInventSuccess()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var id=await Project(f);var q=new QueuePort();var service=Service(f,q);
        var check=await service.CheckReleaseAsync(id,default);Assert.Equal(ProjectOperationStatus.UpdateAvailable,check.Status);Assert.Contains("DownloadTag",check.Detail);
        await service.IgnoreAsync(check.Id,default);Assert.Equal(ProjectOperationStatus.Ignored,(await service.CheckReleaseAsync(id,default)).Status);
        Assert.Equal(0,q.Enqueues);
        var api=Api();api.Releases=(_,_)=>Task.FromResult(new ReleasePage([new(5,"nightly","nightly","notes",false,false,DateTimeOffset.UtcNow,"https://github.com/test/repo/releases/tag/nightly",[])],1,false));
        var unknown=await Service(f,q,api:api).CheckReleaseAsync(id,default);Assert.Equal(ProjectOperationStatus.ComparisonUnknown,unknown.Status);Assert.Equal("nightly",unknown.NewVersion);
    }
    [Fact]
    public async Task FailedBackupPreventsAnyDownloadAndFailureIsAudited()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var id=await Project(f);var q=new QueuePort();var service=Service(f,q);var check=await service.CheckReleaseAsync(id,default);
        await Assert.ThrowsAsync<FileNotFoundException>(()=>service.PrepareReleaseAsync(check.Id,2,["missing-config"],f.Storage.DefaultDirectory,default));
        Assert.Equal(0,q.Enqueues);var history=await new SqliteProjectStore(f.Factory).OperationsAsync(default);
        Assert.Contains(history,x=>x.Kind==ProjectOperationKind.PrepareRelease&&x.Status==ProjectOperationStatus.Failed);
        Assert.Equal(new byte[]{1,2,3},await File.ReadAllBytesAsync((await new SqliteProjectStore(f.Factory).GetAsync(id,default)).LocalPath));
    }
    [Fact]
    public async Task FailureAfterDownloadLeavesOldVersionAndRecoverableConfiguration()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var id=await Project(f);var q=new QueuePort();var installer=new FailedInstallation();var service=Service(f,q,installer);
        var config=Path.Combine(f.Paths.DataDirectory,"settings.json");await File.WriteAllTextAsync(config,"before");
        var check=await service.CheckReleaseAsync(id,default);var prepared=await service.PrepareReleaseAsync(check.Id,2,["settings.json"],f.Storage.DefaultDirectory,default);
        Assert.NotNull(prepared.BackupPath);Assert.Equal(1,q.Enqueues);Assert.Equal(ProjectOperationStatus.Queued,prepared.Status);
        q.State=q.State with{Tasks=q.State.Tasks.Select(x=>x with{Status=DownloadStatus.Completed,DownloadedBytes=123}).ToArray()};
        await service.InstallAsync(prepared.Id,"",default);
        var store=new SqliteProjectStore(f.Factory);Assert.Equal("v1",(await store.GetAsync(id,default)).LocalVersion);Assert.Equal(1,installer.Calls);
        var operation=(await store.OperationsAsync(default)).Single(x=>x.Id==prepared.Id);Assert.Equal(ProjectOperationStatus.Failed,operation.Status);
        await File.WriteAllTextAsync(config,"after");var recovery=Path.Combine(f.Paths.DataDirectory,"recovered");
        await service.RestoreAsync(prepared.Id,recovery,default);
        Assert.Equal("before",await File.ReadAllTextAsync(Path.Combine(recovery,"configs","settings.json")));Assert.Equal("after",await File.ReadAllTextAsync(config));
        Assert.Contains(await store.OperationsAsync(default),x=>x.Kind==ProjectOperationKind.RestoreBackup&&x.Status==ProjectOperationStatus.Completed);
        var retry=await service.RefreshOperationAsync(prepared.Id,default);Assert.Equal(ProjectOperationStatus.ReadyToInstall,retry.Status);
        Assert.Contains(await store.OperationsAsync(default),x=>x.Kind==ProjectOperationKind.InstallRelease&&x.Status==ProjectOperationStatus.Failed);
    }
    [Fact]
    public async Task ScheduledChecksOnlyCheckAndDoNotDownloadOrInstall()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();await Project(f,true);var q=new QueuePort();var installer=new FailedInstallation();var service=Service(f,q,installer);
        var scheduler=new UpdateScheduler(new SqliteProjectStore(f.Factory),service,TimeProvider.System,f.Errors);
        Assert.Equal(1,await scheduler.RunDueAsync());Assert.Equal(0,await scheduler.RunDueAsync());Assert.Equal(0,q.Enqueues);Assert.Equal(0,installer.Calls);
        var op=Assert.Single(await new SqliteProjectStore(f.Factory).OperationsAsync(default));Assert.Equal(ProjectOperationKind.CheckRelease,op.Kind);
        await scheduler.StopAsync();
    }
    [Fact]
    public async Task PortableUpdateAndRollbackOnlySwitchRegistrationAndKeepBothVersions()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var fs=new ProjectFileSystem(f.Paths);var store=new SqliteProjectStore(f.Factory);
        var oldDir=Path.Combine(f.Paths.DataDirectory,"portable-old");Directory.CreateDirectory(oldDir);await File.WriteAllTextAsync(Path.Combine(oldDir,"version.txt"),"old");
        var oldPackage=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("version.txt",new byte[]{1}));
        var projectId=await store.ImportAsync(new LocalProject{Name="portable",Kind=LocalProjectKind.Portable,LocalPath=oldDir,LocalVersion="v1",VersionEvidence=VersionEvidence.ExtractedRelease,
            PackagePath=oldPackage,ContentSha256=await fs.HashAsync(oldPackage,default),RepositoryFullName="test/repo"},default);
        var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("tool.exe",InstallationFixtures.Pe()),("version.txt",System.Text.Encoding.UTF8.GetBytes("new")));
        var task=new DownloadTask{FileName=Path.GetFileName(zip),TargetPath=zip,SourceUrl="https://github.com/test/repo/releases/download/v2/new.zip",Kind=DownloadKind.ReleaseAsset,Status=DownloadStatus.Completed,Sha256=await fs.HashAsync(zip,default)};
        await f.Store.AddAsync([task],default);
        var parent=ProjectAudit.New(await store.GetAsync(projectId,default),ProjectOperationKind.PrepareRelease);parent.NewVersion="v2";parent.DownloadTaskId=task.Id;
        parent.OldDirectorySha256=await fs.DirectoryHashAsync(oldDir,default);parent.Status=ProjectOperationStatus.ReadyToInstall;await store.SaveOperationAsync(parent,default);
        var queue=new QueuePort{State=new(1,[new(task.Id,task.FileName,task.SourceUrl,task.TargetPath,DownloadStatus.Completed,new FileInfo(zip).Length,new FileInfo(zip).Length,null,null,0)],[],1)};
        var manager=new InstallationManager(new SqliteInstallationStore(f.Factory),InstallationFixtures.Inspector(),new SafeZipExtractor(new()),new NeverExecuteInstaller(),new TestInstallConfirmation(true),new InstallationWorkspace(f.Paths),f.Errors);
        await manager.InitializeAsync();var service=Service(f,queue,manager);var newDir=Path.Combine(f.Paths.DataDirectory,"portable-new");
        await service.InstallAsync(parent.Id,newDir,default);
        Assert.Equal("v2",(await store.GetAsync(projectId,default)).LocalVersion);Assert.True(Directory.Exists(oldDir));Assert.Equal("new",await File.ReadAllTextAsync(Path.Combine(newDir,"version.txt")));
        await service.RollbackPortableAsync(parent.Id,default);
        var rolled=await store.GetAsync(projectId,default);Assert.Equal("v1",rolled.LocalVersion);Assert.Equal(oldDir,rolled.LocalPath);Assert.Equal(oldPackage,rolled.PackagePath);
        Assert.True(Directory.Exists(newDir));Assert.Equal("old",await File.ReadAllTextAsync(Path.Combine(oldDir,"version.txt")));
    }
}
