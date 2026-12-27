using System.Security;
using GitHubHub.Application.Catalog;
namespace GitHubHub.Application.Abstractions;

public sealed record GitHubApiOptions
{
    public string ApiVersion { get; init; } = "2026-03-10";
    public int MaxConcurrency { get; init; } = 3;
    public int TimeoutSeconds { get; init; } = 30;
    public int CacheSeconds { get; init; } = 60;
    public int MaxRetries { get; init; } = 2;
    public int MaxAutomaticDelaySeconds { get; init; } = 15;
    public int SearchSpacingMilliseconds { get; init; } = 6500;
}
public sealed record TokenSnapshot(string? Secret, long Revision) { public override string ToString() => $"TokenSnapshot(HasToken={Secret is not null}, Revision={Revision})"; }
public interface ISecureTokenStore
{
    long Revision { get; }
    Task<TokenSnapshot> ReadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(SecureString token, CancellationToken cancellationToken = default);
    Task DeleteAsync(CancellationToken cancellationToken = default);
}
public sealed record ApiRateLimit(string Resource, int? Remaining, int? Limit, DateTimeOffset? ResetUtc);
public sealed record ApiUsageSnapshot(int Queued, int InFlight, IReadOnlyList<ApiRateLimit> Limits, string LastSource);
public interface IApiSessionState { event Action<ApiUsageSnapshot>? Changed; ApiUsageSnapshot Snapshot { get; } }
public interface IApiCacheControl { void Clear(); }
public interface IDiscoveryLibrary
{
    Task<IReadOnlyList<SearchHistoryItem>> GetHistoryAsync(CancellationToken cancellationToken = default);
    Task RememberAsync(string query, RepositorySort sort, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RepositorySummary>> GetFavoritesAsync(CancellationToken cancellationToken = default);
    Task SaveFavoriteAsync(RepositorySummary repository, CancellationToken cancellationToken = default);
    Task RemoveFavoriteAsync(long githubId, CancellationToken cancellationToken = default);
    Task ClearHistoryAsync(CancellationToken cancellationToken = default);
}
