using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Application.ViewModels;

public sealed partial class RepositoryExplorerViewModel(IGitHubClient api, ISafeMarkdownService markdown, IExternalLinkService links, IErrorReporter errors) : ObservableObject, IDisposable
{
    private string owner = "", name = "", url = "";
    private CancellationTokenSource context = new();
    private long generation;
    [ObservableProperty] private string reference = "";
    [ObservableProperty] private string currentPath = "";
    [ObservableProperty] private string fileText = "";
    [ObservableProperty] private IReadOnlyList<RepositoryContent> contents = [];
    [ObservableProperty] private IReadOnlyList<RepositoryReference> tags = [];
    [ObservableProperty] private IReadOnlyList<RepositoryReference> branches = [];
    [ObservableProperty] private IReadOnlyList<RepositoryLanguage> languages = [];
    [ObservableProperty] private IReadOnlyList<MarkdownBlock> readmeBlocks = [];
    [ObservableProperty] private string readmeMessage = "打开仓库后获取 README。";
    [ObservableProperty] private string contentsMessage = "";
    [ObservableProperty] private string tagsMessage = "";
    [ObservableProperty] private string branchesMessage = "";
    [ObservableProperty] private string languagesMessage = "";
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private int tagPage = 1;
    [ObservableProperty] private int branchPage = 1;
    [ObservableProperty] private bool hasNextTags;
    [ObservableProperty] private bool hasNextBranches;

