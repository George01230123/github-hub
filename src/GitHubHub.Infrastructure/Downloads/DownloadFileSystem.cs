using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GitHubHub.Application.Downloads;
namespace GitHubHub.Infrastructure.Downloads;

public interface IDownloadFileIo
{
    Task<Stream> OpenWriteAsync(string path, bool append, CancellationToken token);
    Task EnsureSpaceAsync(string path, long? remaining, CancellationToken token);
}
public sealed class DownloadFileIo : IDownloadFileIo
{
    public Task<Stream> OpenWriteAsync(string path, bool append, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("临时文件不能是链接。");
        Stream stream = new FileStream(path, append ? FileMode.Open : FileMode.Create, append ? FileAccess.ReadWrite : FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (append) stream.Position = stream.Length;
        return Task.FromResult(stream);
    }
    public Task EnsureSpaceAsync(string path, long? remaining, CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        if (!remaining.HasValue) return;
        var root = Path.GetPathRoot(Path.GetFullPath(path))!;
        if (root.StartsWith("\\", StringComparison.Ordinal)) return; // UNC free space is enforced by actual writes.
        if (new DriveInfo(root).AvailableFreeSpace < remaining.Value) throw new IOException("目标磁盘空间不足。", unchecked((int)0x80070070));
    }, token);
}
public sealed record FileCheckpoint(string SourceKey, long Length, string Sha256, string? ETag, DateTime? LastModifiedUtc, bool RangeSupported, bool Ready, string? Verification);
public static class DownloadArtifacts
{
    public static string Part(string target) => target + ".githubhub.part";
    public static string Meta(string target) => target + ".githubhub.meta.json";
    public static string CloneStage(string target) => target + ".githubhub.clone.partial";
    public static string GitLog(string target) => target + ".githubhub.git.log";
    public static string Key(TransferRequest request) => request.SourceKey ?? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{request.Kind}|{request.SourceUrl}|{request.ExpectedCommit}|{request.CloneDepth}")));
    public static async Task<string> HashAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
    }
    public static async Task<FileCheckpoint?> ReadAsync(string target, CancellationToken token)
    {
        var path = Meta(target);
        if (!File.Exists(path)) return null;
        if (new FileInfo(path).Length > 16384) throw new InvalidDataException("下载检查点过大。");
        try { return JsonSerializer.Deserialize<FileCheckpoint>(await File.ReadAllTextAsync(path, token)); }
        catch (JsonException) { return null; }
    }
    public static async Task WriteAsync(string target, FileCheckpoint checkpoint, CancellationToken token)
    {
        var path = Meta(target); var temporary = path + ".tmp";
        if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) || File.Exists(temporary) && File.GetAttributes(temporary).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("下载检查点不能是链接。");
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(checkpoint), token);
        File.Move(temporary, path, true);
    }
    public static string Verification(string? expected, string hashSource) => expected is null
        ? "仅记录本地 SHA256；无官方哈希，未验证来源真实性"
        : hashSource == "GitHub public release" ? "SHA256 与 GitHub 公开发布页一致，未验证发布者签名"
        : hashSource == "GitHub API asset.digest" ? "SHA256 与 GitHub Release digest 匹配；不是发布者签名验证" : "SHA256 与用户提供值匹配；未验证发布者身份";
    public static void CheckExpected(string actual, string? expected)
    {
        if (expected is not null && !actual.Equals(DownloadSourceRules.Hash(expected), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("SHA256 不匹配；临时文件未提交，来源真实性未获确认。");
    }
}
