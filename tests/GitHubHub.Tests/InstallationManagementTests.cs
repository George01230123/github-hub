using GitHubHub.Application.Installations;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Installations;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace GitHubHub.Tests;
public sealed class InstallationManagementTests
{
    [Fact]
    public async Task DeclinedConsentProducesNoExecutionExtractionOrInstallRecord()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("tool.exe",InstallationFixtures.Pe()));
        var id=await InstallationFixtures.CompletedReleaseAsync(f,zip);
        var confirm=new TestInstallConfirmation(false);var execute=new NeverExecuteInstaller();var manager=Manager(f,confirm,execute);
        await manager.InitializeAsync();var package=await manager.InspectAsync(id,default);var target=Path.Combine(f.Paths.DataDirectory,"declined");
        var steps=new List<string>();
        Assert.Null(await manager.InstallAsync(id,package,target,default,steps.Add));
        Assert.Equal(new[]{"重新检查文件和摘要","等待本次操作授权"},steps);
        Assert.Equal(1,confirm.Calls);Assert.Equal(0,execute.Calls);
        Assert.False(Directory.Exists(target));Assert.Empty((await manager.LoadAsync()).History);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PortableCandidateAndPlainArchiveHaveDifferentLibraryEffects(bool portable)
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,(portable?"tool.exe":"readme.txt",portable?InstallationFixtures.Pe():new byte[]{1,2,3}));
        var id=await InstallationFixtures.CompletedReleaseAsync(f,zip);var executor=new NeverExecuteInstaller();
        var manager=Manager(f,new(true),executor);await manager.InitializeAsync();var inspected=await manager.InspectAsync(id,default);
        var record=await manager.InstallAsync(id,inspected,Path.Combine(f.Paths.DataDirectory,"target"),default);
        Assert.NotNull(record);Assert.Equal(InstallationStatus.Extracted,record.Status);Assert.Equal(0,executor.Calls);
        var persisted=await new SqliteInstallationStore(f.Factory).LoadAsync(default);
        Assert.Single(persisted.History);Assert.Equal(portable?1:0,persisted.Projects.Count);
        if(portable){Assert.Equal("v1",persisted.Projects[0].Version);Assert.Contains("未执行",persisted.Projects[0].Provenance);}
    }
    [Fact]
    public async Task ChangedPackageAfterReviewIsBlockedBeforeSideEffects()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("tool.exe",InstallationFixtures.Pe()));var id=await InstallationFixtures.CompletedReleaseAsync(f,zip);
        var confirm=new TestInstallConfirmation(true){DuringReview=()=>File.AppendAllText(zip,"tamper")};
        var executor=new NeverExecuteInstaller();var manager=Manager(f,confirm,executor);await manager.InitializeAsync();
        var package=await manager.InspectAsync(id,default);
        await Assert.ThrowsAsync<InvalidDataException>(()=>manager.InstallAsync(id,package,Path.Combine(f.Paths.DataDirectory,"blocked"),default));
        Assert.Equal(0,executor.Calls);Assert.Empty((await manager.LoadAsync()).History);Assert.False(Directory.Exists(Path.Combine(f.Paths.DataDirectory,"blocked")));
    }
    [Fact]
    public async Task UnknownFileAndNonReleaseDownloadsCannotExecuteEvenWithApproval()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var file=Path.Combine(f.Paths.DataDirectory,"unknown.exe");await File.WriteAllBytesAsync(file,InstallationFixtures.Pe());
        var id=await InstallationFixtures.CompletedReleaseAsync(f,file);var confirm=new TestInstallConfirmation(true);var executor=new NeverExecuteInstaller();
        var manager=Manager(f,confirm,executor);var package=await manager.InspectAsync(id,default);
        Assert.False(package.CanExecute);await Assert.ThrowsAsync<InvalidOperationException>(()=>manager.InstallAsync(id,package,"",default));
        Assert.Equal(0,confirm.Calls);Assert.Equal(0,executor.Calls);
        var second=await InstallationFixtures.CompletedReleaseAsync(f,file,DownloadKind.RepositoryFile);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>manager.InspectAsync(second,default));
    }
    [Fact]
    public async Task StagedPackageRejectsTamperAndKeepsMotw()
    {
        await using var f=new DownloadFixture();var file=Path.Combine(f.Paths.DataDirectory,"package.zip");await File.WriteAllBytesAsync(file,[1,2,3]);
        var workspace=new InstallationWorkspace(f.Paths);
        await using(var staged=await workspace.StageAsync(file,await InstallFileSafety.HashAsync(file,default),default))
        {
            Assert.NotEqual(file,staged.Path);Assert.Equal(new byte[]{1,2,3},await File.ReadAllBytesAsync(staged.Path));
            Assert.Contains("ZoneId=3",await File.ReadAllTextAsync(staged.Path+":Zone.Identifier"));
            Assert.Throws<IOException>(()=>File.WriteAllBytes(staged.Path,[9]));
        }
        await Assert.ThrowsAsync<InvalidDataException>(()=>workspace.StageAsync(file,new string('0',64),default));
    }
    [Fact]
    public async Task RecoveryMarksInterruptedWithoutExecutingOrRegistering()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var store=new SqliteInstallationStore(f.Factory);var pending=new Installation{Name="interrupted",Status=InstallationStatus.Running,StartedAtUtc=DateTime.UtcNow};
        await store.StartAsync(pending,default);var execute=new NeverExecuteInstaller();var manager=Manager(f,new(true),execute);
        await manager.InitializeAsync();var state=await manager.LoadAsync();
        Assert.Equal(InstallationStatus.Interrupted,Assert.Single(state.History).Status);Assert.Empty(state.Projects);Assert.Equal(0,execute.Calls);
        // Rechecking the database in the same process does not turn an active attempt into a crash.
        var active=new Installation{Name="active",Status=InstallationStatus.Running};await store.StartAsync(active,default);
        await manager.InitializeAsync();Assert.Equal(InstallationStatus.Running,(await manager.LoadAsync()).History.Single(x=>x.Id==active.Id).Status);
    }
    [Fact]
    public async Task RegisterRealInstalledDirectoryIsExplicitAndIdempotent()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteInstallationStore(f.Factory);
        var row=new Installation{Name="test software",Version="1",Status=InstallationStatus.InstallerFinished,ExitCode=0};await store.StartAsync(row,default);
        var folder=Path.Combine(f.Paths.DataDirectory,"installed");Directory.CreateDirectory(folder);
        var manager=Manager(f,new(false),new());await manager.RegisterInstalledDirectoryAsync(row.Id,folder,default);
        var state=await manager.LoadAsync();Assert.Single(state.Projects);Assert.Equal(InstallationStatus.UserRegistered,state.History[0].Status);
        Assert.Contains("不是系统验证",state.History[0].Detail);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>manager.RegisterInstalledDirectoryAsync(row.Id,folder,default));
        await using var db=f.Factory.CreateDbContext();Assert.Equal(1,await db.LocalProjects.CountAsync());Assert.Equal(1,await db.ProjectVersions.CountAsync());
    }
    [Theory]
    [InlineData(0,InstallationStatus.InstallerFinished)]
    [InlineData(3010,InstallationStatus.InstallerFinished)]
    [InlineData(1602,InstallationStatus.Cancelled)]
    [InlineData(1603,InstallationStatus.Failed)]
    public async Task ExitCodesAloneDoNotInventInstalledSoftware(int code,InstallationStatus status)
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var file=Path.Combine(f.Paths.DataDirectory,"sample.msi");await File.WriteAllBytesAsync(file,[1,2,3]);
        var id=await InstallationFixtures.CompletedReleaseAsync(f,file);
        var inspector=new PackageInspector(new(new()),new TestPackageTrust(false),new TestMsiReader{Metadata=new("test","1","test","{11223344-1122-1122-1122-112233445566}")});
        var executor=new NeverExecuteInstaller{Result=new(code,false,null,"测试退出状态映射，不是真实安装")};
        var manager=Manager(f,new(true),executor,inspector);await manager.InitializeAsync();
        var result=await manager.InstallAsync(id,await manager.InspectAsync(id,default),"",default);
        Assert.Equal(status,result!.Status);Assert.Equal(1,executor.Calls);Assert.Empty((await manager.LoadAsync()).Projects);
    }
    [Fact]
    public async Task RemovingSourceQueueRecordDuringExtractionKeepsInstallHistoryAndLibrary()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("tool.exe",InstallationFixtures.Pe()));
        var id=await InstallationFixtures.CompletedReleaseAsync(f,zip);
        var manager=new InstallationManager(new SqliteInstallationStore(f.Factory),InstallationFixtures.Inspector(),
            new RemovingSourceExtractor(f,id),new NeverExecuteInstaller(),new TestInstallConfirmation(true),new InstallationWorkspace(f.Paths),f.Errors);
        await manager.InitializeAsync();var package=await manager.InspectAsync(id,default);
        var result=await manager.InstallAsync(id,package,Path.Combine(f.Paths.DataDirectory,"result"),default);
        Assert.Equal(InstallationStatus.Extracted,result!.Status);
        var state=await manager.LoadAsync();Assert.Null(Assert.Single(state.History).DownloadTaskId);Assert.Single(state.Projects);
        Assert.Contains("github.com",state.History[0].SourceUrl);
    }
    private sealed class RemovingSourceExtractor(DownloadFixture f,long id):IArchiveExtractor
    {
        public async Task<ExtractionResult> ExtractAsync(string source,string target,string hash,CancellationToken token)
        {
            var result=await new SafeZipExtractor(new()).ExtractAsync(source,target,hash,token);
            await f.Store.DeleteAsync(id,token);return result;
        }
    }
    private static InstallationManager Manager(DownloadFixture f,TestInstallConfirmation confirmation,NeverExecuteInstaller execute,IPackageInspector? inspector=null)
        =>new(new SqliteInstallationStore(f.Factory),inspector??InstallationFixtures.Inspector(),new SafeZipExtractor(new()),execute,confirmation,new InstallationWorkspace(f.Paths),f.Errors);
}
