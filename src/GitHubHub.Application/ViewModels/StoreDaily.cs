using System.Text.Json;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Catalog;
using GitHubHub.Core.Distribution;
using GitHubHub.Core.Entities;

namespace GitHubHub.Application.ViewModels;

public sealed partial class StoreViewModel
{
    private static readonly HttpClient FeedClient=new(new HttpClientHandler{AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(24),MaxResponseContentBufferSize=1024*1024};
    private const string FeedUrl="https://raw.githubusercontent.com/George01230123/github-hub/catalog-data/windows.json";
    private readonly Dictionary<string,string> ignored=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,ReleaseInfo> releases=new(StringComparer.OrdinalIgnoreCase);
    private DateOnly dataDate;
    private DateTime nextSync;
    private bool HasInterests;
    [ObservableProperty] private bool personal=true;
    [ObservableProperty] private string feedStatus="内置目录";
    partial void OnPersonalChanged(bool value)
    {
        if(loading)return;
        SavePreferences();Reset();
    }
    private static bool Author(string repo)=>repo.StartsWith("George01230123/",StringComparison.OrdinalIgnoreCase);
    private IEnumerable<StoreEntry> AuthorProjects()
    {
        foreach(var app in catalog.Where(x=>Author(x.Repo)))yield return app;
        foreach(var (slug,name,description) in new[]{
            ("QiduReader-Android","栖读 · Android","手机小说阅读器，提供 Full 与 Lite 两个版本"),
            ("novel-downloader","小说下载器","搜索、下载并迁移本地书架"),
            ("JMComic-Portable","JMComic Portable","便携漫画下载和阅读工具"),
            ("NetDoctor","NetDoctor","Windows 网络诊断与系统优化"),
            ("CursorStudio","CursorStudio","使用自己的图片制作鼠标指针"),
            ("my-first-project","my-first-project","作者首个公开仓库")})
            yield return new(name,"George01230123/"+slug,"作者项目",description,"#8FE4AB");
    }
    private StoreEntry[] PersonalOrder(StoreEntry[] entries)
    {
        var signals=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(Personal)
        {
            foreach(var favorite in discovery.Favorites)signals[favorite.FullName]=2;
            foreach(var task in downloads.Tasks.Select(t=>t.Item).Where(t=>t.Status==DownloadStatus.Completed))
            {
                if(!Uri.TryCreate(task.SourceUrl,UriKind.Absolute,out var url)||url.Host!="github.com")continue;
                var parts=url.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries);
                if(parts.Length>=3)signals[parts[0]+"/"+parts[1]]=3;
            }
        }
        var weights=new Dictionary<string,int>();
        foreach(var entry in catalog.Where(x=>!Author(x.Repo)))
        {
            if(!signals.TryGetValue(entry.Repo,out var weight))continue;
            weights[entry.Category]=weights.GetValueOrDefault(entry.Category)+weight;
            seen.Add(entry.Repo);
        }
        HasInterests=weights.Count>0;
        return entries.OrderByDescending(x=>pins.Contains(x.Repo)).ThenByDescending(x=>x.Category==preferred)
            .ThenByDescending(x=>seen.Contains(x.Repo)||x.InstalledVersion!=null?0:weights.GetValueOrDefault(x.Category))
            .ThenByDescending(x=>HasInterests&&x.Added.Length>0).ToArray();
    }
    private static (DateOnly Date,StoreEntry[] Items) ParseFeed(string json)
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        var date=DateOnly.ParseExact(root.GetProperty("date").GetString()!,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        if(root.GetProperty("schema").GetInt32()!=1||date>DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)))throw new InvalidDataException();
        var rows=new Dictionary<string,StoreEntry>(StringComparer.OrdinalIgnoreCase);
        foreach(var prop in root.GetProperty("rows").EnumerateObject())
        {
            var r=prop.Value;
            var app=r.GetProperty("app").Deserialize<string[]>()!;
            if(app is not {Length:5}||app.Any(string.IsNullOrWhiteSpace)||app[1]!=prop.Name||Author(app[1])||
                !Regex.IsMatch(app[1],@"^[a-zA-Z0-9-]+/[a-zA-Z0-9_.-]+\z")||app[1].EndsWith("/..")||app[1].EndsWith("/.")||
                !Regex.IsMatch(app[4],@"^#[0-9a-fA-F]{6}\z")||app[0].Length>100||app[3].Length>500)throw new InvalidDataException();
            var seed=PublicApps.FirstOrDefault(e=>string.Equals(e.Repo,prop.Name,StringComparison.OrdinalIgnoreCase));
            var item=seed??new StoreEntry(app[0],app[1],app[2],app[3],app[4]);
            rows.Add(prop.Name,item with { Stars=r.GetProperty("stars").GetInt64(),Downloads=r.GetProperty("downloads").GetInt64(),
                Pushed=r.GetProperty("pushed").GetString()??"",Published=r.GetProperty("published").GetString()??"",
                Added=r.GetProperty("added").GetString()??"",Tag=r.GetProperty("tag").GetString()??"" });
        }
        if(rows.Count>220||PublicApps.Count(x=>rows.ContainsKey(x.Repo))<85)throw new InvalidDataException();
        return (date,Featured.Select(x=>rows.GetValueOrDefault(x.Repo,x)).Concat(rows.Values.Where(x=>x.Added.Length!=0&&!PublicApps.Any(y=>y.Repo.Equals(x.Repo,StringComparison.OrdinalIgnoreCase)))).ToArray());
    }
    private void ApplyFeed((DateOnly Date,StoreEntry[] Items) data)
    {
        var existing=catalog.ToDictionary(x=>x.Repo,StringComparer.OrdinalIgnoreCase);
        catalog=data.Items.Select(x=>existing.TryGetValue(x.Repo,out var old)?
            x with{InstalledVersion=old.InstalledVersion,SystemManaged=old.SystemManaged,AvailableVersion=old.AvailableVersion}:x).ToArray();
        dataDate=data.Date;
        FeedStatus=$"{dataDate:yyyy-MM-dd} · {catalog.Count(x=>!Author(x.Repo))} 款";
        if(!DetailOpen&&!IsBusy&&!InstalledOnly){
            if(BrowsingCatalog||Query.Length>0)Filter();
            else if(Heading is "高星榜" or "下载榜" or "新发布" or "新上架" or "近期活跃")RankCommand.Execute(Heading);
        }
    }
    private string? FeedPath=>paths is null?null:Path.Combine(paths.DataDirectory,"windows-catalog.json");
    public async Task DailyAsync()
    {
        if(FeedPath is not {} path||SyncFeedCommand.IsRunning||DateTime.UtcNow<nextSync)return;
        if(dataDate==default&&File.Exists(path))
        {
            try{
                if(new FileInfo(path).Length>1048576)throw new InvalidDataException();
                ApplyFeed(ParseFeed(await File.ReadAllTextAsync(path)));
                nextSync=File.GetLastWriteTimeUtc(path).AddDays(1);
            }catch(Exception){FeedStatus="缓存不可用 · 内置目录";}
        }
        if(DateTime.UtcNow>=nextSync)await SyncFeedCommand.ExecuteAsync(null);
    }
    [RelayCommand]
    private async Task SyncFeedAsync()
    {
        if(FeedPath is not {} path)return;
        FeedStatus="正在同步…";
        try{
            var json=await FeedClient.GetStringAsync(FeedUrl);
            var data=ParseFeed(json);
            if(data.Date<dataDate)throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path+".tmp",json);
            File.Move(path+".tmp",path,true);
            nextSync=DateTime.UtcNow.AddDays(1);ApplyFeed(data);
        }catch(Exception ex){
            nextSync=DateTime.UtcNow.AddHours(1);
            FeedStatus=dataDate==default?"离线 · 内置目录":$"离线 · {dataDate:yyyy-MM-dd}";
            ErrorReporter.Report(ex,"每日目录");
        }
    }
    public string IgnoreLabel=>Selected is {AvailableVersion:null} e&&ignored.ContainsKey(e.Repo)?"恢复提醒":"忽略此版本";
    public bool CanIgnore=>Selected is {} e&&(e.AvailableVersion!=null||ignored.ContainsKey(e.Repo));
    [RelayCommand]
    private void ToggleIgnore()
    {
        if(Selected is not {} x)return;
        if(x.AvailableVersion is {} tag)ignored[x.Repo]=tag;else ignored.Remove(x.Repo);
        SavePreferences();
        catalog=catalog.Select(ApplyVersion).ToArray();
        RefreshNotice();Filter();
    }
    public IReadOnlyList<(StoreEntry App,ReleaseAssetInfo Asset)> BatchChoices()
    {
        var choices=new List<(StoreEntry,ReleaseAssetInfo)>();
        foreach(var app in catalog.Where(x=>x.AvailableVersion!=null))
        {
            if(!releases.TryGetValue(app.Repo,out var release)||release.TagName!=app.AvailableVersion)continue;
            var matches=release.Assets.Where(x=>(x.Size>0||x.PublicPage)&&
                x.DownloadUrl.StartsWith($"https://github.com/{app.Repo}/releases/download/",StringComparison.OrdinalIgnoreCase)&&
                PackageAdvisor.Assess(x.Name,DeviceProfile.Current) is { Compatibility:Compatibility.Match,Type:PackageType.Exe or PackageType.Msi }).ToArray();
            if(matches is [var asset]&&asset.Digest is { Length:71 } digest&&digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)
                &&digest[7..].All(Uri.IsHexDigit))choices.Add((app,asset));
        }
        return choices;
    }
    public async Task DownloadBatchAsync(IReadOnlyCollection<ReleaseAssetInfo> selected)
    {
        var assets=BatchChoices().Where(x=>selected.Contains(x.Asset)).Select(x=>x.Asset).DistinctBy(x=>x.DownloadUrl).ToArray();
        if(assets.Length==0)return;
        if(await downloads.EnqueueAssetsAsync(assets)>0)navigation.Navigate("downloads");
        else Message=downloads.Message;
    }
}
