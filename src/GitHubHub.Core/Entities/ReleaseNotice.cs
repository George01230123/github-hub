namespace GitHubHub.Core.Entities;
public sealed class ReleaseNotice : Entity
{
    public long SubscriptionId { get; set; }
    public long GitHubReleaseId { get; set; }
    public bool IsPrerelease { get; set; }
    public string TagName { get; set; } = "";
    public string ReleaseUrl { get; set; } = "";
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime ObservedAtUtc { get; set; }
    public bool IsBaseline { get; set; }
    public bool IsRead { get; set; }
    public bool IsIgnored { get; set; }
}
