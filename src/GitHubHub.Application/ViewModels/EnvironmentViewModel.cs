using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Environments;
using GitHubHub.Application.Projects;
namespace GitHubHub.Application.ViewModels;
public sealed partial class EnvironmentViewModel(EnvironmentManager manager,IEnvironmentDesktop desktop,IProjectStore projects):ObservableObject
{
    public ObservableCollection<RuntimeResult> Runtimes {get;}=[];
    public ObservableCollection<DependencyResult> Dependencies {get;}=[];
    public ObservableCollection<ProjectRow> Projects {get;}=[];
    [ObservableProperty] private ProjectRow? selectedProject;
    [ObservableProperty] private string projectPath="";
    [ObservableProperty] private string message="点击检测本机环境，将先列出实际 EXE 路径和固定版本命令供审阅。项目检查只读本地文件，不执行项目脚本。";
    [ObservableProperty] private string snapshotInfo="尚无检测结果。";
    [ObservableProperty] private string projectTypes="尚未识别项目类型。";
    [ObservableProperty] private bool isBusy;
    private CancellationTokenSource? active;private bool stopping;
    public EnvironmentSnapshot? Snapshot {get;private set;}
    partial void OnSelectedProjectChanged(ProjectRow? value){if(value is not null)ProjectPath=value.Path;}
    private async Task Run(Func<CancellationToken,Task> action)
    {
        if(IsBusy||stopping)return;IsBusy=true;using var cts=new CancellationTokenSource();active=cts;
        try{await action(cts.Token);}
        catch(OperationCanceledException){Message="检测已取消；此前已完成的快照保留，未保存部分结果。";}
        catch(Exception){Message="检测未完成：目录、权限、清单或本机探测异常。检查实际路径后重试；不会自动安装或修复。";}
        finally{active=null;IsBusy=false;}
    }
    private void Apply(EnvironmentSnapshot snapshot)
    {
        ProjectTypes=snapshot.ProjectPath is null?"尚未识别项目类型。":$"识别类型：{(snapshot.ProjectTypes.Count==0?"未知/没有受支持标记":string.Join("、",snapshot.ProjectTypes.Select(x=>x.Type).Distinct()))}\n"+string.Join("\n",snapshot.ProjectTypes.Select(x=>x.Type+" ← "+x.Evidence))+"\n"+string.Join("\n",snapshot.TypeWarnings);
        Snapshot=snapshot;Runtimes.Clear();foreach(var row in snapshot.Runtimes)Runtimes.Add(row);
        Dependencies.Clear();foreach(var row in snapshot.Dependencies)Dependencies.Add(row);
        SnapshotInfo=$"快照 UTC {snapshot.CapturedAtUtc:u} · {snapshot.OS} / {snapshot.Architecture}\n项目：{snapshot.ProjectPath??"未检查项目"}";
    }
    [RelayCommand] private Task RefreshProjectsAsync()=>Run(async token=>
    {
        var rows=await projects.LoadAsync(token);Projects.Clear();foreach(var p in rows)Projects.Add(new(p,Directory.Exists(p.LocalPath)||File.Exists(p.LocalPath)));
        Message="本地项目登记已刷新；可选择目录型项目，或直接选择其他本地目录。";
    });
    [RelayCommand] private Task BrowseAsync()=>Run(async _=>{if(await desktop.ChooseFolderAsync() is {} path)ProjectPath=path;});
    [RelayCommand] private Task ScanAsync()=>Run(async token=>
    {
        Message="正在查找本机工具路径…";var candidates=await manager.DiscoverAsync(token);token.ThrowIfCancellationRequested();
        if(!await desktop.ReviewProbesAsync(candidates)){Message="未授权执行版本命令，当前快照保留。";return;}
        Message="正在运行固定版本查询；每条命令最多 5 秒，可取消…";
        Apply(await manager.ProbeAsync(candidates,token));
        Message=$"本机检测结束：{Runtimes.Count(x=>x.State==DetectionState.Detected)} 项已检测，{Runtimes.Count(x=>x.State==DetectionState.Missing)} 项未找到，其他请查看证据。此结果不代表项目可运行。";
    });
    [RelayCommand] private Task InspectProjectAsync()=>Run(async token=>
    {
        var path=ProjectPath;Message="正在只读分析清单和安装元数据…";
        Apply(await manager.InspectProjectAsync(path,Snapshot,token));
        Message=$"项目检查结束：满足证据 {Dependencies.Count(x=>x.State==DependencyState.Satisfied)}，未找到 {Dependencies.Count(x=>x.State==DependencyState.Missing)}，版本不符 {Dependencies.Count(x=>x.State==DependencyState.VersionMismatch)}；其余项目请查看无法确定/无效原因。没有执行构建、包恢复或安装。";
    });
    [RelayCommand] private Task ExportAsync()=>Run(async token=>
    {
        if(Snapshot is null){Message="请先完成一次检测。";return;}
        if(await desktop.SaveReportAsync(EnvironmentManager.Export(Snapshot),token))Message="已导出实际检测快照，包含本机工具和项目路径；请按需分享。";
    });
    [RelayCommand] private void Cancel()=>active?.Cancel();
    public async Task StopAsync(){stopping=true;active?.Cancel();while(IsBusy)await Task.Delay(25);}
}
