using System.Net;
using System.Net.Http.Headers;
using System.Security;
using System.Text.Json;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Infrastructure.GitHub;

public sealed class AnonymousTokenStore : ISecureTokenStore
{
    public long Revision => 0;
    public Task<TokenSnapshot> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(new TokenSnapshot(null, 0));
    public Task SaveAsync(SecureString token, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

public sealed class GitHubApiTransport(
    HttpClient client, ISecureTokenStore tokens, GitHubApiOptions options,
    ApiSessionState state, ApiResponseCache cache, ApiRequestQueue queue, IApiDelay delay)
{
    public void ClearCache() => cache.Clear();
    public Task<HttpResponseMessage> GetAsync(string relative, CancellationToken cancellationToken)
    {
        if (relative.StartsWith('/') || Uri.TryCreate(relative, UriKind.Absolute, out _)) throw new ArgumentException("只能请求 GitHub API 相对路径。");
        return queue.ExecuteAsync(async token =>
        {
            var identity = await tokens.ReadAsync(token);
            var partition = (identity.Secret is null ? "anon:" : "auth:") + identity.Revision;
            state.Partition(partition);
            var key = partition + "|" + options.ApiVersion + "|" + relative;
            var cached = cache.Get(key);
            if (cached is not null && cached.FreshUntil > DateTimeOffset.UtcNow)
            {
                state.Source("内存缓存（有时效）");
                return Response(cached);
            }
            var resource = relative.StartsWith("search/", StringComparison.Ordinal) ? "search" : "core";
            for (var attempt = 0; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                if (identity.Revision != tokens.Revision) throw new GitHubApiException(GitHubErrorKind.Unauthorized, "身份配置已更改，请重新请求。");
                await queue.WaitTurnAsync(resource, token);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("https://api.github.com/" + relative));
                    request.Headers.UserAgent.ParseAdd("GitHubHub/0.4");
                    request.Headers.Accept.ParseAdd("application/vnd.github+json");
                    request.Headers.Add("X-GitHub-Api-Version", options.ApiVersion);
                    if (identity.Secret is not null)
                    {
                        if (identity.Secret.Any(x => !(char.IsAsciiLetterOrDigit(x) || x == '_'))) throw new GitHubApiException(GitHubErrorKind.Unauthorized, "已保存 Token 格式无效，请在设置中重新配置。");
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", identity.Secret);
                    }
                    if (cached?.ETag is not null) request.Headers.TryAddWithoutValidation("If-None-Match", cached.ETag);
                    else if (cached?.Modified is not null) request.Headers.IfModifiedSince = cached.Modified;
                    using var response = await SendFollowingSafeRedirectsAsync(request, deadline.Token).ConfigureAwait(false);
                    state.Observe(response, resource);
                    if (response.StatusCode == HttpStatusCode.NotModified)
                    {
                        if (cached is null) throw new GitHubApiException(GitHubErrorKind.InvalidResponse, "GitHub 返回了无法匹配缓存的 304 响应。");
                        cached = cached with { FreshUntil = DateTimeOffset.UtcNow.AddSeconds(options.CacheSeconds) };
                        if (identity.Revision != tokens.Revision) throw new GitHubApiException(GitHubErrorKind.Unauthorized, "身份配置已更改，请重试。");
                        cache.Put(key, cached); state.Source("304 条件请求已验证");
                        return Response(cached);
                    }
                    var body = await ReadBoundedAsync(response, deadline.Token).ConfigureAwait(false);
                    if (response.IsSuccessStatusCode)
                    {
                        try { using var json = JsonDocument.Parse(body); }
                        catch (JsonException ex) { throw new GitHubApiException(GitHubErrorKind.InvalidResponse, "GitHub 返回了无效 JSON。", innerException: ex); }
                        if (identity.Revision != tokens.Revision) throw new GitHubApiException(GitHubErrorKind.Unauthorized, "身份配置已更改，请重试。");
                        var headers = response.Headers.ToDictionary(x => x.Key, x => x.Value.ToArray(), StringComparer.OrdinalIgnoreCase);
                        cached = new(body, response.Headers.ETag?.ToString(), response.Content.Headers.LastModified, headers,
                            DateTimeOffset.UtcNow.AddSeconds(relative.StartsWith("search/", StringComparison.Ordinal) ? Math.Min(30, options.CacheSeconds) : options.CacheSeconds));
                        cache.Put(key, cached); state.Source("GitHub 实时网络");
                        return Response(cached);
                    }
                    var error = Error(response, body);
                    if ((error.Kind == GitHubErrorKind.RateLimited || error.Kind == GitHubErrorKind.Unavailable && ((int)response.StatusCode >= 500 || (int)response.StatusCode == 408)) && attempt < options.MaxRetries)
                    {
                        var backoff = TimeSpan.FromSeconds(Math.Pow(2, attempt) + Random.Shared.NextDouble() * .25);
                        if (error.Kind == GitHubErrorKind.RateLimited)
                        {
                            var until = error.RetryAtUtc ?? DateTimeOffset.UtcNow.AddSeconds(60);
                            state.Block(resource, until);
                            if (until - DateTimeOffset.UtcNow > TimeSpan.FromSeconds(options.MaxAutomaticDelaySeconds)) throw error;
                            if (until > DateTimeOffset.UtcNow && until - DateTimeOffset.UtcNow > backoff) backoff = until - DateTimeOffset.UtcNow;
                        }
                        await delay.WaitAsync(backoff, token);
                        continue;
                    }
                    if (error.Kind == GitHubErrorKind.RateLimited) state.Block(resource, error.RetryAtUtc ?? DateTimeOffset.UtcNow.AddSeconds(60));
                    throw error;
                }
                catch (OperationCanceledException ex) when (!token.IsCancellationRequested)
                {
                    if (attempt >= options.MaxRetries) throw new TimeoutException("GitHub API 请求超时，请重试。", ex);
                    await delay.WaitAsync(TimeSpan.FromSeconds(Math.Pow(2, attempt)), token);
                }
                catch (HttpRequestException) when (attempt < options.MaxRetries)
                {
                    await delay.WaitAsync(TimeSpan.FromSeconds(Math.Pow(2, attempt)), token);
                }
            }
        }, cancellationToken);
    }
    private async Task<HttpResponseMessage> SendFollowingSafeRedirectsAsync(HttpRequestMessage original, CancellationToken token)
    {
        var uri = original.RequestUri!;
        for (var count = 0; count <= 3; count++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            foreach (var header in original.Headers) request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 307 or 308)) return response;
            var location = response.Headers.Location;
            response.Dispose();
            if (location is null) throw new GitHubApiException(GitHubErrorKind.InvalidResponse, "GitHub 重定向缺少地址。");
            uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
            if (uri.Scheme != "https" || uri.Host != "api.github.com" || !uri.IsDefaultPort || uri.UserInfo.Length != 0)
                throw new GitHubApiException(GitHubErrorKind.Forbidden, "已阻止离开 GitHub API 源站的重定向。");
        }
        throw new GitHubApiException(GitHubErrorKind.Unavailable, "GitHub API 重定向过多。");
    }
    private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, CancellationToken token)
    {
        const int max = 4 * 1024 * 1024;
        if (response.Content.Headers.ContentLength > max) throw new GitHubApiException(GitHubErrorKind.InvalidResponse, "API 响应过大，已停止读取。");
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var output = new MemoryStream();
        var buffer = new byte[16384];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, token);
            if (read == 0) break;
            if (output.Length + read > max) throw new GitHubApiException(GitHubErrorKind.InvalidResponse, "API 响应过大，已停止读取。");
            await output.WriteAsync(buffer.AsMemory(0, read), token);
        }
        return output.ToArray();
    }
    private static HttpResponseMessage Response(ApiCacheEntry entry)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(entry.Body) };
        response.Content.Headers.ContentType = new("application/json");
        foreach (var header in entry.Headers) response.Headers.TryAddWithoutValidation(header.Key, header.Value);
        return response;
    }
    private static GitHubApiException Error(HttpResponseMessage response, byte[] body)
    {
        var code = (int)response.StatusCode;
        var limited = code == 429 || code == 403 &&
            (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) && remaining.Contains("0")
             || response.Headers.RetryAfter is not null || System.Text.Encoding.UTF8.GetString(body).Contains("rate limit", StringComparison.OrdinalIgnoreCase));
        if (limited)
        {
            var until = response.Headers.RetryAfter?.Date;
            if (response.Headers.RetryAfter?.Delta is { } delta) until = DateTimeOffset.UtcNow.Add(delta);
            if (until is null && response.Headers.TryGetValues("X-RateLimit-Reset", out var values)) until = ApiSessionState.Unix(values.FirstOrDefault());
            until ??= DateTimeOffset.UtcNow.AddSeconds(60);
            return new(GitHubErrorKind.RateLimited, $"GitHub API 已限流，可于 {until.Value.ToLocalTime():yyyy-MM-dd HH:mm:ss} 后重试。", code, until);
        }
        return code switch
        {
            404 => new(GitHubErrorKind.NotFound, "仓库、文件或 README 不存在，或当前身份没有权限。", code),
            401 => new(GitHubErrorKind.Unauthorized, "GitHub Token 无效或已过期；可在设置中删除 Token 后使用匿名模式。", code),
            403 => new(GitHubErrorKind.Forbidden, "GitHub 拒绝访问，请检查仓库权限。", code),
            400 or 422 => new(GitHubErrorKind.Validation, "搜索条件无效，请检查 GitHub 搜索语法。", code),
            _ => new(GitHubErrorKind.Unavailable, $"GitHub API 暂不可用（HTTP {code}）。", code)
        };
    }
}
