using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Installations;
using Xunit;
namespace GitHubHub.Tests;
public sealed class InstallerExecutionBoundaryTests
{
    [Fact]
    public async Task MsiCommandIsInteractiveNeverQuietAndNeverAutomaticallyReboots()
    {
        await using var f=new DownloadFixture();var file=Path.Combine(f.Paths.DataDirectory,"space & package.msi");await File.WriteAllBytesAsync(file,[1,2,3]);
        var msi=new TestMsiReader{Metadata=new("test","1","test","{11223344-1122-1122-1122-112233445566}")};
        var inspector=new PackageInspector(new(new()),new TestPackageTrust(false),msi);var reviewed=await inspector.InspectAsync(file,default);
        var process=new RecordingInstallerProcess();
        var result=await new InstallerExecutor(msi,inspector,process).ExecuteAsync(file,reviewed,Path.Combine(f.Paths.DataDirectory,"install.log"));
        Assert.Equal("msiexec.exe",Path.GetFileName(process.Executable));Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.System),Path.GetDirectoryName(process.Executable));
        Assert.Contains("/norestart",process.Arguments);Assert.DoesNotContain("/quiet",process.Arguments);Assert.DoesNotContain("/qn",process.Arguments);
        Assert.Contains(file,process.Arguments);Assert.Equal(1602,result.ExitCode);Assert.False(result.SystemVerified);Assert.Equal(1,process.Calls);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DirectExecutorStillRefusesUnknownOrChangedFile(bool change)
    {
        await using var f=new DownloadFixture();var file=Path.Combine(f.Paths.DataDirectory,"package.exe");
        await File.WriteAllBytesAsync(file,InstallationFixtures.Pe(change?"Inno Setup Setup Data (6.4)":"application"));
        var inspector=InstallationFixtures.Inspector(true);var reviewed=await inspector.InspectAsync(file,default);
        if(change)await File.AppendAllTextAsync(file,"changed");
        var process=new RecordingInstallerProcess();
        await Assert.ThrowsAsync<InvalidOperationException>(()=>new InstallerExecutor(new TestMsiReader(),inspector,process).ExecuteAsync(file,reviewed,Path.Combine(f.Paths.DataDirectory,"log")));
        Assert.Equal(0,process.Calls);
    }
    private sealed class RecordingInstallerProcess:IInteractiveInstallerProcess
    {
        public int Calls;public string Executable="";public IReadOnlyList<string> Arguments=[];
        public Task<InteractiveInstallerProcessResult> RunAsync(string executable,IReadOnlyList<string> arguments,string directory)
        {Calls++;Executable=executable;Arguments=arguments;return Task.FromResult(new InteractiveInstallerProcessResult(0,1602));}
    }
}
