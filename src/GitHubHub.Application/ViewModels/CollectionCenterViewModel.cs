using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Collections;
namespace GitHubHub.Application.ViewModels;

public sealed partial class CollectionCenterViewModel(ICollectionStore store,CollectionManager manager,SubscriptionChecker checker,ICollectionDesktop desktop):ObservableObject
{
    public ObservableCollection<CollectionRow> Collections { get; }=[];
    public ObservableCollection<CollectionRepository> Repositories { get; }=[];
    public ObservableCollection<SubscriptionRow> Subscriptions { get; }=[];
    public ObservableCollection<NoticeRow> Notices { get; }=[];
    public IReadOnlyList<CollectionSort> Sorts { get; }=Enum.GetValues<CollectionSort>();
    [ObservableProperty] private CollectionRow? selectedCollection;
    [ObservableProperty] private CollectionRepository? selectedRepository;
    [ObservableProperty] private SubscriptionRow? selectedSubscription;
    [ObservableProperty] private NoticeRow? selectedNotice;
    [ObservableProperty] private string name="";
    [ObservableProperty] private string description="";
    [ObservableProperty] private string repositoryName="";
    [ObservableProperty] private string search="";
    [ObservableProperty] private CollectionSort sort;
    [ObservableProperty] private bool includePrereleases;
    [ObservableProperty] private bool scheduledChecks;
    [ObservableProperty] private int intervalHours=24;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string message="导入会新建合集；同名合集允许存在。订阅首次成功检查建立基线，只提醒之后新发现的 Release。";
    private CancellationTokenSource? active;
    private readonly CancellationTokenSource lifetime=new();
    private readonly List<Task> pendingLoads=[];
    private long selectionGeneration;
    partial void OnSelectedCollectionChanged(CollectionRow? value)
    {
        Name=value?.Name??"";Description=value?.Description??"";Repositories.Clear();
        var generation=++selectionGeneration;
        if(value is not null&&!lifetime.IsCancellationRequested){pendingLoads.RemoveAll(x=>x.IsCompleted);pendingLoads.Add(LoadItemsAsync(value.Id,generation));}
    }
    private async Task LoadItemsAsync(long id,long generation)
    {
        try{var items=await store.ItemsAsync(id,lifetime.Token);if(generation!=selectionGeneration)return;foreach(var row in items)Repositories.Add(row);}
        catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        catch(Exception){if(generation==selectionGeneration)Message="合集仓库读取失败，请刷新重试。";}
    }
    partial void OnSelectedSubscriptionChanged(SubscriptionRow? value)
    {
        if(value is null)return;RepositoryName=value.FullName;IncludePrereleases=value.Settings.IncludePrereleases;ScheduledChecks=value.Settings.ScheduledChecks;IntervalHours=value.Settings.IntervalHours;
    }
    private async Task Run(Func<CancellationToken,Task> action)
    {
        if(IsBusy||lifetime.IsCancellationRequested)return;
        IsBusy=true;using var cts=new CancellationTokenSource();active=cts;
        try{await action(cts.Token);await ReloadAsync(cts.Token);}
        catch(OperationCanceledException){Message="操作已取消；已提交的独立订阅检查结果保留。";}
        catch(GitHubHub.Application.Catalog.GitHubApiException ex){Message=$"GitHub {ex.Kind}（HTTP {ex.StatusCode}）；请求未成功。"+(ex.RetryAtUtc is {} retry?$" 请于 {retry:u} 后重试。":" 请检查网络或仓库权限后重试。");}
        catch(Exception ex){Message=ex is ArgumentException or System.Text.Json.JsonException or InvalidOperationException?ex.Message:"操作失败，网络或仓库可能不可访问；请重试。";}
        finally{active=null;IsBusy=false;}
    }
    private async Task ReloadAsync(CancellationToken token)
    {
        var id=SelectedCollection?.Id;
        var collections=await store.ListAsync(Search,Sort,token);var subscriptions=await store.SubscriptionsAsync(token);var notices=await store.NoticesAsync(token);
        Collections.Clear();foreach(var row in collections)Collections.Add(row);
        SelectedCollection=Collections.FirstOrDefault(x=>x.Id==id);
        if(SelectedCollection is {} selected)
        {
            var generation=++selectionGeneration;var items=await store.ItemsAsync(selected.Id,token);
            if(generation==selectionGeneration){Repositories.Clear();foreach(var row in items)Repositories.Add(row);}
        }
        var subscriptionId=SelectedSubscription?.Settings.Id;
        Subscriptions.Clear();foreach(var row in subscriptions)Subscriptions.Add(row);
        SelectedSubscription=Subscriptions.FirstOrDefault(x=>x.Settings.Id==subscriptionId);
        Notices.Clear();foreach(var row in notices)Notices.Add(row);
    }
    [RelayCommand] private Task RefreshAsync()=>Run(ReloadAsync);
    [RelayCommand] private void NewCollection(){SelectedCollection=null;Name="";Description="";}
    [RelayCommand] private Task SaveAsync()=>Run(async token=>{var id=await manager.SaveAsync(SelectedCollection?.Id,Name,Description,token);await ReloadAsync(token);SelectedCollection=Collections.FirstOrDefault(x=>x.Id==id);Message="合集已保存。";});
    [RelayCommand] private Task DeleteAsync()=>Run(async token=>{if(SelectedCollection is not {} c)return;if(await desktop.ConfirmDeleteAsync(c.Name)){await store.DeleteAsync(c.Id,token);Message="合集已删除，仓库与订阅保留。";}});
    [RelayCommand] private Task AddRepositoryAsync()=>Run(async token=>{if(SelectedCollection is not {} c)throw new ArgumentException("请先选择或保存合集。");await manager.AddAsync(c.Id,RepositoryName,token);Message="真实仓库已解析并添加；重复成员不会重复创建。";});
    [RelayCommand] private Task RemoveRepositoryAsync()=>Run(async token=>{if(SelectedCollection is {} c&&SelectedRepository is {} r)await store.RemoveAsync(c.Id,r.Id,token);});
    [RelayCommand] private Task MoveUpAsync()=>Move(-1);
    [RelayCommand] private Task MoveDownAsync()=>Move(1);
    private Task Move(int direction)=>Run(async token=>{if(SelectedCollection is {} c&&SelectedRepository is {} r)await store.MoveAsync(c.Id,r.Id,direction,token);});
    [RelayCommand] private Task ImportAsync()=>Run(async token=>{var json=await desktop.ReadImportAsync(token);if(json is null)return;var id=await manager.ImportAsync(json,token);await ReloadAsync(token);SelectedCollection=Collections.FirstOrDefault(x=>x.Id==id);Message="导入成功，已新建合集。";});
    [RelayCommand] private Task ExportAsync()=>Run(async token=>{if(SelectedCollection is not {} c)throw new ArgumentException("请先选择合集。");if(await desktop.WriteExportAsync(await manager.ExportAsync(c.Id,token),token))Message="合集已导出，不含 Token、订阅或本地路径。";});
    [RelayCommand] private Task SubscribeAsync()=>Run(async token=>{await manager.SubscribeAsync(RepositoryName,IncludePrereleases,ScheduledChecks,IntervalHours,token);Message="订阅设置已保存；点击检查建立首次基线。";});
    [RelayCommand] private Task UnsubscribeAsync()=>Run(async token=>{if(SelectedSubscription is not {} s)return;if(await desktop.ConfirmDeleteAsync("订阅 "+s.FullName+" 及其提醒记录"))await store.UnsubscribeAsync(s.Settings.Id,token);});
    [RelayCommand] private Task CheckAsync()=>Run(async token=>{await checker.CheckAsync(SelectedSubscription?.Settings.Id,token:token);Message="检查已结束，请查看成功时间和错误列；首次成功检查仅建立基线。";});
    [RelayCommand] private Task ReadAsync()=>Run(async token=>{if(SelectedNotice is {} n)await store.MarkAsync(n.Notice.Id,false,token);});
    [RelayCommand] private Task IgnoreAsync()=>Run(async token=>{if(SelectedNotice is {} n)await store.MarkAsync(n.Notice.Id,true,token);});
    [RelayCommand] private void Cancel()=>active?.Cancel();
    public async Task StopAsync(){lifetime.Cancel();active?.Cancel();while(IsBusy)await Task.Delay(25);await Task.WhenAll(pendingLoads);await checker.WaitForIdleAsync();}
}
