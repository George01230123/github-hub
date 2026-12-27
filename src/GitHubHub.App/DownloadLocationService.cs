using System.Diagnostics;
using System.IO;
using GitHubHub.Application.Downloads;
namespace GitHubHub.App;
public sealed class DownloadLocationService : IDownloadLocationService
{
    public Task OpenAsync(string path) => Task.Run(() =>
    {
        var directory = Directory.Exists(path) ? path : Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is null || !Directory.Exists(directory)) throw new DirectoryNotFoundException("下载目录不存在。");
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add(directory); Process.Start(start)?.Dispose();
    });
}
