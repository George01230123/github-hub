using GitHubHub.Infrastructure.Downloads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;
namespace GitHubHub.Tests;

public sealed class DownloadStorageTests
{
    [Theory]
    [InlineData("../bad.zip")]
    [InlineData("bad/asset.zip")]
    [InlineData("CON.txt")]
    [InlineData("NUL")]
    [InlineData("asset.zip.")]
    [InlineData("asset.zip ")]
    public async Task UnsafeReleaseNamesAreRejected(string name)
    {
        await using var fixture = new DownloadFixture();
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Storage.AllocateAsync(fixture.Storage.DefaultDirectory, name, [], CancellationToken.None));
    }

    [Fact]
    public async Task ExistingFilesAndReservationsGetDifferentNames()
    {
        await using var fixture = new DownloadFixture();
        Directory.CreateDirectory(fixture.Storage.DefaultDirectory);
        var existing = Path.Combine(fixture.Storage.DefaultDirectory, "app.zip");
        await File.WriteAllBytesAsync(existing, [1]);
        var reserved = Path.Combine(fixture.Storage.DefaultDirectory, "app (1).zip");
        var result = await fixture.Storage.AllocateAsync(fixture.Storage.DefaultDirectory, "app.zip", [reserved], CancellationToken.None);
        Assert.EndsWith("app (2).zip", result);
        Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(existing));
    }

    [Fact]
    public async Task ResourceCannotCollideWithAnotherTasksPartialFile()
    {
        await using var fixture = new DownloadFixture();
        var reserved = Path.Combine(fixture.Storage.DefaultDirectory, "app.zip");
        var result = await fixture.Storage.AllocateAsync(fixture.Storage.DefaultDirectory, "app.zip.githubhub.part", [reserved], CancellationToken.None);
        Assert.NotEqual(DownloadStorage.PartialPath(reserved), result);
        var reverse = await fixture.Storage.AllocateAsync(fixture.Storage.DefaultDirectory, "app.zip", [DownloadStorage.PartialPath(reserved)], CancellationToken.None);
        Assert.NotEqual(reserved, reverse);
    }

    [Fact]
    public async Task QueueLockPreventsTwoWriters()
    {
        await using var fixture = new DownloadFixture();
        using var first = new DownloadSessionLock(fixture.Paths);
        using var second = new DownloadSessionLock(fixture.Paths);
        await first.AcquireAsync(CancellationToken.None);
        await Assert.ThrowsAsync<IOException>(() => second.AcquireAsync(CancellationToken.None));
    }

    [Fact]
    public async Task IncrementalMigrationPreservesExistingTaskAndAddsResumeFields()
    {
        await using var fixture = new DownloadFixture();
        await using var db = fixture.Factory.CreateDbContext();
        await db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().First());
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO DownloadTasks (SourceUrl,TargetPath,Status,DownloadedBytes,TotalBytes,CreatedAtUtc)
            VALUES ('https://github.com/test/repo/releases/download/v1/test.bin','C:/test.bin','Paused',4,10,'2026-01-01');
            """);
        await db.Database.MigrateAsync();
        var state = await fixture.Store.LoadAsync(CancellationToken.None);
        var row = Assert.Single(state.Tasks);
        Assert.Equal(4, row.DownloadedBytes);
        Assert.Null(row.EntityTag);
        Assert.Equal(GitHubHub.Core.Entities.DownloadKind.ReleaseAsset, row.Kind);
        Assert.Equal("ReleaseAsset", await db.Database.SqlQueryRaw<string>("SELECT Kind AS Value FROM DownloadTasks LIMIT 1").SingleAsync());
        Assert.Equal(7, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
