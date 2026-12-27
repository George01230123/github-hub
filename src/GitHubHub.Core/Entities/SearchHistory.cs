namespace GitHubHub.Core.Entities;

public sealed class SearchHistory : Entity
{
    public string Query { get; set; } = "";
    public string SortKey { get; set; } = "";
    public DateTime LastUsedAtUtc { get; set; }
}
