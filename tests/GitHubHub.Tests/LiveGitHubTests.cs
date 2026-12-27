using GitHubHub.Application.Abstractions;
using GitHubHub.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;

public sealed class LiveGitHubFactAttribute : FactAttribute
{
    public LiveGitHubFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("GITHUBHUB_LIVE_TESTS") != "1")
            Skip = "设置 GITHUBHUB_LIVE_TESTS=1 执行真实 GitHub API 测试。";
    }
}
public sealed class LiveGitHubTests(ITestOutputHelper output)
{
    [LiveGitHubFact]
    [Trait("Category", "Live")]
    public async Task PublicSearchDetailsAndReleasesWorkAgainstRealGitHub()
    {
        using var services = new ServiceCollection().AddInfrastructure().AddSingleton<ISecureTokenStore, GitHubHub.Infrastructure.GitHub.AnonymousTokenStore>().BuildServiceProvider();
        var api = services.GetRequiredService<IGitHubClient>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var search = await api.SearchRepositoriesAsync("repo:PowerShell/PowerShell", cancellationToken: timeout.Token);
        var match = Assert.Single(search.Items);
        Assert.Equal("PowerShell/PowerShell", match.FullName, ignoreCase: true);
        var repository = await api.GetRepositoryAsync(match.Owner, match.Name, timeout.Token);
        Assert.True(repository.Repository.Id > 0);
        Assert.StartsWith("https://github.com/", repository.CloneUrl);
        var releases = await api.GetReleasesAsync(match.Owner, match.Name, pageSize: 1, cancellationToken: timeout.Token);
        var release = Assert.Single(releases.Items);
        Assert.NotEmpty(release.TagName);
        Assert.NotEmpty(release.Assets);
        output.WriteLine($"UTC: {DateTimeOffset.UtcNow:O}");
        output.WriteLine($"Live repository: {repository.Repository.FullName}, id={repository.Repository.Id}, stars={repository.Repository.Stars}");
        output.WriteLine($"Live release: {release.TagName}, assets={release.Assets.Count}, hasNextPage={releases.HasNextPage}");
    }
}
