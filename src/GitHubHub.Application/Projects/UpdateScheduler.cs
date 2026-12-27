using GitHubHub.Application.Abstractions;
namespace GitHubHub.Application.Projects;
public sealed class UpdateScheduler(IProjectStore store,IProjectUpdates updates,TimeProvider clock,IErrorReporter errors):IUpdateScheduler,IDisposable
{
    private readonly CancellationTokenSource stop=new();private Task? loop;private int scanning;
    public void Start(){loop??=Task.Run(Loop);}
    private async Task Loop()
    {
        try
        {
            using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1),clock);
            do
            {
                try{await RunDueAsync(stop.Token);}
                catch(OperationCanceledException)when(stop.IsCancellationRequested){throw;}
                catch(Exception ex){errors.Report(ex,"定时检查周期失败；等待下一周期");}
            }while(await timer.WaitForNextTickAsync(stop.Token));
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        catch(Exception ex){errors.Report(ex,"定时版本检查");}
    }
    public async Task<int> RunDueAsync(CancellationToken token=default)
    {
        if(Interlocked.Exchange(ref scanning,1)!=0)return 0;
        var count=0;
        try
        {
            var now=clock.GetUtcNow().UtcDateTime;
            foreach(var p in (await store.LoadAsync(token)).Where(x=>x.ScheduledChecks&&x.State!=GitHubHub.Core.Entities.ProjectState.Archived&&x.CheckIntervalHours is >=1 and <=168))
            {
                token.ThrowIfCancellationRequested();
                if(p.LastCheckAttemptUtc is {} previous&&now-previous<TimeSpan.FromHours(p.CheckIntervalHours))continue;
                try{await updates.CheckReleaseAsync(p.Id,token);count++;}
                catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
                catch(Exception ex){errors.Report(ex,"定时检查："+p.Name);}
            }
        }
        finally{Volatile.Write(ref scanning,0);}
        return count;
    }
    public async Task StopAsync(){stop.Cancel();if(loop is not null)await loop;}
    public void Dispose(){stop.Cancel();GC.SuppressFinalize(this);}
}
