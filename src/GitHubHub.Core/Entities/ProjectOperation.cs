namespace GitHubHub.Core.Entities;
public enum ProjectOperationKind { CheckRelease, FetchGit, ApplyGit, PrepareRelease, InstallRelease, RestoreBackup, ExportOldCommit, RollbackPortable, Relocate, ForgetRecord, RecycleFiles, IgnoreRelease, Import }
public enum ProjectOperationStatus { Running, Completed, Failed, Cancelled, Interrupted, UpdateAvailable, UpToDate, ComparisonUnknown, Ignored, Queued, ReadyToInstall, AwaitingVerification, UserConfirmed }
public sealed class ProjectOperation : Entity
{
    public long? ParentOperationId { get; set; }
    public long? LocalProjectId { get; set; }
    public ProjectOperationKind Kind { get; set; }
    public ProjectOperationStatus Status { get; set; }
    public string ProjectName { get; set; } = "";
    public string ProjectPath { get; set; } = "";
    public string OldVersion { get; set; } = "";
    public string NewVersion { get; set; } = "";
    public VersionEvidence OldEvidence { get; set; }
    public string? OldDirectorySha256 { get; set; }
    public string? OldContentSha256 { get; set; }
    public string? OldPackagePath { get; set; }
    public string? OldSourceUrl { get; set; }
    public long? OldDownloadTaskId { get; set; }
    public string? OldCommit { get; set; }
    public string? NewCommit { get; set; }
    public string? BackupPath { get; set; }
    public string? BackupSha256 { get; set; }
    public string? ReleaseJson { get; set; }
    public long? DownloadTaskId { get; set; }
    public long? InstallationId { get; set; }
    public string? ResultPath { get; set; }
    public string Detail { get; set; } = "";
    public DateTime StartedAtUtc { get; set; }
    public DateTime? FinishedAtUtc { get; set; }
}
