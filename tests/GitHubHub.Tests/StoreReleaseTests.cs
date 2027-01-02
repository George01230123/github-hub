using System.Net;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Downloads;
using GitHubHub.Application.Navigation;
using GitHubHub.Application.ViewModels;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.GitHub;
using Xunit;

namespace GitHubHub.Tests;

public sealed class StoreReleaseTests
{
    private const string Repo="microsoft/PowerToys";
    private const string PathPrefix="/microsoft/PowerToys/releases/download/v2/";
    private static readonly string Hash=new('b',64);
    private sealed class PageHandler : HttpMessageHandler
    {
        public int Calls;
        public string Target="/microsoft/PowerToys/releases/tag/v2";
        public string Html=$"<li><a href='{PathPrefix}test-x64.msi'>File</a><span>sha256:{Hash}</span></li>";
        public bool Limited;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
        {
            Calls++;
            Assert.Equal("github.com",req.RequestUri!.Host);
            Assert.Null(req.Headers.Authorization);
            if(Limited)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
            if(req.RequestUri.AbsolutePath.EndsWith("/latest"))
            {
                var response=new HttpResponseMessage(HttpStatusCode.Found);
                response.Headers.Location=new Uri(Target,UriKind.RelativeOrAbsolute);
                return Task.FromResult(response);
            }
            Assert.EndsWith("/expanded_assets/v2",req.RequestUri.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("<ul>"+Html+"</ul>")});
        }
    }
    private sealed class Installed : IInstalledCatalog
    {
        public Task<IReadOnlyDictionary<string,string>> ReadAsync(CancellationToken token) =>
            Task.FromResult<IReadOnlyDictionary<string,string>>(new Dictionary<string,string>{{"PowerToys","1.0.0"}});
    }
    private readonly TestGitHubClient github=new();
    private readonly NavigationService navigation=new();
    [Theory]
    [InlineData("v2.0",1,true,"downloads")]
    [InlineData("v2.0",2,true,"store")]
    [InlineData("v2.0",1,false,"store")]
    [InlineData("v1.0.0",1,true,"store")]
    [InlineData("v0.9",1,true,"store")]
    public async Task QuickUpdateRequiresUniqueNewerInstaller(string tag,int count,bool hashed,string page)
    {
        using var vm=Create();
        await vm.InstalledCommand.ExecuteAsync(null);
        var assets=Enumerable.Range(1,count).Select(i=>{
            var name=$"tool{i}-win-{GitHubHub.Core.Distribution.DeviceProfile.Current.Cpu}.msi";
            return new ReleaseAssetInfo(i,name,1024,$"https://github.com/{Repo}/releases/download/{tag}/{name}",0,hashed?"sha256:"+new string('a',64):null);
        }).ToArray();
        github.Releases=(_,_)=>Task.FromResult(new ReleasePage([CatalogFixtures.Release() with {TagName=tag,Assets=assets}],1,false));
        await vm.QuickUpdateCommand.ExecuteAsync(null);
        Assert.Equal(page,navigation.Current.Id);
        Assert.Equal(hashed,vm.CanInstallChoice);
    }
    [Theory]
    [InlineData("Microsoft PowerToys (Preview) x64","PowerToys")]
    [InlineData("OBS Studio 32.0.1 (64-bit)","OBS Studio")]
    [InlineData("Notepad++ (64-bit)","Notepad++")]
    [InlineData("Mozilla Firefox (x64)","Firefox")]
    [InlineData("Firefox Developer Edition","Firefox Developer Edition")]
    [InlineData("PowerToys Extra","PowerToys Extra")]
    public void NormalizesKnownSuffixes(string display,string expected) =>
        Assert.Equal(expected,GitHubHub.Infrastructure.Installations.WindowsInstalledCatalog.Normalize(display));
    [Fact]
    public async Task UpdateScanDoesNotNavigateOrDownload()
    {
        using var vm=Create();
        github.Releases=(_,_)=>Task.FromResult(new ReleasePage([CatalogFixtures.Release() with {TagName="v3.0.0"}],1,false));
        await vm.CheckUpdatesCommand.ExecuteAsync(null);
        Assert.Equal("1 款可更新",vm.UpdateNotice);
        Assert.False(vm.InstalledOnly);
        await vm.InstalledCommand.ExecuteAsync(null);
        Assert.Equal("v3.0.0",Assert.Single(vm.Entries).AvailableVersion);
        Assert.Equal("store",navigation.Current.Id);
    }
    [Fact]
    public void PersonalizationRespectsPinBeforeCategory()
    {
        using var vm=Create();
        vm.Category="阅读";
        vm.PreferCategoryCommand.Execute(null);
        Assert.Equal("阅读",vm.Entries.First().Category);
        var chosen=vm.Entries.Single(x=>x.Name=="PowerToys");
        vm.ViewDetailsCommand.Execute(chosen);
        vm.TogglePinCommand.Execute(null);
        vm.BackToStoreCommand.Execute(null);
        Assert.Equal(chosen,vm.Hero);
        Assert.Equal(chosen,vm.Entries.First());
        vm.ResetCommand.Execute(null);
        Assert.Equal(chosen,vm.Hero);
    }
    [Fact]
    public async Task IgnoreIsVersionSpecificAndBatchOnlyUsesVerifiedChoice()
    {
        using var vm=Create();
        var name=$"tool-win-{GitHubHub.Core.Distribution.DeviceProfile.Current.Cpu}.msi";
        void SetVersion(string tag,bool duplicate=false){
            var asset=new ReleaseAssetInfo(1,name,1024,$"https://github.com/{Repo}/releases/download/{tag}/{name}",1,"sha256:"+Hash);
            github.Releases=(_,_)=>Task.FromResult(new ReleasePage([CatalogFixtures.Release() with {TagName=tag,Assets=duplicate?[asset,asset with{Id=2}]:[asset]}],1,false));
        }
        SetVersion("v2.0");
        await vm.CheckUpdatesCommand.ExecuteAsync(null);
        await vm.InstalledCommand.ExecuteAsync(null);
        Assert.Single(vm.BatchChoices());
        vm.ToggleIgnoreCommand.Execute(null);
        Assert.Empty(vm.BatchChoices());
        Assert.Null(vm.Selected!.AvailableVersion);
        Assert.Equal("恢复提醒",vm.IgnoreLabel);
        vm.ToggleIgnoreCommand.Execute(null);
        Assert.Single(vm.BatchChoices());
        vm.ToggleIgnoreCommand.Execute(null);
        SetVersion("v3.0",true);
        await vm.CheckUpdatesCommand.ExecuteAsync(null);
        Assert.Equal("v3.0",vm.Selected!.AvailableVersion);
        Assert.Empty(vm.BatchChoices());
    }
    [Fact]
    public async Task CachedDailyCatalogOrdersByDownloadsAndExcludesAuthor()
    {
        var paths=new TestDownloadPaths();
        Directory.CreateDirectory(paths.DataDirectory);
        try{
            var errors=new RecordingErrors();
            using var vm=new StoreViewModel(github,errors,new(github,errors),
                new(new TestDownloadQueue(),new StubDownloadStorage(),new InlineDispatcher(),errors),
                navigation,new(github,errors),paths:paths);
            var rows=vm.Entries.ToDictionary(x=>x.Repo,x=>new {app=new[]{x.Name,x.Repo,x.Category,x.Description,x.Accent},
                stars=12,downloads=x.Name=="LocalSend"?9999:10,added="",tag="v1",published="",pushed=""});
            await File.WriteAllTextAsync(Path.Combine(paths.DataDirectory,"windows-catalog.json"),
                System.Text.Json.JsonSerializer.Serialize(new{schema=1,date="2026-01-01",rows}));
            await vm.DailyAsync();
            await vm.RankCommand.ExecuteAsync("下载榜");
            Assert.Equal("LocalSend",vm.Entries.First().Name);
            Assert.Equal(112,vm.Entries.Count);
            Assert.DoesNotContain(vm.Entries,x=>x.Owner=="George01230123");
            await vm.RankCommand.ExecuteAsync("本作者项目");
            Assert.Equal(8,vm.Entries.Count);
            Assert.All(vm.Entries,x=>Assert.Equal("George01230123",x.Owner));
        }finally{Directory.Delete(paths.DataDirectory,true);}
    }
    [Fact, Trait("Category","Live")]
    public async Task LiveWindowsDailyCatalog()
    {
        var paths=new TestDownloadPaths();
        try{
            var errors=new RecordingErrors();
            using var vm=new StoreViewModel(github,errors,new(github,errors),
                new(new TestDownloadQueue(),new StubDownloadStorage(),new InlineDispatcher(),errors),
                navigation,new(github,errors),paths:paths);
            await vm.DailyAsync();
            Assert.True(File.Exists(Path.Combine(paths.DataDirectory,"windows-catalog.json")),vm.FeedStatus);
            Assert.True(vm.Entries.Count>=112);
            await vm.RankCommand.ExecuteAsync("下载榜");
            Assert.True(vm.Entries.Count>=85);
            Assert.True(vm.Entries.First().Downloads>0);
            Assert.DoesNotContain(vm.Entries,x=>x.Owner=="George01230123");
        }finally{if(Directory.Exists(paths.DataDirectory))Directory.Delete(paths.DataDirectory,true);}
    }
    private StoreViewModel Create(IPublicReleaseReader? web=null)
    {
        var errors=new RecordingErrors();
        return new(github,errors,new(github,errors),
            new(new TestDownloadQueue(),new StubDownloadStorage(),new InlineDispatcher(),errors),
            navigation,new(github,errors),web:web,installed:new Installed());
    }
    [Fact]
    public async Task LimitedApiUsesCachedPublicAssetsAndDirectTransfer()
    {
        var handler=new PageHandler();
        using var http=new HttpClient(handler);
        var web=new PublicReleaseReader(http);
        github.Releases=(_,_)=>throw new GitHubApiException(GitHubErrorKind.RateLimited,"限流");
        using var vm=Create(web);
        await vm.InspectCommand.ExecuteAsync(null);
        Assert.Contains("API 限流",vm.Origin);
        var item=Assert.Single(vm.Packages);
        var source=DownloadSourceRules.Release(item.Asset);
        Assert.Equal("https://github.com"+PathPrefix+"test-x64.msi",source.RequestUrl);
        Assert.Equal(Hash.ToUpperInvariant(),source.ExpectedSha256);
        Assert.Null(source.ExpectedBytes);
        await vm.PublicPageCommand.ExecuteAsync(null);
        Assert.Equal(2,handler.Calls);
    }
    [Fact]
    public async Task PermissionFailuresDoNotSwitchToWeb()
    {
        var handler=new PageHandler();
        using var http=new HttpClient(handler);
        github.Releases=(_,_)=>throw new GitHubApiException(GitHubErrorKind.Forbidden,"拒绝访问");
        using var vm=Create(new PublicReleaseReader(http));
        await vm.InspectCommand.ExecuteAsync(null);
        Assert.Empty(vm.Packages);
        Assert.Equal(0,handler.Calls);
        Assert.Contains("拒绝",vm.Message);
    }
    [Fact]
    public async Task PublicRateLimitPausesFurtherRequests()
    {
        var handler=new PageHandler{Limited=true};
        using var http=new HttpClient(handler);
        var web=new PublicReleaseReader(http);
        await Assert.ThrowsAsync<InvalidDataException>(()=>web.ReadAsync(Repo,default));
        await Assert.ThrowsAsync<InvalidDataException>(()=>web.ReadAsync(Repo,default));
        Assert.Equal(1,handler.Calls);
    }
    [Theory]
    [InlineData("https://others.example/microsoft/PowerToys/releases/tag/v2")]
    [InlineData("/foreign/app/releases/tag/v2")]
    [InlineData("/microsoft/PowerToys/releases/tag/v2?test=1")]
    public async Task RejectsUnexpectedRedirects(string target)
    {
        var handler=new PageHandler{Target=target};
        using var http=new HttpClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(()=>new PublicReleaseReader(http).ReadAsync(Repo,default));
        Assert.Equal(1,handler.Calls);
    }
    [Theory]
    [InlineData("/owner/app/releases/download/v2/file.exe")]
    [InlineData("/microsoft/PowerToys/releases/download/v3/file.exe")]
    [InlineData("/microsoft/PowerToys/releases/download/v2/bad%2Fname.exe")]
    [InlineData("/microsoft/PowerToys/releases/download/v2/file.exe?x=3")]
    public async Task RejectsWrongAssetOrMissingDigest(string link)
    {
        var handler=new PageHandler{Html=$"<li><a href='{link}'>a</a>sha256:{Hash}</li><li><a href='{PathPrefix}other.exe'>b</a></li>"};
        using var http=new HttpClient(handler);
        await Assert.ThrowsAsync<InvalidDataException>(()=>new PublicReleaseReader(http).ReadAsync(Repo,default));
    }
    [Fact]
    public async Task InstalledFilterUsesVersionEvidence()
    {
        using var vm=Create();
        await vm.InstalledCommand.ExecuteAsync(null);
        Assert.Equal("1.0.0",Assert.Single(vm.Entries).InstalledVersion);
        github.Releases=(_,_)=>Task.FromResult(new ReleasePage([CatalogFixtures.Release() with {TagName="v2.1"}],1,false));
        await vm.InspectCommand.ExecuteAsync(null);
        Assert.Contains("新版",vm.Comparison);
        Assert.True(vm.NewerRelease);
        Assert.True(vm.Selected!.SystemManaged);
        vm.SpotlightCommand.Execute("keepassxreboot/keepassxc");
        Assert.Equal("KeePassXC",vm.Selected!.Name);
        Assert.False(vm.NewerRelease);
        Assert.False(vm.Selected.SystemManaged);
        vm.ResetCommand.Execute(null);
        Assert.Equal(112,vm.Entries.Count);
    }
    [Fact]
    public void FeaturedMediaAndSwitchAreBoundToSelectedEntry()
    {
        using var vm=Create();
        Assert.All(vm.Entries,item=>Assert.NotNull(item.Media));
        var first=vm.Preview;
        vm.SwitchImageCommand.Execute(null);
        Assert.NotEqual(first,vm.Preview);
        vm.Selected=vm.Entries[1];
        Assert.Equal(vm.Selected.Media!.Preview,vm.Preview);
    }
    [Fact]
    public async Task FailingRankShowsLastSuccessAsCached()
    {
        using var vm=Create();
        github.Search=(_,_,_)=>Task.FromResult(new RepositorySearchPage([CatalogFixtures.Summary()],1,false,1,20,false));
        await vm.RankCommand.ExecuteAsync("高星榜");
        vm.ResetCommand.Execute(null);
        github.Search=(_,_,_)=>throw new HttpRequestException();
        await vm.RankCommand.ExecuteAsync("高星榜");
        Assert.Contains("非实时",vm.ListStatus);
        Assert.Equal("owner/repo",Assert.Single(vm.Entries).Repo);
    }
    [Theory]
    [InlineData("app.msi",DownloadStatus.Completed,true)]
    [InlineData("app.exe",DownloadStatus.Failed,false)]
    [InlineData("a.apk",DownloadStatus.Completed,false)]
    [InlineData("pkg.zip",DownloadStatus.Completed,true)]
    public void ReviewRequiresCompletedWindowsPackage(string name,DownloadStatus status,bool expected)
    {
        var item=new DownloadItem(1,name,"","",status,1,1,null,null,0);
        Assert.Equal(expected,new DownloadItemViewModel(item).CanReview);
        Assert.False(new DownloadItemViewModel(item with {Kind=DownloadKind.RepositoryZip}).CanReview);
    }
}
