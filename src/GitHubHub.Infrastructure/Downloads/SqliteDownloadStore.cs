using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using QueueTask = GitHubHub.Core.Entities.DownloadTask;

namespace GitHubHub.Infrastructure.Downloads;

public sealed class SqliteDownloadStore(IDbContextFactory<HubDbContext> factory) : IDownloadStore
{
    // EF SQLite's asynchronous APIs may do synchronous native I/O: keep every operation off Dispatcher.
    public Task<DownloadStoreState> LoadAsync(CancellationToken cancellationToken) => Task.Run(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        return new DownloadStoreState(
            await db.DownloadTasks.AsNoTracking().OrderBy(x => x.Id).ToListAsync(cancellationToken),
            await db.DownloadHistory.AsNoTracking().OrderByDescending(x => x.Id).ToListAsync(cancellationToken));
    }, cancellationToken);
    public Task AddAsync(IReadOnlyList<QueueTask> tasks, CancellationToken cancellationToken) => Task.Run(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        db.DownloadTasks.AddRange(tasks);
        await db.SaveChangesAsync(cancellationToken);
    }, cancellationToken);
    public Task DeleteAsync(long id, CancellationToken cancellationToken) => Task.Run(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var row = await db.DownloadTasks.FindAsync([id], cancellationToken);
        if (row is not null) { db.DownloadTasks.Remove(row); await db.SaveChangesAsync(cancellationToken); }
    }, cancellationToken);
    public Task SaveAsync(QueueTask task, DownloadHistory? history, CancellationToken cancellationToken) => Task.Run(async () =>
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction=await db.Database.BeginTransactionAsync(cancellationToken);
        db.DownloadTasks.Update(task);
        if (history is not null) db.DownloadHistory.Add(history);
        await GitHubHub.Infrastructure.Projects.ProjectRegistration.RegisterDownloadAsync(db,task,cancellationToken);
        // Task, history and actual local path registration are committed together.
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }, cancellationToken);
}
