using GitHubHub.Application.Catalog;
using GitHubHub.Application.Navigation;
using GitHubHub.Application.ViewModels;
using GitHubHub.Core.Distribution;
using Xunit;

namespace GitHubHub.Tests;

public sealed class StoreTests
{
    private readonly TestGitHubClient github = new();
    private readonly RecordingErrors errors = new();
    private readonly NavigationService navigation = new();
    private StoreViewModel Create() => new(github,errors,new(github,errors),
        new(new TestDownloadQueue(),new StubDownloadStorage(),new InlineDispatcher(),errors),
        navigation,new(github,errors));

    private static ReleasePage Assets(params string[] names) =>
        new([CatalogFixtures.Release() with { Assets = names.Select((n,i)=>new ReleaseAssetInfo(i+1,n,1024,
            $"https://github.com/microsoft/PowerToys/releases/download/v1/{n}",0)).ToArray() }],1,false);

    [Fact]
    public void OfflineDiscoveryAndCategoryReset()
    {
        using var vm=Create();
        Assert.Equal(112,vm.Entries.Select(e=>e.Repo).Distinct().Count());
        vm.Query="屏幕截图";
        Assert.Equal("ShareX",Assert.Single(vm.Entries).Name);
        vm.Category="阅读";
        Assert.Empty(vm.Entries);
        Assert.Null(vm.Selected);
        vm.ResetCommand.Execute(null);
        vm.Query="栖读";
        Assert.Empty(vm.Entries);
        vm.RankCommand.Execute("本作者项目");
        Assert.Contains(vm.Entries,x=>x.Repo=="George01230123/QiduReader");
        Assert.Empty(github.Searches);
        Assert.Empty(github.ReleasePages);
    }
    [Theory]
    [InlineData("近期活跃",RepositorySort.Updated)]
    [InlineData("高星榜",RepositorySort.Stars)]
    public async Task RankingUsesRealSearchSort(string mode,RepositorySort sort)
    {
        github.Search=(_,_,_)=>Task.FromResult(new RepositorySearchPage([CatalogFixtures.Summary()],1,false,1,20,false));
        using var vm=Create();
        await vm.RankCommand.ExecuteAsync(mode);
        Assert.Equal(sort,Assert.Single(github.Searches).Sort);
        Assert.Equal("owner/repo",vm.Selected!.Repo);
        Assert.StartsWith("01",vm.Selected.DisplayName);
        Assert.False(vm.BrowsingCatalog);
        Assert.Empty(github.ReleasePages);
    }
    [Fact]
    public void RecommendationRespectsEveryCategory()
    {
        using var vm=Create();
        foreach(var category in vm.Categories.Skip(1))
        {
            vm.Category=category;
            Assert.True(vm.BrowsingCatalog);
            var first=vm.Hero;
            vm.NextPickCommand.Execute(null);
            Assert.NotEqual(first,vm.Hero);
            vm.SelectPickCommand.Execute(null);
            Assert.Equal(category,vm.Selected!.Category);
            Assert.Equal(vm.Hero,vm.Selected);
        }
        vm.Query="no-matches-for-this";
        Assert.False(vm.BrowsingCatalog);
        vm.ResetCommand.Execute(null);
        Assert.True(vm.BrowsingCatalog);
        Assert.Equal(92,vm.Entries.Count(x=>x.Media!.LinuxPreview));
    }
    [Theory]
    [InlineData("downloads")]
    [InlineData("install")]
    [InlineData("library")]
    [InlineData("updates")]
    public void ManagementShortcutsRouteToExistingPages(string page)
    {
        using var vm=Create();
        vm.ManageCommand.Execute(page);
        Assert.Equal(page,navigation.Current.Id);
    }
    [Fact]
    public void CarouselWrapsAndStopsDuringPauseSearchAndDetails()
    {
        using var vm=Create();
        var start=vm.Hero;
        vm.PreviousPickCommand.Execute(null);
        Assert.NotEqual(start,vm.Hero);
        vm.TickBanner();
        Assert.Equal(start,vm.Hero);
        vm.ToggleRotationCommand.Execute(null);
        vm.TickBanner();
        Assert.Equal(start,vm.Hero);
        vm.ToggleRotationCommand.Execute(null);
        vm.SelectPickCommand.Execute(null);
        vm.TickBanner();
        Assert.True(vm.DetailOpen);
        Assert.Equal(start,vm.Selected);
        Assert.Equal(start,vm.Hero);
        vm.BackToStoreCommand.Execute(null);
        vm.Query="PDF";
        vm.TickBanner();
        Assert.False(vm.DetailOpen);
        Assert.Equal(start,vm.Hero);
        Assert.Empty(github.ReleasePages);
    }
    [Fact]
    public void CardBackKeepsSearchAndCategoryAndRejectsStaleCard()
    {
        using var vm=Create();
        var stale=vm.Entries.First();
        vm.Category="阅读";
        vm.Query="PDF";
        var entries=vm.Entries;
        vm.ViewDetailsCommand.Execute(stale);
        Assert.False(vm.DetailOpen);
        vm.ViewDetailsCommand.Execute(entries.Last());
        Assert.True(vm.DetailOpen);
        vm.BackToStoreCommand.Execute(null);
        Assert.False(vm.DetailOpen);
        Assert.Same(entries,vm.Entries);
        Assert.Equal("PDF",vm.Query);
        Assert.Equal("阅读",vm.Category);
        Assert.Empty(github.ReleasePages);
    }
    [Fact]
    public async Task AcquisitionOnlyLoadsPackagesUntilExplicitDownload()
    {
        using var vm=Create();
        github.Releases=(_,_)=>Task.FromResult(Assets($"win-{DeviceProfile.Current.Cpu}.msi"));
        await vm.AcquireCommand.ExecuteAsync(vm.Entries.First());
        Assert.True(vm.DetailOpen);
        Assert.NotNull(vm.Choice);
        Assert.Equal("store",navigation.Current.Id);
        vm.BackToStoreCommand.Execute(null);
        vm.ViewDetailsCommand.Execute(vm.Entries[1]);
        Assert.Empty(vm.Packages);
        Assert.Null(vm.Choice);
    }
    [Fact]
    public async Task BackCancelsOutstandingAcquisition()
    {
        using var vm=Create();
        var late=new TaskCompletionSource<ReleasePage>();
        github.Releases=(_,_)=>late.Task;
        var pending=vm.AcquireCommand.ExecuteAsync(vm.Entries.First());
        vm.BackToStoreCommand.Execute(null);
        late.SetResult(Assets("setup.exe"));
        await pending;
        Assert.False(vm.DetailOpen);
        Assert.False(vm.IsBusy);
        Assert.Empty(vm.Packages);
    }
    [Fact]
    public async Task MatchingOnlyAndExplicitDownload()
    {
        var match=$"win-{DeviceProfile.Current.Cpu}.msi";
        github.Releases=(_,_)=>Task.FromResult(Assets("a.apk","setup.exe",match,"hash.sha256","source.zip"));
        using var vm=Create();
        await vm.InspectCommand.ExecuteAsync(null);
        Assert.Equal(4,vm.Packages.Count);
        Assert.Equal(match,vm.Choice!.Asset.Name);
        Assert.Equal("store",navigation.Current.Id);
        vm.Format="APK";
        Assert.Null(vm.Choice);
        Assert.Single(vm.Packages);
        await vm.DownloadCommand.ExecuteAsync(null);
        Assert.Equal("store",navigation.Current.Id);
        vm.Format="匹配本机";
        Assert.Single(vm.Packages);
        await vm.DownloadCommand.ExecuteAsync(null);
        Assert.Equal("downloads",navigation.Current.Id);
    }
    [Fact]
    public async Task SwitchingItemDiscardsOldResponse()
    {
        var late=new TaskCompletionSource<ReleasePage>();
        github.Releases=(_,_)=>late.Task;
        using var vm=Create();
        var loading=vm.InspectCommand.ExecuteAsync(null);
        vm.Selected=vm.Entries[1];
        late.SetResult(Assets("win-x64.exe"));
        await loading;
        Assert.Empty(vm.Packages);
        Assert.Null(vm.Choice);
        Assert.Empty(vm.Version);
    }
    [Fact]
    public async Task FailedRankLeavesCatalogVisible()
    {
        github.Search=(_,_,_)=>throw new HttpRequestException();
        using var vm=Create();
        await vm.RankCommand.ExecuteAsync("高星榜");
        Assert.Contains("网络",vm.Message);
        Assert.Equal(112,vm.Entries.Count);
    }
    [Fact]
    public async Task RejectsCrossRepositoryAssetsAndPrereleases()
    {
        var page=Assets("win-x64.exe");
        github.Releases=(_,_)=>Task.FromResult(page);
        using var vm=Create();
        vm.Selected=vm.Entries[1];
        await vm.InspectCommand.ExecuteAsync(null);
        Assert.Empty(vm.Packages);
        vm.Selected=vm.Entries[0];
        github.Releases=(_,_)=>Task.FromResult(new ReleasePage([page.Items[0] with {IsPrerelease=true}],1,false));
        await vm.InspectCommand.ExecuteAsync(null);
        Assert.Empty(vm.Version);
        Assert.Empty(vm.Packages);
    }
}
