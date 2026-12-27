using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;

public sealed class LiveDownloadTests(ITestOutputHelper output)
{
    [LiveGitHubFact]
    [Trait("Category", "Live")]
    public async Task RealReleaseResourceIsDownloadedToDiskAndHistoryIsPersisted()
    {
        await using var fixture = new DownloadFixture();
        await fixture.MigrateAsync();
        using var services = new ServiceCollection().AddInfrastructure().AddSingleton<ISecureTokenStore, GitHubHub.Infrastructure.GitHub.AnonymousTokenStore>().BuildServiceProvider();
        var api = services.GetRequiredService<IGitHubClient>();
        var releases = await api.GetReleasesAsync("PowerShell", "PowerShell", pageSize: 1);
        // Select a real small metadata resource, never a binary installer or media file.
        var asset = Assert.Single(releases.Items).Assets.First(x => x.Name == "hashes.sha256" && x.Size <= 65536);
        var queue = fixture.CreateQueue(services.GetRequiredService<IDownloadTransfer>());
        await queue.EnqueueAsync([asset], fixture.Storage.DefaultDirectory);
        var state = await DownloadFixture.WaitAsync(queue, s => s.Tasks[0].Status is DownloadStatus.Completed or DownloadStatus.Failed);
        var item = Assert.Single(state.Tasks);
        Assert.True(item.Status == DownloadStatus.Completed, item.Error);
        Assert.Equal(asset.Size, new FileInfo(item.TargetPath).Length);
        Assert.Equal(asset.Size, item.DownloadedBytes);
        var persisted = await fixture.Store.LoadAsync(CancellationToken.None);
        Assert.True(Assert.Single(persisted.History).Succeeded);
        Assert.Equal(asset.DownloadUrl, persisted.Tasks[0].SourceUrl);
        output.WriteLine($"UTC: {DateTimeOffset.UtcNow:O}");
        output.WriteLine($"Downloaded real release resource: {asset.DownloadUrl}");
        output.WriteLine($"Actual bytes: {new FileInfo(item.TargetPath).Length}; persisted histories: {persisted.History.Count}");
    }
}
