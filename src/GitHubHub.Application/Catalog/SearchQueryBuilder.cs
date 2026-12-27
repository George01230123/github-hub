using System.Globalization;
using System.Text.RegularExpressions;
namespace GitHubHub.Application.Catalog;

public static partial class SearchQueryBuilder
{
    public static string Build(string keywords, DiscoveryFilters filters)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(keywords)) parts.Add(keywords.Trim());
        if (!string.IsNullOrWhiteSpace(filters.Language))
        {
            if (!filters.Language.Trim().All(x => char.IsLetterOrDigit(x) || " #+._-".Contains(x))) throw new ArgumentException("语言只能包含名称、空格及 # + . - 字符。");
            parts.Add($"language:\"{filters.Language.Trim()}\"");
        }
        if (filters.MinimumStars is < 0) throw new ArgumentException("最低 Star 数不能为负数。");
        if (filters.MaximumStars is < 0 || filters.MinimumStars > filters.MaximumStars) throw new ArgumentException("Star 范围无效。");
        if (filters.MaximumStars.HasValue) parts.Add($"stars:<={filters.MaximumStars.Value}");
        if (filters.MinimumStars.HasValue) parts.Add($"stars:>={filters.MinimumStars.Value}");
        if (filters.UpdatedSince.HasValue) parts.Add("pushed:>=" + filters.UpdatedSince.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(filters.License))
        {
            if (!LicensePattern().IsMatch(filters.License.Trim())) throw new ArgumentException("请输入许可证标识，例如 mit 或 apache-2.0。");
            parts.Add("license:" + filters.License.Trim());
        }
        parts.Add(filters.Kind switch { RepositoryKind.Source => "fork:false", RepositoryKind.Fork => "fork:only", RepositoryKind.Archived => "archived:true", RepositoryKind.Active => "archived:false", _ => "" });
        if (parts.All(string.IsNullOrWhiteSpace)) throw new ArgumentException("请输入关键词或至少一个筛选条件。");
        if (!parts.Any(x => x.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("is:public", StringComparer.OrdinalIgnoreCase))) parts.Add("is:public");
        return string.Join(" ", parts.Where(x => !string.IsNullOrWhiteSpace(x)));
    }
    [GeneratedRegex(@"^[a-zA-Z0-9.-]+$", RegexOptions.CultureInvariant)] private static partial Regex LicensePattern();
}
