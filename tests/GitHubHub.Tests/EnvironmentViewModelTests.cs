using GitHubHub.Application.Environments;
using GitHubHub.Application.ViewModels;
using GitHubHub.Infrastructure.Environments;
using GitHubHub.Infrastructure.Projects;
using Xunit;
namespace GitHubHub.Tests;
internal sealed class TestEnvironmentDesktop:IEnvironmentDesktop
{
    public bool Approve {get;set;}
    public string? Folder {get;set;}
    public string? Exported {get;private set;}
    public Task<string?> ChooseFolderAsync()=>Task.FromResult(Folder);
    public Task<bool> ReviewProbesAsync(IReadOnlyList<RuntimeCandidate> candidates)=>Task.FromResult(Approve);
    public Task<bool> SaveReportAsync(string json,CancellationToken token){Exported=json;return Task.FromResult(true);}
}
internal sealed class TestRuntimeInspector:IRuntimeInspector
{
    public int Probes {get;private set;}
    public Func<CancellationToken,Task<IReadOnlyList<RuntimeResult>>> Probe {get;set;}=_=>Task.FromResult<IReadOnlyList<RuntimeResult>>([new(RuntimeKind.Node,"Node",null,DetectionState.Detected,["22.1.0"],"test",DateTimeOffset.UtcNow)]);
    public Task<IReadOnlyList<RuntimeCandidate>> DiscoverAsync(CancellationToken token)=>Task.FromResult<IReadOnlyList<RuntimeCandidate>>([new(RuntimeKind.Node,"Node","C:/node.exe","test")]);
    public Task<IReadOnlyList<RuntimeResult>> ProbeAsync(IReadOnlyList<RuntimeCandidate> candidates,CancellationToken token){Probes++;return Probe(token);}
}
public sealed class EnvironmentViewModelTests
{
    [Fact]
    public async Task ReviewDenialDoesNotExecuteThenScanInspectAndExportPreserveEvidence()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();using var files=new EnvironmentFiles();files.Write("package.json","""{"engines":{"node":">=20"}}""");
        var scanner=new TestRuntimeInspector();var desktop=new TestEnvironmentDesktop{Folder=files.Root};var vm=new EnvironmentViewModel(new(scanner,new ProjectDependencyInspector(),TimeProvider.System),desktop,new SqliteProjectStore(f.Factory));
        await vm.ScanCommand.ExecuteAsync(null);Assert.Equal(0,scanner.Probes);Assert.Null(vm.Snapshot);desktop.Approve=true;await vm.ScanCommand.ExecuteAsync(null);Assert.Single(vm.Runtimes);
        await vm.BrowseCommand.ExecuteAsync(null);await vm.InspectProjectCommand.ExecuteAsync(null);Assert.Equal(DependencyState.Satisfied,Assert.Single(vm.Dependencies).State);
        await vm.ExportCommand.ExecuteAsync(null);Assert.NotNull(desktop.Exported);Assert.Contains("Satisfied",desktop.Exported);Assert.Contains("ProjectPath",desktop.Exported);await vm.StopAsync();
    }
    [Fact]
    public async Task CancelAndStopWaitForProbeAndNeverPublishPartialResults()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var scanner=new TestRuntimeInspector{Probe=async token=>{started.SetResult();await Task.Delay(Timeout.Infinite,token);return [];}};
        var vm=new EnvironmentViewModel(new(scanner,new ProjectDependencyInspector(),TimeProvider.System),new TestEnvironmentDesktop{Approve=true},new SqliteProjectStore(f.Factory));
        var task=vm.ScanCommand.ExecuteAsync(null);await started.Task.WaitAsync(TimeSpan.FromSeconds(10));await vm.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));await task;Assert.False(vm.IsBusy);Assert.Null(vm.Snapshot);Assert.Contains("取消",vm.Message);Assert.Empty(vm.Runtimes);
    }
}
