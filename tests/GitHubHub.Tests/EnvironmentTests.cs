using GitHubHub.Application.Environments;
using GitHubHub.Infrastructure.Environments;
using Xunit;
namespace GitHubHub.Tests;
internal sealed class EnvironmentFiles:IDisposable
{
    public string Root {get;}=Path.Combine(Path.GetTempPath(),"GitHubHub.Environment.Tests",Guid.NewGuid().ToString("N"));
    public EnvironmentFiles()=>Directory.CreateDirectory(Root);
    public void Write(string relative,string text){var file=Path.Combine(Root,relative);Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,text);}
    public void Dispose(){var full=Path.GetFullPath(Root);if(!full.StartsWith(Path.Combine(Path.GetTempPath(),"GitHubHub.Environment.Tests")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException();Directory.Delete(full,true);}
}
internal sealed class TestVersionProcess:IVersionProcess
{
    public int Calls {get;private set;}
    public Func<RuntimeCandidate,CancellationToken,Task<VersionProcessResult>> Run {get;set;}=(_,_)=>Task.FromResult(new VersionProcessResult(0,"v22.1.0","",null));
    public Task<VersionProcessResult> RunAsync(RuntimeCandidate c,CancellationToken token){Calls++;return Run(c,token);}
}
public sealed class EnvironmentTests
{
    [Theory]
    [InlineData("1.2.3","1.2.3",DependencyState.Satisfied)]
    [InlineData("1.2.4","==1.2.3",DependencyState.VersionMismatch)]
    [InlineData("22.1.0",">=20 <23",DependencyState.Satisfied)]
    [InlineData("23.0.0",">=20 <23",DependencyState.VersionMismatch)]
    [InlineData("1.9.9","^1.2.3",DependencyState.Satisfied)]
    [InlineData("2.0.0","^1.2.3",DependencyState.VersionMismatch)]
    [InlineData("0.2.8","^0.2.3",DependencyState.Satisfied)]
    [InlineData("0.3.0","^0.2.3",DependencyState.VersionMismatch)]
    [InlineData("0.0.4","^0.0.3",DependencyState.VersionMismatch)]
    [InlineData("1.2.9","~1.2.3",DependencyState.Satisfied)]
    [InlineData("1.3.0","~1.2.3",DependencyState.VersionMismatch)]
    [InlineData("1.2.3",">=1.0.0, <2.0.0",DependencyState.Satisfied)]
    [InlineData("18.2.3","18",DependencyState.Unknown)]
    [InlineData("1.2.3","^1",DependencyState.Unknown)]
    [InlineData("1.2.3","1.2.x",DependencyState.Unknown)]
    [InlineData("1.2.3","1.2.3 || 2.0.0",DependencyState.Unknown)]
    [InlineData("1.2.3-alpha","*",DependencyState.Unknown)]
    [InlineData("1.2.3","git+https://example.invalid/repo",DependencyState.Unknown)]
    [InlineData(null,">=1",DependencyState.Missing)]
    public void ConstraintsNeverGuessUnsupportedSemantics(string? actual,string required,DependencyState expected)=>Assert.Equal(expected,VersionRequirement.Evaluate(actual,required));
    [Fact]
    public async Task RuntimeStatesDistinguishNotFoundFailedAndUnrecognizedAndCancellation()
    {
        var process=new TestVersionProcess();var scanner=new RuntimeInspector(process,TimeProvider.System);
        var rows=await scanner.ProbeAsync([new(RuntimeKind.Node,"Node",null,"not found")],default);Assert.Equal(DetectionState.Missing,Assert.Single(rows).State);Assert.Equal(0,process.Calls);
        process.Run=(_,_)=>Task.FromResult(new VersionProcessResult(1,"v22.1.0","error",null));rows=await scanner.ProbeAsync([new(RuntimeKind.Node,"Node","C:/node.exe","test")],default);Assert.Equal(DetectionState.Failed,Assert.Single(rows).State);
        process.Run=(_,_)=>Task.FromResult(new VersionProcessResult(0,"unrecognized","",null));rows=await scanner.ProbeAsync([new(RuntimeKind.Node,"Node","C:/node.exe","test")],default);Assert.Equal(DetectionState.Unknown,Assert.Single(rows).State);
        process.Run=(_,_)=>Task.FromResult(new VersionProcessResult(0,"v22.1.0","",null));rows=await scanner.ProbeAsync([new(RuntimeKind.Node,"Node","C:/node.exe","test")],default);Assert.Equal("22.1.0",Assert.Single(Assert.Single(rows).Versions));
        using var cts=new CancellationTokenSource();cts.Cancel();await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>scanner.ProbeAsync([new(RuntimeKind.Node,"Node","C:/node.exe","test")],cts.Token));
    }
    [Fact]
    public void FixedCommandsDoNotInheritInjectionEnvironmentOrAcceptScripts()
    {
        var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"nodejs","node.exe");
        var start=VersionProcess.CreateStartInfo(new(RuntimeKind.Node,"Node",file,"test"),Path.GetTempPath());
        Assert.False(start.UseShellExecute);Assert.True(start.CreateNoWindow);Assert.Equal(new[]{"--version"},start.ArgumentList);
        foreach(var key in new[]{"NODE_OPTIONS","PYTHONPATH","PYTHONSTARTUP","JAVA_TOOL_OPTIONS","JDK_JAVA_OPTIONS","DOTNET_STARTUP_HOOKS","GITHUB_TOKEN"})Assert.False(start.Environment.ContainsKey(key));
        Assert.Throws<ArgumentException>(()=>VersionProcess.CreateStartInfo(new(RuntimeKind.Node,"Node","C:/project/npm.cmd","test"),Path.GetTempPath()));
        Assert.Throws<ArgumentException>(()=>VersionProcess.CreateStartInfo(new(RuntimeKind.Node,"Node","node.exe","test"),Path.GetTempPath()));
        Assert.Throws<ArgumentException>(()=>VersionProcess.CreateStartInfo(new(RuntimeKind.Node,"Node",@"\\host\share\node.exe","test"),Path.GetTempPath()));
    }
    [Fact]
    public void ParsersUseRecognizableActualToolOutputAndSupportStderrAndSdkLists()
    {
        Assert.Equal(new[]{"2.55.0"},RuntimeInspector.ParseVersions(RuntimeKind.Git,"git version 2.55.0.windows.1\r\n"));
        Assert.Equal(new[]{"21.0.9"},RuntimeInspector.ParseVersions(RuntimeKind.Java,"openjdk version \"21.0.9\" 2025-10-21"));
        Assert.Equal(new[]{"10.0.401","9.0.200-preview.1"},RuntimeInspector.ParseVersions(RuntimeKind.DotNetSdk,"10.0.401 [C:/dotnet/sdk]\n9.0.200-preview.1 [C:/dotnet/sdk]\n"));
        Assert.Equal(new[]{"Microsoft.WindowsDesktop.App 10.0.12"},RuntimeInspector.ParseVersions(RuntimeKind.DotNetRuntime,"Microsoft.WindowsDesktop.App 10.0.12 [C:/dotnet/shared]\n"));
        Assert.Empty(RuntimeInspector.ParseVersions(RuntimeKind.Node,"not node 22.0.0"));Assert.Empty(RuntimeInspector.ParseVersions(RuntimeKind.Node,new string('x',65537)));
    }
    [Fact]
    public async Task NodeReadsActualLocalMetadataMissingPackagesAndRejectsTraversal()
    {
        using var f=new EnvironmentFiles();f.Write("package.json","""{"engines":{"node":">=20 <23","npm":">=10"},"dependencies":{"good":"^1.2.3","absent":"1.0.0","../escape":"*","@scope/tool":"2.0.0"},"scripts":{"postinstall":"never execute"}}""");
        f.Write("node_modules/good/package.json","""{"name":"good","version":"1.9.0"}""");f.Write("node_modules/@scope/tool/package.json","""{"name":"@scope/tool","version":"1.0.0"}""");
        var runtime=new RuntimeResult(RuntimeKind.Node,"Node",null,DetectionState.Detected,["22.1.0"],"test",DateTimeOffset.UtcNow);
        var rows=await new ProjectDependencyInspector().InspectAsync(f.Root,[runtime],default);
        Assert.Contains(rows,x=>x.Name=="good"&&x.State==DependencyState.Satisfied);Assert.Contains(rows,x=>x.Name=="absent"&&x.State==DependencyState.Missing);Assert.Contains(rows,x=>x.Name=="无效包名"&&x.State==DependencyState.Invalid);Assert.Contains(rows,x=>x.Name=="@scope/tool"&&x.State==DependencyState.VersionMismatch);
        Assert.Contains(rows,x=>x.Name=="node"&&x.State==DependencyState.Satisfied);Assert.Contains(rows,x=>x.Name=="npm"&&x.State==DependencyState.Unknown);Assert.False(File.Exists(Path.Combine(f.Root,"never execute")));
    }
    [Fact]
    public async Task PythonChecksOnlyProjectVenvNormalizesNamesAndDoesNotFollowIncludesOrUrls()
    {
        using var f=new EnvironmentFiles();f.Write("requirements.txt","demo_pkg>=1.0.0,<2.0.0\nmissing==1.0.0\n-r external.txt\nhttps://user:secret@example.invalid/pkg\ndemo; python_version > '3'\n");
        f.Write(".venv/Lib/site-packages/demo_pkg-1.2.3.dist-info/METADATA","Metadata-Version: 2.1\nName: demo-pkg\nVersion: 1.2.3\n\nBody");
        var rows=await new ProjectDependencyInspector().InspectAsync(f.Root,[],default);
        Assert.Contains(rows,x=>x.Name=="demo_pkg"&&x.State==DependencyState.Satisfied);Assert.Contains(rows,x=>x.Name=="missing"&&x.State==DependencyState.Missing);Assert.Equal(3,rows.Count(x=>x.State==DependencyState.Unknown));Assert.DoesNotContain("secret",System.Text.Json.JsonSerializer.Serialize(rows));
    }
    [Fact]
    public async Task DotNetSupportsSdkAndRuntimeEvidenceButDoesNotGuessImportsOrRestoreState()
    {
        using var f=new EnvironmentFiles();f.Write("global.json","""{"sdk":{"version":"10.0.401","rollForward":"latestPatch"}}""");
        f.Write("src/App/App.csproj","""<Project><PropertyGroup><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF></PropertyGroup><ItemGroup><PackageReference Include="Demo" Version="1.2.3"/><PackageReference Include="Conditional" Version="1.0.0" Condition="'x'=='y'"/></ItemGroup></Project>""");
        f.Write("src/App/obj/project.assets.json","""{"libraries":{},"packageFolders":{}}""");
        var tools=new[]{new RuntimeResult(RuntimeKind.DotNetSdk,"SDK",null,DetectionState.Detected,["10.0.401"],"test",DateTimeOffset.UtcNow),new RuntimeResult(RuntimeKind.DotNetRuntime,"Runtime",null,DetectionState.Detected,["Microsoft.WindowsDesktop.App 10.0.12"],"test",DateTimeOffset.UtcNow)};
        var rows=await new ProjectDependencyInspector().InspectAsync(f.Root,tools,default);Assert.Contains(rows,x=>x.Name=="global.json SDK"&&x.State==DependencyState.Satisfied);Assert.Contains(rows,x=>x.Name=="net10.0-windows"&&x.State==DependencyState.Satisfied);Assert.Contains(rows,x=>x.Name=="Demo"&&x.State==DependencyState.Missing);Assert.Contains(rows,x=>x.Name=="Conditional"&&x.State==DependencyState.Unknown);
        f.Write("src/App/obj/project.assets.json","{}");rows=await new ProjectDependencyInspector().InspectAsync(f.Root,tools,default);Assert.Contains(rows,x=>x.Name=="Demo"&&x.State==DependencyState.Unknown);
    }
    [Theory]
    [InlineData("{bad json")]
    [InlineData("{\"dependencies\":{},\"dependencies\":{}}")]
    [InlineData("{\"dependencies\":[]}")]
    public async Task InvalidJsonNeverBecomesSuccessfulDependencyEvidence(string text)
    {
        using var f=new EnvironmentFiles();f.Write("package.json",text);var rows=await new ProjectDependencyInspector().InspectAsync(f.Root,[],default);Assert.Contains(rows,x=>x.State==DependencyState.Invalid);Assert.DoesNotContain(rows,x=>x.State==DependencyState.Satisfied);
    }
    [Fact]
    public async Task RejectsXmlDtdOversizedFilesAndRelativeRootsAndHonorsCancellation()
    {
        using var f=new EnvironmentFiles();f.Write("App.csproj","<!DOCTYPE Project [<!ENTITY x 'test'>]><Project>&x;</Project>");f.Write("package.json",new string(' ',1048577));
        var scanner=new ProjectDependencyInspector();var rows=await scanner.InspectAsync(f.Root,[],default);Assert.Equal(2,rows.Count(x=>x.State==DependencyState.Invalid));await Assert.ThrowsAsync<IOException>(()=>scanner.InspectAsync("relative",[],default));
        using var cts=new CancellationTokenSource();cts.Cancel();await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>scanner.InspectAsync(f.Root,[],cts.Token));
    }
    [Fact]
    public async Task MissingManifestsAndUnknownSdkNeverClaimComplete()
    {
        using var f=new EnvironmentFiles();var scanner=new ProjectDependencyInspector();Assert.Equal(DependencyState.Unknown,Assert.Single(await scanner.InspectAsync(f.Root,[],default)).State);f.Write("global.json","""{"sdk":{"version":"99.0.100","rollForward":"latestMajor"}}""");Assert.Equal(DependencyState.Unknown,Assert.Single(await scanner.InspectAsync(f.Root,[],default)).State);
    }
    [Fact]
    public async Task DirectoryJunctionsAreNotFollowedForInstalledPackageEvidence()
    {
        using var outside=new EnvironmentFiles();outside.Write("demo/package.json","""{"name":"demo","version":"1.0.0"}""");
        using var project=new EnvironmentFiles();project.Write("package.json","""{"dependencies":{"demo":"1.0.0"}}""");
        var junction=Path.Combine(project.Root,"node_modules");
        var start=new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"cmd.exe")){Arguments=$"/d /c mklink /J \"{junction}\" \"{outside.Root}\"",UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        using(var process=System.Diagnostics.Process.Start(start)!){var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();await process.WaitForExitAsync();Assert.True(process.ExitCode==0,await stderr);await stdout;}
        try
        {
            var rows=await new ProjectDependencyInspector().InspectAsync(project.Root,[],default);
            Assert.Contains(rows,x=>x.Name=="demo"&&x.State==DependencyState.Unknown);Assert.DoesNotContain(rows,x=>x.State==DependencyState.Satisfied);
        }
        finally
        {
            if(Path.GetDirectoryName(Path.GetFullPath(junction))!=project.Root)throw new IOException();
            Directory.Delete(junction);
        }
    }
    [Fact]
    public async Task FileAndDeclarationLimitsReportIncompleteOrInvalidRatherThanSuccess()
    {
        using var project=new EnvironmentFiles();
        for(var i=0;i<31;i++)project.Write("App"+i+".csproj","<Project/>");
        project.Write("requirements.txt",new string('\n',1001));
        var rows=await new ProjectDependencyInspector().InspectAsync(project.Root,[],default);
        Assert.Contains(rows,x=>x.Name=="项目文件上限"&&x.State==DependencyState.Unknown);
        Assert.Contains(rows,x=>x.Name=="requirements.txt"&&x.State==DependencyState.Invalid);
    }

    [Fact]
    public async Task ExternalNodeRequirementIsNotExecutedOrExportedWithCredentials()
    {
        using var project=new EnvironmentFiles();project.Write("package.json","""{"dependencies":{"demo":"https://user:secret@example.invalid/package.tgz"}}""");
        project.Write("node_modules/demo/package.json","""{"name":"demo","version":"1.0.0"}""");
        var rows=await new ProjectDependencyInspector().InspectAsync(project.Root,[],default);
        Assert.Contains(rows,x=>x.Name=="demo"&&x.State==DependencyState.Unknown);Assert.DoesNotContain("secret",System.Text.Json.JsonSerializer.Serialize(rows));
    }

}
