using GitHubHub.Application.Catalog;
using GitHubHub.Application.ViewModels;
using Xunit;
namespace GitHubHub.Tests;

public sealed class CatalogFailureTests
{
    [Fact]
    public async Task TransportTimeoutIsReportedSeparatelyFromUserCancellation()
    {
        var errors = new RecordingErrors();
        var api = new TestGitHubClient
        {
            Search = (_, _, _) => Task.FromException<RepositorySearchPage>(new TaskCanceledException("timeout"))
        };
        using var vm = new DiscoveryViewModel(api, errors) { Query = "test" };
        await vm.SearchCommand.ExecuteAsync(null);
        Assert.Contains("超时", vm.Message);
        Assert.False(vm.IsBusy);
        Assert.Single(errors.Exceptions);
    }

    [Fact]
    public async Task CancelDuringReleasesKeepsLoadedRepository()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var errors = new RecordingErrors();
        var api = new TestGitHubClient
        {
            Releases = async (_, token) => { entered.SetResult(); await Task.Delay(Timeout.Infinite, token); return null!; }
        };
        using var vm = new RepositoryBrowserViewModel(api, errors) { RepositoryInput = "owner/repo" };
        var task = vm.LoadRepositoryCommand.ExecuteAsync(null);
        await entered.Task;
        vm.CancelCommand.Execute(null);
        await task;
        Assert.NotNull(vm.Details);
        Assert.Contains("已取消", vm.ReleaseMessage);
        Assert.Empty(errors.Exceptions);
        Assert.True(vm.RefreshReleasesCommand.CanExecute(null));
    }
}
