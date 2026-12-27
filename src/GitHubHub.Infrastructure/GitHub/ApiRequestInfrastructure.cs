using System.Net;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Infrastructure.GitHub;

public sealed class ApiSessionState : IApiSessionState
{
    private readonly object sync = new();
    private readonly Dictionary<string, ApiRateLimit> limits = [];
    private readonly Dictionary<string, DateTimeOffset> blocked = [];
    private int queued, running;
    private string source = "尚未请求";
    private string partition = "";
    public event Action<ApiUsageSnapshot>? Changed;
    public ApiUsageSnapshot Snapshot { get { lock (sync) return SnapshotCore(); } }
    private ApiUsageSnapshot SnapshotCore() => new(queued, running, limits.Values.OrderBy(x => x.Resource).ToArray(), source);
    private void Publish() { try { Changed?.Invoke(SnapshotCore()); } catch { /* Observers must not fail HTTP operations. */ } }
    public void QueueChange(int waiting, int active) { lock (sync) { queued += waiting; running += active; Publish(); } }
    public void Source(string value) { lock (sync) { source = value; Publish(); } }
    public void Partition(string value) { lock (sync) { if (partition == value) return; partition = value; limits.Clear(); blocked.Clear(); Publish(); } }
    public void Observe(HttpResponseMessage response, string fallback)
    {
        lock (sync)
        {
            string? Header(string key) => response.Headers.TryGetValues(key, out var values) ? values.FirstOrDefault() : null;
            int? Number(string key) => int.TryParse(Header(key), out var value) ? value : null;
            var resource = Header("X-RateLimit-Resource") ?? fallback;
            var reset = Unix(Header("X-RateLimit-Reset"));
            if (Number("X-RateLimit-Remaining") is { } remaining)
            {
                limits[resource] = new(resource, remaining, Number("X-RateLimit-Limit"), reset);
                if (remaining == 0 && reset.HasValue) blocked[resource] = reset.Value;
            }
            Publish();
        }
    }
    public void Block(string resource, DateTimeOffset until) { lock (sync) { blocked[resource] = until; Publish(); } }
    public DateTimeOffset? BlockedUntil(string resource) { lock (sync) return blocked.GetValueOrDefault(resource) is var date && date > DateTimeOffset.UtcNow ? date : null; }
    internal static DateTimeOffset? Unix(string? text) => long.TryParse(text, out var seconds) && seconds is >= 0 and <= 253402300799 ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
}
public interface IApiDelay { Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken); }
public sealed class ApiDelay : IApiDelay { public Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken); }

public sealed class ApiRequestQueue(GitHubApiOptions options, ApiSessionState state, IApiDelay delay)
{
    private readonly object sync = new();
    private readonly Queue<Func<Task>> waiting = [];
    private readonly SemaphoreSlim turn = new(1, 1);
    private int active;
    private DateTimeOffset nextSearch;
    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        lock (sync)
        {
            if (waiting.Count >= 128) throw new GitHubApiException(GitHubErrorKind.Unavailable, "API 分页请求队列已满，请稍后重试。");
            waiting.Enqueue(async () =>
            {
                try { cancellationToken.ThrowIfCancellationRequested(); completion.TrySetResult(await action(cancellationToken)); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { completion.TrySetCanceled(cancellationToken); }
                catch (Exception ex) { completion.TrySetException(ex); }
            });
            state.QueueChange(1, 0);
            Pump();
        }
        return await completion.Task;
    }
    private void Pump()
    {
        while (active < options.MaxConcurrency && waiting.Count > 0)
        {
            var work = waiting.Dequeue(); ++active; state.QueueChange(-1, 1);
            _ = Task.Run(async () =>
            {
                try { await work(); }
                finally { lock (sync) { --active; state.QueueChange(0, -1); Pump(); } }
            });
        }
    }
    public async Task WaitTurnAsync(string resource, CancellationToken token)
    {
        await turn.WaitAsync(token);
        try
        {
            var now = DateTimeOffset.UtcNow;
            var until = state.BlockedUntil(resource) ?? now;
            if (until - now > TimeSpan.FromSeconds(options.MaxAutomaticDelaySeconds))
                throw new GitHubApiException(GitHubErrorKind.RateLimited, $"GitHub {resource} 额度已耗尽，可于 {until.ToLocalTime():yyyy-MM-dd HH:mm:ss} 后重试。", retryAtUtc: until);
            if (resource == "search" && nextSearch > until) until = nextSearch;
            if (until > now) await delay.WaitAsync(until - now, token);
            if (resource == "search") nextSearch = DateTimeOffset.UtcNow.AddMilliseconds(options.SearchSpacingMilliseconds);
        }
        finally { turn.Release(); }
    }
}

internal sealed record ApiCacheEntry(byte[] Body, string? ETag, DateTimeOffset? Modified, Dictionary<string, string[]> Headers, DateTimeOffset FreshUntil);
public sealed class ApiResponseCache : IApiCacheControl
{
    private readonly object sync = new();
    private readonly Dictionary<string, ApiCacheEntry> entries = [];
    private readonly Queue<string> order = [];
    internal ApiCacheEntry? Get(string key) { lock (sync) return entries.GetValueOrDefault(key); }
    internal void Put(string key, ApiCacheEntry entry)
    {
        lock (sync)
        {
            if (!entries.ContainsKey(key)) order.Enqueue(key);
            entries[key] = entry;
            while (entries.Count > 128 || entries.Values.Sum(x => (long)x.Body.Length) > 32 * 1024 * 1024)
            {
                if (!order.TryDequeue(out var oldest)) break;
                entries.Remove(oldest);
            }
        }
    }
    public void Clear() { lock (sync) { entries.Clear(); order.Clear(); } }
}
