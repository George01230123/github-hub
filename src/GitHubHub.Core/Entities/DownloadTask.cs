namespace GitHubHub.Core.Entities;

public sealed class DownloadTask : Entity
{
    public long? ReleaseAssetId { get; set; }
    public long GitHubAssetId { get; set; }
    public DownloadKind Kind { get; set; }
    public string SourceKey { get; set; } = "";
    public string RequestUrl { get; set; } = "";
    public string Reference { get; set; } = "";
    public string? ExpectedCommit { get; set; }
    public int CloneDepth { get; set; }
    public int Priority { get; set; }
    public string? ExpectedSha256 { get; set; }
    public string HashSource { get; set; } = "";
    public string? Sha256 { get; set; }
    public string? Verification { get; set; }
    public string? ProcessLogPath { get; set; }
    public int Attempts { get; set; }
    public string FileName { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string TargetPath { get; set; } = "";
    public DownloadStatus Status { get; set; }
    public long DownloadedBytes { get; set; }
    public long? TotalBytes { get; set; }
    public string? EntityTag { get; set; }
    public DateTime? LastModifiedUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public string? Error { get; set; }
    public string? Detail { get; set; }
}
