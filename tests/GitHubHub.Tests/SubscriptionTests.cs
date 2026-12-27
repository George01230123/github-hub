using GitHubHub.Application.Collections;
using GitHubHub.Application.Catalog;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace GitHubHub.Tests;
public sealed class SubscriptionTests
{
    private static ReleaseInfo Release(long id,bool pre=false)=>CatalogFixtures.Release() with{Id=id,TagName="v"+id,IsPrerelease=pre};
    [Fact]
    public async Task BaselineIdentityDedupReadIgnoreRestartRetractionAndPromotionArePersistent()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);
        var releases=new[]{Release(1),Release(2,true)};
        var api=new TestGitHubClient{Releases=(page,_)=>Task.FromResult(new ReleasePage(releases,page,false))};
        var manager=new CollectionManager(store,api);await manager.SubscribeAsync("owner/repo",false,false,24);
        var checker=new SubscriptionChecker(store,api,TimeProvider.System);await checker.CheckAsync();Assert.Empty(await store.NoticesAsync(default));
        releases=[Release(3),Release(1),Release(2,true)];await checker.CheckAsync();var notice=Assert.Single(await store.NoticesAsync(default));Assert.Equal(3,notice.Notice.GitHubReleaseId);
        await store.MarkAsync(notice.Notice.Id,true,default);
        checker=new SubscriptionChecker(new SqliteCollectionStore(f.Factory),api,TimeProvider.System);await checker.CheckAsync();notice=Assert.Single(await store.NoticesAsync(default));Assert.True(notice.Notice.IsRead);Assert.True(notice.Notice.IsIgnored);
        releases=[Release(2),Release(4,true)];await checker.CheckAsync();Assert.Equal(2,(await store.NoticesAsync(default)).Count); // promotion is a new channel event; removed IDs remain seen
        await manager.SubscribeAsync("owner/repo",true,false,24);releases=[Release(2),Release(4,true),Release(5,true)];await checker.CheckAsync();
        var notices=await store.NoticesAsync(default);Assert.Equal(3,notices.Count);Assert.Contains(notices,x=>x.Notice.GitHubReleaseId==5&&x.Notice.IsPrerelease);Assert.DoesNotContain(notices,x=>x.Notice.GitHubReleaseId==4);
        var id=Assert.Single(await store.SubscriptionsAsync(default)).Settings.Id;await store.UnsubscribeAsync(id,default);Assert.Empty(await store.NoticesAsync(default));
        await using var db=f.Factory.CreateDbContext();Assert.Equal(0,await db.DownloadTasks.CountAsync());Assert.Equal(0,await db.Installations.CountAsync());Assert.Single(await db.Repositories.ToListAsync());
    }
    [Theory]
    [InlineData(GitHubErrorKind.NotFound,404)][InlineData(GitHubErrorKind.Forbidden,403)][InlineData(GitHubErrorKind.RateLimited,429)][InlineData(GitHubErrorKind.Unauthorized,401)]
    public async Task ApiFailurePreservesSuccessfulTimestampAndSeenIdsAndRecordsSafeRetryState(GitHubErrorKind kind,int status)
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);var api=new TestGitHubClient();await new CollectionManager(store,api).SubscribeAsync("owner/repo",false,true,1);
        var checker=new SubscriptionChecker(store,api,TimeProvider.System);await checker.CheckAsync();var prior=Assert.Single(await store.SubscriptionsAsync(default)).Settings.LastCheckedAtUtc;
        api.Releases=(_,_)=>throw new GitHubApiException(kind,"secret token should never persist",status);await checker.CheckAsync();
        var state=Assert.Single(await store.SubscriptionsAsync(default)).Settings;Assert.Equal(prior,state.LastCheckedAtUtc);Assert.NotNull(state.LastAttemptAtUtc);Assert.Contains(kind.ToString(),state.LastError);Assert.DoesNotContain("secret",state.LastError);
        api.Releases=(page,_)=>Task.FromResult(new ReleasePage([Release(9)],page,false));await checker.CheckAsync();Assert.Single(await store.NoticesAsync(default));Assert.Null(Assert.Single(await store.SubscriptionsAsync(default)).Settings.LastError);
    }
    [Fact]
    public async Task CancellationAndPaginationOverflowNeverAdvancePartialBaseline()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);using var cts=new CancellationTokenSource();var api=new TestGitHubClient();await new CollectionManager(store,api).SubscribeAsync("owner/repo",false,false,24);
        var checker=new SubscriptionChecker(store,api,TimeProvider.System);
        api.Releases=(page,token)=>{cts.Cancel();token.ThrowIfCancellationRequested();return Task.FromResult(new ReleasePage([],page,false));};
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>checker.CheckAsync(token:cts.Token));Assert.Null(Assert.Single(await store.SubscriptionsAsync(default)).Settings.LastCheckedAtUtc);
        api.Releases=(page,_)=>Task.FromResult(new ReleasePage([Release(page)],page,true));await checker.CheckAsync();Assert.Null(Assert.Single(await store.SubscriptionsAsync(default)).Settings.LastCheckedAtUtc);Assert.Empty(await store.NoticesAsync(default));
        await using var db=f.Factory.CreateDbContext();Assert.Empty(await db.ReleaseNotices.ToListAsync());
        api.Releases=(page,_)=>Task.FromResult(new ReleasePage([Release(page)],page,page==1));await checker.CheckAsync();Assert.NotNull(Assert.Single(await store.SubscriptionsAsync(default)).Settings.LastCheckedAtUtc);Assert.Empty(await store.NoticesAsync(default));
    }
    [Fact]
    public async Task DueChecksRespectOptInAndIntervalAndDraftsAreNeverNotifications()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);var api=new TestGitHubClient();var manager=new CollectionManager(store,api);await manager.SubscribeAsync("owner/repo",false,false,24);
        var checker=new SubscriptionChecker(store,api,TimeProvider.System);await checker.CheckAsync(dueOnly:true);Assert.Empty(api.ReleasePages);
        await manager.SubscribeAsync("owner/repo",false,true,24);await checker.CheckAsync(dueOnly:true);Assert.Single(api.ReleasePages);await checker.CheckAsync(dueOnly:true);Assert.Single(api.ReleasePages);
        api.Releases=(page,_)=>Task.FromResult(new ReleasePage([Release(1) with{IsDraft=true}],page,false));await checker.CheckAsync();Assert.Empty(await store.NoticesAsync(default));
        await Assert.ThrowsAsync<ArgumentException>(()=>manager.SubscribeAsync("owner/repo",false,true,0));await Assert.ThrowsAsync<ArgumentException>(()=>manager.SubscribeAsync("owner/repo",false,true,169));
        Assert.DoesNotContain(typeof(SubscriptionChecker).GetConstructors().SelectMany(x=>x.GetParameters()),x=>x.ParameterType.Namespace?.Contains("Downloads")==true||x.ParameterType.Namespace?.Contains("Installations")==true);
    }
    [Fact]
    public async Task ConcurrentChecksSerializeAndReleaseIdentityNeverDuplicates()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);var api=new TestGitHubClient();await new CollectionManager(store,api).SubscribeAsync("owner/repo",true,false,24);var checker=new SubscriptionChecker(store,api,TimeProvider.System);await checker.CheckAsync();
        api.Releases=async(page,token)=>{await Task.Delay(20,token);return new ReleasePage([Release(99)],page,false);};
        await Task.WhenAll(checker.CheckAsync(),checker.CheckAsync(),checker.CheckAsync());Assert.Single(await store.NoticesAsync(default));
    }
    [Fact]
    public async Task SchedulerStartsOnlyOptedInChecksAndStopCancelsInFlightNetwork()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();var store=new SqliteCollectionStore(f.Factory);var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api=new TestGitHubClient{Releases=async(page,token)=>{started.TrySetResult();await Task.Delay(Timeout.Infinite,token);return new ReleasePage([],page,false);}};
        await new CollectionManager(store,api).SubscribeAsync("owner/repo",false,true,1);
        using var scheduler=new SubscriptionScheduler(new(store,api,TimeProvider.System),TimeProvider.System,f.Errors);
        scheduler.Start();scheduler.Start();await started.Task.WaitAsync(TimeSpan.FromSeconds(10));await scheduler.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(api.ReleasePages);Assert.Null(Assert.Single(await store.SubscriptionsAsync(default)).Settings.LastCheckedAtUtc);Assert.Empty(f.Errors.Exceptions);
    }

}
