using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Downloads;
using GitHubHub.Infrastructure.GitHub;
using Xunit;
namespace GitHubHub.Tests;

public sealed class DownloadEngineReliabilityTests
{
    private static readonly byte[] Body = Enumerable.Range(0, 10000).Select(x => (byte)(x % 251)).ToArray();
    private static HttpClient Client() => new(new SocketsHttpHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
    private static Task Ignore(TransferProgress _) => Task.CompletedTask;
    [Fact]
    public async Task ImpossibleSpaceRequirementLeavesExistingPrefixIntact()
    {
        await using var f = new DownloadFixture();
        var r = new TransferRequest("https://github.com/o/r/releases/download/v1/a", Path.Combine(f.Paths.DataDirectory, "full"), long.MaxValue, null, null);
        await HttpDownloadTransferTests.PrefixAsync(r, Body, "\"v1\"");
        using var client = new HttpClient(new Handler(_ =>
        {
            var response = Ok([]);
            response.Content.Headers.ContentLength = long.MaxValue;
            return response;
        }));
        var transfer = new HttpDownloadTransfer(client);
        var error = await Assert.ThrowsAsync<IOException>(() => transfer.DownloadAsync(r, Ignore, default));
        Assert.Equal(unchecked((int)0x80070070), error.HResult);
        Assert.Equal(Body.Length, (await transfer.RecoverAsync(r, default)).Bytes);
        Assert.Equal(Body, await File.ReadAllBytesAsync(DownloadArtifacts.Part(r.TargetPath)));
        Assert.False(File.Exists(r.TargetPath));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task CrashTailRequiresMatchingServerValidatorAndPrefix(bool matches, bool editDuringRequest)
    {
        await using var f = new DownloadFixture();
        var r = new TransferRequest("https://github.com/o/r/releases/download/v1/a", Path.Combine(f.Paths.DataDirectory, "tail"), Body.Length, null, null);
        await HttpDownloadTransferTests.PrefixAsync(r, Body[..128], "\"v1\"");
        var part = DownloadArtifacts.Part(r.TargetPath);
        await File.AppendAllTextAsync(part, "unconfirmed");
        var before = await File.ReadAllBytesAsync(part);
        using var client = new HttpClient(new Handler(message =>
        {
            Assert.Equal(128L, message.Headers.Range!.Ranges.Single().From);
            if (editDuringRequest)
            {
                before[1] ^= 0xff;
                File.WriteAllBytes(part, before);
            }
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(Body[128..]) };
            response.Headers.ETag = new(matches ? "\"v1\"" : "\"v2\"");
            response.Content.Headers.ContentRange = new(128, Body.Length - 1, Body.Length);
            return response;
        }));
        var transfer = new HttpDownloadTransfer(client);
        Assert.Equal(128, (await transfer.RecoverAsync(r, default)).Bytes);
        Assert.Equal(before, await File.ReadAllBytesAsync(part));
        if (!matches || editDuringRequest)
        {
            if (editDuringRequest)
                await Assert.ThrowsAsync<IOException>(() => transfer.DownloadAsync(r, Ignore, default));
            else
                await Assert.ThrowsAsync<InvalidDataException>(() => transfer.DownloadAsync(r, Ignore, default));
            Assert.Equal(before, await File.ReadAllBytesAsync(part));
            Assert.False(File.Exists(r.TargetPath));
            return;
        }
        await transfer.DownloadAsync(r, Ignore, default);
        Assert.Equal(Body, await File.ReadAllBytesAsync(r.TargetPath));
    }

    [Theory]
    [InlineData("space")]
    [InlineData("write")]
    [InlineData("lock")]
    public async Task StorageProblemIsActionableAndManualResumeSucceeds(string fault)
    {
        await using var f = new DownloadFixture();
        await f.MigrateAsync();
        var target = Path.Combine(f.Storage.DefaultDirectory, "asset.bin");
        Directory.CreateDirectory(f.Storage.DefaultDirectory);
        using var client = new HttpClient(new Handler(_ => Ok(Body)));
        var io = new FaultIo(fault);
        var queue = f.CreateQueue(new HttpDownloadTransfer(client, io));
        try
        {
            await queue.EnqueueAsync([DownloadFixture.Asset(size: Body.Length)], f.Storage.DefaultDirectory);
            var failed = await DownloadFixture.WaitAsync(queue, s => s.Tasks.Any(t => t.Status == DownloadStatus.Failed));
            var item = Assert.Single(failed.Tasks);
            Assert.Contains(fault == "lock" ? "占用" : "释放", item.Error);
            Assert.Equal(item.Error, Assert.Single(failed.History).Error);
            Assert.False(File.Exists(target));
        }
        finally { io.Lock?.Dispose(); }
        io.Fixed = true;
        await queue.ResumeAsync((await queue.GetSnapshotAsync()).Tasks.Single().Id);
        await DownloadFixture.WaitAsync(queue, s => s.Tasks.Single().Status == DownloadStatus.Completed);
        Assert.Equal(Body, await File.ReadAllBytesAsync(target));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TamperedOrUnconfirmedPartialIsNeverAppended(bool tamper)
    {
        await using var f = new DownloadFixture();
        await using var server = new LoopbackDownloadServer(async c =>
        {
            Assert.Null(c.Request.Headers["Range"]);
            c.Response.ContentLength64 = Body.Length; await c.Response.OutputStream.WriteAsync(Body);
        });
        var r = new TransferRequest(server.Url, Path.Combine(f.Paths.DataDirectory, "safe.bin"), Body.Length, null, null);
        await HttpDownloadTransferTests.PrefixAsync(r, Body[..128], "\"v1\"", range: tamper);
        if (tamper) { var bytes = Body[..128]; bytes[5] ^= 0xff; await File.WriteAllBytesAsync(DownloadArtifacts.Part(r.TargetPath), bytes); }
        using var client = Client();
        await new HttpDownloadTransfer(client).DownloadAsync(r, Ignore, default);
        Assert.Equal(Body, await File.ReadAllBytesAsync(r.TargetPath));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadyReceiptRecoversBothSidesOfAtomicMoveWithoutNetwork(bool moved)
    {
        await using var f = new DownloadFixture();
        var r = new TransferRequest("https://github.com/o/r/releases/download/v1/a", Path.Combine(f.Paths.DataDirectory, "ready"), Body.Length, null, null);
        await HttpDownloadTransferTests.PrefixAsync(r, Body, "\"v1\"", ready: true);
        if (moved) File.Move(DownloadArtifacts.Part(r.TargetPath), r.TargetPath);
        using var client = new HttpClient(new Handler(_ => throw new Xunit.Sdk.XunitException("恢复完整检查点不应联网")));
        var transfer = new HttpDownloadTransfer(client);
        var recovered = await transfer.RecoverAsync(r, default);
        Assert.Equal(moved, recovered.Completed);
        var result = await transfer.DownloadAsync(r, Ignore, default);
        Assert.Equal(Body.Length, result.Bytes);
        Assert.Equal(Body, await File.ReadAllBytesAsync(r.TargetPath));
        // A subsequent local edit invalidates recovery, and cannot be overwritten.
        await File.WriteAllBytesAsync(r.TargetPath, [9]);
        Assert.False((await transfer.RecoverAsync(r, default)).Completed);
        await Assert.ThrowsAsync<IOException>(() => transfer.DownloadAsync(r, Ignore, default));
    }
    [Theory]
    [InlineData(null)]
    [InlineData("user")]
    [InlineData("GitHub API asset.digest")]
    public async Task HashResultStatesItsActualProvenance(string? source)
    {
        await using var f = new DownloadFixture();
        await using var server = new LoopbackDownloadServer(async c => { c.Response.ContentLength64 = Body.Length; await c.Response.OutputStream.WriteAsync(Body); });
        var hash = Convert.ToHexString(SHA256.HashData(Body));
        var r = new TransferRequest(server.Url, Path.Combine(f.Paths.DataDirectory, "hash"), Body.Length, null, null, ExpectedSha256: source is null ? null : hash, HashSource: source ?? "");
        using var client = Client();
        var result = await new HttpDownloadTransfer(client).DownloadAsync(r, Ignore, default);
        Assert.Equal(hash, result.Sha256);
        Assert.Contains(source is null ? "未验证来源真实性" : source == "user" ? "用户提供值匹配" : "Release digest 匹配", result.Verification);
    }
    [Fact]
    public async Task HashMismatchNeverCommitsFile()
    {
        await using var f = new DownloadFixture();
        using var client = new HttpClient(new Handler(_ => Ok(Body)));
        var target = Path.Combine(f.Paths.DataDirectory, "bad");
        await Assert.ThrowsAsync<InvalidDataException>(() => new HttpDownloadTransfer(client).DownloadAsync(
            new("https://github.com/o/r/releases/download/v1/a", target, Body.Length, null, null, ExpectedSha256: new string('0',64)), Ignore, default));
        Assert.False(File.Exists(target));
        Assert.True(File.Exists(DownloadArtifacts.Part(target)));
    }
    [Theory]
    [InlineData("space")]
    [InlineData("permission")]
    [InlineData("write")]
    [InlineData("corrupt")]
    public async Task StorageFaultsNeverProduceSuccessfulFinalFile(string fault)
    {
        await using var f = new DownloadFixture();
        using var client = new HttpClient(new Handler(_ => Ok(Body)));
        var target = Path.Combine(f.Paths.DataDirectory, fault);
        var transfer = new HttpDownloadTransfer(client, new FaultIo(fault));
        await Assert.ThrowsAnyAsync<Exception>(() => transfer.DownloadAsync(new("https://github.com/o/r/releases/download/v1/a", target, Body.Length, null, null), Ignore, default));
        Assert.False(File.Exists(target));
        Assert.False((await transfer.RecoverAsync(new("https://github.com/o/r/releases/download/v1/a",target,Body.Length,null,null),default)).Completed);
    }
    [Theory]
    [InlineData(403,false)]
    [InlineData(404,false)]
    [InlineData(429,true)]
    [InlineData(500,true)]
    [InlineData(503,true)]
    public async Task HttpFailuresAreClassifiedWithoutBypassingAccessLimits(int status, bool retry)
    {
        await using var f = new DownloadFixture();
        using var client = new HttpClient(new Handler(_ =>
        {
            var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent("denied") };
            if (status == 429) response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
            return response;
        }));
        var ex = await Assert.ThrowsAsync<DownloadExecutionException>(() => new HttpDownloadTransfer(client).DownloadAsync(
            new("https://api.github.com/repos/o/r/releases/assets/1", Path.Combine(f.Paths.DataDirectory,"status"),null,null,null),Ignore,default));
        Assert.Equal(status, ex.StatusCode); Assert.Equal(retry, ex.Retryable);
        if (status == 429) Assert.NotNull(ex.RetryAt);
    }
    [Fact]
    public async Task RedirectRebuildsHeadersAndDoesNotForwardTokenToAssetHost()
    {
        await using var f = new DownloadFixture();
        var calls = 0;
        var vault = new MemoryTokenStore(); using var secret = new System.Security.SecureString(); foreach (var c in "github_pat_test") secret.AppendChar(c); secret.MakeReadOnly(); await vault.SaveAsync(secret);
        using var client = new HttpClient(new Handler(request =>
        {
            if (++calls == 1)
            {
                Assert.Equal("api.github.com", request.RequestUri!.Host);
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                return new(HttpStatusCode.Found) { Headers = { Location = new Uri("https://release-assets.githubusercontent.com/actual") } };
            }
            Assert.Equal("release-assets.githubusercontent.com", request.RequestUri!.Host);
            Assert.Null(request.Headers.Authorization);
            return Ok(Body);
        }));
        await new HttpDownloadTransfer(client, tokens: vault).DownloadAsync(
            new("https://github.com/o/r/releases/download/v1/a",Path.Combine(f.Paths.DataDirectory,"redirect"),Body.Length,null,null,RequestUrl:"https://api.github.com/repos/o/r/releases/assets/1"),Ignore,default);
        Assert.Equal(2,calls);
    }
    [Theory]
    [InlineData("https://evil.example/asset")]
    [InlineData("http://github.com/asset")]
    [InlineData("https://user:pass@github.com/asset")]
    public async Task UnsafeRedirectIsRefused(string url)
    {
        await using var f = new DownloadFixture();
        var calls=0;
        using var client = new HttpClient(new Handler(_ => { calls++; return new(HttpStatusCode.Found) { Headers = { Location = new Uri(url) } }; }));
        await Assert.ThrowsAsync<DownloadExecutionException>(()=>new HttpDownloadTransfer(client).DownloadAsync(
            new("https://api.github.com/repos/o/r/releases/assets/1",Path.Combine(f.Paths.DataDirectory,"redirect"),null,null,null),Ignore,default));
        Assert.Equal(1,calls);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BrokenConnectionAndIdleTimeoutLeaveOnlyRecoverablePartial(bool abrupt)
    {
        await using var f = new DownloadFixture();
        await using var server = new LoopbackDownloadServer(async c =>
        {
            c.Response.ContentLength64 = 100000; c.Response.Headers["ETag"]="\"v1\""; c.Response.Headers["Accept-Ranges"]="bytes";
            await c.Response.OutputStream.WriteAsync(new byte[256]); await c.Response.OutputStream.FlushAsync();
            await Task.Delay(abrupt ? 10 : 1500); c.Response.Abort();
        });
        using var client = Client();
        var target=Path.Combine(f.Paths.DataDirectory,"idle");
        var ex=await Assert.ThrowsAsync<DownloadExecutionException>(()=>new HttpDownloadTransfer(client,options:new(IdleTimeoutSeconds:1)).DownloadAsync(
            new(server.Url,target,100000,null,null),Ignore,default));
        Assert.True(ex.Retryable); Assert.False(File.Exists(target));
        Assert.InRange(new FileInfo(DownloadArtifacts.Part(target)).Length,0,99999);
    }
    [Fact]
    public async Task CorruptZeroLengthReadyReceiptCannotPublishUnverifiedFile()
    {
        await using var f=new DownloadFixture();var target=Path.Combine(f.Paths.DataDirectory,"zero");
        var r=new TransferRequest("https://api.github.com/repos/o/r/releases/assets/1",target,0,null,null);
        await File.WriteAllBytesAsync(DownloadArtifacts.Part(target),[]);
        await DownloadArtifacts.WriteAsync(target,new(DownloadArtifacts.Key(r),0,new string('0',64),"\"v1\"",null,true,true,"invalid"),default);
        var calls=0;using var client=new HttpClient(new Handler(_=>{calls++;return Ok([]);}));
        var result=await new HttpDownloadTransfer(client).DownloadAsync(r,Ignore,default);
        Assert.Equal(1,calls);Assert.Equal(Convert.ToHexString(SHA256.HashData([])),result.Sha256);
    }
    [Fact]
    public async Task ResponseHeaderTimeoutIsFiniteAndRetryable()
    {
        await using var f=new DownloadFixture();
        await using var server=new LoopbackDownloadServer(async c=>{await Task.Delay(1500);c.Response.ContentLength64=0;});
        using var client=Client();var target=Path.Combine(f.Paths.DataDirectory,"headers");
        var ex=await Assert.ThrowsAsync<DownloadExecutionException>(()=>new HttpDownloadTransfer(client,options:new(HeaderTimeoutSeconds:1)).DownloadAsync(
            new(server.Url,target,null,null,null),Ignore,default));
        Assert.True(ex.Retryable);Assert.False(File.Exists(target));
    }
    [Fact]
    public async Task ForbiddenRateLimitCarriesServerResetTime()
    {
        await using var f=new DownloadFixture();
        var reset=DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds();
        using var client=new HttpClient(new Handler(_=>
        {
            var response=new HttpResponseMessage(HttpStatusCode.Forbidden){Content=new StringContent("API rate limit exceeded")};
            response.Headers.Add("X-RateLimit-Remaining","0");response.Headers.Add("X-RateLimit-Reset",reset.ToString());return response;
        }));
        var ex=await Assert.ThrowsAsync<DownloadExecutionException>(()=>new HttpDownloadTransfer(client).DownloadAsync(
            new("https://api.github.com/repos/o/r/releases/assets/1",Path.Combine(f.Paths.DataDirectory,"limited"),null,null,null),Ignore,default));
        Assert.True(ex.Retryable);Assert.Equal(reset,ex.RetryAt?.ToUnixTimeSeconds());
    }
    private static HttpResponseMessage Ok(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
    internal sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(respond(request)); }
    }
    private sealed class FaultIo(string fault) : IDownloadFileIo
    {
        public FileStream? Lock { get; private set; }
        public bool Fixed { get; set; }
        private readonly DownloadFileIo actual = new();
        public Task EnsureSpaceAsync(string path,long? remaining,CancellationToken token) => !Fixed && fault=="space" ? Task.FromException(new IOException("磁盘空间不足",unchecked((int)0x80070070))) : actual.EnsureSpaceAsync(path,remaining,token);
        public async Task<Stream> OpenWriteAsync(string path,bool append,CancellationToken token)
        {
            if (!Fixed && fault == "lock") Lock = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            if (fault=="permission") throw new UnauthorizedAccessException("测试写权限不足");
            var inner=await actual.OpenWriteAsync(path,append,token);
            if (Fixed) return inner;
            return fault is "write" or "corrupt" ? new FaultStream(inner,fault) : inner;
        }
    }
    private sealed class FaultStream(Stream inner,string fault) : Stream
    {
        public override bool CanRead=>false; public override bool CanSeek=>inner.CanSeek; public override bool CanWrite=>true;
        public override long Length=>inner.Length; public override long Position {get=>inner.Position;set=>inner.Position=value;}
        public override void Flush()=>inner.Flush(); public override Task FlushAsync(CancellationToken token)=>inner.FlushAsync(token);
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>inner.Seek(offset,origin);
        public override void SetLength(long value)=>inner.SetLength(value);
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken token=default)
        {
            if(fault=="write") throw new IOException("测试写入时磁盘已满",unchecked((int)0x80070070));
            var corrupted=buffer.ToArray(); if(corrupted.Length>0) corrupted[0]^=0xff;
            return inner.WriteAsync(corrupted,token);
        }
        protected override void Dispose(bool disposing) { if(disposing) inner.Dispose(); base.Dispose(disposing); }
        public override ValueTask DisposeAsync()=>inner.DisposeAsync();
    }
}
