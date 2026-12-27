using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Projects;
using GitHubHub.Core.Entities;
namespace GitHubHub.Application.ViewModels;
public sealed class ProjectSelection { public long? Id {get;set;} }
public sealed partial class LocalLibraryViewModel(IProjectLibrary library,IProjectUpdates updates,IProjectGit git,IProjectLauncher launcher,ProjectSelection selection,IErrorReporter errors,IProjectTypeInspector? types=null):ObservableObject
{
    [ObservableProperty]private IReadOnlyList<ProjectRow> projects=[];
    [ObservableProperty]private ProjectRow? selectedProject;
    [ObservableProperty]private string search="";
    [ObservableProperty]private string categoryFilter="";
    [ObservableProperty]private string tagFilter="";
    [ObservableProperty]private string stateFilter="全部";
    [ObservableProperty]private string kindFilter="全部";
    [ObservableProperty]private bool favoritesOnly;
    [ObservableProperty]private bool missingOnly;
    [ObservableProperty]private ProjectSort sort=ProjectSort.Name;
    [ObservableProperty]private string category="";
    [ObservableProperty]private string tagText="";
    [ObservableProperty]private string notes="";
    [ObservableProperty]private bool favorite;
    [ObservableProperty]private ProjectState state;
    [ObservableProperty]private bool scheduledChecks;
    [ObservableProperty]private int checkIntervalHours=24;
    [ObservableProperty]private string importPath="";
    [ObservableProperty]private string importName="";
    [ObservableProperty]private string relocatePath="";
    [ObservableProperty]private GitProjectInfo? gitInfo;
    [ObservableProperty]private string message="自动登记真实完成的下载；登记下载不表示已安装。";
    [ObservableProperty]private string projectTypeDetail="尚未识别源码类型；选择目录型项目后点击识别。";
    [ObservableProperty]private bool isBusy;
    public string[] States{get;}=["全部",..Enum.GetNames<ProjectState>()];
    public string[] Kinds{get;}=["全部",..Enum.GetNames<LocalProjectKind>()];
    public ProjectState[] EditStates{get;}=Enum.GetValues<ProjectState>();
    public ProjectSort[] Sorts{get;}=Enum.GetValues<ProjectSort>();
    partial void OnSelectedProjectChanged(ProjectRow? value)
    {
        selection.Id=value?.Id;GitInfo=null;ProjectTypeDetail="尚未识别源码类型；选择目录型项目后点击识别。";
        if(value is null)return;var p=value.Project;Category=p.Category;Notes=p.Notes;Favorite=p.IsFavorite;State=p.State;ScheduledChecks=p.ScheduledChecks;CheckIntervalHours=p.CheckIntervalHours;RelocatePath=p.LocalPath;
        try{TagText=string.Join(", ",JsonSerializer.Deserialize<string[]>(p.TagsJson)??[]);}catch(JsonException){TagText="";}
    }
    [RelayCommand(IncludeCancelCommand=true)]private async Task InspectTypeAsync(CancellationToken token)
    {
        if(SelectedProject is null||types is null||IsBusy)return;var path=SelectedProject.Path;var id=SelectedProject.Id;IsBusy=true;
        try
        {
            var result=await types.InspectAsync(path,token);
            if(SelectedProject?.Id!=id||SelectedProject.Path!=path)return;
            ProjectTypeDetail=(result.Types.Count==0?"未知/未发现受支持标记":string.Join("、",result.Types.Select(x=>x.Type).Distinct()))+"\n"+string.Join("\n",result.Types.Select(x=>x.Type+" ← "+x.Evidence))+"\n"+string.Join("\n",result.Warnings);
            Message="源码类型按实际标记识别，不执行项目脚本；多语言项目可同时显示多种类型。";
        }
        catch(OperationCanceledException){Message="类型识别已取消。";}
        catch(Exception ex){Fail(ex);}finally{IsBusy=false;}
    }
    public async Task StopTypeInspectionAsync(){InspectTypeCommand.Cancel();if(InspectTypeCommand.ExecutionTask is {} task)await task;}
    [RelayCommand]public async Task RefreshAsync()
    {
        IsBusy=true;
        try
        {
            await library.InitializeAsync();var id=SelectedProject?.Id??selection.Id;
            Projects=await library.ListAsync(new(Search,CategoryFilter,TagFilter,Enum.TryParse<ProjectState>(StateFilter,out var state)?state:null,
                Enum.TryParse<LocalProjectKind>(KindFilter,out var kind)?kind:null,FavoritesOnly,MissingOnly,Sort));
            SelectedProject=Projects.FirstOrDefault(x=>x.Id==id);Message=$"{Projects.Count} 个匹配项目；版本证据按实际下载/安装/Git 状态区分。";
        }
        catch(Exception ex){Fail(ex);}finally{IsBusy=false;}
    }
    [RelayCommand]private async Task SaveAsync()
    {
        if(SelectedProject is null)return;
        await Action(async()=>{await library.SaveMetadataAsync(SelectedProject.Id,new(Category,TagText.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries),Notes,Favorite,State,ScheduledChecks,CheckIntervalHours),default);await RefreshAsync();},"项目元数据已保存；定时任务只检查，不自动安装或更新。");
    }
    [RelayCommand(IncludeCancelCommand=true)]private Task ImportAsync(CancellationToken token)=>Action(async()=>{await library.ImportAsync(ImportPath,ImportName,token);await RefreshAsync();},"导入流程已结束；只登记实际路径。");
    [RelayCommand]private Task RelocateAsync()=>SelectedProject is null?Task.CompletedTask:Action(async()=>{await library.RelocateAsync(SelectedProject.Id,RelocatePath,default);await RefreshAsync();},"重新定位流程结束；请核对操作记录。");
    [RelayCommand]private Task ForgetAsync()=>SelectedProject is null?Task.CompletedTask:Action(async()=>{await library.ForgetAsync(SelectedProject.Id,default);await RefreshAsync();},"记录清理流程结束；未永久删除文件。");
    [RelayCommand]private Task RecycleAsync()=>SelectedProject is null?Task.CompletedTask:Action(async()=>{await library.RecycleAsync(SelectedProject.Id,default);await RefreshAsync();},"实际文件隔离流程结束；备份位置保存在操作记录。");
    [RelayCommand]private Task OpenFolderAsync()=>Open(ProjectOpenTarget.Folder);
    [RelayCommand]private Task OpenTerminalAsync()=>Open(ProjectOpenTarget.Terminal);
    [RelayCommand]private Task OpenCodeAsync()=>Open(ProjectOpenTarget.VsCode);
    private Task Open(ProjectOpenTarget target)=>SelectedProject is null?Task.CompletedTask:Action(()=>launcher.OpenAsync(SelectedProject.Path,target),"已请求打开所选项目位置。");
    [RelayCommand(IncludeCancelCommand=true)]private Task InspectGitAsync(CancellationToken token)=>SelectedProject is null?Task.CompletedTask:Action(async()=>GitInfo=await git.InspectAsync(SelectedProject.Path,token),"读取的是本地 Git 状态，未联网。");
    [RelayCommand(IncludeCancelCommand=true)]private Task FetchAsync(CancellationToken token)=>SelectedProject is null?Task.CompletedTask:Action(async()=>GitInfo=await updates.FetchAsync(SelectedProject.Id,token),"Fetch 已结束；工作树未被自动更新。");
    [RelayCommand(IncludeCancelCommand=true)]private Task ApplyGitAsync(CancellationToken token)=>SelectedProject is null||GitInfo is null?Task.CompletedTask:Action(async()=>{await updates.ApplyGitAsync(SelectedProject.Id,GitInfo,token);GitInfo=await git.InspectAsync(SelectedProject.Path,token);await RefreshAsync();},"源码更新流程已结束，请核对实际 HEAD 和操作记录。");
    [RelayCommand]private Task CheckConsistencyAsync()=>Action(async()=>{var report=await library.CheckConsistencyAsync(default);Message=$"{report.Projects} 项目 / {report.Operations} 操作\n"+(report.Issues.Count==0?"数据库与路径检查通过。":string.Join("\n",report.Issues));},"",false);
    private async Task Action(Func<Task> action,string success,bool replace=true)
    {IsBusy=true;try{await action();if(replace)Message=success;}catch(OperationCanceledException){Message="操作已取消。";}catch(Exception ex){Fail(ex);}finally{IsBusy=false;}}
    private void Fail(Exception ex){errors.Report(ex,"本地项目管理");Message=ex is IOException or ArgumentException or InvalidOperationException?ex.Message:"项目操作失败，请检查日志。";}
}
