using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using GitHubHub.Application.Downloads;
using GitHubHub.Infrastructure.Downloads;
using Xunit;

namespace GitHubHub.Tests;

public sealed class HttpDownloadTransferTests
{
    private static readonly byte[] Payload = Enumerable.Range(0, 512 * 1024).Select(x => (byte)(x % 251)).ToArray();

    [Fact]
    public async Task RealHttpPauseThenRangeResumeProducesExactBytes()
    {
        await using var fixture = new DownloadFixture();
        var ranges = new ConcurrentQueue<string?>();
        await using var server = new LoopbackDownloadServer(async context =>
        {
            var range = context.Request.Headers["Range"];
            ranges.Enqueue(range);
            var offset = range is null ? 0 : int.Parse(range.Split('=')[1].Split('-')[0]);
            if (offset > 0) Assert.Equal("\"version-1\"", context.Request.Headers["If-Range"]);
            context.Response.StatusCode = offset > 0 ? 206 : 200;
            context.Response.Headers["ETag"] = "\"version-1\"";
            context.Response.Headers["Accept-Ranges"] = "bytes";
            context.Response.ContentLength64 = Payload.Length - offset;
            if (offset > 0) context.Response.Headers["Content-Range"] = $"bytes {offset}-{Payload.Length - 1}/{Payload.Length}";
            for (var index = offset; index < Payload.Length; index += 4096)
            {
                await context.Response.OutputStream.WriteAsync(Payload.AsMemory(index, Math.Min(4096, Payload.Length - index)));
                await Task.Delay(4);
            }
        });
        using var client = Client();
        var transfer = new HttpDownloadTransfer(client);
        var target = Path.Combine(fixture.Paths.DataDirectory, "range.bin");
        using var pause = new CancellationTokenSource();
        string? savedTag = null;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transfer.DownloadAsync(
            new(server.Url, target, Payload.Length, null, null), p =>
            {
                savedTag = p.EntityTag;
                if (p.Bytes > 0) pause.Cancel();
                return Task.CompletedTask;
            }, pause.Token));
        var prefix = new FileInfo(DownloadStorage.PartialPath(target)).Length;
        Assert.InRange(prefix, 1, Payload.Length - 1);
        Assert.False(File.Exists(target));
        var result = await transfer.DownloadAsync(new(server.Url, target, Payload.Length, savedTag, null), _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal(Payload.Length, result.Bytes);
        Assert.Equal(Payload, await File.ReadAllBytesAsync(target));
        Assert.False(File.Exists(DownloadStorage.PartialPath(target)));
        Assert.Contains($"bytes={prefix}-", ranges);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IgnoredRangeOrMissingValidatorRestartsWithoutConcatenation(bool validator)
    {
        await using var fixture = new DownloadFixture();
        var body = new byte[] { 10, 20, 30, 40, 50 };
        await using var server = new LoopbackDownloadServer(async context =>
        {
            Assert.Equal(validator ? "bytes=3-" : null, context.Request.Headers["Range"]);
            context.Response.StatusCode = 200;
            context.Response.Headers["ETag"] = "\"new-version\"";
            context.Response.ContentLength64 = body.Length;
            await context.Response.OutputStream.WriteAsync(body);
        });
        var target = Path.Combine(fixture.Paths.DataDirectory, "restart.bin");
        await PrefixAsync(new(server.Url, target, body.Length, null, null), [99,99,99], validator ? "\"old-version\"" : null);
        using var client = Client();
        var notes = new List<string>();
        await new HttpDownloadTransfer(client).DownloadAsync(new(server.Url, target, body.Length, validator ? "\"old-version\"" : null, null),
            p => { notes.Add(p.Detail); return Task.CompletedTask; }, CancellationToken.None);
        Assert.Equal(body, await File.ReadAllBytesAsync(target));
        Assert.Contains(notes, x => x.Contains("从头"));
    }

    [Theory]
    [InlineData("bytes 0-4/5", "\"v1\"")]
    [InlineData("bytes 2-4/5", "\"changed\"")]
    public async Task InvalidRangeOrChangedValidatorNeverAppendsToPrefix(string range, string returnedTag)
    {
        await using var fixture = new DownloadFixture();
        await using var server = new LoopbackDownloadServer(async context =>
        {
            context.Response.StatusCode = 206;
            context.Response.Headers["Content-Range"] = range;
            context.Response.Headers["ETag"] = returnedTag;
            var bytes = range.StartsWith("bytes 0", StringComparison.Ordinal) ? new byte[5] : new byte[3];
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes);
        });
        var target = Path.Combine(fixture.Paths.DataDirectory, "invalid.bin");
        await PrefixAsync(new(server.Url, target, 5, null, null), [1,2], "\"v1\"");
        using var client = Client();
        await Assert.ThrowsAsync<InvalidDataException>(() => new HttpDownloadTransfer(client).DownloadAsync(
            new(server.Url, target, 5, "\"v1\"", null), _ => Task.CompletedTask, CancellationToken.None));
        Assert.Equal(new byte[] { 1, 2 }, await File.ReadAllBytesAsync(DownloadStorage.PartialPath(target)));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task Range416FallsBackToFullGetInsteadOfAssumingCompletion()
    {
        await using var fixture = new DownloadFixture();
        var count = 0;
        var body = new byte[] { 8, 7, 6, 5 };
        await using var server = new LoopbackDownloadServer(async context =>
        {
            if (Interlocked.Increment(ref count) == 1)
            {
                Assert.Equal("bytes=4-", context.Request.Headers["Range"]);
                context.Response.StatusCode = 416;
                context.Response.Headers["Content-Range"] = "bytes */4";
                context.Response.ContentLength64 = 0;
            }
            else
            {
                Assert.Null(context.Request.Headers["Range"]);
                context.Response.ContentLength64 = 4;
                await context.Response.OutputStream.WriteAsync(body);
            }
        });
        var target = Path.Combine(fixture.Paths.DataDirectory, "range416.bin");
        await PrefixAsync(new(server.Url, target, 4, null, null), [1,1,1,1], "\"v1\"");
        using var client = Client();
        await new HttpDownloadTransfer(client).DownloadAsync(new(server.Url, target, 4, "\"v1\"", null), _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal(2, count);
        Assert.Equal(body, await File.ReadAllBytesAsync(target));
    }

    [Fact]
    public async Task SizeMismatchAndExistingFinalFileAreNeverReportedAsComplete()
    {
        await using var fixture = new DownloadFixture();
        await using var server = new LoopbackDownloadServer(async context =>
        {
            context.Response.ContentLength64 = 3;
            await context.Response.OutputStream.WriteAsync(new byte[] { 1, 2, 3 });
        });
        var target = Path.Combine(fixture.Paths.DataDirectory, "mismatch.bin");
        using var client = Client();
        var transfer = new HttpDownloadTransfer(client);
        await Assert.ThrowsAsync<InvalidDataException>(() => transfer.DownloadAsync(
            new(server.Url, target, 5, null, null), _ => Task.CompletedTask, CancellationToken.None));
        Assert.False(File.Exists(target));
        await File.WriteAllBytesAsync(target, [9]);
        await Assert.ThrowsAsync<IOException>(() => transfer.DownloadAsync(
            new(server.Url, target, 3, null, null), _ => Task.CompletedTask, CancellationToken.None));
        Assert.Equal(new byte[] { 9 }, await File.ReadAllBytesAsync(target));
    }

    [Fact]
    public async Task ChunkedDownloadUsesExpectedSizeAndTruncationRemainsPartial()
    {
        await using var fixture = new DownloadFixture();
        await using var server = new LoopbackDownloadServer(async context =>
        {
            context.Response.SendChunked = true;
            await context.Response.OutputStream.WriteAsync(new byte[] { 1, 2, 3 });
        });
        var target = Path.Combine(fixture.Paths.DataDirectory, "short.bin");
        using var client = Client();
        await Assert.ThrowsAsync<DownloadExecutionException>(() => new HttpDownloadTransfer(client).DownloadAsync(
            new(server.Url, target, 5, null, null), _ => Task.CompletedTask, CancellationToken.None));
        Assert.False(File.Exists(target));
        Assert.Equal(3, new FileInfo(DownloadStorage.PartialPath(target)).Length);
    }

    internal static async Task PrefixAsync(TransferRequest request, byte[] bytes, string? etag, bool range = true, bool ready = false)
    {
        await File.WriteAllBytesAsync(DownloadArtifacts.Part(request.TargetPath), bytes);
        await DownloadArtifacts.WriteAsync(request.TargetPath, new(DownloadArtifacts.Key(request), bytes.Length,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), etag, null, range, ready, "本地测试检查点"), CancellationToken.None);
    }
    private static HttpClient Client() => new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.None }) { Timeout = Timeout.InfiniteTimeSpan };
}

