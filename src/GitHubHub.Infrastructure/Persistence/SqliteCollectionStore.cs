using GitHubHub.Application.Collections;
using GitHubHub.Application.Catalog;
using GitHubHub.Core.Entities;
using Microsoft.EntityFrameworkCore;
namespace GitHubHub.Infrastructure.Persistence;

public sealed class SqliteCollectionStore(IDbContextFactory<HubDbContext> factory) : ICollectionStore
{
    private readonly SemaphoreSlim writes=new(1,1);
    private Task<T> Read<T>(Func<HubDbContext,Task<T>> action,CancellationToken token)=>Task.Run(async()=>{await using var db=await factory.CreateDbContextAsync(token);return await action(db);},token);
    private Task<T> Write<T>(Func<HubDbContext,Task<T>> action,CancellationToken token)=>Task.Run(async()=>
    {
        await writes.WaitAsync(token);
        try
        {
            await using var db=await factory.CreateDbContextAsync(token);
            await using var tx=await db.Database.BeginTransactionAsync(token);
            var value=await action(db);await db.SaveChangesAsync(token);await tx.CommitAsync(token);return value;
        }
        finally{writes.Release();}
    },token);
    private static async Task<Repository> Upsert(HubDbContext db,RepositorySummary r,CancellationToken token)
    {
        var row=await db.Repositories.SingleOrDefaultAsync(x=>x.GitHubId==r.Id,token);
        if(row is null){row=new Repository{GitHubId=r.Id};db.Repositories.Add(row);}
        row.Owner=r.Owner;row.Name=r.Name;row.HtmlUrl=r.HtmlUrl;row.Description=r.Description;row.Stars=r.Stars;row.Forks=r.Forks;row.Language=r.Language;row.Archived=r.Archived;row.UpdatedAtUtc=r.UpdatedAt.UtcDateTime;
        await db.SaveChangesAsync(token);return row;
    }
    public Task<IReadOnlyList<CollectionRow>> ListAsync(string search,CollectionSort sort,CancellationToken token)=>Read<IReadOnlyList<CollectionRow>>(async db=>
    {
        var rows=await db.Collections.AsNoTracking().Select(c=>new CollectionRow(c.Id,c.Name,c.Description,db.CollectionItems.Count(x=>x.CollectionId==c.Id))).ToListAsync(token);
        var filtered=rows.Where(x=>x.Name.Contains(search,StringComparison.OrdinalIgnoreCase)||(x.Description?.Contains(search,StringComparison.OrdinalIgnoreCase)??false));
        return (sort switch{CollectionSort.Newest=>filtered.OrderByDescending(x=>x.Id),CollectionSort.RepositoryCount=>filtered.OrderByDescending(x=>x.Count).ThenBy(x=>x.Name),_=>filtered.OrderBy(x=>x.Name,StringComparer.OrdinalIgnoreCase)}).ToArray();
    },token);
    public Task<long> SaveAsync(long? id,string name,string? description,CancellationToken token)=>Write(async db=>
    {
        var row=id.HasValue?await db.Collections.SingleAsync(x=>x.Id==id,token):new Collection();
        row.Name=CollectionManager.ValidateName(name);row.Description=CollectionManager.ValidateDescription(description);
        if(!id.HasValue)db.Collections.Add(row);await db.SaveChangesAsync(token);return row.Id;
    },token);
    public Task DeleteAsync(long id,CancellationToken token)=>Write(async db=>{db.Collections.Remove(await db.Collections.SingleAsync(x=>x.Id==id,token));return 0;},token);
    public Task<IReadOnlyList<CollectionRepository>> ItemsAsync(long id,CancellationToken token)=>Read<IReadOnlyList<CollectionRepository>>(async db=>await(from i in db.CollectionItems.AsNoTracking() join r in db.Repositories on i.RepositoryId equals r.Id where i.CollectionId==id orderby i.SortOrder,i.Id select new CollectionRepository(r.Id,r.Owner+"/"+r.Name,r.Description,r.Stars,i.SortOrder)).ToListAsync(token),token);
    public Task AddAsync(long id,RepositorySummary repository,CancellationToken token)=>Write(async db=>
    {
        if(!await db.Collections.AnyAsync(x=>x.Id==id,token))throw new InvalidOperationException("合集不存在。");
        var r=await Upsert(db,repository,token);
        if(!await db.CollectionItems.AnyAsync(x=>x.CollectionId==id&&x.RepositoryId==r.Id,token))
        {
            var count=await db.CollectionItems.CountAsync(x=>x.CollectionId==id,token);
            if(count>=CollectionManager.MaxRepositories)throw new InvalidOperationException("每个合集最多 200 个仓库。");
            var max=await db.CollectionItems.Where(x=>x.CollectionId==id).MaxAsync(x=>(int?)x.SortOrder,token)??-1;
            db.CollectionItems.Add(new CollectionItem{CollectionId=id,RepositoryId=r.Id,SortOrder=max+1});
        }
        return 0;
    },token);
    public Task RemoveAsync(long id,long repositoryId,CancellationToken token)=>Write(async db=>{db.CollectionItems.RemoveRange(await db.CollectionItems.Where(x=>x.CollectionId==id&&x.RepositoryId==repositoryId).ToListAsync(token));return 0;},token);
    public Task MoveAsync(long id,long repositoryId,int direction,CancellationToken token)=>Write(async db=>
    {
        if(direction is not (-1 or 1))throw new ArgumentException("移动方向无效。");
        var rows=await db.CollectionItems.Where(x=>x.CollectionId==id).OrderBy(x=>x.SortOrder).ThenBy(x=>x.Id).ToListAsync(token);
        var index=rows.FindIndex(x=>x.RepositoryId==repositoryId);var target=index+direction;
        if(index<0)throw new InvalidOperationException("仓库已移除。");
        if(target>=0&&target<rows.Count)(rows[index],rows[target])=(rows[target],rows[index]);
        for(var i=0;i<rows.Count;i++)rows[i].SortOrder=i;
        return 0;
    },token);
    public Task<long> ImportAsync(string name,string? description,IReadOnlyList<RepositorySummary> repositories,CancellationToken token)=>Write(async db=>
    {
        var row=new Collection{Name=CollectionManager.ValidateName(name),Description=CollectionManager.ValidateDescription(description)};
        if(repositories.Count>CollectionManager.MaxRepositories)throw new ArgumentException("仓库数量超限。");
        db.Collections.Add(row);await db.SaveChangesAsync(token);var order=0;
        foreach(var summary in repositories){var r=await Upsert(db,summary,token);db.CollectionItems.Add(new CollectionItem{CollectionId=row.Id,RepositoryId=r.Id,SortOrder=order++});}
        return row.Id;
    },token);
    public Task<IReadOnlyList<SubscriptionRow>> SubscriptionsAsync(CancellationToken token)=>Read<IReadOnlyList<SubscriptionRow>>(async db=>await(from s in db.Subscriptions.AsNoTracking() join r in db.Repositories on s.RepositoryId equals r.Id orderby r.Owner,r.Name select new SubscriptionRow(s,r.Owner+"/"+r.Name)).ToListAsync(token),token);
    public Task SubscribeAsync(RepositorySummary repository,bool prereleases,bool scheduled,int hours,CancellationToken token)=>Write(async db=>
    {
        if(hours is <1 or >168)throw new ArgumentException("间隔无效。");
        var r=await Upsert(db,repository,token);var row=await db.Subscriptions.SingleOrDefaultAsync(x=>x.RepositoryId==r.Id,token);
        if(row is null){row=new Subscription{RepositoryId=r.Id};db.Subscriptions.Add(row);}
        row.IncludePrereleases=prereleases;row.ScheduledChecks=scheduled;row.IntervalHours=hours;return 0;
    },token);
    public Task UnsubscribeAsync(long id,CancellationToken token)=>Write(async db=>{db.Subscriptions.Remove(await db.Subscriptions.SingleAsync(x=>x.Id==id,token));return 0;},token);
    public Task RecordCheckAsync(long id,IReadOnlyList<ReleaseInfo>? releases,string? error,DateTime now,CancellationToken token)=>Write(async db=>
    {
        var row=await db.Subscriptions.SingleOrDefaultAsync(x=>x.Id==id,token);if(row is null)return 0;
        row.LastAttemptAtUtc=now;row.LastError=error;
        if(releases is null)return 0;
        var baseline=row.LastCheckedAtUtc is null;
        foreach(var r in releases.Where(x=>!x.IsDraft))
        {
            var seen=await db.ReleaseNotices.SingleOrDefaultAsync(x=>x.SubscriptionId==id&&x.GitHubReleaseId==r.Id&&x.IsPrerelease==r.IsPrerelease,token);
            if(seen is not null)continue;
            // Track excluded prereleases as baseline so enabling that channel does not flood old notices.
            db.ReleaseNotices.Add(new ReleaseNotice{SubscriptionId=id,GitHubReleaseId=r.Id,IsPrerelease=r.IsPrerelease,TagName=r.TagName,ReleaseUrl=r.HtmlUrl,PublishedAtUtc=r.PublishedAt?.UtcDateTime,ObservedAtUtc=now,IsBaseline=baseline||(r.IsPrerelease&&!row.IncludePrereleases)});
        }
        row.LastCheckedAtUtc=now;return 0;
    },token);
    public Task<IReadOnlyList<NoticeRow>> NoticesAsync(CancellationToken token)=>Read<IReadOnlyList<NoticeRow>>(async db=>await(from n in db.ReleaseNotices.AsNoTracking() join s in db.Subscriptions on n.SubscriptionId equals s.Id join r in db.Repositories on s.RepositoryId equals r.Id where !n.IsBaseline orderby n.ObservedAtUtc descending,n.Id descending select new NoticeRow(n,r.Owner+"/"+r.Name)).ToListAsync(token),token);
    public Task MarkAsync(long id,bool ignored,CancellationToken token)=>Write(async db=>{var n=await db.ReleaseNotices.SingleAsync(x=>x.Id==id,token);n.IsRead=true;n.IsIgnored=ignored;return 0;},token);
}
