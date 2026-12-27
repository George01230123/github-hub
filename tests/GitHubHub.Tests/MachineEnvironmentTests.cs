using GitHubHub.Application.Environments;
using GitHubHub.Infrastructure.Environments;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;
public sealed class MachineEnvironmentTests(ITestOutputHelper output)
{
    private static string SourceRoot()
    {
        var current=new DirectoryInfo(AppContext.BaseDirectory);
        while(current is not null){if(File.Exists(Path.Combine(current.FullName,"GitHubHub.sln")))return current.FullName;current=current.Parent;}
        throw new DirectoryNotFoundException("Run machine verification from the built solution.");
    }
    [Fact][Trait("Category","Machine")]
    public async Task RealWindowsToolProbesAndExistingSolutionDependencyEvidenceAreRecorded()
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(2));var token=deadline.Token;
        var runtime=new RuntimeInspector(new VersionProcess(new()),TimeProvider.System);var candidates=await runtime.DiscoverAsync(token);Assert.Equal(9,candidates.Count);
        var rows=await runtime.ProbeAsync(candidates,token);
        foreach(var row in rows)output.WriteLine($"{row.Kind}: {row.State}; {row.VersionText}; {row.Executable}; {row.Evidence}");
        Assert.Contains(rows,x=>x.Kind==RuntimeKind.DotNetSdk&&x.State==DetectionState.Detected);
        Assert.Contains(rows,x=>x.Kind==RuntimeKind.DotNetRuntime&&x.State==DetectionState.Detected);
        var manager=new EnvironmentManager(runtime,new ProjectDependencyInspector(),TimeProvider.System);
        var snapshot=new EnvironmentSnapshot(1,DateTimeOffset.UtcNow,System.Runtime.InteropServices.RuntimeInformation.OSDescription,System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString(),null,rows,[]);
        var path=SourceRoot();snapshot=await manager.InspectProjectAsync(path,snapshot,token);
        Assert.Contains(snapshot.Dependencies,x=>x.Name=="global.json SDK"&&x.State!=DependencyState.Invalid);
        Assert.Contains(snapshot.Dependencies,x=>x.Ecosystem=="NuGet");
        output.WriteLine($"Actual source manifests: {snapshot.Dependencies.Count} dependency rows; satisfied={snapshot.Dependencies.Count(x=>x.State==DependencyState.Satisfied)}; unknown={snapshot.Dependencies.Count(x=>x.State==DependencyState.Unknown)}; invalid={snapshot.Dependencies.Count(x=>x.State==DependencyState.Invalid)}.");
        if(Environment.GetEnvironmentVariable("GITHUBHUB_ENV_EVIDENCE_DIRECTORY") is {} evidence)
        {
            Directory.CreateDirectory(evidence);await File.WriteAllTextAsync(Path.Combine(evidence,"stage7-machine-snapshot.json"),EnvironmentManager.Export(snapshot),token);
        }
    }
    [Fact][Trait("Category","Machine")]
    public async Task RealDotNetOutputBoundAndPreCancellationReturnWithoutLeakingAProcess()
    {
        var normal=new RuntimeInspector(new VersionProcess(new()),TimeProvider.System);
        var sdk=(await normal.DiscoverAsync(default)).Single(x=>x.Kind==RuntimeKind.DotNetSdk);Assert.NotNull(sdk.Executable);
        var result=await new VersionProcess(new(MaximumOutputCharacters:1)).RunAsync(sdk,default);
        Assert.NotNull(result.Failure);Assert.Empty(result.Output);
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>new VersionProcess(new()).RunAsync(sdk,cancelled.Token));
        var after=await new VersionProcess(new()).RunAsync(sdk,default);Assert.Null(after.Failure);Assert.Equal(0,after.ExitCode);
    }
}
