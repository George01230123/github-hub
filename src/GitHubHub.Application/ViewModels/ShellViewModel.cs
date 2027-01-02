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
    public StoreViewModel? Store { get; }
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
    public object CurrentContent => Current.Id switch { "store" => (object?)Store ?? this, "environment" => (object?)Environment ?? this, "collections" => (object?)Collections ?? this, "discover" => Discovery, "browser" => Browser, "downloads" => Downloads, "settings" => (object?)Api ?? this, "install" => (object?)Installations ?? this, "library" => (object?)Library ?? this, "updates" => (object?)Updates ?? this, _ => this };
    [ObservableProperty] private string status = "正在初始化数据库…";
    [ObservableProperty] private string databaseDetail = "等待初始化";
    [ObservableProperty] private bool isReady;

    public ShellViewModel(INavigationService navigation, IDatabaseInitializer database, IErrorReporter errors,
        DiscoveryViewModel discovery, RepositoryBrowserViewModel browser, DownloadQueueViewModel downloads, ApiSettingsViewModel? api = null, InstallationViewModel? installations = null, LocalLibraryViewModel? library = null, UpdateCenterViewModel? updates = null, CollectionCenterViewModel? collections = null, EnvironmentViewModel? environment = null, StoreViewModel? store = null)
    {
        this.navigation = navigation;
        this.database = database;
        this.errors = errors;
        Store = store;
        Store?.LoadPreferences();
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
            if(Current.Id=="install"&&Installations is not null&&!openingReview)_=Installations.RefreshCommand.ExecuteAsync(null);
        };
    }
    // A user-initiated install is scoped to this queue visit. No intent survives a restart.
    [RelayCommand]
    private async Task DownloadAndInstallAsync()
    {
        if(Store?.Choice is not {} choice || !Store.CanInstallChoice || Installations==null ||
           Store.DownloadCommand.IsRunning || Installations.IsBusy)return;
        if(!Path.IsPathFullyQualified(Downloads.DownloadDirectory)){Store.Message="请填写完整下载路径。";return;}
        string directory;
        try {directory=Path.GetFullPath(Downloads.DownloadDirectory);}
        catch(Exception ex) when(ex is ArgumentException or IOException or NotSupportedException)
        {Store.Message="下载路径无效。";return;}
        await Store.DownloadCommand.ExecuteAsync(null);
        while(Current.Id=="downloads")
        {
            var task=Downloads.StoreTask;
            if(task==null || task.Item.SourceUrl!=choice.Asset.DownloadUrl ||
               !string.Equals(Path.GetDirectoryName(task.Item.TargetPath),Path.TrimEndingDirectorySeparator(directory),StringComparison.OrdinalIgnoreCase))return;
            if(task.CanReview)
            {
                if(!string.Equals(choice.Asset.Digest,"sha256:"+task.Item.Sha256,StringComparison.OrdinalIgnoreCase))
                { Downloads.Message="摘要不一致，已停止自动安装流程。";return; }
                await ReviewDownloadAsync(task);
                if(Current.Id=="install" && Installations.SelectedCandidate?.TaskId==task.Item.Id &&
                   Installations.Package is {CanExecute:true} package &&
                   string.Equals(package.Sha256,task.Item.Sha256,StringComparison.OrdinalIgnoreCase) &&
                   Installations.InstallCommand.CanExecute(null))
                    await Installations.InstallCommand.ExecuteAsync(null);
                return;
            }
            if(!task.CanPause)return;
            await Task.Delay(350);
        }
    }
    private bool openingReview;
    [RelayCommand]
    private async Task ReviewDownloadAsync(DownloadItemViewModel? task)
    {
        if (task is not { CanReview:true } || Installations is null || Installations.IsBusy) return;
        var id=task.Item.Id;
        openingReview=true;
        try { navigation.Navigate("install"); }
        finally { openingReview=false; }
        await Installations.RefreshCommand.ExecuteAsync(null);
        if(Current.Id!="install" || Installations.IsBusy)return;
        Installations.SelectedCandidate=Installations.Candidates.FirstOrDefault(c=>c.TaskId==id);
        if(Installations.SelectedCandidate is null)
        {
            Installations.Message="未找到已完成的下载，请刷新后重试。";
            return;
        }
        await Installations.InspectCommand.ExecuteAsync(null);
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
            if(Store!=null)_=Store.DailyAsync();
            if (Api is not null) await Api.InitializeAsync();
            if(Store is { AutoCheck:true })_=Store.CheckUpdatesCommand.ExecuteAsync(null);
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
