using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;

namespace GitHubHub.Application.ViewModels;

public sealed partial class DownloadItemViewModel(DownloadItem item) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReview))]
    [NotifyPropertyChangedFor(nameof(CanPause))]
    [NotifyPropertyChangedFor(nameof(CanResume))]
    [NotifyPropertyChangedFor(nameof(IsIndeterminate))]
    private DownloadItem item = item;
    public bool CanReview => Item.Status == DownloadStatus.Completed && Item.Kind == DownloadKind.ReleaseAsset
        && Path.GetExtension(Item.FileName).ToLowerInvariant() is ".zip" or ".exe" or ".msi";
    public bool CanPause => Item.Status is DownloadStatus.Pending or DownloadStatus.Running or DownloadStatus.RetryWaiting or DownloadStatus.Verifying;
    [ObservableProperty] private bool isSelected;
    public bool CanResume => Item.Status is DownloadStatus.Paused or DownloadStatus.Failed or DownloadStatus.Cancelled;
    public bool IsIndeterminate => Item.Status == DownloadStatus.Running && !Item.TotalBytes.HasValue;
}

public sealed partial class DownloadQueueViewModel : ObservableObject, IDisposable
{
    private readonly IDownloadQueue queue;
    private readonly IUiDispatcher dispatcher;
    private readonly IErrorReporter errors;
    private readonly IDownloadSourceFactory? sources;
    private readonly IDownloadLocationService? locations;
    private readonly IDownloadLogReader? logs;
    [ObservableProperty] private string repositories = "";
    [ObservableProperty] private DownloadKind sourceKind = DownloadKind.RepositoryZip;
    public IReadOnlyList<DownloadKind> SourceKinds { get; } = [DownloadKind.RepositoryZip, DownloadKind.GitClone, DownloadKind.RepositoryFile];
    [ObservableProperty] private string reference = "";
    [ObservableProperty] private string filePath = "";
    [ObservableProperty] private int cloneDepth = 1;
    [ObservableProperty] private int priority;
    [ObservableProperty] private int concurrency = 3;
    [ObservableProperty] private string expectedSha256 = "";
    [ObservableProperty] private bool startImmediately;
    [ObservableProperty] private DownloadItemViewModel? selectedTask;
    [ObservableProperty] private DownloadItemViewModel? storeTask;
    private (string Url,string Directory)? storeSelection;
    public void FocusStoreDownload(ReleaseAssetInfo asset, string directory)
    {
        dismissed.Clear();
        storeSelection=(asset.DownloadUrl,Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)));
        UpdateStoreTask();
    }
    [ObservableProperty] private DownloadItemViewModel? floatingTask;
    private readonly HashSet<long> dismissed=[];
    [RelayCommand]
    private void DismissTransfer()
    {
        if(FloatingTask is {} row)dismissed.Add(row.Item.Id);
        UpdateStoreTask();
    }
    private void UpdateStoreTask()
    {
        if(storeSelection is {} selection)
            StoreTask=Tasks.FirstOrDefault(t=>t.Item.SourceUrl==selection.Url &&
            string.Equals(Path.GetDirectoryName(t.Item.TargetPath),selection.Directory,StringComparison.OrdinalIgnoreCase));
        FloatingTask=StoreTask is { } focus && !dismissed.Contains(focus.Item.Id) ? focus :
            Tasks.FirstOrDefault(t=>t.CanPause && !dismissed.Contains(t.Item.Id));
    }
    [ObservableProperty] private string logText = "";
    [ObservableProperty] private IReadOnlyList<SpeedSample> speedSamples = [];
    [ObservableProperty] private string speedSummary = "尚无传输采样";
    [ObservableProperty] private bool isAdding;
    private long appliedSequence = -1;
    public ObservableCollection<DownloadItemViewModel> Tasks { get; } = [];
    [ObservableProperty] private IReadOnlyList<DownloadHistoryItem> history = [];
    [ObservableProperty] private string downloadDirectory;
    [ObservableProperty] private string message = "选择 Release 资源，或输入仓库来源后验证并添加。";
    [ObservableProperty] private string summary = "下载队列尚未初始化。";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PauseAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeAllCommand))]
    private bool isReady;

    public DownloadQueueViewModel(IDownloadQueue queue, IDownloadStorage storage, IUiDispatcher dispatcher, IErrorReporter errors, IDownloadSourceFactory? sources = null, IDownloadLocationService? locations = null, IDownloadLogReader? logs = null)
    {
        this.sources = sources; this.locations = locations; this.logs = logs;
        this.queue = queue; this.dispatcher = dispatcher; this.errors = errors;
        downloadDirectory = storage.DefaultDirectory;
        queue.Changed += OnChanged;
    }
    public async Task InitializeAsync()
    {
        try
        {
            await queue.InitializeAsync();
            Apply(await queue.GetSnapshotAsync());
            IsReady = true;
        }
        catch (Exception ex) { Fail(ex); }
    }
    public async Task<int> EnqueueAssetsAsync(IReadOnlyList<ReleaseAssetInfo> assets)
    {
        if (assets.Count == 0) { Message = "请先勾选至少一个 Release 资源。"; return 0; }
        try
        {
            var count = await queue.EnqueueAsync(assets, DownloadDirectory);
            IsReady = true;
            Message = count > 0 ? $"已加入 {count} 个下载任务。下载完成前请勿移动临时文件。" : "所选资源已在此目录的队列中，请使用已有任务的恢复或重试操作。";
            return count;
        }
        catch (Exception ex) { Fail(ex); return 0; }
    }
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task AddSourcesAsync(CancellationToken token)
    {
        if (sources is null) { Message = "下载来源服务不可用。"; return; }
        IsAdding = true;
        try
        {
            var names = Repositories.Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (names.Length is < 1 or > 100) throw new ArgumentException("请填写 1..100 个 owner/repo，每行一个。");
            var selected = new List<DownloadSource>();
            var kind = SourceKind; var reference = Reference; var file = FilePath; var depth = CloneDepth; var priority = Priority; var hash = ExpectedSha256; var directory = DownloadDirectory; var start = StartImmediately;
            foreach (var name in names) selected.Add(await sources.RepositoryAsync(kind, name, reference, file, depth, priority, hash, token));
            var count = await queue.EnqueueSourcesAsync(selected, directory, start, token);
            IsReady = true; Message = $"已从 GitHub 解析并加入 {count} 个明确来源；重复任务已跳过。";
        }
        catch (OperationCanceledException) { Message = "已取消来源解析。"; }
        catch (Exception ex) { Fail(ex); }
        finally { IsAdding = false; }
    }
    [RelayCommand] private Task CancelTaskAsync(long id) => RunAsync(() => queue.CancelAsync(id), "任务已取消。");
    [RelayCommand] private Task DeleteTaskAsync(long id) => RunAsync(() => queue.DeleteAsync(id), "任务及临时数据已移除，保留完整文件和历史。");
    [RelayCommand] private Task RaisePriorityAsync(long id) => RunAsync(() => queue.SetPriorityAsync(id, Tasks.First(x => x.Item.Id == id).Item.Priority + 1), "已提升优先级；正在运行的任务不被抢占。");
    [RelayCommand] private Task LowerPriorityAsync(long id) => RunAsync(() => queue.SetPriorityAsync(id, Tasks.First(x => x.Item.Id == id).Item.Priority - 1), "已降低优先级。");
    [RelayCommand] private Task ApplyConcurrencyAsync() => RunAsync(() => queue.SetConcurrencyAsync(Concurrency), "并发上限已更新；降低上限时等待已有传输结束。");
    [RelayCommand] private Task OpenDirectoryAsync() => RunAsync(() => locations?.OpenAsync(SelectedTask?.Item.TargetPath ?? DownloadDirectory) ?? Task.CompletedTask, "已打开下载目录。");
    [RelayCommand] private async Task ReadLogAsync()
    {
        try { LogText = SelectedTask?.Item.ProcessLogPath is { } p && logs is not null ? await logs.ReadAsync(p) : "所选任务尚无 Git 进程日志。"; }
        catch (Exception ex) { Fail(ex); }
    }
    [RelayCommand] private Task StartSelectedAsync() => BatchAsync(id => queue.ResumeAsync(id));
    [RelayCommand] private Task PauseSelectedAsync() => BatchAsync(queue.PauseAsync);
    [RelayCommand] private Task CancelSelectedAsync() => BatchAsync(queue.CancelAsync);
    [RelayCommand] private Task DeleteSelectedAsync() => BatchAsync(queue.DeleteAsync);
    private Task BatchAsync(Func<long, Task> action) => RunAsync(async () =>
    {
        var ids = Tasks.Where(x => x.IsSelected).Select(x => x.Item.Id).ToArray();
        foreach (var id in ids) await action(id);
    }, "选中任务的批量操作已完成。");
    [RelayCommand] private Task PauseTaskAsync(long id) => RunAsync(() => queue.PauseAsync(id), "任务已暂停。");
    [RelayCommand] private Task ResumeTaskAsync(long id) => RunAsync(() => queue.ResumeAsync(id), "任务已恢复排队。");
    [RelayCommand] private Task RestartTaskAsync(long id) => RunAsync(() => queue.ResumeAsync(id, restart: true), "已清除本任务临时文件，从头重试。");
    [RelayCommand(CanExecute = nameof(IsReady))]
    private Task PauseAllAsync() => RunAsync(queue.PauseAllAsync, "所有未完成任务已暂停。");
    [RelayCommand(CanExecute = nameof(IsReady))]
    private Task ResumeAllAsync() => RunAsync(queue.ResumeAllAsync, "已恢复所有暂停任务；失败任务请单独重试。");
    private async Task RunAsync(Func<Task> action, string success)
    {
        try { await action(); Message = success; }
        catch (Exception ex) { Fail(ex); }
    }
    private void Fail(Exception ex)
    {
        errors.Report(ex, "下载队列操作");
        Message = ex is IOException or ArgumentException or InvalidOperationException or GitHubApiException ? ex.Message : "下载队列操作失败，请检查日志后重试。";
    }
    private void OnChanged(DownloadQueueSnapshot snapshot) => dispatcher.Post(() => Apply(snapshot));
    private void Apply(DownloadQueueSnapshot snapshot)
    {
        if (snapshot.Sequence <= appliedSequence) return;
        appliedSequence = snapshot.Sequence;
        var existing = Tasks.ToDictionary(x => x.Item.Id);
        for (var index = 0; index < snapshot.Tasks.Count; index++)
        {
            var item = snapshot.Tasks[index];
            if (existing.TryGetValue(item.Id, out var row)) row.Item = item;
            else Tasks.Insert(index, new DownloadItemViewModel(item));
        }
        foreach (var obsolete in Tasks.Where(x => !snapshot.Tasks.Any(t => t.Id == x.Item.Id)).ToArray()) Tasks.Remove(obsolete);
        dismissed.RemoveWhere(id=>!existing.ContainsKey(id));
        UpdateStoreTask();
        SpeedSamples = snapshot.SpeedSamples ?? [];
        SpeedSummary = $"总采样速率 {snapshot.TotalSpeed / 1024:F1} KiB/s · HTTP {snapshot.HttpSpeed / 1024:F1} · Git 对象落盘 {snapshot.GitObjectSpeed / 1024:F1}（非网络带宽）";
        if (History.Count != snapshot.History.Count) History = snapshot.History;
        Summary = $"并发上限 {snapshot.MaxConcurrency} · 下载中 {snapshot.Tasks.Count(x => x.Status == DownloadStatus.Running)} · 等待 {snapshot.Tasks.Count(x => x.Status == DownloadStatus.Pending)} · 已完成 {snapshot.Tasks.Count(x => x.Status == DownloadStatus.Completed)} · 历史 {snapshot.History.Count}";
    }
    public void Dispose() { queue.Changed -= OnChanged; GC.SuppressFinalize(this); }
}
