namespace GitHubHub.Core.Entities;
public sealed class Subscription : Entity
{
    public long RepositoryId { get; set; }
    public bool IncludePrereleases { get; set; }
    public DateTime? LastCheckedAtUtc { get; set; }
    public DateTime? LastAttemptAtUtc { get; set; }
    public string? LastError { get; set; }
    public bool ScheduledChecks { get; set; }
    public int IntervalHours { get; set; } = 24;
}
