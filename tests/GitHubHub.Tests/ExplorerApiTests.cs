using System.Net;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Infrastructure.GitHub;
using Xunit;
namespace GitHubHub.Tests;

public sealed class ExplorerApiTests
{
    [Fact]
    public async Task BranchesContentsReadmeAndLanguagesMapRealWireShapesAndEncodeRefs()
    {
        var paths = new List<string>();
        using var http = ApiPipelineTests.Client((request, _) =>
        {
            paths.Add(request.RequestUri!.PathAndQuery);
            var path = request.RequestUri.AbsolutePath;
            return Task.FromResult(ApiPipelineTests.Json(path.EndsWith("/branches", StringComparison.Ordinal)
                ? "[{\"name\":\"feature/a\",\"commit\":{\"sha\":\"abcdef\"}}]"
                : path.Contains("/contents/", StringComparison.Ordinal)
                ? "{\"name\":\"a b.md\",\"path\":\"docs/a b.md\",\"type\":\"file\",\"size\":2,\"encoding\":\"base64\",\"content\":\"aGk=\"}"
                : path.EndsWith("/readme", StringComparison.Ordinal)
                ? "{\"name\":\"README.md\",\"path\":\"README.md\",\"size\":2,\"encoding\":\"base64\",\"content\":\"aGk=\"}"
                : "{\"C#\":120,\"PowerShell\":10}"));
        });
        var api = new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0, SearchSpacingMilliseconds = 0 });
        Assert.Equal("feature/a", Assert.Single((await api.GetBranchesAsync("o", "r", 2, 1)).Items).Name);
        Assert.Equal("hi", (await api.GetContentsAsync("o", "r", "docs/a b.md", "feature/a")).Text);
        Assert.Equal("hi", (await api.GetReadmeAsync("o", "r", "feature/a")).Markdown);
        Assert.Equal("C#", (await api.GetLanguagesAsync("o", "r"))[0].Name);
        Assert.Contains(paths, x => x.Contains("ref=feature%2Fa", StringComparison.Ordinal));
        Assert.Contains(paths, x => x.Contains("a%20b.md", StringComparison.Ordinal));
        await Assert.ThrowsAsync<ArgumentException>(() => api.GetContentsAsync("o", "r", "../secret"));
    }
    [Theory]
    [InlineData("{\"size\":1,\"encoding\":\"base64\",\"content\":\"!!!!\"}")]
    [InlineData("{\"size\":9999999,\"encoding\":\"none\"}")]
    public async Task InvalidOrOversizedReadmeIsRejected(string payload)
    {
        using var http = ApiPipelineTests.Client((_, _) => Task.FromResult(ApiPipelineTests.Json(payload)));
        await Assert.ThrowsAsync<GitHubApiException>(() => new GitHubApiClient(http, new GitHubApiOptions { MaxRetries = 0 }).GetReadmeAsync("o", "r"));
    }
    [Fact]
    public async Task ExternalRedirectNeverReceivesToken()
    {
        var count = 0; var vault = new MemoryTokenStore();
        using var secret = ApiPipelineTests.Secure("github_pat_test");
        await vault.SaveAsync(secret);
        using var http = ApiPipelineTests.Client((request, _) =>
        {
            count++; Assert.Equal("api.github.com", request.RequestUri!.Host);
            var response = new HttpResponseMessage(HttpStatusCode.Redirect);
            response.Headers.Location = new Uri("https://external.example/collect");
            return Task.FromResult(response);
        });
        var options = new GitHubApiOptions { MaxRetries = 0 };
        var state = new ApiSessionState(); var delay = new RecordedDelay();
        var api = new GitHubApiClient(new GitHubApiTransport(http, vault, options, state, new ApiResponseCache(), new ApiRequestQueue(options, state, delay), delay));
        var error = await Assert.ThrowsAsync<GitHubApiException>(() => api.GetLanguagesAsync("o", "r"));
        Assert.Equal(GitHubErrorKind.Forbidden, error.Kind);
        Assert.Equal(1, count);
    }
}
