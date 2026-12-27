using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Application.ViewModels;

public sealed partial class ReleaseAssetSelectionViewModel(ReleaseAssetInfo asset) : ObservableObject
{
    public ReleaseAssetInfo Asset { get; } = asset;
    public string Name => Asset.Name;
    public long Size => Asset.Size;
    public int DownloadCount => Asset.DownloadCount;
    public string DownloadUrl => Asset.DownloadUrl;
    [ObservableProperty] private bool isSelected;
}
public sealed partial class ReleaseSelectionViewModel : ObservableObject
{
    private readonly ReleaseInfo release;
    public ReleaseSelectionViewModel(ReleaseInfo release)
    {
        this.release = release;
        Assets = release.Assets.Select(x => new ReleaseAssetSelectionViewModel(x)).ToArray();
    }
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
