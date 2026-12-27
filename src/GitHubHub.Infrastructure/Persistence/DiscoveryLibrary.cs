using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Core.Entities;
using Microsoft.EntityFrameworkCore;
namespace GitHubHub.Infrastructure.Persistence;

public sealed class DiscoveryLibrary(IDbContextFactory<HubDbContext> factory) : IDiscoveryLibrary
{
    private readonly SemaphoreSlim writes = new(1, 1);
    public Task<IReadOnlyList<SearchHistoryItem>> GetHistoryAsync(CancellationToken cancellationToken = default) => Task.Run<IReadOnlyList<SearchHistoryItem>>(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.SearchHistory.AsNoTracking().OrderByDescending(x => x.LastUsedAtUtc).Take(50).ToListAsync(cancellationToken);
        return rows.Select(x => new SearchHistoryItem(x.Id, x.Query, Enum.TryParse<RepositorySort>(x.SortKey, out var sort) ? sort : RepositorySort.BestMatch, x.LastUsedAtUtc)).ToArray();
    }, cancellationToken);
    public Task<IReadOnlyList<RepositorySummary>> GetFavoritesAsync(CancellationToken cancellationToken = default) => Task.Run<IReadOnlyList<RepositorySummary>>(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await (from f in db.Favorites.AsNoTracking() join r in db.Repositories.AsNoTracking() on f.RepositoryId equals r.Id orderby f.CreatedAtUtc descending select r).ToListAsync(cancellationToken);
        return rows.Select(r => new RepositorySummary(r.GitHubId, r.Owner, r.Name, r.Owner + "/" + r.Name, r.Description, r.Language, r.Stars, r.Forks, r.HtmlUrl, r.Archived, new DateTimeOffset(DateTime.SpecifyKind(r.UpdatedAtUtc, DateTimeKind.Utc)))).ToArray();
    }, cancellationToken);
    public Task RememberAsync(string query, RepositorySort sort, CancellationToken cancellationToken = default) => WriteAsync(async db =>
    {
        var key = sort.ToString();
        var row = await db.SearchHistory.SingleOrDefaultAsync(x => x.Query == query && x.SortKey == key, cancellationToken);
        if (row is null) { row = new SearchHistory { Query = query, SortKey = key }; db.SearchHistory.Add(row); }
        row.LastUsedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        db.SearchHistory.RemoveRange(await db.SearchHistory.OrderByDescending(x => x.LastUsedAtUtc).Skip(50).ToListAsync(cancellationToken));
    }, cancellationToken);
    public Task SaveFavoriteAsync(RepositorySummary repository, CancellationToken cancellationToken = default) => WriteAsync(async db =>
    {
        var row = await db.Repositories.SingleOrDefaultAsync(x => x.GitHubId == repository.Id, cancellationToken);
        if (row is null) { row = new Repository { GitHubId = repository.Id }; db.Repositories.Add(row); }
        row.Owner = repository.Owner; row.Name = repository.Name; row.HtmlUrl = repository.HtmlUrl; row.Description = repository.Description;
        row.Stars = repository.Stars; row.Forks = repository.Forks; row.Language = repository.Language; row.Archived = repository.Archived; row.UpdatedAtUtc = repository.UpdatedAt.UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        if (!await db.Favorites.AnyAsync(x => x.RepositoryId == row.Id, cancellationToken)) db.Favorites.Add(new Favorite { RepositoryId = row.Id, CreatedAtUtc = DateTime.UtcNow });
    }, cancellationToken);
    public Task RemoveFavoriteAsync(long githubId, CancellationToken cancellationToken = default) => WriteAsync(async db =>
    {
        db.Favorites.RemoveRange(await db.Favorites.Where(f => db.Repositories.Any(r => r.Id == f.RepositoryId && r.GitHubId == githubId)).ToListAsync(cancellationToken));
    }, cancellationToken);
    public Task ClearHistoryAsync(CancellationToken cancellationToken = default) => WriteAsync(async db => db.SearchHistory.RemoveRange(await db.SearchHistory.ToListAsync(cancellationToken)), cancellationToken);
    private Task WriteAsync(Func<HubDbContext, Task> action, CancellationToken cancellationToken) => Task.Run(async () =>
    {
        await writes.WaitAsync(cancellationToken);
        try { await using var db = await factory.CreateDbContextAsync(cancellationToken); await action(db); await db.SaveChangesAsync(cancellationToken); }
        finally { writes.Release(); }
    }, cancellationToken);
}
