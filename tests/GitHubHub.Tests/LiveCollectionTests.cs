using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Collections;
using GitHubHub.Infrastructure;
using GitHubHub.Infrastructure.GitHub;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;
public sealed class LiveCollectionTests(ITestOutputHelper output)
{
    [LiveGitHubFact][Trait("Category","Live")]
    public async Task RealRepositoryImportExportAndSubscriptionBaselineNeverDownloadOrInstall()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        using var provider=new ServiceCollection().AddInfrastructure().AddSingleton<ISecureTokenStore,AnonymousTokenStore>().BuildServiceProvider();
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(2));var token=deadline.Token;
        var store=new SqliteCollectionStore(f.Factory);var api=provider.GetRequiredService<IGitHubClient>();var manager=new CollectionManager(store,api);
        var id=await manager.ImportAsync("""{"schemaVersion":1,"name":"Live API validation","repositories":["sharkdp/fd"]}""",token);
        var item=Assert.Single(await store.ItemsAsync(id,token));Assert.Equal("sharkdp/fd",item.FullName);
        Assert.Contains("sharkdp/fd",await manager.ExportAsync(id,token));
        await manager.SubscribeAsync("sharkdp/fd",true,false,24,token);var checker=new SubscriptionChecker(store,api,TimeProvider.System);await checker.CheckAsync(token:token);
        var subscription=Assert.Single(await store.SubscriptionsAsync(token)).Settings;Assert.Null(subscription.LastError);Assert.NotNull(subscription.LastCheckedAtUtc);Assert.Empty(await store.NoticesAsync(token));
        await checker.CheckAsync(token:token);Assert.Empty(await store.NoticesAsync(token));
        await using var db=f.Factory.CreateDbContext();Assert.Equal(0,await db.DownloadTasks.CountAsync(token));Assert.Equal(0,await db.Installations.CountAsync(token));
        var seen=await db.ReleaseNotices.OrderByDescending(x=>x.PublishedAtUtc).ToListAsync(token);Assert.NotEmpty(seen);
        output.WriteLine($"UTC={DateTimeOffset.UtcNow:O}; source=https://api.github.com/repos/sharkdp/fd; actual GitHub ID={(await db.Repositories.SingleAsync(token)).GitHubId}; collection={id}; baselined release events={seen.Count}; newest tag={seen[0].TagName}; source={seen[0].ReleaseUrl}; notices=0; download tasks=0; installations=0.");
    }
}
