namespace GitHubHub.Core.Entities;
public enum LocalProjectKind { Imported, DownloadedAsset, SourceArchive, GitRepository, Portable, Installed }
public enum ProjectState { Active, Paused, Archived }
public enum VersionEvidence { Unknown, DownloadTag, SourceReference, GitCommit, ExtractedRelease, InstallerMetadata, UserConfirmed }
public sealed class LocalProject : Entity
{
    public long? RepositoryId { get; set; }
    public long? DownloadTaskId { get; set; }
    public string Name { get; set; } = "";
    public string LocalPath { get; set; } = "";
    public DateTime AddedAtUtc { get; set; }
    public LocalProjectKind Kind { get; set; }
    public ProjectState State { get; set; }
    public string Category { get; set; } = "";
    public string TagsJson { get; set; } = "[]";
    public string Notes { get; set; } = "";
    public bool IsFavorite { get; set; }
    public string RepositoryFullName { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string LocalVersion { get; set; } = "";
    public VersionEvidence VersionEvidence { get; set; }
    public string? ContentSha256 { get; set; }
    public string? DirectorySha256 { get; set; }
    public string? PackagePath { get; set; }
    public string? CommitSha { get; set; }
    public string IgnoredTagsJson { get; set; } = "[]";
    public bool ScheduledChecks { get; set; }
    public int CheckIntervalHours { get; set; } = 24;
    public DateTime? LastCheckAttemptUtc { get; set; }
    public DateTime? LastFetchedUtc { get; set; }
}
