using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Application.ViewModels;

public sealed partial class DiscoveryViewModel(IGitHubClient github, IErrorReporter errors, IDiscoveryLibrary? library = null) : RequestViewModel(errors)
{
    public IReadOnlyList<SortOption> SortOptions { get; } =
    [
        new(RepositorySort.BestMatch, "最佳匹配"),
        new(RepositorySort.Stars, "Star 数量"),
        new(RepositorySort.Updated, "最近更新")
    ];
    public IReadOnlyList<RepositoryKindOption> RepositoryKinds { get; } = [
        new(RepositoryKind.All, "全部公开仓库"), new(RepositoryKind.Source, "原创仓库"),
        new(RepositoryKind.Fork, "Fork 仓库"), new(RepositoryKind.Active, "未归档"), new(RepositoryKind.Archived, "已归档")];
    [ObservableProperty] private string languageFilter = "";
    [ObservableProperty] private string minimumStars = "";
    [ObservableProperty] private string maximumStars = "";
    [ObservableProperty] private DateTime? updatedSince;
    [ObservableProperty] private string licenseFilter = "";
    [ObservableProperty] private RepositoryKind repositoryKind;
    [ObservableProperty] private IReadOnlyList<SearchHistoryItem> searchHistory = [];
    [ObservableProperty] private IReadOnlyList<RepositorySummary> favorites = [];
    [ObservableProperty] private string libraryMessage = "收藏为本地保存快照，打开时重新获取真实详情。";
    public async Task InitializeLibraryAsync()
    {
        if (library is null) return;
        try { SearchHistory = await library.GetHistoryAsync(); Favorites = await library.GetFavoritesAsync(); }
        catch (Exception ex) { ErrorReporter.Report(ex, "加载搜索历史和收藏"); LibraryMessage = "本地历史或收藏暂不可用，请重试。"; }
    }
    [RelayCommand] private Task RefreshLibraryAsync() => InitializeLibraryAsync();
    [RelayCommand]
    private async Task SaveFavoriteAsync(RepositorySummary? repository)
    {
        if (library is null || repository is null) return;
        try { await library.SaveFavoriteAsync(repository); Favorites = await library.GetFavoritesAsync(); LibraryMessage = "已收藏；保存的是本次真实 API 返回的仓库快照。"; }
        catch (Exception ex) { ErrorReporter.Report(ex, "保存收藏"); LibraryMessage = "收藏保存失败，请检查数据库后重试。"; }
    }
    [RelayCommand]
    private async Task RemoveFavoriteAsync(RepositorySummary? repository)
    {
        if (library is null || repository is null) return;
        try { await library.RemoveFavoriteAsync(repository.Id); Favorites = await library.GetFavoritesAsync(); LibraryMessage = "已取消收藏。"; }
        catch (Exception ex) { ErrorReporter.Report(ex, "取消收藏"); LibraryMessage = "取消收藏失败，请重试。"; }
    }
    [RelayCommand]
    private async Task ClearHistoryAsync()
    {
        if (library is null) return;
        try { await library.ClearHistoryAsync(); SearchHistory = []; }
        catch (Exception ex) { ErrorReporter.Report(ex, "清空搜索历史"); LibraryMessage = "搜索历史清理失败。"; }
    }
    [RelayCommand]
    private async Task UseHistoryAsync(SearchHistoryItem? item)
    {
        if (item is null) return;
        ClearFilters(); Query = item.Query; SelectedSort = item.Sort;
        await SearchCommand.ExecuteAsync(null);
    }
    [RelayCommand]
    private void ClearFilters()
    {
        LanguageFilter = ""; MinimumStars = ""; MaximumStars = ""; UpdatedSince = null; LicenseFilter = ""; RepositoryKind = RepositoryKind.All;
    }
    [RelayCommand]
    private async Task RecentPopularAsync()
    {
        ClearFilters(); Query = "created:>=" + DateTime.UtcNow.AddDays(-7).ToString("yyyy-MM-dd");
        SelectedSort = RepositorySort.Stars;
        await SearchCommand.ExecuteAsync(null);
    }
    [ObservableProperty] private string query = "";
    [ObservableProperty] private RepositorySort selectedSort = RepositorySort.BestMatch;
    [ObservableProperty] private IReadOnlyList<RepositorySummary> results = [];
    [ObservableProperty] private int totalCount;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    private int page;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    private bool hasNextPage;
    private string committedQuery = "";
    private RepositorySort committedSort;

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SearchAsync(CancellationToken cancellationToken)
    {
        string querySnapshot;
        try
        {
            int? stars = null;
            if (!string.IsNullOrWhiteSpace(MinimumStars))
            {
                if (!int.TryParse(MinimumStars, out var value) || value < 0) throw new ArgumentException("最低 Star 数必须为非负整数。");
                stars = value;
            }
            int? maximum = null;
            if (!string.IsNullOrWhiteSpace(MaximumStars)) { if (!int.TryParse(MaximumStars, out var value) || value < 0) throw new ArgumentException("最高 Star 数必须为非负整数。"); maximum = value; }
            querySnapshot = SearchQueryBuilder.Build(Query, new(LanguageFilter, stars, UpdatedSince, LicenseFilter, RepositoryKind, maximum));
        }
        catch (ArgumentException ex) { Message = ex.Message; return; }
        await LoadPageAsync(querySnapshot, SelectedSort, 1, true, cancellationToken);
    }
    private bool CanGoNext() => !IsBusy && HasNextPage;
    private bool CanGoPrevious() => !IsBusy && Page > 1;
    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private Task NextPageAsync(CancellationToken cancellationToken) =>
        LoadPageAsync(committedQuery, committedSort, Page + 1, false, cancellationToken);
    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private Task PreviousPageAsync(CancellationToken cancellationToken) =>
        LoadPageAsync(committedQuery, committedSort, Page - 1, false, cancellationToken);
    protected override void OnRequestStateChanged()
    {
        NextPageCommand.NotifyCanExecuteChanged();
        PreviousPageCommand.NotifyCanExecuteChanged();
    }
    private async Task LoadPageAsync(string searchQuery, RepositorySort sort, int targetPage, bool reset, CancellationToken cancellationToken)
    {
        var request = BeginRequest(cancellationToken);
        if (reset) { Results = []; Page = 0; HasNextPage = false; TotalCount = 0; }
        Message = "正在搜索 GitHub…";
        try
        {
            var result = await github.SearchRepositoriesAsync(searchQuery, sort, targetPage, 20, request.Token);
            if (!IsCurrent(request)) return;
            request.Token.ThrowIfCancellationRequested();
            Results = result.Items;
            TotalCount = result.TotalCount;
            Page = result.Page;
            HasNextPage = result.HasNextPage;
            committedQuery = searchQuery;
            committedSort = sort;
            if (reset && library is not null)
            {
                try { await library.RememberAsync(searchQuery, sort, request.Token); SearchHistory = await library.GetHistoryAsync(request.Token); }
                catch (Exception ex) when (ex is not OperationCanceledException) { ErrorReporter.Report(ex, "保存搜索历史"); LibraryMessage = "搜索成功，但历史保存失败。"; }
                if (!IsCurrent(request)) return;
            }
            Message = Results.Count == 0 ? "没有找到匹配的项目，请调整关键词或筛选条件。"
                : $"“{searchQuery}”：共 {TotalCount:N0} 个结果 · 当前第 {Page} 页（每页 20 条，最多浏览前 1000 条）"
                  + (result.IncompleteResults ? " · GitHub 返回了不完整结果，可缩小搜索范围后重试。" : "");
        }
        catch (OperationCanceledException) when (request.Token.IsCancellationRequested)
        {
            if (IsCurrent(request)) Message = "搜索已取消。";
        }
        catch (Exception ex) { if (IsCurrent(request)) ReportFailure(ex, "GitHub 项目搜索"); }
        finally { EndRequest(request); }
    }
}
