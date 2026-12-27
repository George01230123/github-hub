using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;

namespace GitHubHub.Infrastructure.Downloads;

public sealed class DownloadStorage(IAppPaths paths) : IDownloadStorage
{
    public string DefaultDirectory => Path.Combine(paths.DataDirectory, "downloads");
    public Task<string> AllocateAsync(string directory, string fileName, IReadOnlyCollection<string> reservedPaths, CancellationToken cancellationToken) => Task.Run(() =>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        var stem = fileName.Split('.')[0].ToUpperInvariant();
        if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || fileName.Contains('/') || fileName.Contains('\\')
            || fileName.EndsWith('.') || fileName.EndsWith(' ') || fileName is "." or ".."
            || stem is "CON" or "PRN" or "AUX" or "NUL" || stem.Length == 4 &&
                (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(stem[3]))
            throw new ArgumentException("下载目标名称不是有效的 Windows 文件名。");
        if (!Path.IsPathFullyQualified(directory)) throw new ArgumentException("下载目录必须是绝对路径。");
        var root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
        var reserved = new HashSet<string>(reservedPaths.SelectMany(x => Artifacts(x)), StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < 10000; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = index == 0 ? fileName : $"{Path.GetFileNameWithoutExtension(fileName)} ({index}){Path.GetExtension(fileName)}";
            var target = Path.Combine(root, name);
            if (Artifacts(target).All(x => !File.Exists(x) && !Directory.Exists(x) && !reserved.Contains(x))) return target;
        }
        throw new IOException("下载目录存在过多同名文件，请换一个目录。");
    }, cancellationToken);
    public Task<long> GetPartialLengthAsync(string targetPath) => Task.Run(() =>
    {
        var file = new FileInfo(PartialPath(targetPath));
        return file.Exists ? file.Length : 0L;
    });
    public Task ResetPartialAsync(string targetPath) => Task.Run(() => File.Delete(PartialPath(targetPath)));
    private static string[] Artifacts(string p) => [p, PartialPath(p), p + ".githubhub.meta.json", p + ".githubhub.meta.json.tmp", p + ".githubhub.clone.partial", p + ".githubhub.git.log"];
    public static string PartialPath(string targetPath) => targetPath + ".githubhub.part";
}

public sealed class DownloadSessionLock(IAppPaths paths) : IDownloadSessionLock, IDisposable
{
    private FileStream? lease;
    public Task AcquireAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (lease is not null) return;
        Directory.CreateDirectory(paths.DataDirectory);
        try { lease = new FileStream(Path.Combine(paths.DataDirectory, "download-queue.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException ex) { throw new IOException("下载队列正被另一个 GitHub Hub 实例使用，请关闭另一个实例后重试。", ex); }
    }, cancellationToken);
    public void Dispose() => lease?.Dispose();
}
