using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Navigation;
using GitHubHub.Application.ViewModels;
using Xunit;
namespace GitHubHub.Tests;

public sealed class ShellViewModelTests
{
    [Fact]
    public async Task InitializeAndSearchNavigateToRealDiscoveryUseCase()
    {
        var navigation = new NavigationService();
        var errors = new RecordingErrors();
        var api = new TestGitHubClient();
        using var discovery = new DiscoveryViewModel(api, errors);
        using var browser = new RepositoryBrowserViewModel(api, errors);
        var vm = new ShellViewModel(navigation, new StubDatabase(false), errors, discovery, browser, new DownloadQueueViewModel(new TestDownloadQueue(), new StubDownloadStorage(), new InlineDispatcher(), errors));
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.True(vm.IsReady);
        Assert.Contains("0 个本地仓库记录", vm.DatabaseDetail);
        discovery.Query = "wpf";
        await vm.SearchCommand.ExecuteAsync(null);
        Assert.Equal("discover", vm.SelectedPage.Id);
        Assert.Same(discovery, vm.CurrentContent);
        Assert.Equal("wpf is:public", Assert.Single(api.Searches).Query);
        await vm.OpenRepositoryCommand.ExecuteAsync(CatalogFixtures.Summary());
        Assert.Same(browser, vm.CurrentContent);
        Assert.Equal("owner/repo", browser.RepositoryInput);
        Assert.NotNull(browser.Details);
        Assert.Empty(errors.Exceptions);
    }
    [Fact]
    public async Task FailedInitializationReportsErrorAndCanRetry()
    {
        var errors = new RecordingErrors();
        var database = new StubDatabase(true);
        var api = new TestGitHubClient();
        using var discovery = new DiscoveryViewModel(api, errors);
        using var browser = new RepositoryBrowserViewModel(api, errors);
        var vm = new ShellViewModel(new NavigationService(), database, errors, discovery, browser, new DownloadQueueViewModel(new TestDownloadQueue(), new StubDownloadStorage(), new InlineDispatcher(), errors));
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.False(vm.IsReady);
        Assert.IsType<InvalidOperationException>(Assert.Single(errors.Exceptions));
        database.Fail = false;
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.True(vm.IsReady);
    }
    private sealed class StubDatabase(bool fail) : IDatabaseInitializer
    {
        public bool Fail { get; set; } = fail;
        public Task<DatabaseStatus> InitializeAsync(CancellationToken cancellationToken = default)
            => Fail ? Task.FromException<DatabaseStatus>(new InvalidOperationException("test"))
                    : Task.FromResult(new DatabaseStatus("test.db", 1, 0));
    }
}
