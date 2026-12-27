using GitHubHub.Application.Downloads;
namespace GitHubHub.Infrastructure.Downloads;
public sealed class DownloadLogReader : IDownloadLogReader
{
    public Task<string> ReadAsync(string path) => Task.Run(() =>
    {
        if (!path.EndsWith(".githubhub.git.log", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("只允许读取任务的 Git 日志。");
        if (!File.Exists(path)) return "尚无 Git 日志。";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (stream.Length > 32768) stream.Seek(-32768, SeekOrigin.End);
        using var reader = new StreamReader(stream); return reader.ReadToEnd();
    });
}
