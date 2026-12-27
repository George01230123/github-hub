using System.Diagnostics;
using System.Windows;
using GitHubHub.Application.Catalog;
using GitHubHub.Infrastructure.Markdown;
namespace GitHubHub.App;

public sealed class ExternalLinkService : IExternalLinkService
{
    public Task OpenAsync(string url)
    {
        var safe = SafeMarkdownService.SafeUrl(url);
        if (safe is null) return Task.CompletedTask;
        var uri = new Uri(safe);
        if (MessageBox.Show($"将在默认浏览器打开外部链接。\n域名：{uri.IdnHost}\n{uri.AbsoluteUri}", "确认打开链接", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return Task.CompletedTask;
    }
}
