using GitHubHub.Application.Projects;
using GitHubHub.Core.Entities;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Navigation;
using GitHubHub.Core.Distribution;

namespace GitHubHub.Application.ViewModels;

public sealed record StoreEntry(string Name,string Repo,string Category,string Description,string Accent)
{
    public StoreMedia? Media => StoreMedia.Find(Repo);
    public long Stars {get;init;}=-1;
    public long Downloads {get;init;}=-1;
    public string Published {get;init;}="";
    public string Pushed {get;init;}="";
    public string Added {get;init;}="";
    public string Tag {get;init;}="";
    public string Metrics=>Stars<0?"":$"★ {Compact(Stars)}    ↓ {Compact(Downloads)}    {Tag}";
    private static string Compact(long n)=>n>=1000000?$"{n/1000000d:0.#}M":n>=1000?$"{n/1000d:0.#}k":n.ToString();
    public string? InstalledVersion { get; init; }
    public bool SystemManaged { get; init; }
    public string AcquireLabel => InstalledVersion is null ? "获取正式版" : "检查更新";
    public string? AvailableVersion { get; init; }
    public string UpdateLabel=>AvailableVersion is null?"":"可更新至 "+AvailableVersion;
    public string Badge => AvailableVersion is not null ? "可更新" : InstalledVersion is null ? Category : "已安装";
    public string InstallLabel => InstalledVersion is null ? "" : $"本机版本  {InstalledVersion}";
    public string ReleaseUrl => $"https://github.com/{Repo}/releases";
    public string Rank { get; init; } = "";
    public string DisplayName => Rank+Name;
    public string Initial => Name == "GitHub Hub" ? "◈" : Name[..1].ToUpperInvariant();
    public string Owner => Repo.Split('/')[0];
    public string Slug => Repo.Split('/')[1];
}
public sealed record StorePackage(ReleaseAssetInfo Asset,PackageAssessment Assessment)
{
    public bool Matches => Assessment.Compatibility==Compatibility.Match;
    public string Label => Asset.Size == 0 ? Asset.Name : $"{Asset.Name}   ·   {Asset.Size/1048576d:N1} MB";
    public string Detail => $"{Assessment.Reason} · {(Asset.Digest?.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)==true?"提供 SHA-256":"无发布摘要")}";
}

