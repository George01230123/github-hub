namespace GitHubHub.Core.Entities;
public enum PackageKind { Unknown, Msi, InnoSetup, Nsis, PortableZip, ZipArchive }
public enum InstallationStatus { Running, Extracted, InstallerFinished, VerifiedInstalled, RebootRequired, UserRegistered, Failed, Cancelled, Interrupted }
public sealed class Installation : Entity
{
    public long? DownloadTaskId { get; set; }
    public long? LocalProjectId { get; set; }
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string RepositoryFullName { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string PackagePath { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public PackageKind Kind { get; set; }
    public string Publisher { get; set; } = "";
    public string Signature { get; set; } = "";
    public string? ProductCode { get; set; }
    public string? TargetPath { get; set; }
    public string? ManifestSha256 { get; set; }
    public string? LogPath { get; set; }
    public InstallationStatus Status { get; set; }
    public int? ExitCode { get; set; }
    public string Detail { get; set; } = "";
    public DateTime StartedAtUtc { get; set; }
    public DateTime? FinishedAtUtc { get; set; }
}
