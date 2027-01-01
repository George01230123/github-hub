using GitHubHub.Core.Distribution;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Application.ViewModels;

public sealed partial class ReleaseAssetSelectionViewModel(ReleaseAssetInfo asset, bool recommended = false) : ObservableObject
{
    public ReleaseAssetInfo Asset { get; } = asset;
    public string Name => Asset.Name;
    public bool IsRecommended { get; } = recommended;
    public PackageAssessment Assessment { get; } = PackageAdvisor.Assess(asset.Name, DeviceProfile.Current);
    public string Guidance
    {
        get
        {
            var kind = Assessment.Type switch
            {
                PackageType.Exe => "EXE 程序", PackageType.Msi => "MSI 安装包",
                PackageType.Apk => "APK 安装包", PackageType.Source => "源码包",
                PackageType.Portable => "便携包", PackageType.Archive => "压缩包",
                PackageType.Metadata => "校验或签名文件", _ => "未知类型"
            };
            var system = Assessment.Platform switch
            {
                DevicePlatform.Unknown => "系统未知", DevicePlatform.Other => "其他平台",
                _ => Assessment.Platform.ToString()
            };
            var cpu = Assessment.Universal ? "通用" : Assessment.Cpu?.ToString() ?? "架构未知";
            var status = Assessment.Compatibility switch
            {
                Compatibility.Match => "预计兼容", Compatibility.Incompatible => "不匹配",
                Compatibility.NotApplicable => "不适用", _ => "待核实"
            };
            return $"{(IsRecommended ? "推荐 · " : "")}{kind} · {system} {cpu} · {status} — {Assessment.Reason}";
        }
    }
    public long Size => Asset.Size;
    public int DownloadCount => Asset.DownloadCount;
    public string DownloadUrl => Asset.DownloadUrl;
    [ObservableProperty] private bool isSelected;
}
public sealed partial class ReleaseSelectionViewModel : ObservableObject
{
    private readonly ReleaseInfo release;
    public ReleaseSelectionViewModel(ReleaseInfo release, long? recommendedId = null)
    {
        this.release = release;
        Assets = release.Assets.Select(x => new ReleaseAssetSelectionViewModel(x, x.Id == recommendedId)).ToArray();
    }
    public static ReleaseSelectionViewModel[] CreatePage(IReadOnlyList<ReleaseInfo> items)
    {
        var pick = ReleaseAdvisor.Recommend(items.Select(r => new ReleaseCandidate(r.Id, r.PublishedAt,
            r.IsPrerelease, r.IsDraft, r.Assets.Select(a => (a.Id, a.Name)).ToArray())), DeviceProfile.Current);
        return items.Select(r => new ReleaseSelectionViewModel(r, r.Id == pick?.ReleaseId ? pick?.AssetId : null)).ToArray();
    }
    public ReleaseAssetSelectionViewModel? Recommendation => Assets.FirstOrDefault(a => a.IsRecommended);
    public bool HasRecommendation => Recommendation != null;
    public string Name => release.Name;
    public string TagName => release.TagName;
    public string Body => release.Body;
    public string Channel => release.Channel;
    public DateTimeOffset? PublishedAt => release.PublishedAt;
    public string HtmlUrl => release.HtmlUrl;
    public IReadOnlyList<ReleaseAssetSelectionViewModel> Assets { get; }
    [RelayCommand] private void SelectAll() { foreach (var asset in Assets) asset.IsSelected = true; }
    [RelayCommand] private void ClearSelection() { foreach (var asset in Assets) asset.IsSelected = false; }
}
