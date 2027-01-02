using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Projects;
using GitHubHub.Core.Entities;
using System.Text.Json;

namespace GitHubHub.Application.ViewModels;

public sealed partial class StoreViewModel
{
    private sealed record Settings(string Category,string[] Pins,bool AutoCheck,bool? Personal=null,Dictionary<string,string>? Ignored=null);
    private string preferred="全部";
    private readonly HashSet<string> pins=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,string> latest=new(StringComparer.OrdinalIgnoreCase);
    private string? SettingsPath=>paths is null ? null : Path.Combine(paths.DataDirectory,"store-preferences.json");
    public string PinLabel=>Selected!=null && pins.Contains(Selected.Repo)?"取消置顶":"置顶首页";
    public string Preference=>preferred=="全部"?"默认排序":"优先 · "+preferred;
    [ObservableProperty] private bool autoCheck;
    [ObservableProperty] private string updateNotice="检查更新";
    [ObservableProperty] private string checkStatus="";
    private bool loading;
    internal void LoadPreferences()
    {
        if(SettingsPath is not {} path || !File.Exists(path))return;
        loading=true;
        try
        {
            var data=JsonSerializer.Deserialize<Settings>(File.ReadAllText(path));
            if(data?.Pins is null)return;
            preferred=Categories.Contains(data.Category)?data.Category:"全部";
            pins.UnionWith(Featured.Where(x=>data.Pins.Contains(x.Repo)).Select(x=>x.Repo));
            AutoCheck=data.AutoCheck;
            Personal=data.Personal??true;
            if(data.Ignored!=null)foreach(var pair in data.Ignored)ignored[pair.Key]=pair.Value;
            OnPropertyChanged(nameof(Preference));
            Filter();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException)
        { Message="首页偏好无法读取，已使用默认设置。"; }
        finally { loading=false; }
    }
    private void SavePreferences()
    {
        if(loading || SettingsPath is not {} path)return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path+".tmp",JsonSerializer.Serialize(new Settings(preferred,pins.ToArray(),AutoCheck,Personal,ignored)));
            File.Move(path+".tmp",path,true);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {Message="偏好仅在本次运行中生效，无法写入数据目录。";}
    }
    partial void OnAutoCheckChanged(bool value)=>SavePreferences();
    [RelayCommand]
    private void PreferCategory()
    {
        preferred=Category;
        OnPropertyChanged(nameof(Preference));
        Reset();
        SavePreferences();
    }
    [RelayCommand]
    private void TogglePin()
    {
        if(Selected is not {} item)return;
        if(!Featured.Any(e=>e.Repo.Equals(item.Repo,StringComparison.OrdinalIgnoreCase)))
        {Message="榜单中的非精选仓库请使用收藏。";return;}
        if(!pins.Add(item.Repo))pins.Remove(item.Repo);
        OnPropertyChanged(nameof(PinLabel));
        if(BrowsingCatalog)
        {
            Entries=Entries.OrderByDescending(x=>pins.Contains(x.Repo)).ThenByDescending(x=>x.Category==preferred).ToArray();
            picks=Banners(Entries);pickIndex=0;
            OnPropertyChanged(nameof(Hero));OnPropertyChanged(nameof(SlideLabel));
        }
        SavePreferences();
    }
    private StoreEntry ApplyVersion(StoreEntry item) =>
        item.InstalledVersion is {} version && latest.TryGetValue(item.Repo,out var tag) &&
        ReleaseVersionComparer.Compare(tag,version)==ReleaseVersionOrder.Newer && ignored.GetValueOrDefault(item.Repo)!=tag ?
            item with {AvailableVersion=tag} : item with {AvailableVersion=null};
    private void RefreshNotice()
    {
        var count=catalog.Count(x=>x.AvailableVersion!=null);
        UpdateNotice=count==0?"检查更新":$"{count} 款可更新";
    }
    private async Task<StoreEntry[]> ScanAsync(CancellationToken token)
    {
            var known = await installed!.ReadAsync(token);
            var projects = library is null ? [] : await library.ListAsync(new ProjectFilter(),token);
            token.ThrowIfCancellationRequested();
            return catalog.Select(source=>
            {
                var e=source with {InstalledVersion=null,AvailableVersion=null,SystemManaged=false};
                var project=projects.FirstOrDefault(x=>x.Exists &&
                    x.Project.Kind is LocalProjectKind.Installed or LocalProjectKind.Portable &&
                    e.Repo.Equals(x.Project.RepositoryFullName,StringComparison.OrdinalIgnoreCase));
                var version=project?.Project.LocalVersion;
                if(project is null && !known.TryGetValue(e.Name,out version))return e;
                return ApplyVersion(e with {SystemManaged=project is null,InstalledVersion=string.IsNullOrWhiteSpace(version)?"未知":version});
            }).ToArray();
    }
    [RelayCommand(IncludeCancelCommand=true)]
    private async Task CheckUpdatesAsync(CancellationToken token)
    {
        if(installed==null)return;
        CheckStatus="扫描已安装软件…";
        try
        {
            var items=(await ScanAsync(token)).Where(x=>x.InstalledVersion is not (null or "未知" or "多版本")).ToArray();
            releases.Clear();
            var checkedCount=0;
            var limited=false;
            foreach(var item in items)
            {
                token.ThrowIfCancellationRequested();
                CheckStatus=$"检查 {item.Name} · 已核对 {checkedCount}/{items.Length}";
                try
                {
                    ReleaseInfo? release=null;
                    if(!limited)
                    {
                        try {release=await github.GetLatestReleaseAsync(item.Owner,item.Slug,token);}
                        catch(GitHubApiException ex) when(ex.Kind==GitHubErrorKind.RateLimited){limited=true;}
                    }
                    if(limited && web!=null)release=await web.ReadAsync(item.Repo,token);
                    if(release is null || release.IsDraft || release.IsPrerelease)continue;
                    latest[item.Repo]=release.TagName;
                    releases[item.Repo]=release;
                    checkedCount++;
                }
                catch(Exception ex) when(ex is GitHubApiException or HttpRequestException or IOException or InvalidDataException){ }
            }
            token.ThrowIfCancellationRequested();
            catalog=(await ScanAsync(token)).Select(ApplyVersion).ToArray();
            RefreshNotice();
            if(!DetailOpen && !IsBusy && (BrowsingCatalog || InstalledOnly))Filter();
            CheckStatus=$"已核对 {checkedCount}/{items.Length} 款 · {DateTime.Now:HH:mm} · 软件管理查看";
        }
        catch(OperationCanceledException){CheckStatus="检查已停止";}
        catch(Exception ex){ErrorReporter.Report(ex,"商店更新提醒");CheckStatus="检查失败，请重试";}
    }
}
