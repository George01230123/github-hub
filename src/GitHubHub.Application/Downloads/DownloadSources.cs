using System.Security.Cryptography;
using System.Text;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Core.Entities;
namespace GitHubHub.Application.Downloads;

public sealed record DownloadSource(DownloadKind Kind, string SourceUrl, string RequestUrl, string FileName, long? ExpectedBytes,
    string Reference = "", string? ExpectedCommit = null, int CloneDepth = 0, int Priority = 0,
    string? ExpectedSha256 = null, string HashSource = "", long GitHubAssetId = 0)
{
    public string Key => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{Kind}|{RequestUrl}|{ExpectedCommit}|{CloneDepth}")));
}
public interface IDownloadSourceFactory
{
    Task<DownloadSource> RepositoryAsync(DownloadKind kind, string repository, string reference, string filePath, int cloneDepth,
        int priority = 0, string? expectedSha256 = null, CancellationToken cancellationToken = default);
}
public sealed class DownloadSourceFactory(IGitHubClient api) : IDownloadSourceFactory
{
    public async Task<DownloadSource> RepositoryAsync(DownloadKind kind, string repository, string reference, string filePath, int cloneDepth,
        int priority = 0, string? expectedSha256 = null, CancellationToken cancellationToken = default)
    {
        var parts = repository.Trim().Split('/');
        if (parts.Length != 2 || parts.Any(x => x.Length == 0 || x is "." or ".." || x.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))))
            throw new ArgumentException("仓库必须为 owner/repo；不接受任意下载 URL。");
        if (kind == DownloadKind.ReleaseAsset) throw new ArgumentException("请从真实 Release 资源列表选择资源。");
        if (cloneDepth is < 0 or > 10000) throw new ArgumentException("浅克隆深度须在 1..10000，0 表示完整克隆。");
        var details = await api.GetRepositoryAsync(parts[0], parts[1], cancellationToken);
        var selected = string.IsNullOrWhiteSpace(reference) ? details.DefaultBranch : reference.Trim();
        if (selected.StartsWith('-') || selected.Any(char.IsControl)) throw new ArgumentException("无效的分支或 Tag。");
        var sha = await api.ResolveCommitAsync(parts[0], parts[1], selected, cancellationToken);
        var prefix = $"https://api.github.com/repos/{Uri.EscapeDataString(details.Repository.Owner)}/{Uri.EscapeDataString(details.Repository.Name)}";
        var web = $"https://github.com/{details.Repository.Owner}/{details.Repository.Name}";
        var hash = DownloadSourceRules.Hash(expectedSha256);
        return kind switch
        {
            DownloadKind.RepositoryZip => new(kind, web, $"{prefix}/zipball/{sha}", $"{details.Repository.Name}-{sha[..12]}.zip", null, selected, sha, Priority: priority, ExpectedSha256: hash, HashSource: hash is null ? "" : "用户提供"),
            DownloadKind.GitClone when hash is null => new(kind, web + ".git", web + ".git", details.Repository.Name, null, selected, sha, cloneDepth, priority),
            DownloadKind.RepositoryFile => await FileAsync(),
            _ => throw new ArgumentException("Git Clone 使用对象检查及本地工作树清单，不接受单文件预期哈希。")
        };
        async Task<DownloadSource> FileAsync()
        {
            var file = await api.GetFileMetadataAsync(parts[0], parts[1], filePath, sha, cancellationToken);
            var encoded = string.Join("/", file.Path.Split('/').Select(Uri.EscapeDataString));
            return new(kind, $"{web}/blob/{sha}/{encoded}", $"{prefix}/contents/{encoded}?ref={sha}", file.Name, file.Size, selected, sha,
                Priority: priority, ExpectedSha256: hash, HashSource: hash is null ? "" : "用户提供");
        }
    }
}
public static class DownloadSourceRules
{
    public static string? Hash(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        if (value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) value = value[7..];
        if (value.Length != 64 || !value.All(Uri.IsHexDigit)) throw new ArgumentException("SHA256 必须为 64 位十六进制。");
        return value.ToUpperInvariant();
    }
    public static DownloadSource Release(ReleaseAssetInfo asset)
    {
        if (asset.PublicPage)
        {
            var digest = Hash(asset.Digest) ?? throw new ArgumentException("公开附件缺少 SHA-256。");
            var source = new DownloadSource(DownloadKind.ReleaseAsset, asset.DownloadUrl, asset.DownloadUrl,
                asset.Name, asset.Size > 0 ? asset.Size : null, ExpectedSha256: digest, HashSource: "GitHub public release");
            Validate(source);
            return source;
        }
        if (asset.Id <= 0 || asset.Size < 0 || !Uri.TryCreate(asset.DownloadUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != "https" || uri.Host != "github.com" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("无效的 GitHub Release 资源。");
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 6 || segments[2] != "releases" || segments[3] != "download") throw new ArgumentException("请选择真实 Release 下载资源。");
        var hash = Hash(asset.Digest);
        return new(DownloadKind.ReleaseAsset, asset.DownloadUrl,
            $"https://api.github.com/repos/{segments[0]}/{segments[1]}/releases/assets/{asset.Id}", asset.Name, asset.Size,
            ExpectedSha256: hash, HashSource: hash is null ? "" : "GitHub API asset.digest", GitHubAssetId: asset.Id);
    }
    public static void Validate(DownloadSource source)
    {
        Hash(source.ExpectedSha256);
        if (!Uri.TryCreate(source.RequestUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("只接受用户选择的 GitHub HTTPS 下载源。");
        if (source.Kind == DownloadKind.ReleaseAsset && uri.Host == "github.com")
        {
            var parts = uri.AbsolutePath.Split('/');
            if (source.SourceUrl != source.RequestUrl || uri.Query.Length != 0 || parts.Length != 7 ||
                parts[3] != "releases" || parts[4] != "download" || parts.Skip(1).Any(string.IsNullOrEmpty) ||
                Uri.UnescapeDataString(parts[^1]) != source.FileName || source.FileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                source.FileName is "." or ".." || Hash(source.ExpectedSha256) is null || source.HashSource != "GitHub public release")
                throw new ArgumentException("公开发布附件地址、名称或摘要无效。");
            return;
        }
        if (source.Kind == DownloadKind.GitClone)
        {
            if (uri.Host != "github.com" || !uri.AbsolutePath.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("无效的 GitHub Clone 来源。");
        }
        else if (uri.Host != "api.github.com" || !uri.AbsolutePath.StartsWith("/repos/", StringComparison.Ordinal)
            || !(source.Kind == DownloadKind.ReleaseAsset && uri.AbsolutePath.Contains("/releases/assets/", StringComparison.Ordinal)
                || source.Kind == DownloadKind.RepositoryZip && uri.AbsolutePath.Contains("/zipball/", StringComparison.Ordinal)
                || source.Kind == DownloadKind.RepositoryFile && uri.AbsolutePath.Contains("/contents/", StringComparison.Ordinal)))
            throw new ArgumentException("下载源类型和 GitHub API 路径不一致。");
    }
}
