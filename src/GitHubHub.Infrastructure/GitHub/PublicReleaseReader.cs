using System.Net;
using System.Text.RegularExpressions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Downloads;
using HtmlAgilityPack;

namespace GitHubHub.Infrastructure.GitHub;

/// <summary>Anonymous public pages only. Never forwards the API token or follows external redirects.</summary>
public sealed class PublicReleaseReader(HttpClient http) : IPublicReleaseReader
{
    private readonly Dictionary<string,(DateTimeOffset Until, ReleaseInfo Release)> cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim gate = new(1,1);
    private DateTimeOffset blockedUntil;
    public async Task<ReleaseInfo> ReadAsync(string repository,CancellationToken token)
    {
        if (!Regex.IsMatch(repository, @"\A[A-Za-z0-9-]+/[A-Za-z0-9_.-]+\z") || repository.Split('/')[1] is "." or "..")
            throw new InvalidDataException("仓库地址无效。");
        await gate.WaitAsync(token);
        try
        {
            if (cache.TryGetValue(repository,out var existing) && existing.Until>DateTimeOffset.UtcNow)
                return existing.Release;
            if (blockedUntil>DateTimeOffset.UtcNow) throw new InvalidDataException($"公开网页请求过于频繁，请在 {blockedUntil.LocalDateTime:t} 后再试。");
            var root = $"https://github.com/{repository}/releases/";
            using var latest = await http.GetAsync(root+"latest",token);
            CheckLimit(latest);
            var location = latest.Headers.Location;
            if ((int)latest.StatusCode is not (301 or 302 or 307 or 308) || location is null)
                throw new InvalidDataException("没有找到可核对的正式版，请打开发布页。");
            var url = new Uri(new Uri(root),location).AbsoluteUri;
            if (!url.StartsWith(root+"tag/",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("发布页已跳转到其他仓库，已停止读取。");
            var tag = url[(root+"tag/").Length..];
            if (tag.Length is 0 or > 256 || tag.IndexOfAny(['/','?','#'])>=0 || Uri.UnescapeDataString(tag) is "." or "..")
                throw new InvalidDataException("无法核对发布标签。");
            using var page = await http.GetAsync(root+"expanded_assets/"+tag,token);
            CheckLimit(page);
            page.EnsureSuccessStatusCode();
            var doc = new HtmlDocument();
            doc.LoadHtml(await page.Content.ReadAsStringAsync(token));
            var assets = new List<ReleaseAssetInfo>();
            var prefix = $"/{repository}/releases/download/{tag}/";
            foreach (var row in doc.DocumentNode.Descendants("li"))
            {
                token.ThrowIfCancellationRequested();
                var anchors = row.Descendants("a").Where(a=>a.Attributes["href"]!=null).Take(2).ToArray();
                if (anchors.Length!=1) continue;
                var href = WebUtility.HtmlDecode(anchors[0].GetAttributeValue("href",""));
                if (!href.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) || href.Split('/')[5] != tag || href.IndexOfAny(['?','#','\\'])>=0) continue;
                var name = Uri.UnescapeDataString(href[prefix.Length..]);
                if (name.Length is 0 or >255 || name.Contains('/') || name.Contains('\\')) continue;
                var hashes = Regex.Matches(row.InnerText,@"sha256:[a-fA-F0-9]{64}(?![a-fA-F0-9])");
                if (hashes.Count!=1) continue;
                var item = new ReleaseAssetInfo(0,name,0,"https://github.com"+href,0,hashes[0].Value,true);
                try { DownloadSourceRules.Release(item); }
                catch(ArgumentException) { continue; }
                assets.Add(item);
            }
            if (assets.Count==0) throw new InvalidDataException("网页没有可核验 SHA-256 的附件，请查看原发布页。");
            var label=Uri.UnescapeDataString(tag);
            var release=new ReleaseInfo(0,label,label,"",false,false,null,url,assets);
            if(cache.Count>=64)cache.Clear();
            cache[repository]=(DateTimeOffset.UtcNow.AddMinutes(5),release);
            return release;
        }
        finally { gate.Release(); }
    }
    private void CheckLimit(HttpResponseMessage response)
    {
        if ((int)response.StatusCode is not (429 or 403)) return;
        var retry=response.Headers.RetryAfter;
        blockedUntil=retry?.Date ?? DateTimeOffset.UtcNow.Add(retry?.Delta ?? TimeSpan.FromMinutes(5));
        throw new InvalidDataException($"公开网页暂不可用（HTTP {(int)response.StatusCode}），请在 {blockedUntil.LocalDateTime:t} 后重试。");
    }
}
