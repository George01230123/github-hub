namespace GitHubHub.Application.Environments;
public enum RuntimeKind { Git, DotNetSdk, DotNetRuntime, Node, Python, Java, CMake, Docker, PowerShell }
public enum DetectionState { Detected, Missing, Failed, Unknown }
public enum DependencyState { Satisfied, Missing, VersionMismatch, Unknown, Invalid }
public sealed record RuntimeCandidate(RuntimeKind Kind,string Name,string? Executable,string Source);
public sealed record RuntimeResult(RuntimeKind Kind,string Name,string? Executable,DetectionState State,IReadOnlyList<string> Versions,string Evidence,DateTimeOffset CheckedAtUtc)
{
    public string VersionText=>string.Join("; ",Versions);
    public string Status=>State switch{DetectionState.Detected=>"已检测",DetectionState.Missing=>"未找到",DetectionState.Failed=>"检测失败",_=>"版本无法识别"};
}
public sealed record DependencyResult(string Ecosystem,string Name,string Required,string? Installed,DependencyState State,string Source,string Evidence)
{
    public string Status=>State switch{DependencyState.Satisfied=>"证据满足",DependencyState.Missing=>"未找到",DependencyState.VersionMismatch=>"版本不符",DependencyState.Invalid=>"声明/文件无效",_=>"无法确定"};
}
public sealed record EnvironmentSnapshot(int SchemaVersion,DateTimeOffset CapturedAtUtc,string OS,string Architecture,string? ProjectPath,IReadOnlyList<RuntimeResult> Runtimes,IReadOnlyList<DependencyResult> Dependencies)
{
    public IReadOnlyList<GitHubHub.Application.Projects.ProjectTypeFinding> ProjectTypes {get;init;}=[];
    public IReadOnlyList<string> TypeWarnings {get;init;}=[];
}
public interface IRuntimeInspector
{
    Task<IReadOnlyList<RuntimeCandidate>> DiscoverAsync(CancellationToken token);
    Task<IReadOnlyList<RuntimeResult>> ProbeAsync(IReadOnlyList<RuntimeCandidate> candidates,CancellationToken token);
}
public interface IProjectDependencyInspector
{
    Task<IReadOnlyList<DependencyResult>> InspectAsync(string projectPath,IReadOnlyList<RuntimeResult> runtimes,CancellationToken token);
}
public interface IEnvironmentDesktop
{
    Task<string?> ChooseFolderAsync();
    Task<bool> ReviewProbesAsync(IReadOnlyList<RuntimeCandidate> candidates);
    Task<bool> SaveReportAsync(string json,CancellationToken token);
}
