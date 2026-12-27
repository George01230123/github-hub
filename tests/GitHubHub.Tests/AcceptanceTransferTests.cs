using GitHubHub.Application.Downloads;
using GitHubHub.Infrastructure.Downloads;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;
public sealed class AcceptanceTransferTests(ITestOutputHelper output)
{
    [Fact]
    public async Task ActualSocketInterruptionResumesOnlyAfterServerConfirmsRangeAndIdentity()
    {
        await using var f=new DownloadFixture();var body=Enumerable.Range(0,262144).Select(x=>(byte)(x%239)).ToArray();var requests=0;string? observedRange=null;
        await using var server=new LoopbackDownloadServer(async context=>
        {
            var attempt=Interlocked.Increment(ref requests);context.Response.Headers["ETag"]="\"range-fixture\"";context.Response.Headers["Accept-Ranges"]="bytes";
            if(attempt==1)
            {
                context.Response.ContentLength64=body.Length;await context.Response.OutputStream.WriteAsync(body.AsMemory(0,65536));await context.Response.OutputStream.FlushAsync();await Task.Delay(150);context.Response.Abort();
            }
            else
            {
                observedRange=context.Request.Headers["Range"];Assert.NotNull(observedRange);var offset=int.Parse(observedRange![6..^1],System.Globalization.CultureInfo.InvariantCulture);
                Assert.Equal("\"range-fixture\"",context.Request.Headers["If-Range"]);context.Response.StatusCode=206;context.Response.Headers["Content-Range"]=$"bytes {offset}-{body.Length-1}/{body.Length}";context.Response.ContentLength64=body.Length-offset;
                await context.Response.OutputStream.WriteAsync(body.AsMemory(offset));
            }
        });
        using var client=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false}){Timeout=Timeout.InfiniteTimeSpan};var transfer=new HttpDownloadTransfer(client);var target=Path.Combine(f.Paths.DataDirectory,"resumed.bin");var request=new TransferRequest(server.Url,target,body.Length,null,null);
        await Assert.ThrowsAsync<DownloadExecutionException>(()=>transfer.DownloadAsync(request,_=>Task.CompletedTask,default));Assert.False(File.Exists(target));
        var recovered=await transfer.RecoverAsync(request,default);Assert.InRange(recovered.Bytes,1,body.Length-1);
        var result=await transfer.DownloadAsync(request,_=>Task.CompletedTask,default);Assert.Equal(body.Length,result.Bytes);Assert.Equal(body,await File.ReadAllBytesAsync(target));Assert.Equal(2,requests);Assert.NotNull(observedRange);
        output.WriteLine($"Actual TCP response interrupted; verified checkpoint={recovered.Bytes}; server-confirmed {observedRange}; final={result.Bytes}; SHA256={result.Sha256}.");
    }
}