public sealed partial class StoreViewModel(IGitHubClient github,IErrorReporter errors,
    RepositoryBrowserViewModel browser,DownloadQueueViewModel downloads,INavigationService navigation,
    DiscoveryViewModel discovery, IExternalLinkService? links = null,
    IPublicReleaseReader? web = null, IInstalledCatalog? installed = null, IProjectLibrary? library = null, IAppPaths? paths = null) : RequestViewModel(errors)
{
    private static readonly StoreEntry[] Featured = [
        new("PowerToys","microsoft/PowerToys","效率","窗口分区、快捷启动、批量重命名","#94C5FF"),
        new("LocalSend","localsend/localsend","效率","局域网文件传输与跨设备分享","#62D6C1"),
        new("Windows Terminal","microsoft/terminal","开发","多标签终端、命令行与 PowerShell","#9BC5FF"),
        new("ScreenToGif","NickeManarin/ScreenToGif","影音","录屏、GIF 动图编辑和导出","#C1ABFF"),
        new("KeePassXC","keepassxreboot/keepassxc","效率","密码管理、加密数据库与自动填充","#80DFBD"),
        new("BleachBit","bleachbit/bleachbit","系统工具","磁盘清理、缓存和临时文件预览","#92C9FF"),
        new("ShareX","ShareX/ShareX","效率","屏幕截图、录屏和图片分享","#66E1C0"),
        new("SumatraPDF","sumatrapdfreader/sumatrapdf","阅读","轻量 PDF 和电子书阅读器","#FFD38A"),
        new("OBS Studio","obsproject/obs-studio","影音","视频录制与直播推流","#C0ADFF"),
        new("Files","files-community/Files","系统工具","多标签文件管理器与资源管理器","#8FCEFF"),
        new("Notepad++","notepad-plus-plus/notepad-plus-plus","开发","文本编辑器、代码高亮和插件","#8FE4AB"),
        new("OpenRA","OpenRA/OpenRA","游戏","经典即时战略游戏引擎","#FFA69C"),
        new("Koodo Reader","koodo-reader/koodo-reader","阅读","电子书管理、阅读与同步","#FFD38A"),
        new("Flow Launcher","Flow-Launcher/Flow.Launcher","效率","键盘启动器与文件搜索","#66E1C0"),
        new("Ventoy","ventoy/Ventoy","系统工具","多系统启动盘与 ISO 镜像工具","#8FCEFF"),
        new("UniGetUI","Devolutions/UniGetUI","系统工具","图形化软件包管理与更新","#8FCEFF"),
        new("Git Extensions","gitextensions/gitextensions","开发","Git 仓库管理与提交历史","#8FE4AB"),
        new("mpv.net","mpvnet-player/mpv.net","影音","视频与音频播放器","#C0ADFF"),
        new("Luanti","luanti-org/luanti","游戏","沙盒与方块世界游戏平台","#FFA69C"),
        new("fd","sharkdp/fd","开发","命令行文件查找工具","#8FE4AB"),
        new("CopyQ","hluk/CopyQ","效率","剪贴板分类管理","#88E6CB"),
        new("Czkawka","qarmin/czkawka","系统工具","重复文件与相似图片","#96D4FF"),
        new("HandBrake","HandBrake/HandBrake","影音","视频转码与压缩","#CAB3FF"),
        new("Shotcut","mltframework/shotcut","影音","多轨视频剪辑","#CAB3FF"),
        new("LosslessCut","mifi/lossless-cut","影音","快速裁剪音视频","#CAB3FF"),
        new("Audacity","audacity/audacity","影音","录音与音频剪辑","#CAB3FF"),
        new("Flameshot","flameshot-org/flameshot","效率","截屏与标注","#88E6CB"),
        new("Joplin","laurent22/joplin","阅读","Markdown 笔记","#FFDB91"),
        new("Zettlr","Zettlr/Zettlr","阅读","长文写作与文献管理","#FFDB91"),
        new("MarkText","marktext/marktext","阅读","即时预览 Markdown","#FFDB91"),
        new("PDF Arranger","pdfarranger/pdfarranger","阅读","PDF 拆分与合并","#FFDB91"),
        new("VSCodium","VSCodium/vscodium","开发","代码编辑器","#B4C5FF"),
        new("DBeaver","dbeaver/dbeaver","开发","数据库客户端","#B4C5FF"),
        new("DB Browser for SQLite","sqlitebrowser/sqlitebrowser","开发","SQLite 可视化编辑","#B4C5FF"),
        new("GitHub Desktop","desktop/desktop","开发","图形化 Git 客户端","#B4C5FF"),
        new("Insomnia","Kong/insomnia","开发","接口调试","#B4C5FF"),
        new("Godot","godotengine/godot","开发","游戏开发引擎","#B4C5FF"),
        new("OpenTTD","OpenTTD/OpenTTD","游戏","运输经营模拟","#FFBCA8"),
        new("Mindustry","Anuken/Mindustry","游戏","自动化工厂与塔防","#FFBCA8"),
        new("SuperTuxKart","supertuxkart/stk-code","游戏","卡丁车竞速","#FFBCA8"),
        new("OpenRCT2","OpenRCT2/OpenRCT2","游戏","主题公园经营","#FFBCA8"),
        new("Warzone 2100","Warzone2100/warzone2100","游戏","即时战略与基地建设","#FFBCA8"),
        new("Krita","KDE/krita","影音","绘画与插画","#CAB3FF"),
        new("Xournal++","xournalpp/xournalpp","阅读","手写笔记与 PDF 批注","#FFDB91"),
        new("FreeCAD","FreeCAD/FreeCAD","开发","参数化三维建模","#B4C5FF"),
        new("PeaZip","peazip/PeaZip","系统工具","压缩解压与归档","#96D4FF"),
        new("FreeTube","FreeTubeApp/FreeTube","影音","视频订阅与播放","#CAB3FF"),
        new("RustDesk","rustdesk/rustdesk","效率","远程桌面协助","#88E6CB"),
        new("Kdenlive","KDE/kdenlive","影音","视频编辑与字幕","#CAB3FF"),
        new("Transmission","transmission/transmission","系统工具","种子下载与分享","#96D4FF"),
        new("Mumble","mumble-voip/mumble","影音","团队语音通话","#CAB3FF"),
        new("Stellarium","Stellarium/stellarium","阅读","星空与天文图鉴","#FFDB91"),
        new("Prism Launcher","PrismLauncher/PrismLauncher","游戏","游戏实例与模组管理","#FFBCA8"),
        new("qBittorrent","qbittorrent/qBittorrent","系统工具","BT 下载与队列管理","#96D4FF"),
        new("darktable","darktable-org/darktable","影音","RAW 摄影后期处理","#CAB3FF"),
        new("RawTherapee","RawTherapee/RawTherapee","影音","数码底片调色与降噪","#CAB3FF"),
        new("Pinta","PintaProject/Pinta","影音","轻量绘图与照片编辑","#CAB3FF"),
        new("OpenShot","OpenShot/openshot-qt","影音","视频剪辑与转场制作","#CAB3FF"),
        new("Pencil2D","pencil2d/pencil","影音","手绘二维动画制作","#CAB3FF"),
        new("LMMS","LMMS/lmms","影音","音频编排与合成","#CAB3FF"),
        new("Mixxx","mixxxdj/mixxx","影音","现场混音与节拍同步","#CAB3FF"),
        new("Strawberry","strawberrymusicplayer/strawberry","影音","音乐收藏与播放","#CAB3FF"),
        new("Clementine","clementine-player/Clementine","影音","音乐库与播放列表","#CAB3FF"),
        new("MusicBrainz Picard","metabrainz/picard","影音","音频标签批量整理","#CAB3FF"),
        new("Kodi","xbmc/xbmc","影音","家庭影音媒体中心","#CAB3FF"),
        new("SMPlayer","smplayer-dev/smplayer","影音","视频播放与字幕加载","#CAB3FF"),
        new("mpv","mpv-player/mpv","影音","命令行视频播放器","#CAB3FF"),
        new("Avidemux","mean00/avidemux2","影音","视频切割与编码","#CAB3FF"),
        new("calibre","kovidgoyal/calibre","阅读","电子书格式转换与书库","#FFDB91"),
        new("Sigil","Sigil-Ebook/Sigil","阅读","EPUB 电子书制作","#FFDB91"),
        new("Zotero","zotero/zotero","阅读","文献管理与引用","#FFDB91"),
        new("JabRef","JabRef/jabref","阅读","学术文献与 BibTeX 管理","#FFDB91"),
        new("QOwnNotes","pbek/QOwnNotes","阅读","本地 Markdown 笔记","#FFDB91"),
        new("Logseq","logseq/logseq","阅读","双向链接知识笔记","#FFDB91"),
        new("TeXstudio","texstudio-org/texstudio","阅读","论文排版与公式编辑","#FFDB91"),
        new("ONLYOFFICE","ONLYOFFICE/DesktopEditors","效率","本地办公文档编辑","#88E6CB"),
        new("draw.io","jgraph/drawio-desktop","效率","流程图与架构图绘制","#88E6CB"),
        new("Freeplane","freeplane/freeplane","效率","思维导图与知识整理","#88E6CB"),
        new("GnuCash","Gnucash/gnucash","效率","家庭财务与复式记账","#88E6CB"),
        new("Element","element-hq/element-desktop","效率","Matrix 团队聊天","#88E6CB"),
        new("Signal","signalapp/Signal-Desktop","效率","即时通讯桌面客户端","#88E6CB"),
        new("Telegram Desktop","telegramdesktop/tdesktop","效率","群组聊天与文件分享","#88E6CB"),
        new("Ferdium","ferdium/ferdium-app","效率","多账号消息聚合","#88E6CB"),
        new("Zulip","zulip/zulip-desktop","效率","按主题组织团队消息","#88E6CB"),
        new("Mattermost","mattermost/desktop","效率","团队频道与协作","#88E6CB"),
        new("Bitwarden","bitwarden/clients","系统工具","密码库与跨端同步","#96D4FF"),
        new("Cryptomator","cryptomator/cryptomator","系统工具","云盘文件本地加密","#96D4FF"),
        new("KopiaUI","kopia/kopia","系统工具","文件快照与增量备份","#96D4FF"),
        new("Syncthing Tray","Martchus/syncthingtray","系统工具","同步任务托盘管理","#96D4FF"),
        new("OpenRGB","CalcProgrammer1/OpenRGB","系统工具","电脑灯光控制","#96D4FF"),
        new("Ungoogled Chromium","ungoogled-software/ungoogled-chromium","系统工具","精简浏览器","#96D4FF"),
        new("Brave","brave/brave-browser","系统工具","隐私浏览与标签管理","#96D4FF"),
        new("Firefox","mozilla-firefox/firefox","系统工具","网页浏览与扩展","#96D4FF"),
        new("Geany","geany/geany","开发","轻量集成开发环境","#B4C5FF"),
        new("Arduino IDE","arduino/arduino-ide","开发","开发板编程与串口调试","#B4C5FF"),
        new("Thonny","thonny/thonny","开发","Python 入门与调试","#B4C5FF"),
        new("Spyder","spyder-ide/spyder","开发","Python 科学计算","#B4C5FF"),
        new("Git Cola","git-cola/git-cola","开发","图形化 Git 版本控制","#B4C5FF"),
        new("Pulsar","pulsar-edit/pulsar","开发","可扩展代码编辑器","#B4C5FF"),
        new("Lapce","lapce/lapce","开发","Rust 编写的代码编辑器","#B4C5FF"),
        new("Zed","zed-industries/zed","开发","协作代码编辑器","#B4C5FF"),
        new("Beekeeper Studio","beekeeper-studio/beekeeper-studio","开发","SQL 查询与数据库管理","#B4C5FF"),
        new("Bruno","usebruno/bruno","开发","本地 API 请求调试","#B4C5FF"),
        new("OpenSCAD","openscad/openscad","开发","脚本化三维建模","#B4C5FF"),
        new("PrusaSlicer","prusa3d/PrusaSlicer","开发","三维打印模型切片","#B4C5FF"),
        new("SuperTux","SuperTux/supertux","游戏","横版跳跃闯关","#FFBCA8"),
        new("Endless Sky","endless-sky/endless-sky","游戏","太空探索与贸易","#FFBCA8"),
        new("OpenMW","OpenMW/openmw","游戏","角色扮演游戏引擎，需自备游戏数据","#FFBCA8"),
        new("Dolphin","dolphin-emu/dolphin","游戏","主机模拟器，需自备授权游戏","#FFBCA8"),
        new("RetroArch","libretro/RetroArch","游戏","复古游戏前端","#FFBCA8"),
        new("PPSSPP","hrydgard/ppsspp","游戏","掌机模拟器，需自备授权游戏","#FFBCA8"),
        new("ScummVM","scummvm/scummvm","游戏","经典冒险游戏运行平台","#FFBCA8"),
        new("栖读","George01230123/QiduReader","阅读","便携小说阅读器与本地书架","#FFD38A"),
        new("GitHub Hub","George01230123/github-hub","开发","开源软件发现、下载和版本管理","#8FE4AB")
    ];
    private static readonly StoreEntry[] PublicApps=Featured.Where(x=>!Author(x.Repo)).ToArray();
    public string[] Categories {get;}=["全部","效率","阅读","系统工具","影音","开发","游戏"];
    public string[] Formats {get;}=["全部附件","匹配本机","EXE","MSI","便携包","APK","源码包"];
    public string Device => $"Windows  ·  {DeviceProfile.Current.Cpu}";
    public DownloadQueueViewModel Downloads => downloads;
    [ObservableProperty] private string query="";
    [ObservableProperty] private string category="全部";
    [ObservableProperty] private string format="全部附件";
    [ObservableProperty] private string heading="编辑精选";
    [ObservableProperty] private IReadOnlyList<StoreEntry> entries=PublicApps;
    [ObservableProperty] private StoreEntry? selected=Featured[0];
    [ObservableProperty] private string version="";
    [ObservableProperty] private string origin="";
    [ObservableProperty] private string notes="";
    [ObservableProperty] private string comparison="";
    [ObservableProperty] private string? preview=Featured[0].Media?.Preview;
    [ObservableProperty] private string? alternate=Featured[0].Media?.Second;
    public bool CanSwitch => Alternate is not null;
    partial void OnAlternateChanged(string? value) => OnPropertyChanged(nameof(CanSwitch));
    [RelayCommand]
    private void SwitchImage() { if (Alternate is not null) (Preview,Alternate)=(Alternate,Preview); }
    private IReadOnlyList<StoreEntry> catalog=Featured;
    [ObservableProperty] private bool installedOnly;
    [ObservableProperty] private bool browsingCatalog=true;
    public string Topic => Category switch
    {
        "游戏"=>"建造与探索", "系统工具"=>"整理你的电脑", "影音"=>"创作与剪辑",
        "阅读"=>"沉浸阅读与写作", "开发"=>"开发者工具箱", "效率"=>"高效办公", _=>"本期推荐"
    };
    public StoreEntry Hero => picks[pickIndex];
    [ObservableProperty] private bool detailOpen;
    [ObservableProperty] private bool paused;
    public string RotationLabel => Paused ? "播放" : "暂停";
    partial void OnPausedChanged(bool value)=>OnPropertyChanged(nameof(RotationLabel));
    public string SlideLabel => $"{pickIndex+1:00} / {picks.Length:00}";
    private int pickIndex;
    private StoreEntry[] Banners(IEnumerable<StoreEntry> entries) =>
        entries.OrderByDescending(e=>pins.Contains(e.Repo)).ThenByDescending(e=>e.Category==preferred)
            .ThenByDescending(e=>!HasInterests&&e.Repo=="OpenRA/OpenRA").ToArray();
    [RelayCommand] private void ToggleRotation()=>Paused=!Paused;
    [RelayCommand] private void PreviousPick()=>MovePick(-1);
    public void TickBanner()
    {
        if(!Paused && BrowsingCatalog && !DetailOpen && !IsBusy)MovePick(1);
    }
    [RelayCommand]
    private void ViewDetails(StoreEntry? entry)
    {
        if(entry is null || !Entries.Contains(entry) || IsBusy)return;
        Selected=entry;
        DetailOpen=true;
    }
    [RelayCommand]
    private async Task AcquireAsync(StoreEntry? entry,CancellationToken token)
    {
        if(IsBusy || entry is null || !Entries.Contains(entry))return;
        ViewDetails(entry);
        await ReadReleaseAsync(false,token);
    }
    [RelayCommand]
    private void BackToStore()
    {
        if(!DetailOpen)return;
        if(IsBusy)CancelCommand.Execute(null);
        DetailOpen=false;
        Message="";
    }
    private StoreEntry[] picks=PublicApps.OrderByDescending(e=>e.Repo=="OpenRA/OpenRA").ToArray();
    [RelayCommand]
    private void NextPick()=>MovePick(1);
    private void MovePick(int step)
    {
        pickIndex=(pickIndex+step+picks.Length)%picks.Length;
        OnPropertyChanged(nameof(SlideLabel));
        OnPropertyChanged(nameof(Hero));
    }
    [RelayCommand]
    private void SelectPick()
    {
        ViewDetails(Hero);
    }
    [RelayCommand]
    private void Manage(string page)
    {
        if(page is "downloads" or "install" or "library" or "updates")navigation.Navigate(page);
    }
    private readonly Dictionary<string,(DateTimeOffset At,StoreEntry[] Items)> lastRanks = new();
    [RelayCommand]
    private async Task InstalledAsync()
    {
        if (installed is null) return;
        var req=BeginRequest(CancellationToken.None);
        Message="正在核对本机已安装程序与项目库…";
        try
        {
            var found=await ScanAsync(req.Token);
            if(!IsCurrent(req)||req.Token.IsCancellationRequested)return;
            catalog=found;
            RefreshNotice();
            InstalledOnly=true;
            applyingList=true;
            try { Query=""; Category="全部"; } finally {applyingList=false;}
            Filter();
        }
        catch(OperationCanceledException) when(req.Token.IsCancellationRequested){}
        catch(Exception ex){if(IsCurrent(req))ReportFailure(ex,"读取本机安装记录");}
        finally { EndRequest(req); }
    }
    [ObservableProperty] private IReadOnlyList<StorePackage> packages=[];
    [ObservableProperty] private StorePackage? choice;
    [ObservableProperty] private string listStatus=$"{PublicApps.Length} 款精选 · 可离线搜索";
    private IReadOnlyList<StorePackage> all=[];

    partial void OnQueryChanged(string value) => Filter();
    partial void OnCategoryChanged(string value) => Filter();
    partial void OnFormatChanged(string value) => FilterPackages();
    private void InitializePreview()
    {
        Preview=Selected?.Media?.Preview;
        Alternate=Selected?.Media?.Second;
    }
    partial void OnSelectedChanged(StoreEntry? value)
    {
        OnPropertyChanged(nameof(IgnoreLabel));OnPropertyChanged(nameof(CanIgnore));
        if(IsBusy && !applyingList)CancelCommand.Execute(null);
        OnPropertyChanged(nameof(PinLabel));
        ClearRelease();
        InitializePreview();
        Message="";
    }
    [ObservableProperty] private bool newerRelease;
    public string DownloadLabel => NewerRelease && Choice is { Matches:true, Assessment.Type:PackageType.Exe or PackageType.Msi }
        ? "下载更新包" : "下载所选附件";
    partial void OnNewerReleaseChanged(bool value) => OnPropertyChanged(nameof(DownloadLabel));
    public bool CanInstallChoice => Choice is { Matches:true, Assessment.Type:PackageType.Exe or PackageType.Msi,
        Asset.Digest: {Length:71} digest } && digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase)
        && digest[7..].All(Uri.IsHexDigit) && Packages.Contains(Choice);
    partial void OnChoiceChanged(StorePackage? value)
    {
        OnPropertyChanged(nameof(DownloadLabel));
        OnPropertyChanged(nameof(CanInstallChoice));
    }
    [RelayCommand]
    private void Spotlight(string repo)
    {
        Reset();
        Selected=catalog.FirstOrDefault(e=>e.Repo==repo)??Selected;
    }
    private void ClearRelease()
    {
        NewerRelease=false;all=[];Packages=[];Choice=null;Version="";Origin="";Notes="";Comparison="";
    }
    private void FilterPackages()
    {
        Packages=all.Where(p=>Format switch
        {
            "匹配本机"=>p.Matches,"EXE"=>p.Assessment.Type==PackageType.Exe,
            "MSI"=>p.Assessment.Type==PackageType.Msi,"APK"=>p.Assessment.Type==PackageType.Apk,
            "便携包"=>p.Assessment.Type==PackageType.Portable,"源码包"=>p.Assessment.Type==PackageType.Source,
            _=>true
        }).ToArray();
        Choice=Packages.FirstOrDefault(x=>x.Matches);
        if(all.Count>0)Message=Packages.Count==0?"此版本没有符合筛选条件的附件。":
            Choice is null?"未确认兼容性，请核对后手动选择。":"已按文件名匹配本机，请核对后下载。";
    }
    [RelayCommand]
    private void Reset()
    {
        InstalledOnly=false;Query=""; Category="全部"; Filter();
    }
    private void Filter()
    {
        if(applyingList)return;
        DetailOpen=false;
        if(IsBusy)CancelCommand.Execute(null);
        Message="";
        Heading=InstalledOnly?"软件管理中心":Category=="全部"?"编辑精选":Category+"专题";
        var words=Query.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        var results=catalog.Where(x=>(InstalledOnly||!Author(x.Repo))&&(!InstalledOnly||x.InstalledVersion!=null)&&(Category=="全部"||Category==x.Category)&&
            words.All(w=>$"{x.Name} {x.Repo} {x.Description} {x.Category} {x.Media?.Introduction}".Contains(w,StringComparison.OrdinalIgnoreCase))).ToArray();
        if(!InstalledOnly)
            results=PersonalOrder(results);
        else results=results.OrderByDescending(x=>x.AvailableVersion!=null).ToArray();
        BrowsingCatalog=!InstalledOnly && words.Length==0 && results.Length>0;
        if(BrowsingCatalog)
        {
            picks=Banners(results);
            pickIndex=0;
            OnPropertyChanged(nameof(SlideLabel));
            OnPropertyChanged(nameof(Hero));
            OnPropertyChanged(nameof(Topic));
        }
        if(BrowsingCatalog && Category=="全部" && (pins.Count>0||preferred!="全部"||HasInterests))Heading="为你精选";
        Show(results,InstalledOnly?$"匹配 {results.Length} 款 · 按精选名称及本地项目记录识别":results.Length==0?"没有匹配项，可使用顶部搜索查找更多仓库。":$"{results.Length} 款精选 · 可离线搜索");
    }
    private bool applyingList;
    private void Show(IReadOnlyList<StoreEntry> items,string info)
    {
        applyingList=true;
        try
        {
            Entries=items;
            Selected=items.FirstOrDefault();
            ListStatus=info;
        }
        finally { applyingList=false; }
    }
    [RelayCommand(AllowConcurrentExecutions=true)]
    private async Task RankAsync(string mode,CancellationToken token)
    {
        Reset();
        if(mode is "本作者项目" or "新上架" or "下载榜" or "新发布" or "我的收藏" || catalog.Any(x=>x.Stars>=0)){
            BrowsingCatalog=false;Heading=mode;
            var rows=catalog.Where(x=>!Author(x.Repo));
            var sorted=mode switch{
                "本作者项目"=>AuthorProjects(),
                "我的收藏"=>rows.Where(x=>discovery.Favorites.Any(f=>f.FullName.Equals(x.Repo,StringComparison.OrdinalIgnoreCase))),
                "新上架"=>rows.Where(x=>DateOnly.TryParse(x.Added,out var date)&&date>=DateOnly.FromDateTime(DateTime.Today.AddDays(-30))).OrderByDescending(x=>x.Added),
                "下载榜"=>rows.Where(x=>x.Downloads>=0).OrderByDescending(x=>x.Downloads),
                "新发布"=>rows.Where(x=>x.Published.Length>0).OrderByDescending(x=>x.Published),
                "近期活跃"=>rows.Where(x=>x.Pushed.Length>0).OrderByDescending(x=>x.Pushed),
                _=>rows.Where(x=>x.Stars>=0).OrderByDescending(x=>x.Stars)
            };
            var list=sorted.Select((x,i)=>x with {Rank=$"{i+1:00}   "}).ToArray();
            Show(list,mode=="本作者项目"?"George01230123 · 公开项目":mode=="我的收藏"?$"已收藏的精选软件 · {list.Length} 款":
                list.Length==0?"暂无数据，请同步目录":$"{list.Length} 款 · {FeedStatus}"+(mode=="下载榜"?" · 各平台附件合计":""));
            return;
        }
        var req=BeginRequest(token);
        BrowsingCatalog=false;
        Message="正在查询 GitHub…";
        try
        {
            var sort=mode=="近期活跃"?RepositorySort.Updated:RepositorySort.Stars;
            var page=await github.SearchRepositoriesAsync("topic:windows archived:false is:public",sort,1,20,req.Token);
            if(!IsCurrent(req)||req.Token.IsCancellationRequested)return;
            Heading=mode;
            var items=page.Items.Where(r=>!r.Archived&&!Author(r.FullName)).Select((r,index)=>new StoreEntry(r.Name,r.FullName,
                $"★ {r.Stars:N0}",r.Description??r.FullName,"#99CBFF"){Rank=$"{index+1:00}   "}).ToArray();
            Message="";
            if(items.Length>0)lastRanks[mode]=(DateTimeOffset.Now,items);
            Show(items,$"GitHub · {items.Length} 个 Windows 主题仓库，附件待核对"+(page.IncompleteResults?" · 结果不完整":""));
        }
        catch(OperationCanceledException) when(req.Token.IsCancellationRequested){}
        catch(Exception ex)
        {
            if(!IsCurrent(req))return;
            if(lastRanks.TryGetValue(mode,out var cached))
            {
                Heading=mode;
                Show(cached.Items,$"上次成功结果 · {cached.At:MM-dd HH:mm} · 非实时");
            }
            else BrowsingCatalog=true;
            ReportFailure(ex,"商店榜单");
        }
        finally{if(IsCurrent(req)&&req.Token.IsCancellationRequested&&Message=="正在查询 GitHub…"){BrowsingCatalog=true;Message="已停止查询。";}EndRequest(req);}
    }
    [RelayCommand(AllowConcurrentExecutions=true)]
    private Task InspectAsync(CancellationToken token) => ReadReleaseAsync(false,token);
    [RelayCommand(AllowConcurrentExecutions=true)]
    private Task PublicPageAsync(CancellationToken token) => ReadReleaseAsync(true,token);
    [RelayCommand]
    private Task QuickUpdateAsync(CancellationToken token) =>
        Selected?.SystemManaged==true ? ReadReleaseAsync(false,token,true) : Task.CompletedTask;
    private async Task ReadReleaseAsync(bool usePage,CancellationToken token,bool quick=false)
    {
        if(Selected is not {} item)return;
        var req=BeginRequest(token);
        ClearRelease();Message="正在读取最新正式版…";
        try
        {
            ReleaseInfo? r=null;
            string source="GitHub API";
            if(!usePage)
            {
                try { r=await github.GetLatestReleaseAsync(item.Owner,item.Slug,req.Token); }
                catch(HttpRequestException) when(web!=null)
                {
                    if(!IsCurrent(req)||req.Token.IsCancellationRequested)return;
                    source="API 连接失败";usePage=true;
                }
                catch(GitHubApiException ex) when(web!=null && ex.Kind is GitHubErrorKind.RateLimited or GitHubErrorKind.Unavailable)
                {
                    if(!IsCurrent(req)||req.Token.IsCancellationRequested)return;
                    source=ex.Kind==GitHubErrorKind.RateLimited ? "API 限流" : "API 暂不可用";
                    Message=source+"，正在核对公开发布页…";
                    usePage=true;
                }
            }
            if(usePage)
            {
                if(web is null){Message="公开发布页服务不可用。";return;}
                source=(source=="GitHub API"?"":source+" · ")+"GitHub 公开页 · 仅列带 SHA-256 的附件";
                r=await web.ReadAsync(item.Repo,req.Token);
            }
            if(!IsCurrent(req)||req.Token.IsCancellationRequested||Selected!=item)return;
            if(r is null||r.IsDraft||r.IsPrerelease){Message="没有可见的正式版，请打开仓库查看。";return;}
            Origin=source;
            Notes=r.Body.Length>3000?r.Body[..3000]+"…":r.Body;
            if(item.InstalledVersion is {} local)
            {
                var order=ReleaseVersionComparer.Compare(r.TagName,local);
                NewerRelease=order==ReleaseVersionOrder.Newer;
                Comparison=order switch
                {
                    ReleaseVersionOrder.Newer=>"有新版可下载",
                    ReleaseVersionOrder.Same=>"与已安装版本一致",
                    ReleaseVersionOrder.Older=>"本机版本较新",
                    _=>"版本格式不同，请手动核对"
                };
            }
            Version=r.TagName+(r.PublishedAt is {} date?$"  ·  {date:yyyy-MM-dd}":"");
            all=r.Assets.Where(x=>(x.Size>0||x.PublicPage)&&x.DownloadUrl.StartsWith($"https://github.com/{item.Repo}/releases/download/",StringComparison.OrdinalIgnoreCase))
                .Select(x=>new StorePackage(x,PackageAdvisor.Assess(x.Name,DeviceProfile.Current)))
                .Where(x=>x.Assessment.Type!=PackageType.Metadata).OrderByDescending(x=>x.Matches).ToArray();
            Format="全部附件";FilterPackages();
            if(quick && NewerRelease && all.Count>0)
            {
                var installers=all.Where(p=>p.Matches && p.Assessment.Type is PackageType.Msi or PackageType.Exe).ToArray();
                if(installers is [var candidate] && candidate.Asset.Digest is { Length:71 } digest &&
                   digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase) && digest[7..].All(Uri.IsHexDigit))
                {
                    Choice=candidate;
                    await DownloadCommand.ExecuteAsync(null);
                }
                else Message="无法确定唯一匹配且带 SHA-256 的安装包，请手动核对附件。";
            }
            if(all.Count==0)Message="此正式版没有可用附件，请查看仓库说明。";
        }
        catch(OperationCanceledException) when(req.Token.IsCancellationRequested){}
        catch(InvalidDataException ex){if(IsCurrent(req)&&Selected==item)Message=ex.Message;}
        catch(Exception ex){if(IsCurrent(req)&&Selected==item)ReportFailure(ex,"商店正式版");}
        finally{if(IsCurrent(req)&&req.Token.IsCancellationRequested&&Selected==item)Message="已取消查询。";EndRequest(req);}
    }
    [RelayCommand]
    private async Task DownloadAsync()
    {
        if(Choice is not {} choice||!Packages.Contains(choice)){Message="请先选择下载附件。";return;}
        var directory=downloads.DownloadDirectory;
        if(await downloads.EnqueueAssetsAsync([choice.Asset])>0)
        {
            downloads.FocusStoreDownload(choice.Asset,directory);
            navigation.Navigate("downloads");
        }
        else
        {
            Message=downloads.Message;
            if(Path.IsPathFullyQualified(directory) && downloads.Tasks.Any(t=>t.Item.SourceUrl==choice.Asset.DownloadUrl &&
                string.Equals(Path.GetDirectoryName(t.Item.TargetPath),Path.TrimEndingDirectorySeparator(directory),StringComparison.OrdinalIgnoreCase)))
            {
                downloads.FocusStoreDownload(choice.Asset,directory);
                navigation.Navigate("downloads");
            }
        }
    }
    [RelayCommand]
    private async Task ReleasePageAsync()
    {
        if (links is null || Selected is not {} item) return;
        try { await links.OpenAsync(item.ReleaseUrl); }
        catch (Exception ex) { ReportFailure(ex, "打开 GitHub 发布页"); }
    }

    [RelayCommand]
    private async Task OpenAsync()
    {
        if(Selected is not {} item)return;
        navigation.Navigate("browser");
        browser.RepositoryInput=item.Repo;
        await browser.LoadRepositoryCommand.ExecuteAsync(null);
    }
    [RelayCommand]
    private async Task FavoriteAsync(CancellationToken token)
    {
        if(Selected is not {} item)return;
        try
        {
            var details=await github.GetRepositoryAsync(item.Owner,item.Slug,token);
            await discovery.SaveFavoriteCommand.ExecuteAsync(details.Repository);
            if(Selected==item)Message=discovery.LibraryMessage;
        }
        catch(Exception ex){if(Selected==item)ReportFailure(ex,"商店收藏");}
    }
}
