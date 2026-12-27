using System.Collections.Concurrent;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Infrastructure;
using GitHubHub.Infrastructure.GitHub;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;
namespace GitHubHub.Tests;

public sealed class LiveDiscoveryCenterTests(ITestOutputHelper output)
{
    [LiveGitHubFact]
    [Trait("Category", "Live")]
    public async Task EveryEndpointAndRealPaginationIsVerifiedAgainstGitHub()
    {
        var trace = new ConcurrentQueue<string>();
        var registry = new ServiceCollection().AddInfrastructure(new GitHubApiOptions { CacheSeconds = 0 });
        registry.AddSingleton<ISecureTokenStore, AnonymousTokenStore>();
        registry.AddHttpClient<GitHubApiTransport>().AddHttpMessageHandler(() => new TraceHandler(trace));
        using var services = registry.BuildServiceProvider();
        var api = services.GetRequiredService<IGitHubClient>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(110));
        var token = timeout.Token;
        var query = SearchQueryBuilder.Build("user:dotnet", new(MinimumStars: 100));
        var search = await api.SearchRepositoriesAsync(query, RepositorySort.Stars, 1, 1, token);
        var search2 = await api.SearchRepositoriesAsync(query, RepositorySort.Stars, 2, 1, token);
        Assert.NotEmpty(search.Items); Assert.NotEmpty(search2.Items); Assert.NotEqual(search.Items[0].Id, search2.Items[0].Id);
        output.WriteLine($"Search: real pages 1/2, total={search.TotalCount}, repo={search.Items[0].FullName}");

        var details = await api.GetRepositoryAsync("cli", "cli", token);
        Assert.Equal("cli/cli", details.Repository.FullName);
        output.WriteLine($"Repository: {details.Repository.FullName}, default={details.DefaultBranch}");
        var release = await api.GetReleasesAsync("cli", "cli", 1, 1, token);
        Assert.Single(release.Items);
        var tags = await api.GetTagsAsync("cli", "cli", 1, 1, token);
        var tags2 = await api.GetTagsAsync("cli", "cli", 2, 1, token);
        Assert.NotEqual(Assert.Single(tags.Items).Name, Assert.Single(tags2.Items).Name);
        var branches = await api.GetBranchesAsync("cli", "cli", 1, 1, token);
        Assert.Single(branches.Items);
        if (branches.HasNextPage)
        {
            var next = await api.GetBranchesAsync("cli", "cli", 2, 1, token);
            Assert.NotEqual(branches.Items[0].Name, Assert.Single(next.Items).Name);
        }
        var contents = await api.GetContentsAsync("cli", "cli", "", details.DefaultBranch, token);
        Assert.True(contents.IsDirectory); Assert.NotEmpty(contents.Items);
        var readme = await api.GetReadmeAsync("cli", "cli", details.DefaultBranch, token);
        Assert.NotEmpty(readme.Markdown);
        var file = await api.GetContentsAsync("cli", "cli", readme.Path, details.DefaultBranch, token);
        Assert.Equal(readme.Markdown, file.Text);
        var languages = await api.GetLanguagesAsync("cli", "cli", token);
        Assert.NotEmpty(languages);
        output.WriteLine($"Release={release.Items[0].TagName}; Tags={tags.Items[0].Name}/{tags2.Items[0].Name}; Branch={branches.Items[0].Name}");
        output.WriteLine($"Contents={contents.Items.Count}; README path={readme.Path}, chars={readme.Markdown.Length}; Languages={languages.Count}");
        await api.GetRepositoryAsync("cli", "cli", token);
        var usage = services.GetRequiredService<IApiSessionState>().Snapshot;
        Assert.NotEmpty(usage.Limits);
        output.WriteLine($"UTC: {DateTimeOffset.UtcNow:O}");
        foreach (var line in trace) output.WriteLine(line);
        foreach (var limit in usage.Limits) output.WriteLine($"Quota: {limit.Resource}, remaining={limit.Remaining}, limit={limit.Limit}, reset={limit.ResetUtc:O}");
        output.WriteLine($"Final source: {usage.LastSource}");
    }
    private sealed class TraceHandler(ConcurrentQueue<string> trace) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            trace.Enqueue($"HTTP {(int)response.StatusCode} GET {request.RequestUri!.PathAndQuery} conditional={request.Headers.IfNoneMatch.Any() || request.Headers.IfModifiedSince.HasValue}");
            return response;
        }
    }
}
