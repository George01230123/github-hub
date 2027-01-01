using GitHubHub.Core.Distribution;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Application.ViewModels;

public sealed partial class RepositoryBrowserViewModel(IGitHubClient github, IErrorReporter errors, RepositoryExplorerViewModel? explorer = null) : RequestViewModel(errors)
{
    public RepositoryExplorerViewModel? Explorer => explorer;
    protected override void OnCancellationRequested() => explorer?.CancelCommand.Execute(null);
    [RelayCommand] private Task RefreshRepositoryAsync() { github.ClearCache(); return LoadRepositoryCommand.ExecuteAsync(null); }
    [ObservableProperty] private string repositoryInput = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshReleasesCommand))]
    private RepositoryDetails? details;
    [ObservableProperty] private IReadOnlyList<ReleaseSelectionViewModel> releases = [];
    [ObservableProperty] private string releaseMessage = "打开仓库后查看 Release。";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviousReleasePageCommand))]
    private int releasePageNumber;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextReleasePageCommand))]
    private bool hasNextReleasePage;

    public async Task OpenRepositoryAsync(RepositorySummary repository)
    {
        RepositoryInput = $"{repository.Owner}/{repository.Name}";
        await LoadRepositoryCommand.ExecuteAsync(null);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task LoadRepositoryAsync(CancellationToken cancellationToken)
    {
        var input = RepositoryInput.Trim();
        if (!RepositoryPattern().IsMatch(input) || input.Split('/')[1] is "." or "..")
        {
            Message = "请输入有效的仓库名称，格式：owner/repo。";
            return;
        }
        var segments = input.Split('/');
        var request = BeginRequest(cancellationToken);
        explorer?.Reset();
        Details = null;
        Releases = [];
        ReleasePageNumber = 0;
        HasNextReleasePage = false;
        ReleaseMessage = "等待仓库详情…";
        Message = "正在获取仓库详情…";
        try
        {
            var repository = await github.GetRepositoryAsync(segments[0], segments[1], request.Token);
            if (!IsCurrent(request)) return;
            request.Token.ThrowIfCancellationRequested();
            Details = repository;
            Message = "仓库详情已从 GitHub 加载。";
            await Task.WhenAll(LoadReleasesCoreAsync(repository, 1, request), explorer?.OpenAsync(repository) ?? Task.CompletedTask);
        }
        catch (OperationCanceledException) when (request.Token.IsCancellationRequested)
        {
            if (IsCurrent(request)) { Message = "仓库加载已取消。"; ReleaseMessage = "Release 未加载。"; }
        }
        catch (Exception ex)
        {
            if (IsCurrent(request)) { ReportFailure(ex, "GitHub 仓库详情"); ReleaseMessage = "请先成功加载仓库。"; }
        }
        finally { EndRequest(request); }
    }

    private bool CanRefreshReleases() => !IsBusy && Details is not null;
    private bool CanGoNext() => CanRefreshReleases() && HasNextReleasePage;
    private bool CanGoPrevious() => CanRefreshReleases() && ReleasePageNumber > 1;
    [RelayCommand(CanExecute = nameof(CanRefreshReleases))]
    private Task RefreshReleasesAsync(CancellationToken cancellationToken) => LoadReleasePageAsync(1, cancellationToken);
    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private Task NextReleasePageAsync(CancellationToken cancellationToken) => LoadReleasePageAsync(ReleasePageNumber + 1, cancellationToken);
    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private Task PreviousReleasePageAsync(CancellationToken cancellationToken) => LoadReleasePageAsync(ReleasePageNumber - 1, cancellationToken);
    protected override void OnRequestStateChanged()
    {
        RefreshReleasesCommand.NotifyCanExecuteChanged();
        NextReleasePageCommand.NotifyCanExecuteChanged();
        PreviousReleasePageCommand.NotifyCanExecuteChanged();
    }
    private async Task LoadReleasePageAsync(int targetPage, CancellationToken cancellationToken)
    {
        if (Details is not { } repository) return;
        var request = BeginRequest(cancellationToken);
        try { await LoadReleasesCoreAsync(repository, targetPage, request); }
        finally { EndRequest(request); }
    }
    private async Task LoadReleasesCoreAsync(RepositoryDetails repository, int targetPage, Request request)
    {
        ReleaseMessage = "正在获取 Release…";
        try
        {
            var page = await github.GetReleasesAsync(repository.Repository.Owner, repository.Repository.Name, targetPage, 20, request.Token);
            if (!IsCurrent(request)) return;
            request.Token.ThrowIfCancellationRequested();
            Releases = ReleaseSelectionViewModel.CreatePage(page.Items);
            var choice = Releases.FirstOrDefault(r => r.HasRecommendation);
            var device = DeviceProfile.Current;
            var advice = choice is null ? "本页没有能确认匹配的正式版，请核对发布说明。"
                : $"本页最新匹配正式版 {choice.TagName} · {choice.Recommendation!.Name}。{choice.Recommendation.Assessment.Reason}。";
            ReleasePageNumber = page.Page;
            HasNextReleasePage = page.HasNextPage;
            ReleaseMessage = page.Items.Count == 0 ? "此仓库尚无可见 Release。"
                : $"Release 第 {page.Page} 页 · 本页 {page.Items.Count} 个版本 · 本机 {device.Platform} {device.Cpu}\n{advice}";
        }
        catch (OperationCanceledException) when (request.Token.IsCancellationRequested)
        {
            if (IsCurrent(request)) ReleaseMessage = "Release 加载已取消，可点击刷新重试。";
        }
        catch (Exception ex)
        {
            if (!IsCurrent(request)) return;
            var detailMessage = Message;
            ReportFailure(ex, "GitHub Release 列表");
            ReleaseMessage = Message + " 可点击刷新 Release 重试。";
            Message = detailMessage;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9-]+/[A-Za-z0-9_.-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex RepositoryPattern();
}
