using GitHubHub.Application.Navigation;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace GitHubHub.Tests;

public sealed class FoundationTests
{
    [Fact]
    public void NavigationIncludesStoreAndPreservesExistingRoutes()
    {
        var nav = new NavigationService(); Assert.Equal("store", nav.Current.Id);
        Assert.Equal(new[] { "store","home","discover","browser","downloads","library","install","updates","collections","environment","settings" },
            nav.Pages.Select(x => x.Id));
        var changes = 0; nav.Changed += (_, _) => changes++; nav.Navigate("settings"); Assert.Equal("settings", nav.Current.Id); Assert.Equal(1, changes); Assert.Throws<ArgumentOutOfRangeException>(() => nav.Navigate("missing"));
    }
    [Fact]
    public async Task MigrationCreatesEmptySchemaAndEnforcesRelations()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True"); await connection.OpenAsync();
        await using var db = new HubDbContext(new DbContextOptionsBuilder<HubDbContext>().UseSqlite(connection).Options);
        await db.Database.MigrateAsync(); await db.Database.MigrateAsync();
        Assert.Equal(7, (await db.Database.GetAppliedMigrationsAsync()).Count()); Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(17, db.Model.GetEntityTypes().Count()); Assert.Equal(0, await db.Repositories.CountAsync());
        var repo = new Repository { GitHubId = 42, Owner = "test", Name = "repo" }; db.Repositories.Add(repo); await db.SaveChangesAsync();
        db.Releases.Add(new Release { RepositoryId = repo.Id, TagName = "v1" }); await db.SaveChangesAsync();
        db.Repositories.Remove(repo); await db.SaveChangesAsync(); Assert.Equal(0, await db.Releases.CountAsync());
        db.Favorites.Add(new Favorite { RepositoryId = 999 }); await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        db.AppSettings.AddRange(new AppSetting { Key = "theme" }, new AppSetting { Key = "theme" }); await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
    [Fact]
    public void ProductionAssembliesRespectLayerDirection()
    {
        var core = typeof(Repository).Assembly; var app = typeof(NavigationService).Assembly; var infra = typeof(HubDbContext).Assembly;
        Assert.DoesNotContain(core.GetReferencedAssemblies(), x => x.Name!.StartsWith("GitHubHub."));
        Assert.DoesNotContain(app.GetReferencedAssemblies(), x => x.Name is "GitHubHub.Infrastructure" or "GitHubHub.App");
        Assert.DoesNotContain(infra.GetReferencedAssemblies(), x => x.Name == "GitHubHub.App");
        var all = new[] { core, app, infra }.SelectMany(x => x.GetTypes()).Where(x => x.IsPublic);
        Assert.All(all.GroupBy(x => x.FullName), g => Assert.Single(g));
    }
}
