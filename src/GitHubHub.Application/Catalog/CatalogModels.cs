namespace GitHubHub.Application.Catalog;

public sealed record RepositorySummary(
    long Id, string Owner, string Name, string FullName, string? Description,
    string? Language, int Stars, int Forks, string HtmlUrl, bool Archived, DateTimeOffset UpdatedAt);

public sealed record RepositoryDetails(
    RepositorySummary Repository, string DefaultBranch, string? License, string? Homepage,
    int OpenIssues, int Subscribers, DateTimeOffset CreatedAt, DateTimeOffset? PushedAt,
    long SizeKb, string CloneUrl, IReadOnlyList<string> Topics);

public sealed record ReleaseAssetInfo(long Id, string Name, long Size, string DownloadUrl, int DownloadCount, string? Digest = null, bool PublicPage = false);

public interface IPublicReleaseReader
{
    Task<ReleaseInfo> ReadAsync(string repository, CancellationToken token);
}
public sealed record ReleaseInfo(
    long Id, string Name, string TagName, string Body, bool IsPrerelease, bool IsDraft,
    DateTimeOffset? PublishedAt, string HtmlUrl, IReadOnlyList<ReleaseAssetInfo> Assets)
{
    public string Channel => IsDraft ? "草稿" : IsPrerelease ? "预发布" : "正式版";
}
public sealed record RepositorySearchPage(
    IReadOnlyList<RepositorySummary> Items, int TotalCount, bool IncompleteResults,
    int Page, int PageSize, bool HasNextPage);
public sealed record ReleasePage(IReadOnlyList<ReleaseInfo> Items, int Page, bool HasNextPage);
public enum RepositorySort { BestMatch, Stars, Updated }
public sealed record SortOption(RepositorySort Value, string Label);

public enum GitHubErrorKind { NotFound, RateLimited, Unauthorized, Forbidden, Validation, Unavailable, InvalidResponse }
public sealed class GitHubApiException(
    GitHubErrorKind kind, string message, int? statusCode = null,
    DateTimeOffset? retryAtUtc = null, Exception? innerException = null)
    : Exception(message, innerException)
{
    public GitHubErrorKind Kind { get; } = kind;
    public int? StatusCode { get; } = statusCode;
    public DateTimeOffset? RetryAtUtc { get; } = retryAtUtc;
}

public interface IInstalledCatalog
{
    Task<IReadOnlyDictionary<string,string>> ReadAsync(CancellationToken token);
}
