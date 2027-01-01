using GitHubHub.Core.Entities;
namespace GitHubHub.Application.Installations;
public sealed record InstallCandidate(long TaskId, string FileName, string Path, string SourceUrl, string? DownloadSha256);
public sealed record PackageInspection(PackageKind Kind, string Sha256, string Name, string Version, string Publisher,
    string Signature, bool SignatureValid, string? ProductCode, int EntryCount, long ExpandedBytes, string Detail)
{
    public bool CanExtract => Kind is PackageKind.PortableZip or PackageKind.ZipArchive;
    public bool CanExecute => Kind == PackageKind.Msi || Kind is PackageKind.InnoSetup or PackageKind.Nsis && SignatureValid;
    public string ActionText => CanExtract ? "安全解压（不运行）" : CanExecute ? "打开交互安装器" : "未知或不受信文件：禁止执行";
}
public sealed record InstallationReview(InstallCandidate Candidate, PackageInspection Package, string TargetPath);
public sealed record ExtractionResult(string TargetPath, string ManifestSha256, int Files, long Bytes);
public sealed record InstallerResult(int ExitCode, bool SystemVerified, string? InstallLocation, string Detail);
public sealed record InstallationSnapshot(IReadOnlyList<Installation> History, IReadOnlyList<LocalProjectItem> Projects);
public sealed record LocalProjectItem(long Id, string Name, string LocalPath, string Version, string Provenance);
public interface IPackageInspector { Task<PackageInspection> InspectAsync(string path, CancellationToken token); }
public interface IArchiveExtractor { Task<ExtractionResult> ExtractAsync(string archive, string target, string expectedHash, CancellationToken token); }
public interface IInstallerExecutor { Task<InstallerResult> ExecuteAsync(string package, PackageInspection inspection, string logPath); }
public interface IInstallationConfirmation { Task<bool> ConfirmAsync(InstallationReview review); }
public interface IInstallationStore
{
    Task<IReadOnlyList<InstallCandidate>> CandidatesAsync(CancellationToken token);
    Task<InstallationSnapshot> LoadAsync(CancellationToken token);
    Task StartAsync(Installation installation, CancellationToken token);
    Task SaveAsync(Installation installation, bool registerProject, CancellationToken token);
    Task RecoverAsync(CancellationToken token);
}
public interface IInstallationManager
{
    string DefaultDirectory { get; }
    Task InitializeAsync(CancellationToken token = default);
    Task<IReadOnlyList<InstallCandidate>> CandidatesAsync(CancellationToken token = default);
    Task<InstallationSnapshot> LoadAsync(CancellationToken token = default);
    Task<PackageInspection> InspectAsync(long downloadId, CancellationToken token);
    Task<Installation?> InstallAsync(long downloadId, PackageInspection reviewedPackage, string target, CancellationToken token, Action<string>? stage = null);
    Task RegisterInstalledDirectoryAsync(long installationId, string directory, CancellationToken token);
    Task WaitForIdleAsync();
}
public interface IInstallationWorkspace
{
    string DefaultDirectory { get; }
    string NewLogPath();
    Task PrepareAsync(CancellationToken token);
    Task<IInstallationPackageLease> StageAsync(string source, string expectedHash, CancellationToken token);
    Task ValidateDirectoryAsync(string directory, CancellationToken token);
}
public interface IInstallationPackageLease : IAsyncDisposable { string Path { get; } }
