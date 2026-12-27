namespace GitHubHub.Core.Entities;

public sealed class DownloadHistory : Entity
{
    public long? DownloadTaskId { get; set; }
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
    public string? Outcome { get; set; }
    public string FileName { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string TargetPath { get; set; } = "";
    public bool Succeeded { get; set; }
    public long Bytes { get; set; }
    public string? Error { get; set; }
    public DateTime CompletedAtUtc { get; set; }
}
