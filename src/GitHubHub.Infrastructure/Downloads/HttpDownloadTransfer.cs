using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;

namespace GitHubHub.Infrastructure.Downloads;

public sealed class HttpDownloadTransfer : IDownloadTransfer
{
    private readonly HttpClient client;
    private readonly IDownloadFileIo files;
    private readonly ISecureTokenStore tokens;
    private readonly GitHubApiOptions apiOptions;
    private readonly DownloadEngineOptions options;
    public HttpDownloadTransfer(HttpClient client, IDownloadFileIo? files = null, ISecureTokenStore? tokens = null, GitHubApiOptions? apiOptions = null, DownloadEngineOptions? options = null)
    {
        this.client = client; this.files = files ?? new DownloadFileIo();
        this.tokens = tokens ?? new GitHub.AnonymousTokenStore(); this.apiOptions = apiOptions ?? new(); this.options = options ?? new();
    }
    public async Task<TransferRecovery> RecoverAsync(TransferRequest request, CancellationToken token)
    {
        var receipt = await DownloadArtifacts.ReadAsync(request.TargetPath, token);
        var final = request.TargetPath;
        if (receipt?.SourceKey == DownloadArtifacts.Key(request) && receipt.Ready && File.Exists(final)
            && new FileInfo(final).Length == receipt.Length && (await DownloadArtifacts.HashAsync(final, token)).Equals(receipt.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            DownloadArtifacts.CheckExpected(receipt.Sha256, request.ExpectedSha256);
            return new(true, receipt.Length, receipt.Sha256, receipt.Verification, "已重新校验完成文件及提交检查点。");
        }
        var part = DownloadArtifacts.Part(final);
        var length = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (receipt?.SourceKey == DownloadArtifacts.Key(request) && receipt.Length > 0 && receipt.Length <= length
            && (!receipt.Ready || receipt.Length == length))
        {
            await using var input = File.OpenRead(part);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            if (await MatchesPrefixAsync(input, receipt, hash, token))
                return new(false, receipt.Length, Detail: length > receipt.Length
                    ? $"已校验前 {receipt.Length:N0} 字节，断点之后的数据将在恢复时重新下载。"
                    : "检查点与本地临时文件 SHA256 匹配。");
        }
        return new(false, 0, Detail: "临时文件无匹配检查点，恢复将从头下载。");
    }

    private static async Task<bool> MatchesPrefixAsync(Stream stream, FileCheckpoint checkpoint, IncrementalHash hash, CancellationToken token)
    {
        stream.Position = 0;
        var buffer = new byte[65536];
        var remaining = checkpoint.Length;
        while (remaining > 0)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), token);
            if (read == 0) return false;
            hash.AppendData(buffer, 0, read);
            remaining -= read;
        }
        return Convert.ToHexString(hash.GetCurrentHash()).Equals(checkpoint.Sha256, StringComparison.OrdinalIgnoreCase);
    }
    public Task ResetAsync(TransferRequest request, CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        File.Delete(DownloadArtifacts.Part(request.TargetPath));
        File.Delete(DownloadArtifacts.Meta(request.TargetPath));
        File.Delete(DownloadArtifacts.Meta(request.TargetPath) + ".tmp");
    }, token);
    public async Task<TransferResult> DownloadAsync(TransferRequest request, Func<TransferProgress, Task> progress, CancellationToken cancellationToken)
    {
        var recovered = await RecoverAsync(request, cancellationToken);
        if (recovered.Completed) return new(recovered.Bytes, recovered.Sha256, recovered.Verification);
        if (File.Exists(request.TargetPath) || Directory.Exists(request.TargetPath)) throw new IOException("目标已经存在；引擎不会覆盖文件或目录。");
        var partial = DownloadArtifacts.Part(request.TargetPath);
        var checkpoint = await DownloadArtifacts.ReadAsync(request.TargetPath, cancellationToken);
        var offset = recovered.Bytes;
        if (checkpoint?.Ready == true && offset == checkpoint.Length && checkpoint.SourceKey == DownloadArtifacts.Key(request)
            && File.Exists(partial) && await DownloadArtifacts.HashAsync(partial, cancellationToken) == checkpoint.Sha256)
        {
            DownloadArtifacts.CheckExpected(checkpoint.Sha256, request.ExpectedSha256);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(partial, request.TargetPath, false);
            return new(offset, checkpoint.Sha256, checkpoint.Verification);
        }
        var tag = StrongTag(checkpoint?.ETag);
        var resume = offset > 0 && checkpoint?.RangeSupported == true && (tag is not null || checkpoint.LastModifiedUtc.HasValue);
        var detail = resume ? "本地哈希匹配，正在请求服务器确认断点。" : offset > 0 ? "服务器未确认可靠断点支持，已从头下载。" : "正在下载。";
        if (!resume) offset = 0;
        using var headers = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        headers.CancelAfter(TimeSpan.FromSeconds(options.HeaderTimeoutSeconds));
        HttpResponseMessage response;
        try { response = await SendAsync(request, offset, checkpoint, headers.Token); }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested) { throw new DownloadExecutionException("连接或重定向超时。", true, inner: ex); }
        catch (HttpRequestException ex) { throw new DownloadExecutionException("无法连接下载源。", true, inner: ex); }
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && offset > 0)
        {
            response.Dispose(); offset = 0; detail = "服务器拒绝 Range，重新下载完整内容。";
            headers.CancelAfter(TimeSpan.FromSeconds(options.HeaderTimeoutSeconds));
            try { response = await SendAsync(request, 0, null, headers.Token); }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested) { throw new DownloadExecutionException("重新连接超时。", true, inner: ex); }
            catch (HttpRequestException ex) { throw new DownloadExecutionException("重新连接失败。", true, inner: ex); }
        }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                using var errorDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                errorDeadline.CancelAfter(TimeSpan.FromSeconds(options.IdleTimeoutSeconds));
                try { throw await ErrorAsync(response, errorDeadline.Token); }
                catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested) { throw new DownloadExecutionException("读取服务器错误响应超时。", true, inner: ex); }
            }
            if (response.Content.Headers.ContentEncoding.Any(x => !x.Equals("identity", StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException("服务器返回压缩传输，不能可靠拼接断点。");
            long? total;
            var newTag = StrongTag(response.Headers.ETag?.ToString())?.ToString();
            var modified = response.Content.Headers.LastModified?.UtcDateTime;
            if (response.StatusCode == HttpStatusCode.PartialContent)
            {
                var range = response.Content.Headers.ContentRange;
                if (range is null || range.Unit != "bytes" || range.From != offset || !range.To.HasValue || !range.Length.HasValue
                    || range.To != range.Length - 1 || range.To < range.From
                    || response.Content.Headers.ContentLength is { } length && length != range.To - range.From + 1)
                    throw new InvalidDataException("服务器返回无效 Content-Range；未拼接文件。");
                if (offset > 0 && (tag is not null ? newTag != tag.ToString() : modified != checkpoint?.LastModifiedUtc))
                    throw new InvalidDataException("断点资源标识不匹配；未拼接文件，请从头重试。");
                total = range.Length; detail = offset > 0 ? "服务器 206 和资源标识已确认，正在续传。" : detail;
            }
            else if (response.StatusCode == HttpStatusCode.OK)
            {
                if (offset > 0) detail = "服务器未接受断点，已从头下载。";
                offset = 0; total = response.Content.Headers.ContentLength ?? request.ExpectedBytes;
            }
            else throw new InvalidDataException("未收到完整文件或有效 Range 响应。");
            if (request.ExpectedBytes.HasValue && total.HasValue && total != request.ExpectedBytes) throw new InvalidDataException("文件大小与所选来源元数据不符。");
            await files.EnsureSpaceAsync(request.TargetPath, total.HasValue ? total - offset : null, cancellationToken);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var output = await files.OpenWriteAsync(partial, offset > 0, cancellationToken);
            if (offset > 0)
            {
                // Recheck under the exclusive handle before discarding an uncheckpointed crash tail.
                if (checkpoint!.Length != offset || checkpoint.SourceKey != DownloadArtifacts.Key(request)
                    || !await MatchesPrefixAsync(output, checkpoint, hash, cancellationToken))
                    throw new IOException("临时文件在续传前发生变化，请重新检查后重试。");
                cancellationToken.ThrowIfCancellationRequested();
                if (output.Length > offset) output.SetLength(offset);
            }
            var supportsRange = response.StatusCode == HttpStatusCode.PartialContent || response.Headers.AcceptRanges.Contains("bytes", StringComparer.OrdinalIgnoreCase);
            var received = offset; var clock = Stopwatch.StartNew(); var sampleAt = clock.Elapsed; var sampleBytes = received;
            async Task CheckpointAsync(bool ready = false, string? verification = null)
            {
                await output.FlushAsync(cancellationToken);
                await DownloadArtifacts.WriteAsync(request.TargetPath, new(DownloadArtifacts.Key(request), received, Convert.ToHexString(hash.GetCurrentHash()), newTag, modified, supportsRange, ready, verification), cancellationToken);
            }
            await CheckpointAsync();
            await progress(new(received, total, newTag, modified, 0, detail));
            var ready = false;
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            try
            {
                idle.CancelAfter(TimeSpan.FromSeconds(options.IdleTimeoutSeconds));
                await using var input = await response.Content.ReadAsStreamAsync(idle.Token);
                var buffer = new byte[65536];
                while (true)
                {
                    idle.CancelAfter(TimeSpan.FromSeconds(options.IdleTimeoutSeconds));
                    int read;
                    try { read = await input.ReadAsync(buffer, idle.Token); }
                    catch (IOException ex) { throw new DownloadExecutionException("连接中断，重试时将重新校验断点。", true, inner: ex); }
                    if (read == 0) break;
                    if (total.HasValue && received + read > total) throw new InvalidDataException("收到的数据超过声明长度。");
                    await output.WriteAsync(buffer.AsMemory(0, read), idle.Token);
                    hash.AppendData(buffer, 0, read); received += read;
                    if (clock.Elapsed - sampleAt >= TimeSpan.FromMilliseconds(250))
                    {
                        var speed = (received - sampleBytes) / Math.Max(.001, (clock.Elapsed - sampleAt).TotalSeconds);
                        await CheckpointAsync(); await progress(new(received, total, newTag, modified, speed, detail));
                        sampleAt = clock.Elapsed; sampleBytes = received;
                    }
                }
                if (total.HasValue && received != total || request.ExpectedBytes.HasValue && received != request.ExpectedBytes)
                    throw new DownloadExecutionException("响应提前结束，文件不完整。", true);
                await progress(new(received, total ?? received, newTag, modified, 0, "正在计算 SHA256 并校验文件。", DownloadStatus.Verifying));
                var actual = Convert.ToHexString(hash.GetCurrentHash());
                DownloadArtifacts.CheckExpected(actual, request.ExpectedSha256);
                var verification = DownloadArtifacts.Verification(request.ExpectedSha256, request.HashSource);
                await output.FlushAsync(cancellationToken);
                await output.DisposeAsync();
                var storedHash = await DownloadArtifacts.HashAsync(partial, cancellationToken);
                if (!storedHash.Equals(actual, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("磁盘文件 SHA256 与实际接收字节不符，未提交文件。");
                DownloadArtifacts.CheckExpected(storedHash, request.ExpectedSha256);
                await DownloadArtifacts.WriteAsync(request.TargetPath, new(DownloadArtifacts.Key(request), received, storedHash, newTag, modified, supportsRange, true, verification), cancellationToken);
                ready = true;
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(partial, request.TargetPath, false);
                return new(received, actual, verification);
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            { throw new DownloadExecutionException("下载流闲置超时。", true, inner: ex); }
            finally
            {
                // Capture an exact matching prefix even when pause happens between throttled UI samples.
                try { if (!ready) { await output.FlushAsync(CancellationToken.None); await DownloadArtifacts.WriteAsync(request.TargetPath, new(DownloadArtifacts.Key(request), received, Convert.ToHexString(hash.GetCurrentHash()), newTag, modified, supportsRange, false, null), CancellationToken.None); } }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException) { /* Invalid checkpoint is rejected on recovery; keep original transfer error. */ }
            }
        }
    }
    private async Task<HttpResponseMessage> SendAsync(TransferRequest request, long offset, FileCheckpoint? checkpoint, CancellationToken token)
    {
        var uri = new Uri(request.RequestUrl ?? request.SourceUrl);
        for (var redirects = 0; redirects <= 10; redirects++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Get, uri);
            message.Headers.AcceptEncoding.ParseAdd("identity");
            message.Headers.UserAgent.ParseAdd("GitHubHub/0.5");
            if (uri.Host == "api.github.com")
            {
                var credential = await tokens.ReadAsync(token);
                if (credential.Secret is { } secret) { if (secret.Any(x => !(char.IsAsciiLetterOrDigit(x) || x == '_'))) throw new DownloadExecutionException("GitHub Token 格式无效。"); message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret); }
                message.Headers.Add("X-GitHub-Api-Version", apiOptions.ApiVersion);
                message.Headers.Accept.ParseAdd(request.Kind == DownloadKind.RepositoryFile ? "application/vnd.github.raw+json" : request.Kind == DownloadKind.RepositoryZip ? "application/vnd.github+json" : "application/octet-stream");
            }
            if (offset > 0)
            {
                message.Headers.Range = new RangeHeaderValue(offset, null);
                message.Headers.IfRange = StrongTag(checkpoint?.ETag) is { } tag ? new RangeConditionHeaderValue(tag) : new RangeConditionHeaderValue(new DateTimeOffset(DateTime.SpecifyKind(checkpoint!.LastModifiedUtc!.Value, DateTimeKind.Utc)));
            }
            var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            var location = response.Headers.Location; response.Dispose();
            if (location is null) throw new DownloadExecutionException("下载重定向缺少目标。");
            uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
            var host = uri.Host;
            if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0
                || !(host is "github.com" or "api.github.com" or "codeload.github.com" || host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
                throw new DownloadExecutionException("已阻止离开受信 GitHub 下载主机的重定向。");
        }
        throw new DownloadExecutionException("下载重定向次数过多。");
    }
    private static EntityTagHeaderValue? StrongTag(string? text) => EntityTagHeaderValue.TryParse(text, out var value) && !value.IsWeak ? value : null;
    private static async Task<DownloadExecutionException> ErrorAsync(HttpResponseMessage response, CancellationToken token)
    {
        var code = (int)response.StatusCode;
        var limited = code == 429 || code == 403 && (response.Headers.TryGetValues("X-RateLimit-Remaining", out var value) && value.Contains("0") || response.Headers.RetryAfter is not null);
        if (code == 403 && !limited)
        {
            await using var errorStream = await response.Content.ReadAsStreamAsync(token);
            var buffer = new byte[16384]; var count = 0;
            while (count < buffer.Length) { var read = await errorStream.ReadAsync(buffer.AsMemory(count), token); if (read == 0) break; count += read; }
            var body = System.Text.Encoding.UTF8.GetString(buffer, 0, count);
            limited = body.Contains("rate limit", StringComparison.OrdinalIgnoreCase);
        }
        var retryAt = response.Headers.RetryAfter?.Date;
        if (response.Headers.RetryAfter?.Delta is { } delta) retryAt = DateTimeOffset.UtcNow.Add(delta);
        if (limited && retryAt is null && response.Headers.TryGetValues("X-RateLimit-Reset", out var reset)) retryAt = GitHub.ApiSessionState.Unix(reset.FirstOrDefault());
        if (limited) retryAt ??= DateTimeOffset.UtcNow.AddMinutes(1);
        return new(limited ? $"下载源限流（HTTP {code}），请在 {retryAt?.ToLocalTime():yyyy-MM-dd HH:mm:ss} 后重试。"
            : code is 401 or 403 ? "下载源拒绝访问；请检查权限，不会绕过访问限制。" : code == 404 ? "下载源不存在或当前身份无权访问（404）。" : $"下载源返回 HTTP {code}。",
            limited || code >= 500 || code == 408, code, retryAt);
    }
}
