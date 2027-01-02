using System.Windows;
using GitHubHub.Application.Downloads;
using GitHubHub.Application.ViewModels;
using GitHubHub.App.Views;
using GitHubHub.Core.Entities;
using Xunit;

namespace GitHubHub.Tests;

[CollectionDefinition("WPF layout", DisableParallelization = true)]
public sealed class WpfLayoutCollection { }

[Collection("WPF layout")]
public sealed class DownloadViewTests
{
    [Fact]
    public async Task ActualWpfDownloadViewLaysOutReadonlyProgressAndHistory()
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var app = new GitHubHub.App.App();
                app.InitializeComponent();
                var queue = new TestDownloadQueue
                {
                    Snapshot = new(1, [
                        new DownloadItem(1, "test.bin", "https://github.com/test/repo/releases/download/v1/test.bin",
                            "C:/test.bin", DownloadStatus.Running, 5, 10, null, "downloading", 1024),
                        new DownloadItem(2, "done.bin", "https://github.com/test/repo/releases/download/v1/done.bin",
                            "C:/done.bin", DownloadStatus.Completed, 10, 10, null, "completed", 0)],
                        [new DownloadHistoryItem(1, 2, "done.bin", "C:/done.bin", true, 10, null, DateTime.UtcNow)], 3)
                };
                using var vm = new DownloadQueueViewModel(queue, new StubDownloadStorage(), new InlineDispatcher(), new RecordingErrors());
                vm.InitializeAsync().GetAwaiter().GetResult();
                var view = new DownloadQueueView { DataContext = vm };
                view.Measure(new Size(1000, 800));
                view.Arrange(new Rect(0, 0, 1000, 800));
                view.UpdateLayout();
                Assert.Equal(2, vm.Tasks.Count);
                Assert.Equal(50, vm.Tasks[0].Item.Percent);
                Assert.True(view.IsMeasureValid);
                var errors = new RecordingErrors();
                var discovery = new DiscoveryViewModel(new TestGitHubClient(), errors) { LanguageFilter = "C#", MinimumStars = "10" };
                var explorer = new RepositoryExplorerViewModel(new TestGitHubClient(), new GitHubHub.Infrastructure.Markdown.SafeMarkdownService(), new TestExternalLinks(), errors)
                {
                    ReadmeBlocks = [new GitHubHub.Application.Catalog.MarkdownBlock("heading", [new("Safe README")], 1)],
                    Contents = [new GitHubHub.Application.Catalog.RepositoryContent("src", "src", "dir", 0, null)]
                };
                using var settings = new ApiSettingsViewModel(new MemoryTokenStore(), new GitHubHub.Infrastructure.GitHub.ApiResponseCache(), new GitHubHub.Infrastructure.GitHub.ApiSessionState(), new GitHubHub.Application.Abstractions.GitHubApiOptions(), new InlineDispatcher(), errors);
                foreach (var other in new System.Windows.Controls.UserControl[] {
                    new DiscoveryView { DataContext = discovery }, new RepositoryExplorerView { DataContext = explorer }, new ApiSettingsView { DataContext = settings }, new InstallationView(), new LocalLibraryView(), new UpdateCenterView(), new CollectionCenterView(), new EnvironmentView() })
                {
                    other.Measure(new Size(1000, 800)); other.Arrange(new Rect(0, 0, 1000, 800)); other.UpdateLayout();
                    Assert.True(other.IsMeasureValid);
                    if(other is EnvironmentView){other.Measure(new Size(740,480));other.Arrange(new Rect(0,0,740,480));other.UpdateLayout();Assert.True(other.IsMeasureValid);}
                    if(other is CollectionCenterView)
                    {
                        var tabs=FindTabs(other);Assert.NotNull(tabs);Assert.Equal(2,tabs.Items.Count);
                        tabs.SelectedIndex=1;other.Measure(new Size(740,480));other.Arrange(new Rect(0,0,740,480));other.UpdateLayout();Assert.True(other.IsMeasureValid);
                    }
                }
                var client=new TestGitHubClient();
                using var store=new StoreViewModel(client,errors,new(client,errors),vm,new GitHubHub.Application.Navigation.NavigationService(),discovery);
                var shop=new StoreView{DataContext=store};
                foreach(var size in new[]{new Size(1110,800),new Size(795,620)}){
                    shop.Measure(size);shop.Arrange(new Rect(size));shop.UpdateLayout();
                    Assert.True(shop.IsMeasureValid);
                    Assert.True(shop.ActualWidth<=size.Width+1);
                }
                discovery.Dispose(); explorer.Dispose();
                result.SetResult();
            }
            catch (Exception ex) { result.SetException(ex); }
        })
        { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await result.Task.WaitAsync(TimeSpan.FromSeconds(60));
    }
    private static System.Windows.Controls.TabControl? FindTabs(System.Windows.DependencyObject node)
    {
        if(node is System.Windows.Controls.TabControl tabs)return tabs;
        for(var i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);i++)
        {
            var found=FindTabs(System.Windows.Media.VisualTreeHelper.GetChild(node,i));if(found is not null)return found;
        }
        return null;
    }

}
