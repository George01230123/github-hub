using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Tests;

// Test-only fixtures. Production pages always resolve the real HttpClient adapter.
internal static class CatalogFixtures
{
    public static RepositorySummary Summary(string name = "repo") =>
        new(1, "owner", name, $"owner/{name}", null, "C#", 10, 2, $"https://github.com/owner/{name}", false, DateTimeOffset.UnixEpoch);
    public static RepositoryDetails Details(string name = "repo") =>
        new(Summary(name), "main", null, null, 2, 1, DateTimeOffset.UnixEpoch, null, 1, $"https://github.com/owner/{name}.git", []);
    public static ReleaseInfo Release() =>
        new(2, "v1", "v1", "notes", false, false, DateTimeOffset.UnixEpoch, "https://github.com/owner/repo/releases/tag/v1", []);
}
internal sealed class RecordingErrors : IErrorReporter
{
    public List<Exception> Exceptions { get; } = [];
    public void Report(Exception exception, string context) => Exceptions.Add(exception);
}
internal sealed class TestGitHubClient : IGitHubClient
{
    public Task<string> ResolveCommitAsync(string owner, string name, string reference, CancellationToken cancellationToken = default) => Task.FromResult(new string('a', 40));
    public Task<RepositoryFileInfo> GetFileMetadataAsync(string owner, string name, string path, string reference, CancellationToken cancellationToken = default) => Task.FromResult(new RepositoryFileInfo(System.IO.Path.GetFileName(path), path, 10));
    public void ClearCache() { }
    public Task<ReferencePage> GetTagsAsync(string owner, string name, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default) => Task.FromResult(new ReferencePage([], page, false));
    public Task<ReferencePage> GetBranchesAsync(string owner, string name, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default) => Task.FromResult(new ReferencePage([], page, false));
    public Task<ContentResult> GetContentsAsync(string owner, string name, string path = "", string? reference = null, CancellationToken cancellationToken = default) => Task.FromResult(new ContentResult([], null, true, path));
    public Task<RepositoryReadme> GetReadmeAsync(string owner, string name, string? reference = null, CancellationToken cancellationToken = default) => Task.FromResult(new RepositoryReadme("README.md", "# Test README"));
    public Task<IReadOnlyList<RepositoryLanguage>> GetLanguagesAsync(string owner, string name, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RepositoryLanguage>>([]);

    public List<(string Query, RepositorySort Sort, int Page)> Searches { get; } = [];
    public List<(string Owner, string Name)> Repositories { get; } = [];
    public List<int> ReleasePages { get; } = [];
    public Func<string, int, CancellationToken, Task<RepositorySearchPage>> Search { get; set; } =
        (_, page, _) => Task.FromResult(new RepositorySearchPage([], 0, false, page, 20, false));
    public Func<string, string, CancellationToken, Task<RepositoryDetails>> Repository { get; set; } =
        (_, name, _) => Task.FromResult(CatalogFixtures.Details(name));
    public Func<int, CancellationToken, Task<ReleasePage>> Releases { get; set; } =
        (page, _) => Task.FromResult(new ReleasePage([], page, false));
    public Task<RepositorySearchPage> SearchRepositoriesAsync(string query, RepositorySort sort = RepositorySort.BestMatch,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        Searches.Add((query, sort, page));
        return Search(query, page, cancellationToken);
    }
    public Task<RepositoryDetails> GetRepositoryAsync(string owner, string name, CancellationToken cancellationToken = default)
    {
        Repositories.Add((owner, name));
        return Repository(owner, name, cancellationToken);
    }
    public Task<ReleasePage> GetReleasesAsync(string owner, string name, int page = 1, int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        ReleasePages.Add(page);
        return Releases(page, cancellationToken);
    }
}

internal sealed class TestExternalLinks : IExternalLinkService { public Task OpenAsync(string url) => Task.CompletedTask; }
