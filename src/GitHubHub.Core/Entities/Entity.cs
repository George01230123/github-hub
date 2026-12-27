namespace GitHubHub.Core.Entities;
public abstract class Entity { public long Id { get; set; } }
public enum DownloadStatus { Pending, Running, Paused, Completed, Failed, Cancelled, RetryWaiting, Verifying }
public enum DownloadKind { ReleaseAsset, RepositoryZip, GitClone, RepositoryFile }
