using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Navigation;

namespace GitHubHub.Application.ViewModels;

public sealed partial class ShellViewModel : ObservableObject
{
    private readonly INavigationService navigation;
    private readonly IDatabaseInitializer database;
    private readonly IErrorReporter errors;
    public DiscoveryViewModel Discovery { get; }
    public RepositoryBrowserViewModel Browser { get; }
    public DownloadQueueViewModel Downloads { get; }
    public InstallationViewModel? Installations { get; }
    public LocalLibraryViewModel? Library { get; }
    public UpdateCenterViewModel? Updates { get; }
    public EnvironmentViewModel? Environment { get; }
    public CollectionCenterViewModel? Collections { get; }
    public ApiSettingsViewModel? Api { get; }
    public IReadOnlyList<PageDefinition> Pages => navigation.Pages;
    public PageDefinition Current => navigation.Current;
    public PageDefinition SelectedPage { get => navigation.Current; set { if (value is not null) navigation.Navigate(value.Id); } }
    public object CurrentContent => Current.Id switch { "environment" => (object?)Environment ?? this, "collections" => (object?)Collections ?? this, "discover" => Discovery, "browser" => Browser, "downloads" => Downloads, "settings" => (object?)Api ?? this, "install" => (object?)Installations ?? this, "library" => (object?)Library ?? this, "updates" => (object?)Updates ?? this, _ => this };
    [ObservableProperty] private string status = "正在初始化数据库…";
    [ObservableProperty] private string databaseDetail = "等待初始化";
    [ObservableProperty] private bool isReady;

    public ShellViewModel(INavigationService navigation, IDatabaseInitializer database, IErrorReporter errors,
        DiscoveryViewModel discovery, RepositoryBrowserViewModel browser, DownloadQueueViewModel downloads, ApiSettingsViewModel? api = null, InstallationViewModel? installations = null, LocalLibraryViewModel? library = null, UpdateCenterViewModel? updates = null, CollectionCenterViewModel? collections = null, EnvironmentViewModel? environment = null)
    {
        this.navigation = navigation;
        this.database = database;
        this.errors = errors;
        Discovery = discovery;
        Browser = browser;
        Downloads = downloads;
        Environment=environment; Collections=collections; Api = api; Installations=installations; Library=library; Updates=updates;
        navigation.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(Current));
            OnPropertyChanged(nameof(SelectedPage));
            OnPropertyChanged(nameof(CurrentContent));
            if(Current.Id=="environment"&&Environment is not null)_=Environment.RefreshProjectsCommand.ExecuteAsync(null);
            if(Current.Id=="collections"&&Collections is not null)_=Collections.RefreshCommand.ExecuteAsync(null);
            if(Current.Id=="updates"&&Updates is not null)_=Updates.RefreshCommand.ExecuteAsync(null);
            if(Current.Id=="library"&&Library is not null)_=Library.RefreshCommand.ExecuteAsync(null);
            if(Current.Id=="install"&&Installations is not null)_=Installations.RefreshCommand.ExecuteAsync(null);
        };
    }
    [RelayCommand]
    private void Navigate(string? id) { if (id is not null) navigation.Navigate(id); }
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SearchAsync()
    {
        navigation.Navigate("discover");
        await Discovery.SearchCommand.ExecuteAsync(null);
    }
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task OpenRepositoryAsync(RepositorySummary? repository)
    {
        if (repository is null) return;
        navigation.Navigate("browser");
        await Browser.OpenRepositoryAsync(repository);
    }
    [RelayCommand]
    private async Task QueueSelectedAssetsAsync()
    {
        var assets = Browser.Releases.SelectMany(x => x.Assets).Where(x => x.IsSelected).Select(x => x.Asset).ToArray();
        var count = await Downloads.EnqueueAssetsAsync(assets);
        Status = Downloads.Message;
        if (count > 0)
        {
            foreach (var asset in Browser.Releases.SelectMany(x => x.Assets)) asset.IsSelected = false;
            navigation.Navigate("downloads");
        }
    }
    [RelayCommand]
    private async Task InitializeAsync()
    {
        IsReady = false;
        try
        {
            var result = await database.InitializeAsync();
            DatabaseDetail = $"SQLite · {result.AppliedMigrations} 个迁移已应用 · {result.RepositoryCount} 个本地仓库记录\n{result.Path}";
            IsReady = true;
            await Downloads.InitializeAsync();
            if(Installations is not null)await Installations.InitializeAsync();
            if(Library is not null)await Library.RefreshAsync();
            await Discovery.InitializeLibraryAsync();
            if (Api is not null) await Api.InitializeAsync();
            Status = Downloads.IsReady ? "就绪 · 实时 GitHub API · 下载队列已就绪" : Downloads.Message;
        }
        catch (Exception ex)
        {
            errors.Report(ex, "数据库初始化");
            Status = "初始化失败，请查看日志后重试";
            DatabaseDetail = "数据库未就绪";
        }
    }
}
