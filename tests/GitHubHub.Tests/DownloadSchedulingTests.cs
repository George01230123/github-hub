using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Downloads;
using Xunit;
namespace GitHubHub.Tests;
public sealed class DownloadSchedulingTests
{
    [Fact]
    public async Task PriorityIsAppliedBeforeStartingAndCancelledTasksDoNotRun()
    {
        await using var f=new DownloadFixture(); await f.MigrateAsync();
        var order=new List<string>();
        var transfer=new StubTransfer { Run=(r,_,_)=>{order.Add(r.SourceUrl);return Task.FromResult(new TransferResult(10));}};
        var q=f.CreateQueue(transfer,1);
        var low=DownloadSourceRules.Release(DownloadFixture.Asset(1)) with {Priority=-1};
        var high=DownloadSourceRules.Release(DownloadFixture.Asset(2)) with {Priority=10};
        var cancelled=DownloadSourceRules.Release(DownloadFixture.Asset(3));
        await q.EnqueueSourcesAsync([low,high,cancelled],f.Storage.DefaultDirectory,false);
        var state=await q.GetSnapshotAsync();
        await q.CancelAsync(state.Tasks.Single(x=>x.SourceUrl==cancelled.SourceUrl).Id);
        await q.ResumeAllAsync();
        var done=await DownloadFixture.WaitAsync(q,s=>s.Tasks.Count(x=>x.Status==DownloadStatus.Completed)==2);
        Assert.Equal([high.SourceUrl,low.SourceUrl],order);
        Assert.Single(done.History,x=>x.Outcome=="Cancelled");
        Assert.Equal(0,await q.EnqueueSourcesAsync([high],f.Storage.DefaultDirectory));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RetriesAreFiniteAndPermissionFailuresAreNotRetried(bool transient)
    {
        await using var f=new DownloadFixture(); await f.MigrateAsync(); var count=0;
        var transfer=new StubTransfer {Run=(_,_,_)=>{Interlocked.Increment(ref count);return Task.FromException<TransferResult>(new DownloadExecutionException("故障",transient,transient?503:403));}};
        var q=f.CreateQueue(transfer);
        await q.EnqueueAsync([DownloadFixture.Asset()],f.Storage.DefaultDirectory);
        var failed=await DownloadFixture.WaitAsync(q,s=>s.Tasks[0].Status==DownloadStatus.Failed);
        Assert.Equal(transient?3:1,count); Assert.Equal(count,failed.Tasks[0].Attempts); Assert.Single(failed.History);
    }
    [Fact]
    public async Task LongRetryAfterStopsInsteadOfRetryingBeforeServerAllows()
    {
        await using var f=new DownloadFixture(); await f.MigrateAsync(); var count=0;
        var q=f.CreateQueue(new StubTransfer {Run=(_,_,_)=>{count++;throw new DownloadExecutionException("限流",true,429,DateTimeOffset.UtcNow.AddMinutes(2));}});
        await q.EnqueueAsync([DownloadFixture.Asset()],f.Storage.DefaultDirectory);
        var failed=await DownloadFixture.WaitAsync(q,s=>s.Tasks[0].Status==DownloadStatus.Failed);
        Assert.Equal(1,count); Assert.Contains("稍后手动重试",failed.Tasks[0].Error);
    }
    [Fact]
    public async Task PauseAndCancelWorkDuringBackoff()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var q=f.CreateQueue(new StubTransfer {Run=(_,_,_)=>throw new DownloadExecutionException("服务器忙",true,503)});
        await q.EnqueueAsync([DownloadFixture.Asset()],f.Storage.DefaultDirectory);
        var state=await DownloadFixture.WaitAsync(q,s=>s.Tasks[0].Status==DownloadStatus.RetryWaiting);
        await q.CancelAsync(state.Tasks[0].Id);
        Assert.Equal(DownloadStatus.Cancelled,(await q.GetSnapshotAsync()).Tasks[0].Status);
        await q.ResumeAsync(state.Tasks[0].Id);
        await DownloadFixture.WaitAsync(q,s=>s.Tasks[0].Status==DownloadStatus.RetryWaiting);
        await q.PauseAllAsync();
        Assert.Equal(DownloadStatus.Paused,(await q.GetSnapshotAsync()).Tasks[0].Status);
    }
    [Fact]
    public async Task RealParallelHttpTasksRespectLimitAndPersistExactFiles()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var active=0;var peak=0;var body=new byte[128*1024];
        await using var server=new LoopbackDownloadServer(async c=>
        {
            var n=Interlocked.Increment(ref active);InterlockedExtensions.Max(ref peak,n);
            try
            {
                c.Response.ContentLength64=body.Length;
                for(var i=0;i<body.Length;i+=4096){await Task.Delay(10);await c.Response.OutputStream.WriteAsync(body.AsMemory(i,4096));}
            }
            finally{Interlocked.Decrement(ref active);}
        });
        using var client=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false}){Timeout=Timeout.InfiniteTimeSpan};
        // Test-only routing changes the endpoint, not the actual HTTP I/O or production source validation.
        var q=f.CreateQueue(new LocalRoute(new HttpDownloadTransfer(client),server.Url),2);
        await q.EnqueueAsync(Enumerable.Range(1,4).Select(x=>DownloadFixture.Asset(x,$"parallel{x}",body.Length)).ToArray(),f.Storage.DefaultDirectory);
        await q.SetConcurrencyAsync(2);
        var done=await DownloadFixture.WaitAsync(q,s=>s.Tasks.All(x=>x.Status==DownloadStatus.Completed));
        Assert.Equal(2,peak); Assert.Equal(4,done.History.Count);
        foreach(var item in done.Tasks){Assert.Equal(body,await File.ReadAllBytesAsync(item.TargetPath));Assert.NotNull(item.Sha256);}
        var id=done.Tasks[0].Id;var target=done.Tasks[0].TargetPath;
        await q.DeleteAsync(id);
        Assert.True(File.Exists(target));Assert.Equal(3,(await q.GetSnapshotAsync()).Tasks.Count);
        var saved=await f.Store.LoadAsync(default);Assert.Equal(4,saved.History.Count);Assert.Contains(saved.History,x=>x.DownloadTaskId==null);
    }
    [Fact]
    public async Task RestartVerifiesCheckpointBeforeAllowingResume()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var target=Path.Combine(f.Paths.DataDirectory,"interrupted");
        var source=DownloadSourceRules.Release(DownloadFixture.Asset());
        var row=new DownloadTask{FileName="interrupted",TargetPath=target,SourceUrl=source.SourceUrl,RequestUrl=source.RequestUrl,SourceKey=source.Key,Status=DownloadStatus.Verifying,DownloadedBytes=10,TotalBytes=10};
        await f.Store.AddAsync([row],default);
        var request=new TransferRequest(source.SourceUrl,target,10,null,null,RequestUrl:source.RequestUrl,SourceKey:source.Key);
        await HttpDownloadTransferTests.PrefixAsync(request,new byte[10],"\"v1\"",ready:true);
        File.Move(DownloadArtifacts.Part(target),target);
        using var client=new HttpClient();
        var q=f.CreateQueue(new HttpDownloadTransfer(client));
        await q.InitializeAsync();
        var state=await q.GetSnapshotAsync();Assert.Equal(DownloadStatus.Completed,state.Tasks[0].Status);Assert.Single(state.History);Assert.NotNull(state.Tasks[0].Sha256);
    }
    private sealed class LocalRoute(IDownloadTransfer inner,string url):IDownloadTransfer
    {
        public Task<TransferResult> DownloadAsync(TransferRequest r,Func<TransferProgress,Task> p,CancellationToken t)=>inner.DownloadAsync(r with{SourceUrl=url,RequestUrl=url},p,t);
        public Task<TransferRecovery> RecoverAsync(TransferRequest r,CancellationToken t)=>inner.RecoverAsync(r with{SourceUrl=url,RequestUrl=url},t);
        public Task ResetAsync(TransferRequest r,CancellationToken t)=>inner.ResetAsync(r,t);
    }
}
