using GitHubHub.Application.Catalog;
namespace GitHubHub.Application.Abstractions;

public interface IGitHubClient
{
    async Task<ReleaseInfo?> GetLatestReleaseAsync(string owner,string name,CancellationToken cancellationToken=default)
        => (await GetReleasesAsync(owner,name,cancellationToken:cancellationToken)).Items.FirstOrDefault(x=>!x.IsDraft&&!x.IsPrerelease);
    Task<ReferencePage> GetTagsAsync(string owner, string name, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<ReferencePage> GetBranchesAsync(string owner, string name, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<ContentResult> GetContentsAsync(string owner, string name, string path = "", string? reference = null, CancellationToken cancellationToken = default);
    Task<RepositoryReadme> GetReadmeAsync(string owner, string name, string? reference = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RepositoryLanguage>> GetLanguagesAsync(string owner, string name, CancellationToken cancellationToken = default);
    void ClearCache();
    Task<string> ResolveCommitAsync(string owner, string name, string reference, CancellationToken cancellationToken = default);
    Task<RepositoryFileInfo> GetFileMetadataAsync(string owner, string name, string path, string reference, CancellationToken cancellationToken = default);
    Task<RepositorySearchPage> SearchRepositoriesAsync(
        string query, RepositorySort sort = RepositorySort.BestMatch,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<RepositoryDetails> GetRepositoryAsync(string owner, string name, CancellationToken cancellationToken = default);
    Task<ReleasePage> GetReleasesAsync(
        string owner, string name, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
}
