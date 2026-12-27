using GitHubHub.Application.Catalog;
using GitHubHub.Core.Entities;
using QueueTask = GitHubHub.Core.Entities.DownloadTask;

namespace GitHubHub.Application.Downloads;

public sealed record DownloadItem(
    long Id, string FileName, string SourceUrl, string TargetPath, DownloadStatus Status,
    long DownloadedBytes, long? TotalBytes, string? Error, string? Detail, double BytesPerSecond,
    DownloadKind Kind = DownloadKind.ReleaseAsset, int Priority = 0, string? Sha256 = null,
    string? Verification = null, int Attempts = 0, string? ProcessLogPath = null, string? Reference = null,
    IReadOnlyList<SpeedSample>? SpeedSamples = null)
{
    public double Percent => Status == DownloadStatus.Completed ? 100 :
        TotalBytes is > 0 ? Math.Clamp(DownloadedBytes * 100d / TotalBytes.Value, 0, 100) : 0;
    public string StatusText => Status switch
    {
        DownloadStatus.Pending => "等待中",
        DownloadStatus.Running => "下载中",
        DownloadStatus.Paused => "已暂停",
        DownloadStatus.Completed => "已完成",
        DownloadStatus.Failed => "失败",
        DownloadStatus.RetryWaiting => "退避等待",
        DownloadStatus.Verifying => "校验中",
        _ => "已取消"
    };
    public string KindText => Kind switch { DownloadKind.RepositoryZip => "仓库 ZIP", DownloadKind.GitClone => "Git Clone", DownloadKind.RepositoryFile => "仓库单文件", _ => "Release 资源" };
    public long? RemainingBytes => TotalBytes.HasValue ? Math.Max(0, TotalBytes.Value - DownloadedBytes) : null;
    public string RemainingText => RemainingBytes.HasValue ? $"剩余 {RemainingBytes:N0} 字节" : "剩余大小未知";
    public string EtaText => Status == DownloadStatus.Completed ? "已完成" :
        Status == DownloadStatus.Running && RemainingBytes.HasValue && BytesPerSecond > 0
            ? $"ETA {TimeSpan.FromSeconds(Math.Min(RemainingBytes.Value / BytesPerSecond, TimeSpan.MaxValue.TotalSeconds / 2)):g}" : "ETA 未知";
    public string ProgressText => TotalBytes.HasValue
        ? $"{DownloadedBytes:N0} / {TotalBytes:N0} 字节 · {Percent:F1}%"
        : $"{DownloadedBytes:N0} 字节";
    public string SpeedText => Status == DownloadStatus.Running ? $"{BytesPerSecond / 1024d:F1} KiB/s" + (Kind == DownloadKind.GitClone ? "（Git 对象落盘）" : "（HTTP 有效载荷）") : "";
}
public sealed record DownloadHistoryItem(
    long Id, long? TaskId, string FileName, string TargetPath, bool Succeeded,
    long Bytes, string? Error, DateTime CompletedAtUtc, DownloadKind Kind = DownloadKind.ReleaseAsset, string? Sha256 = null, string? Verification = null, string? Outcome = null)
{
    public string Result => Outcome == "Cancelled" ? "已取消" : Succeeded ? "成功" : "失败";
}
public sealed record SpeedSample(DateTimeOffset At, double BytesPerSecond);
public sealed record DownloadQueueSnapshot(long Sequence, IReadOnlyList<DownloadItem> Tasks, IReadOnlyList<DownloadHistoryItem> History, int MaxConcurrency, double TotalSpeed = 0, double HttpSpeed = 0, double GitObjectSpeed = 0, IReadOnlyList<SpeedSample>? SpeedSamples = null);
public sealed record DownloadStoreState(IReadOnlyList<QueueTask> Tasks, IReadOnlyList<DownloadHistory> History);
public sealed record TransferRequest(string SourceUrl, string TargetPath, long? ExpectedBytes, string? EntityTag, DateTime? LastModifiedUtc,
    DownloadKind Kind = DownloadKind.ReleaseAsset, string? RequestUrl = null, string? ExpectedSha256 = null, string HashSource = "",
    string? SourceKey = null, string? Reference = null, string? ExpectedCommit = null, int CloneDepth = 0);
public sealed record TransferProgress(long Bytes, long? TotalBytes, string? EntityTag, DateTime? LastModifiedUtc, double BytesPerSecond, string Detail, DownloadStatus Phase = DownloadStatus.Running, string? LogPath = null);
public sealed record TransferResult(long Bytes, string? Sha256 = null, string? Verification = null);
public sealed record TransferRecovery(bool Completed, long Bytes, string? Sha256 = null, string? Verification = null, string? Detail = null);

public interface IDownloadStore
{
    Task<DownloadStoreState> LoadAsync(CancellationToken cancellationToken);
    Task AddAsync(IReadOnlyList<QueueTask> tasks, CancellationToken cancellationToken);
    Task SaveAsync(QueueTask task, DownloadHistory? history, CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
}
public interface IDownloadStorage
{
    string DefaultDirectory { get; }
    Task<string> AllocateAsync(string directory, string fileName, IReadOnlyCollection<string> reservedPaths, CancellationToken cancellationToken);
    Task<long> GetPartialLengthAsync(string targetPath);
    Task ResetPartialAsync(string targetPath);
}
public interface IDownloadTransfer
{
    Task<TransferResult> DownloadAsync(TransferRequest request, Func<TransferProgress, Task> progress, CancellationToken cancellationToken);
    Task<TransferRecovery> RecoverAsync(TransferRequest request, CancellationToken cancellationToken) => Task.FromResult(new TransferRecovery(false, 0));
    Task ResetAsync(TransferRequest request, CancellationToken cancellationToken) => Task.CompletedTask;
}
public interface IDownloadSessionLock
{
    Task AcquireAsync(CancellationToken cancellationToken);
}
public interface IDownloadQueue
{
    event Action<DownloadQueueSnapshot>? Changed;
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<DownloadQueueSnapshot> GetSnapshotAsync();
    Task<int> EnqueueAsync(IReadOnlyList<ReleaseAssetInfo> assets, string directory, CancellationToken cancellationToken = default);
    Task PauseAsync(long id);
    Task ResumeAsync(long id, bool restart = false);
    Task PauseAllAsync();
    Task ResumeAllAsync();
    Task StopAsync();
    Task<int> EnqueueSourcesAsync(IReadOnlyList<DownloadSource> sources, string directory, bool start = true, CancellationToken cancellationToken = default);
    Task CancelAsync(long id);
    Task DeleteAsync(long id);
    Task SetPriorityAsync(long id, int priority);
    Task SetConcurrencyAsync(int maximum);
}
public interface IUiDispatcher { void Post(Action action); }
public sealed record DownloadQueueOptions(int MaxConcurrency = 3);

public interface IDownloadLocationService { Task OpenAsync(string path); }

public sealed class DownloadExecutionException(string message, bool retryable = false, int? statusCode = null, DateTimeOffset? retryAt = null, Exception? inner = null) : Exception(message, inner)
{
    public bool Retryable { get; } = retryable;
    public int? StatusCode { get; } = statusCode;
    public DateTimeOffset? RetryAt { get; } = retryAt;
}
public sealed record DownloadEngineOptions(int MaxRetries = 2, int HeaderTimeoutSeconds = 30, int IdleTimeoutSeconds = 30, int MaximumRetryDelaySeconds = 30, string? GitExecutable = null, bool AllowLocalGitForTests = false);

public interface IDownloadLogReader { Task<string> ReadAsync(string path); }
