using GitHubHub.Application.Collections;
using GitHubHub.Application.ViewModels;
using GitHubHub.Infrastructure.Persistence;
using Xunit;
namespace GitHubHub.Tests;
internal sealed class TestCollectionDesktop:ICollectionDesktop
{
    public bool Confirm {get;set;}
    public string? Import {get;set;}
    public string? Export {get;private set;}
    public Task<bool> ConfirmDeleteAsync(string name)=>Task.FromResult(Confirm);
    public Task<string?> ReadImportAsync(CancellationToken token)=>Task.FromResult(Import);
    public Task<bool> WriteExportAsync(string json,CancellationToken token){Export=json;return Task.FromResult(true);}
}
public sealed class CollectionViewModelTests
{
    [Fact]
    public async Task CommandsCreateEditAddExportImportAndRequireDeleteConfirmation()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);var api=new TestGitHubClient();var desktop=new TestCollectionDesktop();
        var vm=new CollectionCenterViewModel(store,new(store,api),new(store,api,TimeProvider.System),desktop){Name="Actual test collection"};
        await vm.SaveCommand.ExecuteAsync(null);Assert.Single(vm.Collections);Assert.NotNull(vm.SelectedCollection);
        vm.Name="Edited";await vm.SaveCommand.ExecuteAsync(null);Assert.Equal("Edited",Assert.Single(vm.Collections).Name);
        vm.RepositoryName="owner/repo";await vm.AddRepositoryCommand.ExecuteAsync(null);Assert.Single(vm.Repositories);
        await vm.ExportCommand.ExecuteAsync(null);Assert.NotNull(desktop.Export);desktop.Import=desktop.Export;
        await vm.ImportCommand.ExecuteAsync(null);Assert.Equal(2,vm.Collections.Count);
        await vm.DeleteCommand.ExecuteAsync(null);Assert.Equal(2,vm.Collections.Count);desktop.Confirm=true;await vm.DeleteCommand.ExecuteAsync(null);Assert.Single(vm.Collections);
        await vm.SubscribeCommand.ExecuteAsync(null);Assert.Single(vm.Subscriptions);await vm.CheckCommand.ExecuteAsync(null);Assert.NotNull(Assert.Single(vm.Subscriptions).Settings.LastCheckedAtUtc);
        await vm.StopAsync();Assert.False(vm.IsBusy);
    }
    [Fact]
    public async Task CancellationEndsInFlightApiAndPreservesSavedCollection()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);var started=new TaskCompletionSource();
        var api=new TestGitHubClient{Repository=async(_,name,token)=>{started.SetResult();await Task.Delay(Timeout.Infinite,token);return CatalogFixtures.Details(name);}};
        var vm=new CollectionCenterViewModel(store,new(store,api),new(store,api,TimeProvider.System),new TestCollectionDesktop()){Name="Keep"};
        await vm.SaveCommand.ExecuteAsync(null);vm.RepositoryName="owner/repo";var task=vm.AddRepositoryCommand.ExecuteAsync(null);await started.Task;Assert.True(vm.IsBusy);vm.CancelCommand.Execute(null);await task;
        Assert.False(vm.IsBusy);Assert.Contains("取消",vm.Message);Assert.Single(await store.ListAsync("",CollectionSort.Name,default));Assert.Empty(await store.ItemsAsync(vm.SelectedCollection!.Id,default));await vm.StopAsync();
    }
}
