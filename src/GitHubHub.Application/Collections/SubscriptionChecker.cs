using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
namespace GitHubHub.Application.Collections;

// Deliberately has no download or installation port.
public sealed class SubscriptionChecker(ICollectionStore store,IGitHubClient api,TimeProvider clock)
{
    private readonly SemaphoreSlim gate=new(1,1);
    public async Task CheckAsync(long? id=null,bool dueOnly=false,CancellationToken token=default)
    {
        await gate.WaitAsync(token);
        try
        {
            foreach(var entry in await store.SubscriptionsAsync(token))
            {
                token.ThrowIfCancellationRequested();var s=entry.Settings;
                if(id.HasValue&&s.Id!=id)continue;
                if(dueOnly&&(!s.ScheduledChecks||(s.LastAttemptAtUtc is {} previous&&clock.GetUtcNow().UtcDateTime-previous<TimeSpan.FromHours(s.IntervalHours))))continue;
                try
                {
                    var (owner,name)=CollectionManager.ParseRepository(entry.FullName);var releases=new List<ReleaseInfo>();
                    for(var page=1;page<=10;page++)
                    {
                        var result=await api.GetReleasesAsync(owner,name,page,100,token);releases.AddRange(result.Items);
                        if(!result.HasNextPage)break;
                        if(page==10)throw new InvalidOperationException("超过每次检查 1000 个 Release 的安全上限，未推进检查基线。");
                    }
                    token.ThrowIfCancellationRequested();
                    await store.RecordCheckAsync(s.Id,releases.DistinctBy(x=>(x.Id,x.IsPrerelease)).ToArray(),null,clock.GetUtcNow().UtcDateTime,token);
                }
                catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
                catch(Exception ex)
                {
                    // Persist a bounded safe message, never raw HTTP text or credentials.
                    var message=ex is GitHubApiException apiError?$"GitHub {apiError.Kind}（HTTP {apiError.StatusCode}）；检查失败，可重试。": "检查失败（网络、存储或 Release 数量上限），请重试。";
                    await store.RecordCheckAsync(s.Id,null,message,clock.GetUtcNow().UtcDateTime,token);
                }
            }
        }
        finally{gate.Release();}
    }
    public async Task WaitForIdleAsync(){await gate.WaitAsync();gate.Release();}
}

public sealed class SubscriptionScheduler(SubscriptionChecker checker,TimeProvider clock,IErrorReporter errors):IDisposable
{
    private readonly CancellationTokenSource stop=new();private Task? loop;
    public void Start()=>loop??=Task.Run(async()=>
    {
        try
        {
            using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1),clock);
            do
            {
                try{await checker.CheckAsync(dueOnly:true,token:stop.Token);}
                catch(OperationCanceledException)when(stop.IsCancellationRequested){throw;}
                catch(Exception ex){errors.Report(ex,"订阅定时检查失败");}
            }while(await timer.WaitForNextTickAsync(stop.Token));
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
    });
    public async Task StopAsync(){stop.Cancel();if(loop is not null)await loop;}
    public void Dispose()=>stop.Cancel();
}
