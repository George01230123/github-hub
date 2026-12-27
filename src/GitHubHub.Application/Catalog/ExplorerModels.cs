namespace GitHubHub.Application.Catalog;

public sealed record RepositoryReference(string Name, string Sha);
public sealed record ReferencePage(IReadOnlyList<RepositoryReference> Items, int Page, bool HasNextPage);
public sealed record RepositoryContent(string Name, string Path, string Type, long Size, string? HtmlUrl) { public bool IsDirectory => Type == "dir"; }
public sealed record ContentResult(IReadOnlyList<RepositoryContent> Items, string? Text, bool IsDirectory, string Path);
public sealed record RepositoryReadme(string Path, string Markdown);
public sealed record RepositoryLanguage(string Name, long Bytes);
public sealed record SearchHistoryItem(long Id, string Query, RepositorySort Sort, DateTime LastUsedAtUtc);
public enum RepositoryKind { All, Source, Fork, Archived, Active }
public sealed record RepositoryKindOption(RepositoryKind Value, string Label);
public sealed record DiscoveryFilters(string Language = "", int? MinimumStars = null, DateTime? UpdatedSince = null, string License = "", RepositoryKind Kind = RepositoryKind.All, int? MaximumStars = null);
public sealed record MarkdownSpan(string Text, bool Bold = false, bool Italic = false, bool Code = false, string? Link = null);
public sealed record MarkdownBlock(string Kind, IReadOnlyList<MarkdownSpan> Spans, int Level = 0);
public interface ISafeMarkdownService { Task<IReadOnlyList<MarkdownBlock>> ParseAsync(string markdown, string repositoryUrl, string reference, string readmePath, CancellationToken cancellationToken); }
public interface IExternalLinkService { Task OpenAsync(string url); }

public sealed record RepositoryFileInfo(string Name, string Path, long Size);
