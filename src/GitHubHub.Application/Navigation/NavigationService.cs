using CommunityToolkit.Mvvm.ComponentModel;
namespace GitHubHub.Application.Navigation;

public sealed record PageDefinition(string Id, string Title, string Glyph, string Description, string PlannedScope);
public interface INavigationService { IReadOnlyList<PageDefinition> Pages { get; } PageDefinition Current { get; } event EventHandler? Changed; void Navigate(string id); }
public sealed class NavigationService : INavigationService
{
    public IReadOnlyList<PageDefinition> Pages { get; } = [
    new("store","软件商店","◈","发现 Windows 开源软件","分类、榜单与正式版"),
    new("home","工作台","⌂","让开源项目，井然有序。","应用概览与快捷入口"),
new("discover","项目发现","◇","发现值得关注的 GitHub 项目","关键词搜索、排序与分页"),
new("browser","仓库浏览器","▤","在一个地方了解仓库","仓库元数据与 Release"),
new("downloads","批量下载","↓","管理每一次下载","任务队列、暂停恢复与下载历史"),
new("library","本地项目库","▣","连接你的本地项目","项目导入、目录与版本记录"),
new("install","软件安装","⊞","从 Release 到本地软件","资源选择、安装计划与用户确认"),
new("updates","更新管理","↻","掌握项目的新版本","订阅、版本比较与更新提示"),
new("collections","项目合集","▦","整理你的开源收藏","创建合集与归类收藏"),
new("environment","环境管理","⚙","了解项目所需的环境","环境检测与依赖状态"),
new("settings","设置","☷","按你的习惯配置工作台","用户设置、数据位置与日志")];
    public PageDefinition Current { get; private set; }
    public event EventHandler? Changed;
    public NavigationService() { Current = Pages[0]; }
    public void Navigate(string id) { var page = Pages.SingleOrDefault(x => x.Id == id) ?? throw new ArgumentOutOfRangeException(nameof(id)); if (page == Current) return; Current = page; Changed?.Invoke(this, EventArgs.Empty); }
}
