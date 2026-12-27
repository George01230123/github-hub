namespace GitHubHub.Infrastructure.GitHub;

// The wire schema stays inside Infrastructure. Application never depends on JSON or HTTP types.
internal sealed class OwnerDto { public string Login { get; set; } = ""; }
internal sealed class LicenseDto { public string? Name { get; set; } }
internal sealed class RepositoryDto
{
    public long Id { get; set; }
    public OwnerDto? Owner { get; set; }
    public string Name { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? Description { get; set; }
    public string? Language { get; set; }
    public int StargazersCount { get; set; }
    public int ForksCount { get; set; }
    public string HtmlUrl { get; set; } = "";
    public bool Archived { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string DefaultBranch { get; set; } = "";
    public LicenseDto? License { get; set; }
    public string? Homepage { get; set; }
    public int OpenIssuesCount { get; set; }
    public int SubscribersCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PushedAt { get; set; }
    public long Size { get; set; }
    public string CloneUrl { get; set; } = "";
    public List<string>? Topics { get; set; }
}
internal sealed class SearchDto
{
    public int TotalCount { get; set; }
    public bool IncompleteResults { get; set; }
    public List<RepositoryDto>? Items { get; set; }
}
internal sealed class AssetDto
{
    public string? Digest { get; set; }
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public long Size { get; set; }
    public string BrowserDownloadUrl { get; set; } = "";
    public int DownloadCount { get; set; }
}
internal sealed class ReleaseDto
{
    public long Id { get; set; }
    public string? Name { get; set; }
    public string TagName { get; set; } = "";
    public string? Body { get; set; }
    public bool Prerelease { get; set; }
    public bool Draft { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string HtmlUrl { get; set; } = "";
    public List<AssetDto>? Assets { get; set; }
}

internal sealed class CommitDto { public string Sha { get; set; } = ""; }
internal sealed class ReferenceDto { public string Name { get; set; } = ""; public CommitDto? Commit { get; set; } }
internal sealed class ContentDto
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Type { get; set; } = "";
    public long Size { get; set; }
    public string? HtmlUrl { get; set; }
    public string? Encoding { get; set; }
    public string? Content { get; set; }
}
