using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;
using GitHubHub.Application.Installations;
using GitHubHub.Core.Entities;
namespace GitHubHub.Application.ViewModels;
public sealed partial class InstallationViewModel(IInstallationManager manager,IDownloadLocationService locations,IErrorReporter errors):ObservableObject
{
    [ObservableProperty]private IReadOnlyList<InstallCandidate> candidates=[];
    [ObservableProperty]private InstallCandidate? selectedCandidate;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]private PackageInspection? package;
    [ObservableProperty]private IReadOnlyList<Installation> history=[];
    [ObservableProperty]private Installation? selectedRecord;
    [ObservableProperty]private string targetDirectory=Path.Combine(manager.DefaultDirectory,"new-application");
    [ObservableProperty]private string installedDirectory="";
    [ObservableProperty]private string message="仅显示真实完成的 Release 下载。先识别，再审阅确认；不会自动执行未知文件。";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]private bool isBusy;
    [ObservableProperty] private string stage="";
    private bool CanRequest => !IsBusy && Package is not null && (Package.CanExtract || Package.CanExecute);
    partial void OnSelectedCandidateChanged(InstallCandidate? value)
    { Package=null;if(value is not null)TargetDirectory=Path.Combine(manager.DefaultDirectory,Path.GetFileNameWithoutExtension(value.FileName)); }
    public async Task InitializeAsync(){await manager.InitializeAsync();await RefreshAsync();}
    [RelayCommand]private async Task RefreshAsync()
    {
        try{Candidates=await manager.CandidatesAsync();History=(await manager.LoadAsync()).History;}
        catch(Exception ex){Fail(ex);}
    }
    [RelayCommand(IncludeCancelCommand=true)]private async Task InspectAsync(CancellationToken token)
    {
        if(SelectedCandidate is null){Message="请先选择一个完成的 Release 下载。";return;}
        var selected=SelectedCandidate.TaskId;
        Stage="正在识别文件类型并检查安装包";IsBusy=true;
        try{var inspected=await manager.InspectAsync(selected,token);if(SelectedCandidate?.TaskId==selected){Package=inspected;Message=Package.Detail+" "+Package.ActionText;}}
        catch(OperationCanceledException){Message="已取消检查。";}
        catch(Exception ex){Package=null;Fail(ex);}
        finally{IsBusy=false;Stage="";}
    }
    [RelayCommand(IncludeCancelCommand=true,CanExecute=nameof(CanRequest))]private async Task InstallAsync(CancellationToken token)
    {
        if(SelectedCandidate is null||Package is null){Message="请先识别所选包。";return;}
        var id=SelectedCandidate.TaskId;var reviewed=Package;var target=TargetDirectory;
        Stage="准备安装审阅";IsBusy=true;Message="正在重新校验；随后必须在确认窗口明确授权。";
        try
        {
            var result=await manager.InstallAsync(id,reviewed,target,token,value=>Stage=value);
            Message=result is null?"用户未确认，没有执行安装或解压。":result.Detail;
        }
        catch(OperationCanceledException){Message="操作已取消。";}
        catch(Exception ex){Fail(ex);}
        finally{IsBusy=false;Stage="";await RefreshAsync();}
    }
    [RelayCommand]private async Task RegisterDirectoryAsync()
    {
        if(SelectedRecord is null){Message="请选择安装器记录。";return;}
        try{await manager.RegisterInstalledDirectoryAsync(SelectedRecord.Id,InstalledDirectory,CancellationToken.None);Message="已按用户确认登记目录；不冒充系统安装验证。";await RefreshAsync();}
        catch(Exception ex){Fail(ex);}
    }
    [RelayCommand]private async Task OpenDirectoryAsync()
    {
        try{var directory=SelectedRecord?.TargetPath??manager.DefaultDirectory;await locations.OpenAsync(directory);}
        catch(Exception ex){Fail(ex);}
    }
    private void Fail(Exception ex){errors.Report(ex,"安装页面");Message=ex is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException?ex.Message:"操作失败，请检查日志。";}
}
