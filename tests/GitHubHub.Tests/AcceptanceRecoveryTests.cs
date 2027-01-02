using System.Diagnostics;
using System.Net;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Downloads;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;
[CollectionDefinition("Process recovery", DisableParallelization = true)]
public sealed class ProcessRecoveryCollection { }

[Collection("Process recovery")]
public sealed class AcceptanceRecoveryTests(ITestOutputHelper output)
{
    [Fact]
    public async Task ActualKilledProcessRecoversRealInterruptedTransferWithoutInventingSuccess()
    {
        await using var f=new DownloadFixture();await f.MigrateAsync();
        var body=Enumerable.Range(0,1048576).Select(x=>(byte)(x%251)).ToArray();var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var finish=0;
        await using var server=new LoopbackDownloadServer(async context=>
        {
            context.Response.ContentLength64=body.Length;context.Response.Headers["ETag"]="\"owned-test-content\"";context.Response.Headers["Accept-Ranges"]="bytes";
            if(Volatile.Read(ref finish)==0){await context.Response.OutputStream.WriteAsync(body.AsMemory(0,65536));await context.Response.OutputStream.FlushAsync();await Task.Delay(400);await context.Response.OutputStream.WriteAsync(body.AsMemory(65536,65536));await context.Response.OutputStream.FlushAsync();await release.Task;}
            else await context.Response.OutputStream.WriteAsync(body);
        });
        var target=Path.Combine(f.Paths.DataDirectory,"actual-transfer.bin");
        await f.Store.AddAsync([new DownloadTask{FileName="actual-transfer.bin",SourceUrl=server.Url,RequestUrl=server.Url,TargetPath=target,Status=DownloadStatus.Paused,TotalBytes=body.Length}],default);
        var start=new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"GitHubHub.Tests.exe")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        start.ArgumentList.Add("--crash-download-worker");start.ArgumentList.Add(f.Paths.DataDirectory);start.ArgumentList.Add(server.Url);
        using var child=Process.Start(start)!;var stdout=child.StandardOutput.ReadToEndAsync();var stderr=child.StandardError.ReadToEndAsync();
        try
        {
            var ready=Path.Combine(f.Paths.DataDirectory,"worker-ready.json");using var wait=new CancellationTokenSource(TimeSpan.FromSeconds(25));
            while(!File.Exists(ready)){if(child.HasExited)throw new IOException("Worker exited: "+await stderr);await Task.Delay(25,wait.Token);}
            var before=Assert.Single((await f.Store.LoadAsync(default)).Tasks);Assert.Equal(DownloadStatus.Running,before.Status);Assert.False(File.Exists(target));
            child.Kill(entireProcessTree:true);await child.WaitForExitAsync();Assert.NotEqual(0,child.ExitCode);await stdout;await stderr;
            using var client=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false}){Timeout=Timeout.InfiniteTimeSpan};
            var queue=f.CreateQueue(new HttpDownloadTransfer(client));await queue.InitializeAsync();
            var recovered=Assert.Single((await queue.GetSnapshotAsync()).Tasks);Assert.Equal(DownloadStatus.Paused,recovered.Status);Assert.Empty((await queue.GetSnapshotAsync()).History);
            Assert.False(File.Exists(target));Assert.NotNull(recovered.Detail);
            await using(var db=f.Factory.CreateDbContext())
            {
                Assert.Equal("ok",(await db.Database.SqlQueryRaw<string>("PRAGMA integrity_check").ToListAsync()).Single());
                Assert.Empty(await db.Database.SqlQueryRaw<string>("SELECT CAST([table] AS TEXT) AS Value FROM pragma_foreign_key_check").ToListAsync());
            }
            Volatile.Write(ref finish,1);release.TrySetResult();await queue.ResumeAsync(recovered.Id);
            var completed=await DownloadFixture.WaitAsync(queue,s=>s.Tasks.All(x=>x.Status is DownloadStatus.Completed or DownloadStatus.Failed));
            Assert.Equal(DownloadStatus.Completed,Assert.Single(completed.Tasks).Status);Assert.Equal(body,await File.ReadAllBytesAsync(target));Assert.True(Assert.Single(completed.History).Succeeded);
            output.WriteLine($"Killed owned PID={child.Id}; actual HTTP body={body.Length}; pre-crash partial>0; recovery=Paused; no false success; restart completed with verified actual bytes; SQLite integrity ok.");
        }
        finally
        {
            release.TrySetResult();if(!child.HasExited){child.Kill(true);await child.WaitForExitAsync();}
        }
    }
}
