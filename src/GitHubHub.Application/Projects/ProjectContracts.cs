using GitHubHub.Core.Entities;
namespace GitHubHub.Application.Projects;
public enum ProjectSort { Name, RecentlyAdded, RecentlyChecked }
public enum ProjectOpenTarget { Folder, Terminal, VsCode }
public sealed record ProjectFilter(string Search="",string Category="",string Tag="",ProjectState? State=null,LocalProjectKind? Kind=null,bool FavoritesOnly=false,bool MissingOnly=false,ProjectSort Sort=ProjectSort.Name);
public sealed record ProjectRow(LocalProject Project,bool Exists)
{
    public long Id=>Project.Id;
    public string Name=>Project.Name;
    public string Path=>Project.LocalPath;
    public string PathState=>Exists?"路径有效":"路径失效";
}
public sealed record ProjectMetadata(string Category,string[] Tags,string Notes,bool Favorite,ProjectState State,bool ScheduledChecks,int CheckIntervalHours);
public sealed record ProjectReview(string Action,string Name,string Path,string Detail,bool RequireName=false);
public sealed record GitCommitInfo(string Sha,string Author,DateTimeOffset? Date,string Subject);
public sealed record GitProjectInfo(string Branch,string CommitSha,bool Clean,string Remote,DateTimeOffset? LastCommit,
    IReadOnlyList<string> Branches,IReadOnlyList<string> Tags,IReadOnlyList<GitCommitInfo> Commits,string? TrackingSha,int? Ahead,int? Behind,
    IReadOnlyList<string> Changes,DateTimeOffset InspectedAt)
{
    public string Summary=>$"分支 {Branch} · HEAD {CommitSha} · {(Clean?"工作区干净":"存在未提交/未跟踪修改")} · 本地独有 {Ahead?.ToString()??"未知"} / 远程独有 {Behind?.ToString()??"未知"}";
}
public sealed record BackupReference(string Path,string Sha256);
public sealed record ProjectConsistency(IReadOnlyList<string> Issues,int Projects,int Operations);
public interface IProjectConfirmation { Task<bool> ConfirmAsync(ProjectReview review); }
public interface IProjectLauncher { Task OpenAsync(string path,ProjectOpenTarget target); }
public interface IProjectGit
{
    Task<GitProjectInfo> InspectAsync(string path,CancellationToken token);
    Task<GitProjectInfo> FetchAsync(string path,CancellationToken token);
    Task ApplyFastForwardAsync(string path,GitProjectInfo preview,string backupRef,CancellationToken token);
    Task ExportAsync(string path,string sha,string destination,CancellationToken token);
}
public interface IProjectFileSystem
{
    bool Exists(string path);
    bool IsDirectory(string path);
    bool IsGit(string path);
    Task<string> HashAsync(string path,CancellationToken token);
    Task<string> DirectoryHashAsync(string path,CancellationToken token);
    Task ValidateProjectPathAsync(string path,CancellationToken token);
    Task<BackupReference> BackupAsync(LocalProject project,IReadOnlyList<string> configPaths,CancellationToken token);
    Task<string> RestoreAsync(BackupReference backup,string newDirectory,CancellationToken token);
    Task<string> RecycleAsync(string path,CancellationToken token);
}
public interface IProjectStore
{
    Task SynchronizeAsync(CancellationToken token);
    Task<IReadOnlyList<LocalProject>> LoadAsync(CancellationToken token);
    Task<LocalProject> GetAsync(long id,CancellationToken token);
    Task<long> ImportAsync(LocalProject project,CancellationToken token);
    Task SaveMetadataAsync(long id,ProjectMetadata data,CancellationToken token);
    Task RelocateAsync(long id,string path,CancellationToken token);
    Task MarkRelocationUnverifiedAsync(long id,CancellationToken token);
    Task ForgetAsync(long id,CancellationToken token);
    Task TouchCheckAsync(long id,DateTime utc,CancellationToken token);
    Task TouchFetchAsync(long id,DateTime utc,CancellationToken token);
    Task IgnoreAsync(long id,string tag,CancellationToken token);
    Task SaveOperationAsync(ProjectOperation operation,CancellationToken token);
    Task<IReadOnlyList<ProjectOperation>> OperationsAsync(CancellationToken token);
    Task RecoverAsync(CancellationToken token);
    Task AdoptInstallationAsync(long projectId,long installationId,CancellationToken token);
    Task SetGitVersionAsync(long projectId,string expectedPath,string sha,CancellationToken token);
    Task RollbackPathAsync(long projectId,ProjectOperation operation,CancellationToken token);
    Task<IReadOnlyList<string>> DatabaseIssuesAsync(CancellationToken token);
}
public interface IProjectLibrary
{
    Task InitializeAsync(CancellationToken token=default);
    Task<IReadOnlyList<ProjectRow>> ListAsync(ProjectFilter filter,CancellationToken token=default);
    Task SaveMetadataAsync(long id,ProjectMetadata data,CancellationToken token);
    Task<long> ImportAsync(string path,string name,CancellationToken token);
    Task RelocateAsync(long id,string path,CancellationToken token);
    Task ForgetAsync(long id,CancellationToken token);
    Task RecycleAsync(long id,CancellationToken token);
    Task<ProjectConsistency> CheckConsistencyAsync(CancellationToken token);
    Task WaitForIdleAsync();
}
public interface IProjectUpdates
{
    Task<ProjectOperation> CheckReleaseAsync(long projectId,CancellationToken token);
    Task IgnoreAsync(long operationId,CancellationToken token);
    Task<GitProjectInfo> FetchAsync(long projectId,CancellationToken token);
    Task ApplyGitAsync(long projectId,GitProjectInfo preview,CancellationToken token);
    Task<ProjectOperation> PrepareReleaseAsync(long checkId,long assetId,IReadOnlyList<string> configs,string downloadDirectory,CancellationToken token);
    Task<ProjectOperation> RefreshOperationAsync(long id,CancellationToken token);
    Task InstallAsync(long operationId,string newDirectory,CancellationToken token);
    Task RegisterInstalledAsync(long operationId,string directory,CancellationToken token);
    Task RestoreAsync(long operationId,string newDirectory,CancellationToken token);
    Task ExportOldGitAsync(long operationId,string newDirectory,CancellationToken token);
    Task RollbackPortableAsync(long operationId,CancellationToken token);
    Task WaitForIdleAsync();
}
public interface IUpdateScheduler
{
    void Start();
    Task StopAsync();
    Task<int> RunDueAsync(CancellationToken token=default);
}
