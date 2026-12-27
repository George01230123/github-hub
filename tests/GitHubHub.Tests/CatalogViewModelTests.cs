using GitHubHub.Application.Catalog;
using GitHubHub.Application.ViewModels;
using Xunit;
namespace GitHubHub.Tests;

public sealed class CatalogViewModelTests
{
    [Fact]
    public async Task EmptyQueryDoesNotUseNetwork()
    {
        var api = new TestGitHubClient();
        using var vm = new DiscoveryViewModel(api, new RecordingErrors());
        await vm.SearchCommand.ExecuteAsync(null);
        Assert.Empty(api.Searches);
        Assert.Contains("请输入", vm.Message);
    }

    [Fact]
    public async Task PagingUsesCommittedQueryAndSortNotEditedInput()
    {
        var api = new TestGitHubClient
        {
            Search = (_, page, _) => Task.FromResult(new RepositorySearchPage([CatalogFixtures.Summary()], 42, true, page, 20, page < 3))
        };
        using var vm = new DiscoveryViewModel(api, new RecordingErrors()) { Query = "original", SelectedSort = RepositorySort.Stars };
        await vm.SearchCommand.ExecuteAsync(null);
        Assert.Contains("不完整", vm.Message);
        vm.Query = "edited";
        vm.SelectedSort = RepositorySort.Updated;
        await vm.NextPageCommand.ExecuteAsync(null);
        Assert.Equal(("original is:public", RepositorySort.Stars, 2), api.Searches[1]);
        await vm.PreviousPageCommand.ExecuteAsync(null);
        Assert.Equal(1, vm.Page);
        Assert.False(vm.PreviousPageCommand.CanExecute(null));
    }

    [Fact]
    public async Task NewSearchWinsEvenWhenOldTransportIgnoresCancellation()
    {
        var older = new TaskCompletionSource<RepositorySearchPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = new TestGitHubClient
        {
            Search = (q, _, _) => q.StartsWith("older", StringComparison.Ordinal) ? older.Task
                : Task.FromResult(new RepositorySearchPage([CatalogFixtures.Summary("newer")], 1, false, 1, 20, false))
        };
        using var vm = new DiscoveryViewModel(api, new RecordingErrors()) { Query = "older" };
        var first = vm.SearchCommand.ExecuteAsync(null);
        Assert.True(vm.IsBusy);
        vm.Query = "newer";
        await vm.SearchCommand.ExecuteAsync(null);
        older.SetResult(new([CatalogFixtures.Summary("older")], 1, false, 1, 20, false));
        await first;
        Assert.Equal("newer", Assert.Single(vm.Results).Name);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task UserCancellationIsNotLoggedAsFailure()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var errors = new RecordingErrors();
        var api = new TestGitHubClient
        {
            Search = async (_, _, token) => { entered.SetResult(); await Task.Delay(Timeout.Infinite, token); return null!; }
        };
        using var vm = new DiscoveryViewModel(api, errors) { Query = "cancel" };
        var task = vm.SearchCommand.ExecuteAsync(null);
        await entered.Task;
        vm.CancelCommand.Execute(null);
        await task;
        Assert.Contains("已取消", vm.Message);
        Assert.Empty(errors.Exceptions);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task FailedPagePreservesCurrentResultsAndAllowsRetry()
    {
        var api = new TestGitHubClient
        {
            Search = (_, page, _) => page == 2 ? Task.FromException<RepositorySearchPage>(new HttpRequestException("offline"))
                : Task.FromResult(new RepositorySearchPage([CatalogFixtures.Summary()], 40, false, page, 20, true))
        };
        var errors = new RecordingErrors();
        using var vm = new DiscoveryViewModel(api, errors) { Query = "repo" };
        await vm.SearchCommand.ExecuteAsync(null);
        await vm.NextPageCommand.ExecuteAsync(null);
        Assert.Equal(1, vm.Page);
        Assert.Single(vm.Results);
        Assert.True(vm.NextPageCommand.CanExecute(null));
        Assert.Contains("网络", vm.Message);
        Assert.Single(errors.Exceptions);
    }

    [Fact]
    public async Task BrowserRetainsDetailsOnReleaseFailureAndRefreshes()
    {
        var errors = new RecordingErrors();
        var api = new TestGitHubClient
        {
            Releases = (_, _) => Task.FromException<ReleasePage>(new GitHubApiException(GitHubErrorKind.RateLimited, "请求已限流"))
        };
        using var vm = new RepositoryBrowserViewModel(api, errors) { RepositoryInput = "owner/repo" };
        await vm.LoadRepositoryCommand.ExecuteAsync(null);
        Assert.NotNull(vm.Details);
        Assert.Contains("限流", vm.ReleaseMessage);
        Assert.True(vm.RefreshReleasesCommand.CanExecute(null));
        api.Releases = (page, _) => Task.FromResult(new ReleasePage([CatalogFixtures.Release()], page, page == 1));
        await vm.RefreshReleasesCommand.ExecuteAsync(null);
        await vm.NextReleasePageCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.ReleasePageNumber);
        Assert.False(vm.NextReleasePageCommand.CanExecute(null));
        await vm.PreviousReleasePageCommand.ExecuteAsync(null);
        Assert.Equal(1, vm.ReleasePageNumber);
        Assert.Single(vm.Releases);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://github.com/owner/repo")]
    [InlineData("owner/repo/extra")]
    [InlineData("owner/..")]
    public async Task InvalidRepositoryInputDoesNotUseNetwork(string input)
    {
        var api = new TestGitHubClient();
        using var vm = new RepositoryBrowserViewModel(api, new RecordingErrors()) { RepositoryInput = input };
        await vm.LoadRepositoryCommand.ExecuteAsync(null);
        Assert.Empty(api.Repositories);
        Assert.Null(vm.Details);
        Assert.Contains("请输入", vm.Message);
    }

    [Fact]
    public async Task BrowserReportsNotFoundAndEmptyReleaseWithoutInventingData()
    {
        var api = new TestGitHubClient
        {
            Repository = (_, _, _) => Task.FromException<RepositoryDetails>(new GitHubApiException(GitHubErrorKind.NotFound, "仓库不存在"))
        };
        using var vm = new RepositoryBrowserViewModel(api, new RecordingErrors()) { RepositoryInput = "owner/repo" };
        await vm.LoadRepositoryCommand.ExecuteAsync(null);
        Assert.Null(vm.Details);
        Assert.Empty(vm.Releases);
        Assert.Contains("不存在", vm.Message);
        api.Repository = (_, name, _) => Task.FromResult(CatalogFixtures.Details(name));
        await vm.LoadRepositoryCommand.ExecuteAsync(null);
        Assert.Contains("尚无", vm.ReleaseMessage);
        Assert.Empty(vm.Releases);
    }

    [Fact]
    public async Task OlderRepositoryCannotReplaceNewerSelection()
    {
        var older = new TaskCompletionSource<RepositoryDetails>(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = new TestGitHubClient
        {
            Repository = (_, name, _) => name == "older" ? older.Task : Task.FromResult(CatalogFixtures.Details(name))
        };
        using var vm = new RepositoryBrowserViewModel(api, new RecordingErrors()) { RepositoryInput = "owner/older" };
        var first = vm.LoadRepositoryCommand.ExecuteAsync(null);
        vm.RepositoryInput = "owner/newer";
        await vm.LoadRepositoryCommand.ExecuteAsync(null);
        older.SetResult(CatalogFixtures.Details("older"));
        await first;
        Assert.Equal("newer", vm.Details!.Repository.Name);
        Assert.Single(api.ReleasePages);
    }
}