    public void Reset()
    {
        context.Cancel(); ++generation; owner = name = url = "";
        Contents = []; Tags = []; Branches = []; Languages = []; ReadmeBlocks = []; FileText = ""; CurrentPath = "";
        ReadmeMessage = "等待仓库详情…"; ContentsMessage = TagsMessage = BranchesMessage = LanguagesMessage = ""; IsBusy = false;
    }
    public async Task OpenAsync(RepositoryDetails repository)
    {
        owner = repository.Repository.Owner; name = repository.Repository.Name; url = repository.Repository.HtmlUrl; Reference = repository.DefaultBranch;
        await ReloadAsync();
    }
    [RelayCommand] private async Task RefreshAsync() { api.ClearCache(); await ReloadAsync(); }
    [RelayCommand]
    private async Task ReloadAsync()
    {
        if (owner.Length == 0) return;
        context.Cancel(); context.Dispose(); context = new CancellationTokenSource();
        var version = ++generation; var token = context.Token; var reference = Reference;
        IsBusy = true; CurrentPath = ""; FileText = ""; Contents = []; Tags = []; Branches = []; Languages = []; ReadmeBlocks = [];
        TagPage = BranchPage = 1; HasNextBranches = HasNextTags = false;
        try
        {
            await Task.WhenAll(ReadmeAsync(version, reference, token), ContentsAsync("", version, reference, token),
            TagsAsync(1, version, token), BranchesAsync(1, version, token), LanguagesAsync(version, token));
        }
        finally { if (version == generation) IsBusy = false; }
    }
    [RelayCommand] private void Cancel() => context.Cancel();
    [RelayCommand]
    private async Task OpenLinkAsync(string? link)
    {
        if (link is null) return;
        try { await links.OpenAsync(link); }
        catch (Exception ex) { errors.Report(ex, "打开 README 链接"); ReadmeMessage = "无法打开外部链接。"; }
    }
    [RelayCommand] private async Task SelectReferenceAsync(RepositoryReference? item) { if (item is not null) { Reference = item.Name; await ReloadAsync(); } }
    [RelayCommand]
    private async Task OpenContentAsync(RepositoryContent? item)
    {
        if (item is null || IsBusy) return;
        IsBusy = true; var version = generation;
        try { await ContentsAsync(item.Path, version, Reference, context.Token); }
        finally { if (version == generation) IsBusy = false; }
    }
    [RelayCommand]
    private async Task ParentDirectoryAsync()
    {
        if (IsBusy) return;
        var path = CurrentPath.Contains('/') ? CurrentPath[..CurrentPath.LastIndexOf('/')] : "";
        IsBusy = true; var version = generation;
        try { await ContentsAsync(path, version, Reference, context.Token); }
        finally { if (version == generation) IsBusy = false; }
    }
    [RelayCommand] private Task NextTagsAsync() => HasNextTags ? PageTagsAsync(TagPage + 1) : Task.CompletedTask;
    [RelayCommand] private Task PreviousTagsAsync() => TagPage > 1 ? PageTagsAsync(TagPage - 1) : Task.CompletedTask;
    [RelayCommand] private Task NextBranchesAsync() => HasNextBranches ? PageBranchesAsync(BranchPage + 1) : Task.CompletedTask;
    [RelayCommand] private Task PreviousBranchesAsync() => BranchPage > 1 ? PageBranchesAsync(BranchPage - 1) : Task.CompletedTask;
    private async Task PageTagsAsync(int page)
    {
        if (IsBusy) return; IsBusy = true; var version = generation;
        try { await TagsAsync(page, version, context.Token); } finally { if (version == generation) IsBusy = false; }
    }
    private async Task PageBranchesAsync(int page)
    {
        if (IsBusy) return; IsBusy = true; var version = generation;
        try { await BranchesAsync(page, version, context.Token); } finally { if (version == generation) IsBusy = false; }
    }
    private string Failure(Exception ex)
    {
        if (ex is OperationCanceledException && context.IsCancellationRequested) return "请求已取消，可点击刷新重试。";
        errors.Report(ex, "仓库附加信息");
        return ex switch { GitHubApiException apiError => apiError.Message, HttpRequestException => "网络断开，请检查网络后刷新重试。", TimeoutException => "请求超时，请重试。", _ => "加载失败，请点击刷新重试。" };
    }
    private async Task ReadmeAsync(long version, string reference, CancellationToken token)
    {
        ReadmeMessage = "正在获取并安全解析 README…";
        try
        {
            var result = await api.GetReadmeAsync(owner, name, reference, token);
            var blocks = await markdown.ParseAsync(result.Markdown, url, reference, result.Path, token);
            if (version != generation) return;
            token.ThrowIfCancellationRequested(); ReadmeBlocks = blocks; ReadmeMessage = "原生 Markdown · HTML/脚本不执行 · 图片不自动加载 · 外链需确认";
        }
        catch (Exception ex) { if (version == generation) ReadmeMessage = Failure(ex); }
    }
    private async Task ContentsAsync(string path, long version, string reference, CancellationToken token)
    {
        ContentsMessage = "正在读取目录或文件…";
        try
        {
            var result = await api.GetContentsAsync(owner, name, path, reference, token);
            if (version != generation) return;
            token.ThrowIfCancellationRequested();
            CurrentPath = path; Contents = result.IsDirectory ? result.Items : []; FileText = result.Text ?? "";
            ContentsMessage = result.IsDirectory ? result.Items.Count == 0 ? "目录为空。" : $"{result.Items.Count} 项；GitHub Contents 接口每个目录最多返回 1000 项。"
                : "UTF-8 文本预览（最大 100 KiB，不执行文件内容）";
        }
        catch (Exception ex) { if (version == generation) ContentsMessage = Failure(ex); }
    }
    private async Task TagsAsync(int page, long version, CancellationToken token)
    {
        TagsMessage = "正在读取 Tags…";
        try { var result = await api.GetTagsAsync(owner, name, page, 20, token); if (version != generation) return; token.ThrowIfCancellationRequested(); Tags = result.Items; TagPage = result.Page; HasNextTags = result.HasNextPage; TagsMessage = Tags.Count == 0 ? "暂无 Tag。" : $"Tags 第 {TagPage} 页"; }
        catch (Exception ex) { if (version == generation) TagsMessage = Failure(ex); }
    }
    private async Task BranchesAsync(int page, long version, CancellationToken token)
    {
        BranchesMessage = "正在读取 Branches…";
        try { var result = await api.GetBranchesAsync(owner, name, page, 20, token); if (version != generation) return; token.ThrowIfCancellationRequested(); Branches = result.Items; BranchPage = result.Page; HasNextBranches = result.HasNextPage; BranchesMessage = Branches.Count == 0 ? "暂无分支。" : $"Branches 第 {BranchPage} 页"; }
        catch (Exception ex) { if (version == generation) BranchesMessage = Failure(ex); }
    }
    private async Task LanguagesAsync(long version, CancellationToken token)
    {
        LanguagesMessage = "正在读取语言统计…";
        try { var result = await api.GetLanguagesAsync(owner, name, token); if (version != generation) return; token.ThrowIfCancellationRequested(); Languages = result; LanguagesMessage = result.Count == 0 ? "暂无语言统计。" : "Languages：GitHub 返回的源码字节数"; }
        catch (Exception ex) { if (version == generation) LanguagesMessage = Failure(ex); }
    }
    public void Dispose() { context.Cancel(); context.Dispose(); GC.SuppressFinalize(this); }
}
