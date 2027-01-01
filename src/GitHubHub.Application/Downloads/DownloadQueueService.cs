using System.Threading.Channels;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Core.Entities;
using QueueTask = GitHubHub.Core.Entities.DownloadTask;

namespace GitHubHub.Application.Downloads;

public sealed class DownloadQueueService(
    IDownloadStore store, IDownloadTransfer transfer, IDownloadStorage storage,
    IDownloadSessionLock sessionLock, IErrorReporter errors, DownloadQueueOptions options,
    DownloadEngineOptions? engineOptions = null) : IDownloadQueue, IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Channel<bool> wake = Channel.CreateUnbounded<bool>();
    private readonly CancellationTokenSource shutdown = new();
    private readonly Dictionary<long, QueueTask> tasks = [];
    private readonly List<DownloadHistory> history = [];
    private readonly Dictionary<long, Operation> active = [];
    private readonly Dictionary<long, double> speeds = [];
    private readonly Dictionary<long, List<SpeedSample>> samples = [];
    private readonly List<SpeedSample> totalSamples = [];
    private readonly DownloadEngineOptions engine = engineOptions ?? new();
    private int maximum = options.MaxConcurrency;
    private Task[] workers = [];
    private bool initialized, stopping;
    private long sequence;
    public event Action<DownloadQueueSnapshot>? Changed;
    private sealed class Operation(CancellationTokenSource cancellation)
    {
        public CancellationTokenSource Cancellation { get; } = cancellation;
        public bool Cancelled { get; set; }
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private static TransferRequest Request(QueueTask t) => new(t.SourceUrl, t.TargetPath, t.TotalBytes, t.EntityTag,
        t.LastModifiedUtc, t.Kind, string.IsNullOrEmpty(t.RequestUrl) ? null : t.RequestUrl, t.ExpectedSha256,
        t.HashSource, string.IsNullOrEmpty(t.SourceKey) ? null : t.SourceKey, t.Reference, t.ExpectedCommit, t.CloneDepth);
    private void Wake() { for (var i = 0; i < 8; i++) wake.Writer.TryWrite(true); }
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (initialized) return;
            if (stopping) throw new InvalidOperationException("下载队列已关闭。");
            if (maximum is < 1 or > 8 || engine.MaxRetries is < 0 or > 5) throw new ArgumentOutOfRangeException(nameof(options));
            await sessionLock.AcquireAsync(cancellationToken);
            var state = await store.LoadAsync(cancellationToken);
            history.AddRange(state.History);
            foreach (var t in state.Tasks)
            {
                if (t.Status is DownloadStatus.Running or DownloadStatus.Pending or DownloadStatus.Verifying or DownloadStatus.RetryWaiting or DownloadStatus.Paused)
                {
                    t.Status = DownloadStatus.Paused;
                    try
                    {
                        var r = await Task.Run(() => transfer.RecoverAsync(Request(t), cancellationToken), cancellationToken);
                        t.Error = null; t.DownloadedBytes = r.Bytes; t.Detail = r.Detail ?? "已重新检查文件；点击恢复继续。";
                        if (r.Completed) { t.Status = DownloadStatus.Completed; t.Sha256 = r.Sha256; t.Verification = r.Verification; }
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or DownloadExecutionException)
                    { t.Error = DescribeFailure(ex); t.Detail = "恢复检查失败，请检查文件后手动重试。"; }
                    t.UpdatedAtUtc = DateTime.UtcNow;
                    var entry = t.Status == DownloadStatus.Completed && !history.Any(x => x.DownloadTaskId == t.Id && x.Succeeded) ? History(t, true) : null;
                    await store.SaveAsync(t, entry, cancellationToken); if (entry is not null) history.Add(entry);
                }
                tasks.Add(t.Id, t);
            }
            initialized = true;
            workers = Enumerable.Range(0, 8).Select(_ => Task.Run(WorkerAsync)).ToArray();
            Notify();
        }
        finally { gate.Release(); }
    }
    public async Task<DownloadQueueSnapshot> GetSnapshotAsync()
    {
        await gate.WaitAsync(); try { return Snapshot(); } finally { gate.Release(); }
    }
    public Task<int> EnqueueAsync(IReadOnlyList<ReleaseAssetInfo> assets, string directory, CancellationToken cancellationToken = default)
        => EnqueueSourcesAsync(assets.Select(DownloadSourceRules.Release).ToArray(), directory, true, cancellationToken);
    public async Task<int> EnqueueSourcesAsync(IReadOnlyList<DownloadSource> sources, string directory, bool start = true, CancellationToken cancellationToken = default)
    {
        foreach (var source in sources) DownloadSourceRules.Validate(source);
        await InitializeAsync(cancellationToken);
        await gate.WaitAsync(cancellationToken);
        try
        {
            EnsureAvailable();
            var added = new List<QueueTask>();
            var reserved = tasks.Values.Select(x => x.TargetPath).ToList();
            var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            foreach (var source in sources.DistinctBy(x => x.Key))
            {
                if (tasks.Values.Any(x => (x.SourceKey == source.Key || x.SourceUrl == source.SourceUrl && x.Kind == source.Kind)
                    && string.Equals(Path.GetDirectoryName(x.TargetPath), normalized, StringComparison.OrdinalIgnoreCase))) continue;
                var target = await storage.AllocateAsync(directory, source.FileName, reserved, cancellationToken);
                reserved.Add(target);
                added.Add(new QueueTask
                {
                    Kind = source.Kind, SourceKey = source.Key, SourceUrl = source.SourceUrl, RequestUrl = source.RequestUrl,
                    Reference = source.Reference, ExpectedCommit = source.ExpectedCommit, CloneDepth = source.CloneDepth,
                    Priority = Math.Clamp(source.Priority, -100, 100), ExpectedSha256 = source.ExpectedSha256, HashSource = source.HashSource,
                    GitHubAssetId = source.GitHubAssetId, FileName = Path.GetFileName(target), TargetPath = target,
                    Status = start ? DownloadStatus.Pending : DownloadStatus.Paused, TotalBytes = source.ExpectedBytes,
                    CreatedAtUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow
                });
            }
            if (added.Count == 0) return 0;
            await store.AddAsync(added, cancellationToken);
            foreach (var task in added) tasks.Add(task.Id, task);
            Wake(); Notify(); return added.Count;
        }
        finally { gate.Release(); }
    }
    public async Task SetPriorityAsync(long id, int priority)
    {
        await gate.WaitAsync();
        try { if (tasks.TryGetValue(id, out var t)) { t.Priority = Math.Clamp(priority, -100, 100); await store.SaveAsync(t, null, CancellationToken.None); Wake(); Notify(); } }
        finally { gate.Release(); }
    }
    public async Task SetConcurrencyAsync(int value)
    {
        if (value is < 1 or > 8) throw new ArgumentOutOfRangeException(nameof(value));
        await gate.WaitAsync(); try { maximum = value; Wake(); Notify(); } finally { gate.Release(); }
    }
    public async Task PauseAsync(long id) => await InterruptAsync(id, false);
    public async Task CancelAsync(long id) => await InterruptAsync(id, true);
    private async Task InterruptAsync(long id, bool cancel)
    {
        Task? finished = null;
        await gate.WaitAsync();
        try
        {
            if (!tasks.TryGetValue(id, out var t) || t.Status is DownloadStatus.Completed or DownloadStatus.Cancelled) return;
            if (active.TryGetValue(id, out var op)) { op.Cancelled |= cancel; op.Cancellation.Cancel(); finished = op.Finished.Task; }
            else if (cancel || t.Status == DownloadStatus.Pending)
            {
                t.Status = cancel ? DownloadStatus.Cancelled : DownloadStatus.Paused;
                t.Detail = cancel ? "已取消；保留临时文件，允许手动重试。" : "已暂停。";
                t.UpdatedAtUtc = DateTime.UtcNow;
                var entry = cancel ? History(t, false) : null;
                await store.SaveAsync(t, entry, CancellationToken.None); if (entry is not null) history.Add(entry); Notify();
            }
        }
        finally { gate.Release(); }
        if (finished is not null) await finished;
    }
    public async Task DeleteAsync(long id)
    {
        await CancelAsync(id);
        await gate.WaitAsync();
        try
        {
            if (!tasks.TryGetValue(id, out var t)) return;
            await transfer.ResetAsync(Request(t), CancellationToken.None);
            await storage.ResetPartialAsync(t.TargetPath);
            await store.DeleteAsync(id, CancellationToken.None);
            tasks.Remove(id); speeds.Remove(id); samples.Remove(id); Notify();
        }
        finally { gate.Release(); }
    }
    public async Task ResumeAsync(long id, bool restart = false)
    {
        await gate.WaitAsync();
        try
        {
            EnsureAvailable();
            if (!tasks.TryGetValue(id, out var t) || active.ContainsKey(id) ||
                t.Status is not (DownloadStatus.Paused or DownloadStatus.Failed or DownloadStatus.Cancelled)) return;
            if (restart)
            {
                await transfer.ResetAsync(Request(t), CancellationToken.None);
                await storage.ResetPartialAsync(t.TargetPath);
                t.DownloadedBytes = 0; t.EntityTag = null; t.LastModifiedUtc = null;
            }
            t.Status = DownloadStatus.Pending; t.Error = null; t.Detail = "等待下载。"; t.UpdatedAtUtc = DateTime.UtcNow;
            await store.SaveAsync(t, null, CancellationToken.None); Wake(); Notify();
        }
        finally { gate.Release(); }
    }
    public async Task PauseAllAsync()
    {
        long[] ids; await gate.WaitAsync();
        try { ids = tasks.Values.Where(t => t.Status is DownloadStatus.Pending or DownloadStatus.Running or DownloadStatus.Verifying or DownloadStatus.RetryWaiting).Select(t => t.Id).ToArray(); }
        finally { gate.Release(); }
        await Task.WhenAll(ids.Select(PauseAsync));
    }
    public async Task ResumeAllAsync()
    {
        long[] ids; await gate.WaitAsync();
        try { EnsureAvailable(); ids = tasks.Values.Where(t => t.Status == DownloadStatus.Paused).OrderByDescending(t => t.Priority).Select(t => t.Id).ToArray(); }
        finally { gate.Release(); }
        foreach (var id in ids) await ResumeAsync(id);
    }
    private async Task WorkerAsync()
    {
        try { await foreach (var _ in wake.Reader.ReadAllAsync(shutdown.Token)) await RunNextAsync(); }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        catch (Exception ex) { errors.Report(ex, "下载调度器"); }
    }
    private async Task RunNextAsync()
    {
        QueueTask? t = null; Operation? op = null;
        try
        {
            await gate.WaitAsync();
            try
            {
                if (stopping || active.Count >= maximum) return;
                t = tasks.Values.Where(x => x.Status == DownloadStatus.Pending && !active.ContainsKey(x.Id))
                    .OrderByDescending(x => x.Priority).ThenBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).FirstOrDefault();
                if (t is null) return;
                op = new(CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token)); active.Add(t.Id, op);
                t.Status = DownloadStatus.Running; t.Error = null; t.Detail = "正在连接…"; Notify();
            }
            finally { gate.Release(); }
            var checkpoint = DateTime.MinValue;
            var result = await ExecuteAsync(t, async p =>
            {
                await gate.WaitAsync();
                try
                {
                    t.DownloadedBytes = p.Bytes; t.TotalBytes = p.TotalBytes; t.EntityTag = p.EntityTag;
                    t.LastModifiedUtc = p.LastModifiedUtc; t.Detail = p.Detail; t.Status = p.Phase;
                    t.ProcessLogPath = p.LogPath ?? t.ProcessLogPath; t.UpdatedAtUtc = DateTime.UtcNow;
                    speeds[t.Id] = Math.Max(0, p.BytesPerSecond);
                    if (!samples.TryGetValue(t.Id, out var points)) samples[t.Id] = points = [];
                    var now = DateTimeOffset.UtcNow;
                    if (points.Count == 0 || now - points[^1].At >= TimeSpan.FromSeconds(1))
                    {
                        points.Add(new(now, speeds[t.Id])); if (points.Count > 120) points.RemoveAt(0);
                        totalSamples.Add(new(now, speeds.Values.Sum())); if (totalSamples.Count > 120) totalSamples.RemoveAt(0);
                    }
                    if (DateTime.UtcNow - checkpoint >= TimeSpan.FromSeconds(1))
                    { await store.SaveAsync(t, null, CancellationToken.None); checkpoint = DateTime.UtcNow; }
                    Notify();
                }
                finally { gate.Release(); }
            }, op.Cancellation.Token);
            await gate.WaitAsync();
            try
            {
                t.DownloadedBytes = result.Bytes; t.TotalBytes = result.Bytes; t.Sha256 = result.Sha256;
                t.Verification = result.Verification; t.Status = DownloadStatus.Completed; t.Error = null; t.Detail = "已完成。";
                t.UpdatedAtUtc = DateTime.UtcNow;
                var entry = History(t, true); await store.SaveAsync(t, entry, CancellationToken.None); history.Add(entry); Notify();
            }
            finally { gate.Release(); }
        }
        catch (Exception ex)
        {
            if (t is null || op is null) { errors.Report(ex, "启动下载任务"); return; }
            var interrupted = ex is OperationCanceledException && op.Cancellation.IsCancellationRequested;
            if (!interrupted) errors.Report(ex, "下载任务");
            await gate.WaitAsync();
            try
            {
                t.Status = interrupted ? op.Cancelled ? DownloadStatus.Cancelled : DownloadStatus.Paused : DownloadStatus.Failed;
                t.Detail = interrupted ? "传输已停止，临时数据保留；Git 恢复会重新克隆。" : "下载失败，可手动重试。";
                t.Error = interrupted ? null : DescribeFailure(ex);
                t.UpdatedAtUtc = DateTime.UtcNow;
                var entry = interrupted && !op.Cancelled ? null : History(t, false);
                try { await store.SaveAsync(t, entry, CancellationToken.None); if (entry is not null) history.Add(entry); }
                catch (Exception saveError) { errors.Report(saveError, "保存下载状态"); t.Error = "下载状态无法保存，请检查磁盘和日志。"; }
                Notify();
            }
            finally { gate.Release(); }
        }
        finally
        {
            if (op is not null)
            {
                await gate.WaitAsync();
                try { active.Remove(t!.Id); speeds.Remove(t.Id); Wake(); Notify(); } finally { gate.Release(); }
                op.Cancellation.Dispose(); op.Finished.TrySetResult();
            }
        }
    }
    private async Task<TransferResult> ExecuteAsync(QueueTask t, Func<TransferProgress, Task> progress, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            await gate.WaitAsync(token);
            try { t.Attempts++; t.Status = DownloadStatus.Running; await store.SaveAsync(t, null, token); }
            finally { gate.Release(); }
            try { return await transfer.DownloadAsync(Request(t), progress, token); }
            catch (Exception ex) when (!token.IsCancellationRequested && attempt < engine.MaxRetries &&
                (ex is DownloadExecutionException { Retryable: true } or HttpRequestException or TimeoutException))
            {
                var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt));
                if (ex is DownloadExecutionException { RetryAt: { } at }) delay = TimeSpan.FromTicks(Math.Max(delay.Ticks, (at - DateTimeOffset.UtcNow).Ticks));
                if (delay > TimeSpan.FromSeconds(engine.MaximumRetryDelaySeconds))
                    throw new DownloadExecutionException($"服务器要求等待至 {(ex as DownloadExecutionException)?.RetryAt:u}；请稍后手动重试。", inner: ex);
                await gate.WaitAsync(token);
                try
                {
                    t.Status = DownloadStatus.RetryWaiting; speeds[t.Id] = 0;
                    t.Detail = $"{ex.Message} · {delay.TotalSeconds:F0} 秒后第 {attempt + 1}/{engine.MaxRetries} 次重试。";
                    await store.SaveAsync(t, null, token); Notify();
                }
                finally { gate.Release(); }
                await Task.Delay(delay, token);
            }
        }
    }
    public async Task StopAsync()
    {
        await gate.WaitAsync();
        try
        {
            if (!stopping)
            {
                stopping = true; shutdown.Cancel();
                foreach (var t in tasks.Values.Where(x => x.Status == DownloadStatus.Pending))
                { t.Status = DownloadStatus.Paused; t.Detail = "应用退出，任务已暂停。"; await store.SaveAsync(t, null, CancellationToken.None); }
                Notify();
            }
        }
        finally { gate.Release(); }
        await Task.WhenAll(workers);
    }
    private void EnsureAvailable() { if (!initialized || stopping) throw new InvalidOperationException("下载队列未就绪或正在关闭。"); }
    private DownloadQueueSnapshot Snapshot() => new(sequence,
        tasks.Values.OrderByDescending(x => x.Id).Select(x => new DownloadItem(x.Id, x.FileName, x.SourceUrl, x.TargetPath,
            x.Status, x.DownloadedBytes, x.TotalBytes, x.Error, x.Detail, speeds.GetValueOrDefault(x.Id),
            x.Kind, x.Priority, x.Sha256, x.Verification, x.Attempts, x.ProcessLogPath, x.Reference,
            samples.TryGetValue(x.Id, out var points) ? points.ToArray() : [])).ToArray(),
        history.OrderByDescending(x => x.Id).Select(x => new DownloadHistoryItem(x.Id, x.DownloadTaskId, x.FileName,
            x.TargetPath, x.Succeeded, x.Bytes, x.Error, x.CompletedAtUtc, x.Kind, x.Sha256, x.Verification, x.Outcome)).ToArray(),
        maximum, speeds.Values.Sum(), speeds.Where(x => tasks[x.Key].Kind != DownloadKind.GitClone).Sum(x => x.Value),
        speeds.Where(x => tasks[x.Key].Kind == DownloadKind.GitClone).Sum(x => x.Value), totalSamples.ToArray());
    private static DownloadHistory History(QueueTask t, bool succeeded) => new()
    {
        DownloadTaskId = t.Id, Kind = t.Kind, SourceKey = t.SourceKey, RequestUrl = t.RequestUrl,
        Reference = t.Reference, ExpectedCommit = t.ExpectedCommit, CloneDepth = t.CloneDepth, Priority = t.Priority,
        ExpectedSha256 = t.ExpectedSha256, HashSource = t.HashSource, Sha256 = t.Sha256, Verification = t.Verification,
        Attempts = t.Attempts, ProcessLogPath = t.ProcessLogPath, Outcome = t.Status.ToString(),
        FileName = t.FileName, SourceUrl = t.SourceUrl, TargetPath = t.TargetPath, Succeeded = succeeded,
        Bytes = t.DownloadedBytes, Error = t.Error, CompletedAtUtc = DateTime.UtcNow
    };
    private void Notify()
    {
        ++sequence; try { Changed?.Invoke(Snapshot()); } catch (Exception ex) { errors.Report(ex, "下载状态通知"); }
    }
    public void Dispose() { shutdown.Cancel(); GC.SuppressFinalize(this); }
    private static string DescribeFailure(Exception error) => error switch
    {
        IOException { HResult: unchecked((int)0x80070070) or unchecked((int)0x80070027) } =>
            "磁盘空间不足。请检查下载目录所在磁盘和应用数据盘，释放空间后点击恢复，重新校验断点。",
        IOException { HResult: unchecked((int)0x80070020) or unchecked((int)0x80070021) } =>
            "文件被占用。请关闭正在使用下载文件或临时文件的程序，再点击恢复。",
        DownloadExecutionException or InvalidDataException or IOException or TimeoutException => error.Message,
        UnauthorizedAccessException => "没有文件访问权限，请检查下载目录的读写权限后再恢复。",
        HttpRequestException => "网络连接失败，请检查网络后重试。",
        _ => "下载失败，详细信息已记录日志。"
    };
}
