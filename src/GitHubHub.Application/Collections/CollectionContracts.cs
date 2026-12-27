using GitHubHub.Application.Catalog;
using GitHubHub.Core.Entities;
namespace GitHubHub.Application.Collections;
public enum CollectionSort { Name, Newest, RepositoryCount }
public sealed record CollectionRow(long Id, string Name, string? Description, int Count);
public sealed record CollectionRepository(long Id, string FullName, string? Description, int Stars, int SortOrder);
public sealed record SubscriptionRow(Subscription Settings, string FullName);
public sealed record NoticeRow(ReleaseNotice Notice, string FullName);
public sealed record CollectionTransfer(int SchemaVersion, string Name, string? Description, string[] Repositories);
public interface ICollectionStore
{
    Task<IReadOnlyList<CollectionRow>> ListAsync(string search, CollectionSort sort, CancellationToken token);
    Task<long> SaveAsync(long? id, string name, string? description, CancellationToken token);
    Task DeleteAsync(long id, CancellationToken token);
    Task<IReadOnlyList<CollectionRepository>> ItemsAsync(long id, CancellationToken token);
    Task AddAsync(long id, RepositorySummary repository, CancellationToken token);
    Task RemoveAsync(long id, long repositoryId, CancellationToken token);
    Task MoveAsync(long id, long repositoryId, int direction, CancellationToken token);
    Task<long> ImportAsync(string name, string? description, IReadOnlyList<RepositorySummary> repositories, CancellationToken token);
    Task<IReadOnlyList<SubscriptionRow>> SubscriptionsAsync(CancellationToken token);
    Task SubscribeAsync(RepositorySummary repository, bool prereleases, bool scheduled, int hours, CancellationToken token);
    Task UnsubscribeAsync(long id, CancellationToken token);
    Task RecordCheckAsync(long id, IReadOnlyList<ReleaseInfo>? releases, string? error, DateTime now, CancellationToken token);
    Task<IReadOnlyList<NoticeRow>> NoticesAsync(CancellationToken token);
    Task MarkAsync(long id, bool ignored, CancellationToken token);
}
public interface ICollectionDesktop
{
    Task<bool> ConfirmDeleteAsync(string name);
    Task<string?> ReadImportAsync(CancellationToken token);
    Task<bool> WriteExportAsync(string json, CancellationToken token);
}
