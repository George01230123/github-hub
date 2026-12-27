using GitHubHub.Application.Downloads;
using System.Net;
using GitHubHub.Application;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.ViewModels;
using GitHubHub.Infrastructure;
using GitHubHub.Infrastructure.GitHub;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GitHubHub.Tests;

public sealed class GitHubClientTests
{
    private const string RepositoryJson = """
        {"id":123,"owner":{"login":"owner"},"name":"repo","full_name":"owner/repo",
         "description":null,"language":"C#","stargazers_count":321,"forks_count":12,
         "html_url":"https://github.com/owner/repo","updated_at":"2026-01-02T03:04:05Z",
         "created_at":"2020-01-01T00:00:00Z","pushed_at":null,"default_branch":"main",
         "license":{"name":"MIT License"},"open_issues_count":8,"subscribers_count":4,
         "size":99,"clone_url":"https://github.com/owner/repo.git","topics":["wpf"]}
        """;

    [Fact]
    public async Task SearchEscapesQueryAndMapsSnakeCaseWithPagination()
    {
        Uri? actual = null;
        using var http = CreateClient((r, _) =>
        {
            actual = r.RequestUri;
            return Task.FromResult(Json("{\"total_count\":45,\"incomplete_results\":true,\"items\":[" + RepositoryJson + "]}"));
        });
        var result = await new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 }).SearchRepositoriesAsync("C# language:C# & stars:>1", RepositorySort.Stars, 2, 20);
        Assert.Contains("q=C%23%20language%3AC%23%20%26%20stars%3A%3E1", actual!.Query);
        Assert.Contains("page=2", actual.Query);
        Assert.Contains("sort=stars", actual.Query);
        Assert.True(result.HasNextPage);
        Assert.True(result.IncompleteResults);
        Assert.Equal(321, Assert.Single(result.Items).Stars);
        Assert.Null(result.Items[0].Description);
        Assert.Equal("owner", result.Items[0].Owner);
    }

    [Fact]
    public async Task SearchStopsAtGithubThousandResultLimit()
    {
        using var http = CreateClient((_, _) => Task.FromResult(Json("{\"total_count\":1200,\"items\":[" + RepositoryJson + "]}")));
        var api = new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 });
        var page = await api.SearchRepositoriesAsync("test", page: 50);
        Assert.False(page.HasNextPage);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => api.SearchRepositoriesAsync("test", page: 51));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => api.SearchRepositoriesAsync("test", pageSize: 101));
    }

    [Fact]
    public async Task DetailsMapsNullableFieldsAndDoesNotInventValues()
    {
        using var http = CreateClient((r, _) =>
        {
            Assert.Equal("/repos/owner/repo", r.RequestUri!.AbsolutePath);
            return Task.FromResult(Json(RepositoryJson));
        });
        var details = await new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 }).GetRepositoryAsync("owner", "repo");
        Assert.Equal("main", details.DefaultBranch);
        Assert.Equal("MIT License", details.License);
        Assert.Null(details.PushedAt);
        Assert.Equal(99, details.SizeKb);
        Assert.Equal("wpf", Assert.Single(details.Topics));
        await Assert.ThrowsAsync<ArgumentException>(() => new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 }).GetRepositoryAsync("..", "repo"));
    }

    [Fact]
    public async Task ReleasesUseLinkPaginationAndMapAssetsAndFallbackTitle()
    {
        using var http = CreateClient((r, _) =>
        {
            Assert.Equal("/repos/owner/repo/releases?page=1&per_page=20", r.RequestUri!.PathAndQuery);
            var response = Json("""
                [{"id":7,"name":null,"tag_name":"v1","body":null,"prerelease":true,"draft":false,
                  "published_at":null,"html_url":"https://github.com/owner/repo/releases/tag/v1",
                  "assets":[{"id":9,"name":"app.zip","size":2048,"download_count":5,
                  "browser_download_url":"https://github.com/owner/repo/releases/download/v1/app.zip"}]}]
                """);
            response.Headers.TryAddWithoutValidation("Link", "<https://api.github.com/repos/owner/repo/releases?page=2>; rel=\"next\"");
            return Task.FromResult(response);
        });
        var result = await new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 }).GetReleasesAsync("owner", "repo");
        var release = Assert.Single(result.Items);
        Assert.True(result.HasNextPage);
        Assert.Equal("v1", release.Name);
        Assert.Equal("预发布", release.Channel);
        Assert.Equal("", release.Body);
        Assert.Equal(2048, Assert.Single(release.Assets).Size);
    }

    [Theory]
    [InlineData(404, GitHubErrorKind.NotFound)]
    [InlineData(401, GitHubErrorKind.Unauthorized)]
    [InlineData(403, GitHubErrorKind.Forbidden)]
    [InlineData(422, GitHubErrorKind.Validation)]
    [InlineData(503, GitHubErrorKind.Unavailable)]
    [InlineData(429, GitHubErrorKind.RateLimited)]
    public async Task HttpFailuresAreTranslatedToApplicationErrors(int status, GitHubErrorKind expected)
    {
        using var http = CreateClient((_, _) => Task.FromResult(Json("{}", status)));
        var error = await Assert.ThrowsAsync<GitHubApiException>(() => new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 }).GetRepositoryAsync("owner", "repo"));
        Assert.Equal(expected, error.Kind);
        Assert.Equal(status, error.StatusCode);
    }

    [Fact]
    public async Task PrimaryRateLimitIncludesResetTime()
    {
        using var http = CreateClient((_, _) =>
        {
            var response = Json("{}", 403);
            response.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
            response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", "2000000000");
            return Task.FromResult(response);
        });
        var error = await Assert.ThrowsAsync<GitHubApiException>(() => new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 }).GetRepositoryAsync("owner", "repo"));
        Assert.Equal(GitHubErrorKind.RateLimited, error.Kind);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(2000000000), error.RetryAtUtc);
    }

    [Fact]
    public async Task SecondaryRateLimitDetectedFromGithubMessage()
    {
        using var http = CreateClient((_, _) => Task.FromResult(Json("{\"message\":\"You have exceeded a secondary rate limit.\"}", 403)));
        var error = await Assert.ThrowsAsync<GitHubApiException>(() => new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 }).GetRepositoryAsync("owner", "repo"));
        Assert.Equal(GitHubErrorKind.RateLimited, error.Kind);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"items\":null}")]
    public async Task InvalidResponseIsNotPresentedAsAnEmptySearch(string payload)
    {
        using var http = CreateClient((_, _) => Task.FromResult(Json(payload)));
        var error = await Assert.ThrowsAsync<GitHubApiException>(() => new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 }).SearchRepositoriesAsync("test"));
        Assert.Equal(GitHubErrorKind.InvalidResponse, error.Kind);
    }

    [Fact]
    public async Task CancellationIsPassedThroughTransport()
    {
        using var http = CreateClient(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Json("{}");
        });
        using var cancellation = new CancellationTokenSource();
        var task = new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 }).GetRepositoryAsync("owner", "repo", cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Fact]
    public async Task CompositionRootResolvesShellAndConfiguresGithubHeaders()
    {
        var registry = new ServiceCollection().AddApplication().AddInfrastructure();
        registry.AddSingleton<GitHubHub.Application.Installations.IInstallationConfirmation>(new TestInstallConfirmation(false));
        registry.AddSingleton<GitHubHub.Application.Downloads.IDownloadLocationService,TestInstallLocations>();
        registry.AddSingleton<GitHubHub.Application.Projects.IProjectConfirmation>(new ProjectTestConfirmation(false));
        registry.AddSingleton<GitHubHub.Application.Projects.IProjectLauncher,ProjectTestLauncher>();
        registry.AddSingleton<GitHubHub.Application.Collections.ICollectionDesktop,TestCollectionDesktop>();
        registry.AddSingleton<GitHubHub.Application.Environments.IEnvironmentDesktop,TestEnvironmentDesktop>();
        registry.AddSingleton<IErrorReporter, RecordingErrors>();
        registry.AddSingleton<IUiDispatcher, InlineDispatcher>();
        registry.AddSingleton<ISecureTokenStore, AnonymousTokenStore>();
        registry.AddSingleton<GitHubHub.Application.Catalog.IExternalLinkService, TestExternalLinks>();
        registry.AddHttpClient<GitHubApiTransport>().ConfigurePrimaryHttpMessageHandler(() => new Handler((request, _) =>
        {
            Assert.Equal("api.github.com", request.RequestUri!.Host);
            Assert.Contains("GitHubHub/0.4", request.Headers.UserAgent.ToString());
            Assert.Contains("application/vnd.github+json", request.Headers.Accept.ToString());
            Assert.Equal("2026-03-10", Assert.Single(request.Headers.GetValues("X-GitHub-Api-Version")));
            Assert.Null(request.Headers.Authorization);
            return Task.FromResult(Json(RepositoryJson));
        }));
        using var services = registry.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        Assert.NotNull(services.GetRequiredService<ShellViewModel>());
        var detail = await services.GetRequiredService<IGitHubClient>().GetRepositoryAsync("owner", "repo");
        Assert.Equal("owner/repo", detail.Repository.FullName);
    }

    private static HttpResponseMessage Json(string payload, int status = 200) =>
        new((HttpStatusCode)status) { Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json") };
    private static HttpClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new Handler(send)) { BaseAddress = new Uri("https://api.github.com/") };
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
