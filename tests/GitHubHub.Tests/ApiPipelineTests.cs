using System.Net;
using System.Security;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Infrastructure.GitHub;
using Xunit;
namespace GitHubHub.Tests;

public sealed class ApiPipelineTests
{
    [Fact]
    public async Task CacheRevalidationPreservesBodyAndPaginationAndReportsQuota()
    {
        var requests = 0;
        var state = new ApiSessionState();
        using var http = Client((request, _) =>
        {
            var response = ++requests == 1 ? Json("[{\"name\":\"v1\",\"commit\":{\"sha\":\"abc\"}}]") : new HttpResponseMessage(HttpStatusCode.NotModified);
            if (requests > 1) Assert.Equal("\"etag-1\"", request.Headers.IfNoneMatch.Single().ToString());
            response.Headers.TryAddWithoutValidation("ETag", "\"etag-1\"");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", requests == 1 ? "59" : "58");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Limit", "60");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", "2000000000");
            if (requests == 1) response.Headers.TryAddWithoutValidation("Link", "<https://api.github.com/x?page=2>; rel=\"next\"");
            return Task.FromResult(response);
        });
        var api = Api(http, new GitHubApiOptions { CacheSeconds = 0, SearchSpacingMilliseconds = 0 }, state: state);
        var first = await api.GetTagsAsync("o", "r");
        var second = await api.GetTagsAsync("o", "r");
        Assert.Equal(first.Items[0], second.Items[0]);
        Assert.True(second.HasNextPage);
        Assert.Equal(2, requests);
        Assert.Contains("304", state.Snapshot.LastSource);
        Assert.Equal(58, Assert.Single(state.Snapshot.Limits).Remaining);
    }

    [Fact]
    public async Task FreshCacheAvoidsNetworkAndTokenRevisionIsolatesResponses()
    {
        var vault = new MemoryTokenStore();
        var cache = new ApiResponseCache(); var state = new ApiSessionState();
        var calls = 0;
        using var http = Client((request, _) =>
        {
            calls++;
            Assert.Equal(vault.Secret, request.Headers.Authorization?.Parameter);
            return Task.FromResult(Json("{\"C#\":42}"));
        });
        var api = Api(http, new GitHubApiOptions { CacheSeconds = 60 }, vault, cache, state);
        await api.GetLanguagesAsync("o", "r");
        await api.GetLanguagesAsync("o", "r");
        Assert.Equal(1, calls);
        using var secret = Secure("github_pat_test");
        await vault.SaveAsync(secret);
        await api.GetLanguagesAsync("o", "r");
        Assert.Equal(2, calls);
        await vault.DeleteAsync();
        await api.GetLanguagesAsync("o", "r");
        Assert.Equal(3, calls);
        Assert.DoesNotContain("github_pat_test", (await vault.ReadAsync()).ToString());
    }

    [Fact]
    public async Task RetryAfterIsHonoredAndServerErrorsUseExponentialBackoff()
    {
        var delay = new RecordedDelay();
        var attempts = 0;
        using var http = Client((_, _) =>
        {
            var response = ++attempts < 3 ? Json("{}", 503) : Json("{}");
            return Task.FromResult(response);
        });
        await Api(http, new GitHubApiOptions { MaxRetries = 2 }, delay: delay).GetLanguagesAsync("o", "r");
        Assert.Equal(3, attempts);
        Assert.InRange(delay.Waits[0].TotalSeconds, 1, 1.3);
        Assert.InRange(delay.Waits[1].TotalSeconds, 2, 2.3);

        attempts = 0; delay.Waits.Clear();
        using var limited = Client((_, _) =>
        {
            var response = ++attempts == 1 ? Json("{}", 429) : Json("{}");
            if (attempts == 1) response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
            return Task.FromResult(response);
        });
        await Api(limited, new GitHubApiOptions { MaxRetries = 1 }, delay: delay).GetLanguagesAsync("o", "r");
        Assert.Contains(delay.Waits, x => x.TotalSeconds >= 1.8);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task LongRateLimitBlocksWithoutEarlyRetryAndCancellationStopsBackoff()
    {
        var calls = 0; var state = new ApiSessionState();
        using var http = Client((_, _) =>
        {
            calls++; var response = Json("{\"message\":\"secondary rate limit\"}", 403);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(5));
            return Task.FromResult(response);
        });
        var api = Api(http, new GitHubApiOptions(), state: state, delay: new RecordedDelay());
        var error = await Assert.ThrowsAsync<GitHubApiException>(() => api.GetLanguagesAsync("o", "r"));
        Assert.Equal(GitHubErrorKind.RateLimited, error.Kind);
        await Assert.ThrowsAsync<GitHubApiException>(() => api.GetLanguagesAsync("o", "r"));
        Assert.Equal(1, calls);

        using var cancel = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellingDelay = new CallbackDelay(async (_, token) => { entered.SetResult(); await Task.Delay(Timeout.Infinite, token); });
        using var server = Client((_, _) => Task.FromResult(Json("{}", 503)));
        var task = Api(server, new GitHubApiOptions(), delay: cancellingDelay).GetLanguagesAsync("o", "r", cancel.Token);
        await entered.Task; cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Fact]
    public async Task PaginationQueueIsFifoBoundedAndSkipsCancelledWork()
    {
        var options = new GitHubApiOptions { MaxConcurrency = 1, SearchSpacingMilliseconds = 0 };
        var queue = new ApiRequestQueue(options, new ApiSessionState(), new RecordedDelay());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<int>();
        var first = queue.ExecuteAsync(async _ => { entered.SetResult(); await finish.Task; order.Add(1); return 1; }, CancellationToken.None);
        await entered.Task;
        using var cancel = new CancellationTokenSource();
        var cancelled = queue.ExecuteAsync(_ => { order.Add(99); return Task.FromResult(99); }, cancel.Token);
        var second = queue.ExecuteAsync(_ => { order.Add(2); return Task.FromResult(2); }, CancellationToken.None);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        finish.SetResult();
        await Task.WhenAll(first, second);
        Assert.Equal(new[] { 1, 2 }, order);
    }

    [Fact]
    public async Task RequestConcurrencyNeverExceedsConfiguration()
    {
        var queue = new ApiRequestQueue(new GitHubApiOptions { MaxConcurrency = 2 }, new ApiSessionState(), new RecordedDelay());
        var active = 0; var maximum = 0;
        await Task.WhenAll(Enumerable.Range(0, 10).Select(index => queue.ExecuteAsync(async _ =>
        {
            var now = Interlocked.Increment(ref active);
            InterlockedExtensions.Max(ref maximum, now);
            await Task.Delay(15);
            Interlocked.Decrement(ref active);
            return index;
        }, CancellationToken.None)));
        Assert.Equal(2, maximum);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"C#\":-1}")]
    [InlineData("garbage")]
    public async Task InvalidLanguageResponsesAreErrorsNotInventedResults(string body)
    {
        using var http = Client((_, _) => Task.FromResult(Json(body)));
        await Assert.ThrowsAsync<GitHubApiException>(() => Api(http, new GitHubApiOptions { MaxRetries = 0 }).GetLanguagesAsync("o", "r"));
    }

    private static GitHubApiClient Api(HttpClient http, GitHubApiOptions options, ISecureTokenStore? vault = null, ApiResponseCache? cache = null, ApiSessionState? state = null, IApiDelay? delay = null)
    {
        state ??= new ApiSessionState(); delay ??= new RecordedDelay();
        return new GitHubApiClient(new GitHubApiTransport(http, vault ?? new AnonymousTokenStore(), options, state, cache ?? new ApiResponseCache(), new ApiRequestQueue(options, state, delay), delay));
    }
    internal static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => new(new TestHandler(send)) { Timeout = Timeout.InfiniteTimeSpan };
    internal static HttpResponseMessage Json(string body, int status = 200) => new((HttpStatusCode)status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
    internal static SecureString Secure(string text) { var result = new SecureString(); foreach (var value in text) result.AppendChar(value); result.MakeReadOnly(); return result; }
    private sealed class TestHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken); }
}
internal sealed class RecordedDelay : IApiDelay
{
    public List<TimeSpan> Waits { get; } = [];
    public Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken) { cancellationToken.ThrowIfCancellationRequested(); Waits.Add(delay); return Task.CompletedTask; }
}
internal sealed class CallbackDelay(Func<TimeSpan, CancellationToken, Task> action) : IApiDelay
{ public Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken) => action(delay, cancellationToken); }
internal sealed class MemoryTokenStore : ISecureTokenStore
{
    public string? Secret { get; private set; }
    public long Revision { get; private set; }
    public Task<TokenSnapshot> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(new TokenSnapshot(Secret, Revision));
    public Task SaveAsync(SecureString token, CancellationToken cancellationToken = default)
    {
        var pointer = System.Runtime.InteropServices.Marshal.SecureStringToCoTaskMemUnicode(token);
        try { Secret = System.Runtime.InteropServices.Marshal.PtrToStringUni(pointer); ++Revision; }
        finally { System.Runtime.InteropServices.Marshal.ZeroFreeCoTaskMemUnicode(pointer); }
        return Task.CompletedTask;
    }
    public Task DeleteAsync(CancellationToken cancellationToken = default) { Secret = null; ++Revision; return Task.CompletedTask; }
}
