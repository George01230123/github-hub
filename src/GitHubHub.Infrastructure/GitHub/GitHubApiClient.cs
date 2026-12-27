using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Infrastructure.GitHub;

public sealed class GitHubApiClient : IGitHubClient

{
    private readonly GitHubApiTransport transport;
    public GitHubApiClient(GitHubApiTransport transport) { this.transport = transport; }
    public GitHubApiClient(HttpClient client, GitHubApiOptions? options = null)
    {
        options ??= new GitHubApiOptions();
        var state = new ApiSessionState();
        var delay = new ApiDelay();
        transport = new(client, new AnonymousTokenStore(), options, state, new ApiResponseCache(), new ApiRequestQueue(options, state, delay), delay);
    }
    public async Task<string> ResolveCommitAsync(string owner, string name, string reference, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync($"repos/{RepositoryPath(owner, name)}/commits/{Uri.EscapeDataString(reference)}", cancellationToken);
        var dto = await ReadAsync<CommitDto>(response, cancellationToken);
        if (string.IsNullOrWhiteSpace(dto.Sha) || dto.Sha.Length is not (40 or 64) || !dto.Sha.All(Uri.IsHexDigit)) throw InvalidResponse();
        return dto.Sha;
    }
    public async Task<RepositoryFileInfo> GetFileMetadataAsync(string owner, string name, string path, string reference, CancellationToken cancellationToken = default)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(x => x is "." or ".." || x.Contains('\\'))) throw new ArgumentException("无效的单文件路径。");
        using var response = await SendAsync($"repos/{RepositoryPath(owner, name)}/contents/{string.Join("/", segments.Select(Uri.EscapeDataString))}{RefQuery(reference)}", cancellationToken);
        var dto = await ReadAsync<ContentDto>(response, cancellationToken);
        if (dto.Type != "file" || string.IsNullOrWhiteSpace(dto.Name) || dto.Size < 0) throw new GitHubApiException(GitHubErrorKind.Validation, "请选择仓库中的普通单文件。");
        return new(dto.Name, dto.Path, dto.Size);
    }
    public void ClearCache() => transport.ClearCache();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task<RepositorySearchPage> SearchRepositoriesAsync(
        string query, RepositorySort sort = RepositorySort.BestMatch,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        ValidatePage(page, pageSize);
        if ((long)(page - 1) * pageSize >= 1000)
            throw new ArgumentOutOfRangeException(nameof(page), "GitHub 搜索最多可读取前 1000 条结果。");
        var sortQuery = sort switch
        {
            RepositorySort.BestMatch => "",
            RepositorySort.Stars => "&sort=stars&order=desc",
            RepositorySort.Updated => "&sort=updated&order=desc",
            _ => throw new ArgumentOutOfRangeException(nameof(sort))
        };
        using var response = await SendAsync(
            $"search/repositories?q={Uri.EscapeDataString(query.Trim())}&page={page}&per_page={pageSize}{sortQuery}", cancellationToken);
        var data = await ReadAsync<SearchDto>(response, cancellationToken);
        if (data.Items is null || data.TotalCount < 0) throw InvalidResponse();
        var items = data.Items.Select(ToSummary).ToArray();
        return new(items, data.TotalCount, data.IncompleteResults, page, pageSize,
            items.Length > 0 && (long)page * pageSize < Math.Min(data.TotalCount, 1000));
    }

    public async Task<RepositoryDetails> GetRepositoryAsync(string owner, string name, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync($"repos/{RepositoryPath(owner, name)}", cancellationToken);
        var dto = await ReadAsync<RepositoryDto>(response, cancellationToken);
        return new(ToSummary(dto), dto.DefaultBranch, dto.License?.Name, dto.Homepage,
            dto.OpenIssuesCount, dto.SubscribersCount, dto.CreatedAt, dto.PushedAt,
            dto.Size, dto.CloneUrl, dto.Topics ?? []);
    }

    public async Task<ReleasePage> GetReleasesAsync(
        string owner, string name, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        ValidatePage(page, pageSize);
        using var response = await SendAsync($"repos/{RepositoryPath(owner, name)}/releases?page={page}&per_page={pageSize}", cancellationToken);
        var items = await ReadAsync<List<ReleaseDto>>(response, cancellationToken);
        if (items.Any(x => x is null || x.Id <= 0 || string.IsNullOrWhiteSpace(x.TagName))) throw InvalidResponse();
        return new(items.Select(x => new ReleaseInfo(
            x.Id, string.IsNullOrWhiteSpace(x.Name) ? x.TagName : x.Name, x.TagName, x.Body ?? "",
            x.Prerelease, x.Draft, x.PublishedAt, x.HtmlUrl,
            (x.Assets ?? []).Select(a => new ReleaseAssetInfo(a.Id, a.Name, a.Size, a.BrowserDownloadUrl, a.DownloadCount, a.Digest)).ToArray())).ToArray(),
            page, response.Headers.TryGetValues("Link", out var links) && links.Any(x => x.Contains("rel=\"next\"", StringComparison.OrdinalIgnoreCase)));
    }

    public async Task<ReleaseInfo?> GetLatestReleaseAsync(string owner,string name,CancellationToken cancellationToken=default)
    {
        try
        {
            using var response=await SendAsync($"repos/{RepositoryPath(owner,name)}/releases/latest",cancellationToken);
            var x=await ReadAsync<ReleaseDto>(response,cancellationToken);
            if(x.Id<=0||string.IsNullOrWhiteSpace(x.TagName)||x.Draft||x.Prerelease)throw InvalidResponse();
            return new ReleaseInfo(x.Id,string.IsNullOrWhiteSpace(x.Name)?x.TagName:x.Name,x.TagName,x.Body??"",x.Prerelease,x.Draft,x.PublishedAt,x.HtmlUrl,
                (x.Assets??[]).Select(a=>new ReleaseAssetInfo(a.Id,a.Name,a.Size,a.BrowserDownloadUrl,a.DownloadCount,a.Digest)).ToArray());
        }
        catch(GitHubApiException ex) when(ex.Kind==GitHubErrorKind.NotFound){return null;}
    }
    private Task<HttpResponseMessage> SendAsync(string relativeUrl, CancellationToken cancellationToken) => transport.GetAsync(relativeUrl, cancellationToken);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken).ConfigureAwait(false) ?? throw InvalidResponse();
        }
        catch (JsonException ex) { throw new GitHubApiException(GitHubErrorKind.InvalidResponse, "GitHub 返回的数据格式无效，请重试。", innerException: ex); }
    }

    public Task<ReferencePage> GetTagsAsync(string owner, string name, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default) =>
        GetReferencesAsync(owner, name, "tags", page, pageSize, cancellationToken);
    public Task<ReferencePage> GetBranchesAsync(string owner, string name, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default) =>
        GetReferencesAsync(owner, name, "branches", page, pageSize, cancellationToken);
    private async Task<ReferencePage> GetReferencesAsync(string owner, string name, string kind, int page, int pageSize, CancellationToken token)
    {
        ValidatePage(page, pageSize);
        using var response = await SendAsync($"repos/{RepositoryPath(owner, name)}/{kind}?page={page}&per_page={pageSize}", token);
        var rows = await ReadAsync<List<ReferenceDto>>(response, token);
        if (rows.Any(x => x is null || string.IsNullOrWhiteSpace(x.Name) || string.IsNullOrWhiteSpace(x.Commit?.Sha))) throw InvalidResponse();
        return new(rows.Select(x => new RepositoryReference(x.Name, x.Commit!.Sha)).ToArray(), page,
            response.Headers.TryGetValues("Link", out var links) && links.Any(x => x.Contains("rel=\"next\"", StringComparison.OrdinalIgnoreCase)));
    }
    public async Task<IReadOnlyList<RepositoryLanguage>> GetLanguagesAsync(string owner, string name, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync($"repos/{RepositoryPath(owner, name)}/languages", cancellationToken);
        var rows = await ReadAsync<Dictionary<string, long>>(response, cancellationToken);
        if (rows.Any(x => x.Value < 0)) throw InvalidResponse();
        return rows.OrderByDescending(x => x.Value).Select(x => new RepositoryLanguage(x.Key, x.Value)).ToArray();
    }
    public async Task<RepositoryReadme> GetReadmeAsync(string owner, string name, string? reference = null, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync($"repos/{RepositoryPath(owner, name)}/readme" + RefQuery(reference), cancellationToken);
        var dto = await ReadAsync<ContentDto>(response, cancellationToken);
        return new(dto.Path, DecodeText(dto, 512 * 1024));
    }
    public async Task<ContentResult> GetContentsAsync(string owner, string name, string path = "", string? reference = null, CancellationToken cancellationToken = default)
    {
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(x => x is "." or ".." || x.Contains('\\'))) throw new ArgumentException("无效的仓库文件路径。");
        var encoded = string.Join("/", segments.Select(Uri.EscapeDataString));
        using var response = await SendAsync($"repos/{RepositoryPath(owner, name)}/contents" + (encoded.Length > 0 ? "/" + encoded : "") + RefQuery(reference), cancellationToken);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        if (json.RootElement.ValueKind == JsonValueKind.Array)
        {
            var rows = json.RootElement.Deserialize<List<ContentDto>>(JsonOptions) ?? throw InvalidResponse();
            if (rows.Any(x => x is null || string.IsNullOrWhiteSpace(x.Path) || string.IsNullOrWhiteSpace(x.Name))) throw InvalidResponse();
            return new(rows.Select(x => new RepositoryContent(x.Name, x.Path, x.Type, x.Size, x.HtmlUrl)).OrderByDescending(x => x.IsDirectory).ThenBy(x => x.Name).ToArray(), null, true, path);
        }
        if (json.RootElement.ValueKind != JsonValueKind.Object) throw InvalidResponse();
        var file = json.RootElement.Deserialize<ContentDto>(JsonOptions) ?? throw InvalidResponse();
        return new([new(file.Name, file.Path, file.Type, file.Size, file.HtmlUrl)], DecodeText(file, 100 * 1024), false, path);
    }
    private static string RefQuery(string? reference) => string.IsNullOrWhiteSpace(reference) ? "" : "?ref=" + Uri.EscapeDataString(reference);
    private static string DecodeText(ContentDto dto, int max)
    {
        if (dto.Size > max || dto.Encoding != "base64" || dto.Content is null)
            throw new GitHubApiException(GitHubErrorKind.Validation, $"此文件不提供可安全预览的文本或超过 {max / 1024} KiB 限制。");
        try
        {
            var bytes = Convert.FromBase64String(dto.Content);
            if (bytes.Length > max || bytes.Contains((byte)0)) throw new FormatException();
            return new System.Text.UTF8Encoding(false, true).GetString(bytes);
        }
        catch (Exception ex) when (ex is FormatException or System.Text.DecoderFallbackException)
        { throw new GitHubApiException(GitHubErrorKind.Validation, "文件不是可预览的 UTF-8 文本。"); }
    }

    private static RepositorySummary ToSummary(RepositoryDto dto)
    {
        if (dto is null || dto.Id <= 0 || string.IsNullOrWhiteSpace(dto.Owner?.Login) || string.IsNullOrWhiteSpace(dto.Name))
            throw InvalidResponse();
        return new(dto.Id, dto.Owner.Login, dto.Name,
            string.IsNullOrWhiteSpace(dto.FullName) ? $"{dto.Owner.Login}/{dto.Name}" : dto.FullName,
            dto.Description, dto.Language, dto.StargazersCount, dto.ForksCount, dto.HtmlUrl, dto.Archived, dto.UpdatedAt);
    }

    private static GitHubApiException InvalidResponse() => new(GitHubErrorKind.InvalidResponse, "GitHub 返回的数据不完整，请重试。");

    private static void ValidatePage(int page, int pageSize)
    {
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page));
        if (pageSize is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(pageSize));
    }

    private static string RepositoryPath(string owner, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (owner is "." or ".." || name is "." or ".." || owner.IndexOfAny(['/', '\\', '?', '#']) >= 0 || name.IndexOfAny(['/', '\\', '?', '#']) >= 0)
            throw new ArgumentException("仓库地址必须为 owner/repo。");
        return $"{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}";
    }

}
