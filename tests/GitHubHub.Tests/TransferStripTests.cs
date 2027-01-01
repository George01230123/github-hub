using GitHubHub.Application.Downloads;
using GitHubHub.Application.ViewModels;
using GitHubHub.Core.Entities;
using Xunit;

namespace GitHubHub.Tests;

public sealed class TransferStripTests
{
    [Fact]
    public async Task FocusSurvivesCompletionAndDismissalDoesNotDeleteOrRotateBack()
    {
        var queue=new TestDownloadQueue();
        using var vm=new DownloadQueueViewModel(queue,new StubDownloadStorage(),new InlineDispatcher(),new RecordingErrors());
        var dir=Path.GetTempPath();
        var first=new DownloadItem(1,"one.zip","https://example.org/1",Path.Combine(dir,"one.zip"),DownloadStatus.Running,50,100,null,null,1);
        var second=first with {Id=2,FileName="two.zip",SourceUrl="https://example.org/2",TargetPath=Path.Combine(dir,"two.zip")};
        queue.Snapshot=new(1,[first,second],[],3);
        await vm.InitializeAsync();
        Assert.Equal(50,vm.FloatingTask!.Item.Percent);
        vm.FocusStoreDownload(new(2,"two.zip",100,second.SourceUrl,0),dir);
        Assert.Equal(2,vm.FloatingTask!.Item.Id);
        queue.Snapshot=new(2,[first,second with {Status=DownloadStatus.Completed}],[],3);
        await vm.InitializeAsync();
        Assert.True(vm.FloatingTask!.CanReview);
        vm.DismissTransferCommand.Execute(null);
        Assert.Equal(1,vm.FloatingTask!.Item.Id);
        vm.DismissTransferCommand.Execute(null);
        Assert.Null(vm.FloatingTask);
        Assert.Equal(2,vm.Tasks.Count);
    }
}
