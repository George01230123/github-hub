using System.Text.Json;
using GitHubHub.Application.Collections;
using GitHubHub.Application.Catalog;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;
namespace GitHubHub.Tests;
public sealed class CollectionsTests
{
    private static RepositorySummary Repo(long id,string name)=>CatalogFixtures.Summary(name) with{Id=id};
    [Fact]
    public async Task CrudSearchSortIdentityMembershipAndDeletePreserveRepositoryAndSubscription()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);
        var a=await store.SaveAsync(null,"Alpha","cli",default);var b=await store.SaveAsync(null,"Beta",null,default);
        await store.AddAsync(a,Repo(1,"one"),default);await store.AddAsync(a,Repo(1,"renamed"),default);await store.AddAsync(a,Repo(2,"two"),default);
        Assert.Equal(2,(await store.ItemsAsync(a,default)).Count);Assert.Equal("owner/renamed",(await store.ItemsAsync(a,default))[0].FullName);
        Assert.Equal(a,Assert.Single(await store.ListAsync("CLI",CollectionSort.Name,default)).Id);
        Assert.Equal(b,(await store.ListAsync("",CollectionSort.Newest,default))[0].Id);
        Assert.Equal(a,(await store.ListAsync("",CollectionSort.RepositoryCount,default))[0].Id);
        var items=await store.ItemsAsync(a,default);await store.MoveAsync(a,items[1].Id,-1,default);Assert.Equal(items[1].Id,(await store.ItemsAsync(a,default))[0].Id);
        await store.MoveAsync(a,items[1].Id,-1,default);Assert.Equal(items[1].Id,(await store.ItemsAsync(a,default))[0].Id);
        await store.RemoveAsync(a,items[1].Id,default);Assert.Single(await store.ItemsAsync(a,default));
        await store.SaveAsync(a,"Edited","new",default);Assert.Single(await store.ListAsync("edited",CollectionSort.Name,default));
        await store.SubscribeAsync(Repo(1,"renamed"),false,false,24,default);await store.DeleteAsync(a,default);
        Assert.Empty(await store.ItemsAsync(a,default));Assert.Single(await store.SubscriptionsAsync(default));
        await using var db=f.Factory.CreateDbContext();Assert.Equal(2,await db.Repositories.CountAsync());Assert.Equal(0,await db.DownloadTasks.CountAsync());
    }
    [Fact]
    public async Task ImportExportResolvesAllRepositoriesAndKeepsOrderAndSameNamedCollections()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);
        var api=new TestGitHubClient{Repository=(_,name,_)=>Task.FromResult(CatalogFixtures.Details(name) with{Repository=Repo(name=="one"?1:2,name)})};var manager=new CollectionManager(store,api);
        var json="""{"schemaVersion":1,"name":"Imported","description":"safe","repositories":["owner/two","owner/one"]}""";
        var a=await manager.ImportAsync(json);var b=await manager.ImportAsync(await manager.ExportAsync(a));
        Assert.NotEqual(a,b);Assert.Equal(new[]{"owner/two","owner/one"},(await store.ItemsAsync(b,default)).Select(x=>x.FullName));Assert.Equal(4,api.Repositories.Count);
        var exported=await manager.ExportAsync(a);Assert.DoesNotContain("token",exported,StringComparison.OrdinalIgnoreCase);Assert.DoesNotContain("path",exported,StringComparison.OrdinalIgnoreCase);
    }
    [Theory]
    [InlineData("null")]
    [InlineData("""{"schemaVersion":2,"name":"A","repositories":[]}""")]
    [InlineData("""{"schemaVersion":1,"name":"","repositories":[]}""")]
    [InlineData("""{"schemaVersion":1,"name":"A","repositories":["owner/repo","OWNER/REPO"]}""")]
    [InlineData("""{"schemaVersion":1,"name":"A","repositories":["https://evil/repo"]}""")]
    [InlineData("""{"schemaVersion":1,"name":"A","repositories":[],"command":"run"}""")]
    [InlineData("""{"schemaVersion":1,"name":"A","name":"B","repositories":[]}""")]
    public async Task InvalidImportNeverWritesOrCallsNetwork(string json)
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);var api=new TestGitHubClient();var manager=new CollectionManager(store,api);
        await Assert.ThrowsAnyAsync<Exception>(()=>manager.ImportAsync(json));Assert.Empty(api.Repositories);Assert.Empty(await store.ListAsync("",CollectionSort.Name,default));
    }
    [Fact]
    public async Task ImportNetworkFailureCancellationAndOversizeLeaveNoPartialData()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);var api=new TestGitHubClient{Repository=(_,name,_)=>name=="two"?throw new GitHubApiException(GitHubErrorKind.NotFound,"not found"):Task.FromResult(CatalogFixtures.Details(name))};var manager=new CollectionManager(store,api);
        var json="""{"schemaVersion":1,"name":"A","repositories":["owner/one","owner/two"]}""";
        await Assert.ThrowsAsync<GitHubApiException>(()=>manager.ImportAsync(json));Assert.Empty(await store.ListAsync("",CollectionSort.Name,default));
        using var cts=new CancellationTokenSource();cts.Cancel();await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>manager.ImportAsync(json,cts.Token));
        await Assert.ThrowsAsync<ArgumentException>(()=>manager.ImportAsync(new string(' ',CollectionManager.MaxBytes+1)));
        var many=JsonSerializer.Serialize(new{schemaVersion=1,name="A",repositories=Enumerable.Range(0,201).Select(x=>"owner/repo"+x).ToArray()});await Assert.ThrowsAsync<ArgumentException>(()=>manager.ImportAsync(many));
        await using var db=f.Factory.CreateDbContext();Assert.Empty(await db.Repositories.ToListAsync());
    }
    [Fact]
    public async Task StoreImportRollsBackOnIdentityCollision()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);
        await Assert.ThrowsAsync<DbUpdateException>(()=>store.ImportAsync("A",null,[Repo(1,"same"),Repo(2,"same")],default));
        Assert.Empty(await store.ListAsync("",CollectionSort.Name,default));await using var db=f.Factory.CreateDbContext();Assert.Empty(await db.Repositories.ToListAsync());
    }
    [Theory]
    [InlineData("")][InlineData("../repo")][InlineData("owner/repo/extra")][InlineData("https://github.com/a/b")][InlineData("a/b?token=x")]
    public void RepositoryIdentifiersAreBoundedAndNotUrls(string input)=>Assert.Throws<ArgumentException>(()=>CollectionManager.ParseRepository(input));
    [Fact]
    public async Task UpgradeStage5PreservesHistoricalRowsAndDefaultsAndForeignKeys()
    {
        await using var f=new DownloadFixture();await using var db=f.Factory.CreateDbContext();
        await db.GetService<IMigrator>().MigrateAsync("20261226054852_LocalProjectsAndUpdates");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Repositories (GitHubId,Owner,Name,HtmlUrl,UpdatedAtUtc,Stars,Forks,Archived) VALUES (9,'owner','old','https://github.com/owner/old','2026-01-01',0,0,0);
            INSERT INTO Collections (Name,Description) VALUES ('old','keep');
            INSERT INTO CollectionItems (CollectionId,RepositoryId,SortOrder) VALUES (1,1,7);
            INSERT INTO Subscriptions (RepositoryId,IncludePrereleases) VALUES (1,0);
            """);
        await db.Database.MigrateAsync();await db.Database.MigrateAsync();Assert.False(db.Database.HasPendingModelChanges());Assert.Equal(7,(await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Equal("old",(await db.Collections.SingleAsync()).Name);Assert.Equal(7,(await db.CollectionItems.SingleAsync()).SortOrder);
        var subscription=await db.Subscriptions.SingleAsync();Assert.Equal(24,subscription.IntervalHours);Assert.False(subscription.ScheduledChecks);
        Assert.Empty(await db.Database.SqlQueryRaw<string>("SELECT CAST([table] AS TEXT) AS Value FROM pragma_foreign_key_check").ToListAsync());
        Assert.Equal("ok",(await db.Database.SqlQueryRaw<string>("PRAGMA integrity_check").ToListAsync()).Single());
    }
}

