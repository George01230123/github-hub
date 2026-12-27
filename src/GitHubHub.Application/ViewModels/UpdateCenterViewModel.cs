using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Downloads;
using GitHubHub.Application.Projects;
using GitHubHub.Core.Entities;
namespace GitHubHub.Application.ViewModels;
public sealed partial class UpdateCenterViewModel(IProjectLibrary library,IProjectStore store,IProjectUpdates updates,IDownloadStorage downloads,IProjectLauncher launcher,ProjectSelection selection,IErrorReporter errors):ObservableObject
{
    [ObservableProperty]private IReadOnlyList<LocalProject> projects=[];
    [ObservableProperty]private LocalProject? selectedProject;
    [ObservableProperty]private IReadOnlyList<ProjectOperation> history=[];
    [ObservableProperty]private ProjectOperation? selectedOperation;
    [ObservableProperty]private ReleaseInfo? release;
    [ObservableProperty]private ReleaseAssetInfo? selectedAsset;
    [ObservableProperty]private string configPaths="";
    [ObservableProperty]private string downloadDirectory=downloads.DefaultDirectory;
    [ObservableProperty]private string installDirectory="";
    [ObservableProperty]private string recoveryDirectory="";
    [ObservableProperty]private string message="手动/定时检查真实 Release；所有下载、安装、源码应用和恢复仍需明确操作。";
    [ObservableProperty]private bool isBusy;
    partial void OnSelectedProjectChanged(LocalProject? value){selection.Id=value?.Id;Release=null;}
    partial void OnSelectedOperationChanged(ProjectOperation? value)
    {
        try{Release=value?.ReleaseJson is {} json?JsonSerializer.Deserialize<ReleaseInfo>(json):null;}
        catch(JsonException){Release=null;}
        SelectedAsset=null;
    }
    [RelayCommand]public async Task RefreshAsync()
    {
        IsBusy=true;
        try
        {
            await library.InitializeAsync();var projectId=SelectedProject?.Id??selection.Id;Projects=await store.LoadAsync(default);
            SelectedProject=Projects.FirstOrDefault(x=>x.Id==projectId);
            var id=SelectedOperation?.Id;History=await store.OperationsAsync(default);SelectedOperation=History.FirstOrDefault(x=>x.Id==id);
        }
        catch(Exception ex){Fail(ex);}finally{IsBusy=false;}
    }
    [RelayCommand(IncludeCancelCommand=true)]private Task CheckAsync(CancellationToken token)=>SelectedProject is null?Task.CompletedTask:Action(async()=>
    {var op=await updates.CheckReleaseAsync(SelectedProject.Id,token);await RefreshAsync();SelectedOperation=History.Single(x=>x.Id==op.Id);Message=op.Detail;});
    [RelayCommand]private Task IgnoreAsync()=>SelectedOperation is null?Task.CompletedTask:Action(async()=>{await updates.IgnoreAsync(SelectedOperation.Id,default);Message="已忽略精确标签；后台仍可记录真实检查。";await RefreshAsync();});
    [RelayCommand(IncludeCancelCommand=true)]private Task PrepareAsync(CancellationToken token)=>SelectedOperation is null||SelectedAsset is null?Task.CompletedTask:Action(async()=>
    {
        var op=await updates.PrepareReleaseAsync(SelectedOperation.Id,SelectedAsset.Id,ConfigPaths.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries),DownloadDirectory,token);
        await RefreshAsync();SelectedOperation=History.Single(x=>x.Id==op.Id);Message=op.Detail;
    });
    [RelayCommand]private Task RefreshDownloadAsync()=>SelectedOperation is null?Task.CompletedTask:Action(async()=>
    {var op=await updates.RefreshOperationAsync(SelectedOperation.Id,default);await RefreshAsync();SelectedOperation=History.Single(x=>x.Id==op.Id);Message=op.Detail;});
    [RelayCommand(IncludeCancelCommand=true)]private Task InstallAsync(CancellationToken token)=>SelectedOperation is null?Task.CompletedTask:Action(async()=>
    {await updates.InstallAsync(SelectedOperation.Id,InstallDirectory,token);Message="操作结束；以安装审计的实际状态为准，不凭退出码冒充成功。";await RefreshAsync();});
    [RelayCommand]private Task RegisterInstalledAsync()=>SelectedOperation is null?Task.CompletedTask:Action(async()=>
    {await updates.RegisterInstalledAsync(SelectedOperation.Id,InstallDirectory,default);Message="已处理用户确认的目录登记。";await RefreshAsync();});
    [RelayCommand(IncludeCancelCommand=true)]private Task RestoreAsync(CancellationToken token)=>SelectedOperation is null?Task.CompletedTask:Action(async()=>
    {await updates.RestoreAsync(SelectedOperation.Id,RecoveryDirectory,token);Message="恢复流程结束，只写新目录，不宣称系统软件已回滚。";await RefreshAsync();});
    [RelayCommand(IncludeCancelCommand=true)]private Task ExportGitAsync(CancellationToken token)=>SelectedOperation is null?Task.CompletedTask:Action(async()=>
    {await updates.ExportOldGitAsync(SelectedOperation.Id,RecoveryDirectory,token);Message="旧提交导出流程结束；原工作区未覆盖。";await RefreshAsync();});
    [RelayCommand]private Task RollbackPortableAsync()=>SelectedOperation is null?Task.CompletedTask:Action(async()=>
    {await updates.RollbackPortableAsync(SelectedOperation.Id,default);Message="便携路径切回流程结束，文件不被自动删除。";await RefreshAsync();});
    [RelayCommand]private Task OpenResultAsync()=>SelectedOperation is null?Task.CompletedTask:Action(()=>launcher.OpenAsync(SelectedOperation.ResultPath??(SelectedOperation.BackupPath?.StartsWith("refs/",StringComparison.Ordinal)==true?SelectedOperation.ProjectPath:SelectedOperation.BackupPath)??SelectedOperation.ProjectPath,ProjectOpenTarget.Folder));
    private async Task Action(Func<Task> action)
    {IsBusy=true;try{await action();}catch(OperationCanceledException){Message="操作已取消；已提交的步骤请查看审计。";}catch(Exception ex){Fail(ex);await RefreshAsync();}finally{IsBusy=false;}}
    private void Fail(Exception ex){errors.Report(ex,"版本更新中心");Message=ex is IOException or ArgumentException or InvalidOperationException or GitHubApiException?ex.Message:"更新操作失败，请检查日志。";}
}