internal sealed class LoopbackDownloadServer : IAsyncDisposable
{
    private readonly HttpListener listener = new();
    private readonly CancellationTokenSource stop = new();
    private readonly ConcurrentBag<Task> responses = [];
    private readonly ConcurrentBag<Exception> errors = [];
    private readonly Task loop;
    public string Url { get; }
    public LoopbackDownloadServer(Func<HttpListenerContext, Task> handle)
    {
        var port = new TcpListener(IPAddress.Loopback, 0);
        port.Start();
        var number = ((IPEndPoint)port.LocalEndpoint).Port;
        port.Stop();
        Url = $"http://127.0.0.1:{number}/asset";
        listener.Prefixes.Add($"http://127.0.0.1:{number}/");
        listener.Start();
        loop = Task.Run(async () =>
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    var context = await listener.GetContextAsync().WaitAsync(stop.Token);
                    responses.Add(Task.Run(async () =>
                    {
                        try { await handle(context); }
                        catch (Exception ex) when (ex is IOException or HttpListenerException or ObjectDisposedException) { }
                        catch (Exception ex) { errors.Add(ex); }
                        finally
                        {
                            try { context.Response.Close(); }
                            catch (Exception ex) when (ex is IOException or HttpListenerException or InvalidOperationException) { /* Client cancellation can leave Content-Length deliberately incomplete. */ }
                        }
                    }));
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpListenerException or ObjectDisposedException) { }
        });
    }
    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        listener.Stop();
        await loop;
        await Task.WhenAll(responses);
        listener.Close();
        stop.Dispose();
        if (!errors.IsEmpty) throw new AggregateException(errors);
    }
}
