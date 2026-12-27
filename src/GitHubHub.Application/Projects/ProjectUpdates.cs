using System.Text.Json;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Downloads;
using GitHubHub.Application.Installations;
using GitHubHub.Core.Entities;
namespace GitHubHub.Application.Projects;
public sealed class ProjectUpdates(IProjectStore store,IProjectFileSystem files,IProjectGit git,IGitHubClient api,IDownloadQueue downloads,
    IInstallationManager installations,IProjectConfirmation confirmation,IErrorReporter errors):IProjectUpdates
{
    private readonly SemaphoreSlim operation=new(1,1);
    private async Task<ProjectOperation> Op(long id,CancellationToken token)=>
        (await store.OperationsAsync(token)).SingleOrDefault(x=>x.Id==id)??throw new InvalidOperationException("操作记录不存在。");
    private static ReleaseInfo Release(ProjectOperation op)=>op.ReleaseJson is {} json?JsonSerializer.Deserialize<ReleaseInfo>(json)??throw new IOException("Release 数据无效。"):throw new IOException("此记录不含真实 Release 数据。");
    private async Task<ProjectOperation> Run(long id,ProjectOperationKind kind,Func<LocalProject,ProjectOperation,Task> action,CancellationToken token)
    {
        await operation.WaitAsync(token);ProjectOperation? op=null;
        try
        {
            var p=await store.GetAsync(id,token);op=ProjectAudit.New(p,kind);await store.SaveOperationAsync(op,token);
            await action(p,op);if(op.Status==ProjectOperationStatus.Running)op.Status=ProjectOperationStatus.Completed;
            await ProjectAudit.Finish(store,op,CancellationToken.None);return op;
        }
        catch(Exception ex){if(op is not null)await ProjectAudit.Failed(store,op,ex,errors);throw;}
        finally{operation.Release();}
    }
    public Task<ProjectOperation> CheckReleaseAsync(long id,CancellationToken token)=>Run(id,ProjectOperationKind.CheckRelease,async(p,op)=>
    {
        await store.TouchCheckAsync(id,DateTime.UtcNow,token);
        var parts=p.RepositoryFullName.Split('/');
        if(parts.Length!=2||parts.Any(x=>x.Length==0))throw new IOException("项目没有可验证的 GitHub owner/repo；未伪造远程版本。");
        var release=await api.GetLatestReleaseAsync(parts[0],parts[1],token);
        if(release is null){op.Status=ProjectOperationStatus.ComparisonUnknown;op.Detail="没有可访问的正式 Release（也可能无权限）；不能据此宣称已是最新。";return;}
        op.ReleaseJson=JsonSerializer.Serialize(release);op.NewVersion=release.TagName;
        var ignored=JsonSerializer.Deserialize<string[]>(p.IgnoredTagsJson)??[];
        var order=p.VersionEvidence==VersionEvidence.GitCommit?ReleaseVersionOrder.Unknown:ReleaseVersionComparer.Compare(release.TagName,p.LocalVersion);
        op.Status=ignored.Contains(release.TagName,StringComparer.Ordinal)?ProjectOperationStatus.Ignored:order switch
        {ReleaseVersionOrder.Newer=>ProjectOperationStatus.UpdateAvailable,ReleaseVersionOrder.Unknown=>ProjectOperationStatus.ComparisonUnknown,_=>ProjectOperationStatus.UpToDate};
        op.Detail=$"真实 latest Release：{release.TagName}；本地证据 {p.VersionEvidence}；比较 {order}。"+
            (p.VersionEvidence==VersionEvidence.DownloadTag?"本地仅为已下载版本，不表示已安装。":"")+
            (order==ReleaseVersionOrder.Unknown?"版本无法自动比较；只可明确手动选择资源，不宣称新旧关系。":"");
    },token);
    public async Task IgnoreAsync(long checkId,CancellationToken token)
    {
        var check=await Op(checkId,token);if(check.LocalProjectId is not {} id)throw new IOException("原项目已移除。");
        var release=Release(check);
        await Run(id,ProjectOperationKind.IgnoreRelease,async(_,op)=>
        {await store.IgnoreAsync(id,release.TagName,token);op.NewVersion=release.TagName;op.Detail="用户忽略此精确标签，后续检查仍获取真实版本但标为忽略。";},token);
    }
    public async Task<GitProjectInfo> FetchAsync(long id,CancellationToken token)
    {
        GitProjectInfo? result=null;
        await Run(id,ProjectOperationKind.FetchGit,async(p,op)=>
        {result=await git.FetchAsync(p.LocalPath,token);await store.TouchFetchAsync(id,DateTime.UtcNow,token);op.OldCommit=result.CommitSha;op.NewCommit=result.TrackingSha;op.Detail="Fetch 完成；仅更新应用远程跟踪引用，未修改工作树。\n"+result.Summary;},token);
        return result!;
    }
    public async Task ApplyGitAsync(long id,GitProjectInfo preview,CancellationToken token)
    {
        await Run(id,ProjectOperationKind.ApplyGit,async(p,op)=>
        {
            if(p.Kind!=LocalProjectKind.GitRepository)throw new IOException("不是 Git 项目。");
            if(!preview.Clean||preview.Ahead!=0||preview.Behind is not >0)throw new IOException("存在本地修改/提交/分叉或没有可快进更新；不会覆盖或强制重置。");
            if(!await confirmation.ConfirmAsync(new("应用 Git 快进更新",p.Name,p.LocalPath,preview.Summary+"\n"+string.Join("\n",preview.Changes.Take(100))+"\n将再次检查 HEAD、分支、远程引用和工作区；不执行 reset --hard/clean/stash。")))
            {op.Status=ProjectOperationStatus.Cancelled;op.Detail="用户未确认源码更新。";return;}
            var reference="refs/githubhub/backups/"+Guid.NewGuid().ToString("N");op.BackupPath=reference;op.OldCommit=preview.CommitSha;op.NewCommit=preview.TrackingSha;
            await store.SaveOperationAsync(op,token);
            await git.ApplyFastForwardAsync(p.LocalPath,preview,reference,token);
            var actual=await git.InspectAsync(p.LocalPath,token);
            if(actual.CommitSha!=preview.TrackingSha)throw new IOException("实际提交与预览不符，未记录更新成功。");
            await store.SetGitVersionAsync(id,p.LocalPath,actual.CommitSha,token);
            op.Detail="实际 HEAD 已快进到 "+actual.CommitSha+"；旧提交受引用保护，可导出到新目录恢复，不覆盖现有工作区。";
        },token);
    }
    public async Task<ProjectOperation> PrepareReleaseAsync(long checkId,long assetId,IReadOnlyList<string> configs,string directory,CancellationToken token)
    {
        var check=await Op(checkId,token);
        if(check.LocalProjectId is not {} id||check.Kind!=ProjectOperationKind.CheckRelease||check.Status is not (ProjectOperationStatus.UpdateAvailable or ProjectOperationStatus.ComparisonUnknown))
            throw new IOException("请选择真实检查到的新版本，或明确标为无法比较的版本；忽略/旧版本不自动更新。");
        var release=Release(check);
        var asset=release.Assets.SingleOrDefault(x=>x.Id==assetId)??throw new IOException("未选择此 Release 的真实资源。");
        return await Run(id,ProjectOperationKind.PrepareRelease,async(p,op)=>
        {
            if(p.Kind is LocalProjectKind.GitRepository or LocalProjectKind.SourceArchive)throw new IOException("源码项目不能以安装包替换；使用 Git 预览或下载到新位置人工核对。");
            if(p.LocalVersion!=check.OldVersion)throw new IOException("本地版本已改变，请重新检查。");
            var url=new Uri(asset.DownloadUrl);var parts=url.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries);
            if(parts.Length<6||!string.Join("/",parts.Take(2)).Equals(p.RepositoryFullName,StringComparison.OrdinalIgnoreCase))throw new IOException("资源仓库与项目身份不符。");
            DownloadSourceRules.Release(asset);
            if(!Path.IsPathFullyQualified(directory))throw new IOException("下载目录必须是绝对路径。");
            op.ParentOperationId=check.Id;op.NewVersion=release.TagName;op.ReleaseJson=check.ReleaseJson;
            var text=$"本地 {p.LocalVersion} → 远程 {release.TagName}\n资源 {asset.Name} · {asset.Size:N0} 字节\n{asset.DownloadUrl}\n校验：{asset.Digest??"未提供官方哈希，只计算本地 SHA256"}\n"+
                (configs.Count==0?"未选择配置：仅保留旧包，不宣称配置已备份。":"将先备份明确选择的配置："+string.Join(", ",configs))+
                "\n请关闭使用这些配置的软件。旧目录/旧包保留，不自动安装；备份失败不下载。"+
                (check.Status==ProjectOperationStatus.ComparisonUnknown?"\n无法自动比较版本先后；本次是用户明确手动选择，不宣称新版本。":"");
            if(!await confirmation.ConfirmAsync(new("保留旧版本并准备更新下载",p.Name,p.LocalPath,text)))
            {op.Status=ProjectOperationStatus.Cancelled;op.Detail="用户取消更新准备；未下载或安装。";return;}
            var backup=await files.BackupAsync(p,configs,token);op.BackupPath=backup.Path;op.BackupSha256=backup.Sha256;
            if(p.Kind==LocalProjectKind.Portable)op.OldDirectorySha256=await files.DirectoryHashAsync(p.LocalPath,token);
            await store.SaveOperationAsync(op,token);
            await downloads.EnqueueAsync([asset],directory,token);
            var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            var task=(await downloads.GetSnapshotAsync()).Tasks.FirstOrDefault(x=>x.SourceUrl==asset.DownloadUrl&&
                string.Equals(Path.GetDirectoryName(x.TargetPath),full,StringComparison.OrdinalIgnoreCase))??throw new IOException("未找到实际加入的下载任务。");
            op.DownloadTaskId=task.Id;op.Status=ProjectOperationStatus.Queued;
            op.Detail="旧资源/所选配置已建立可验证快照；关联真实下载任务 "+task.Id+"。尚未安装。"+(configs.Count==0?"本次没有选择配置文件。":"");
        },token);
    }
    public async Task<ProjectOperation> RefreshOperationAsync(long id,CancellationToken token)
    {
        var op=await Op(id,token);if(op.Kind!=ProjectOperationKind.PrepareRelease||op.DownloadTaskId is not {} taskId)return op;
        var task=(await downloads.GetSnapshotAsync()).Tasks.SingleOrDefault(x=>x.Id==taskId);
        if(task is null){op.Detail="下载任务已移除；备份仍保留。";return op;}
        if(task.Status==DownloadStatus.Completed&&(op.InstallationId is null||op.Status is ProjectOperationStatus.Failed or ProjectOperationStatus.Cancelled)){var previousFailed=op.Status is ProjectOperationStatus.Failed or ProjectOperationStatus.Cancelled;op.InstallationId=null;op.Status=ProjectOperationStatus.ReadyToInstall;op.Detail="真实下载已完成并校验，安装仍需明确确认。旧版本和配置快照保留。"+(previousFailed?"此前失败记录保留；重试前请核实系统是否已被安装器部分修改。":"");}
        else if(task.Status is DownloadStatus.Failed or DownloadStatus.Cancelled){op.Status=ProjectOperationStatus.Failed;op.Detail="下载未完成："+task.Error+"；旧版本未替换，备份保留。";}
        await store.SaveOperationAsync(op,token);return op;
    }
    public async Task InstallAsync(long operationId,string target,CancellationToken token)
    {
        var parent=await RefreshOperationAsync(operationId,token);
        if(parent.LocalProjectId is not {} id||parent.Status!=ProjectOperationStatus.ReadyToInstall||parent.DownloadTaskId is not {} downloadId)throw new IOException("更新资源尚未真实下载完成。");
        await Run(id,ProjectOperationKind.InstallRelease,async(p,attempt)=>
        {
            attempt.ParentOperationId=parent.Id;attempt.NewVersion=parent.NewVersion;attempt.BackupPath=parent.BackupPath;attempt.BackupSha256=parent.BackupSha256;
            if(p.Kind is LocalProjectKind.GitRepository or LocalProjectKind.SourceArchive)throw new IOException("源码项目不得用安装器更新覆盖；请使用源码预览。");
            var inspection=await installations.InspectAsync(downloadId,token);
            var record=await installations.InstallAsync(downloadId,inspection,target,token);
            if(record is null){attempt.Status=ProjectOperationStatus.Cancelled;attempt.Detail="用户未确认安装；旧版本和备份保留。";return;}
            parent.InstallationId=record.Id;attempt.InstallationId=record.Id;
            if(record.Status is InstallationStatus.Extracted or InstallationStatus.VerifiedInstalled or InstallationStatus.RebootRequired)
            {
                if(record.LocalProjectId is null){attempt.Status=ProjectOperationStatus.AwaitingVerification;attempt.Detail="安装结果没有实际目录；请核实后登记。";}
                else
                {
                    await store.AdoptInstallationAsync(id,record.Id,token);parent.ResultPath=record.TargetPath;
                    attempt.ResultPath=record.TargetPath;attempt.Detail=record.Status==InstallationStatus.Extracted?"新版本已安全解压并关联；未启动程序，旧目录保留。":"Windows Installer 已确认产品状态；新目录关联完成。";
                }
            }
            else if(record.Status==InstallationStatus.InstallerFinished){attempt.Status=ProjectOperationStatus.AwaitingVerification;attempt.Detail="安装器已退出，未确认更新成功；请核实实际目录。";}
            else{attempt.Status=ProjectOperationStatus.Failed;attempt.Detail="安装未成功："+record.Detail+"；备份保留，可恢复到新目录。";}
            parent.Status=attempt.Status==ProjectOperationStatus.Running?ProjectOperationStatus.Completed:attempt.Status;parent.Detail=attempt.Detail;
            await store.SaveOperationAsync(parent,CancellationToken.None);
        },token);
    }
    public async Task RegisterInstalledAsync(long operationId,string directory,CancellationToken token)
    {
        var parent=await Op(operationId,token);
        if(parent.LocalProjectId is not {} id||parent.InstallationId is not {} installationId||parent.Status!=ProjectOperationStatus.AwaitingVerification)throw new IOException("此更新不处于待核实安装状态。");
        await Run(id,ProjectOperationKind.InstallRelease,async(p,attempt)=>
        {
            attempt.ParentOperationId=parent.Id;
            if(!await confirmation.ConfirmAsync(new("登记用户确认的更新目录",p.Name,directory,"请先在系统中确认安装已完成；此操作不冒充系统自动验证。",true)))
            {attempt.Status=ProjectOperationStatus.Cancelled;return;}
            await installations.RegisterInstalledDirectoryAsync(installationId,directory,token);
            await store.AdoptInstallationAsync(id,installationId,token);
            parent.ResultPath=directory;parent.Status=ProjectOperationStatus.UserConfirmed;parent.Detail="用户核实实际安装目录后关联，非自动安装验证。";
            attempt.Status=ProjectOperationStatus.UserConfirmed;attempt.Detail=parent.Detail;await store.SaveOperationAsync(parent,token);
        },token);
    }
    public async Task RestoreAsync(long operationId,string target,CancellationToken token)
    {
        var parent=await Op(operationId,token);if(parent.LocalProjectId is not {} id||parent.BackupPath is null||parent.BackupSha256 is null)throw new IOException("此记录没有有效配置/旧资源备份。");
        await Run(id,ProjectOperationKind.RestoreBackup,async(p,op)=>
        {
            op.ParentOperationId=parent.Id;
            if(!await confirmation.ConfirmAsync(new("恢复备份到新目录",p.Name,target,"只把经过摘要验证的旧包与配置复制到新目录。不会覆盖当前配置，不会运行旧安装包，也不宣称系统软件已回滚。")))
            {op.Status=ProjectOperationStatus.Cancelled;return;}
            op.ResultPath=await files.RestoreAsync(new(parent.BackupPath,parent.BackupSha256),target,token);
            op.Detail="旧安装资源/配置已验证并恢复到新目录；请核实后通过安装页的明确确认流程重装旧包。系统安装状态未自动回滚。";
        },token);
    }
    public async Task ExportOldGitAsync(long operationId,string target,CancellationToken token)
    {
        var parent=await Op(operationId,token);if(parent.LocalProjectId is not {} id||parent.OldCommit is null)throw new IOException("没有可恢复的 Git 提交。");
        await Run(id,ProjectOperationKind.ExportOldCommit,async(p,op)=>
        {
            op.ParentOperationId=parent.Id;op.OldCommit=parent.OldCommit;
            if(!await confirmation.ConfirmAsync(new("导出旧提交到新目录",p.Name,target,"当前分支和未提交修改保持原样；不是 reset，也不宣称当前工作树已回滚。")))
            {op.Status=ProjectOperationStatus.Cancelled;return;}
            await git.ExportAsync(p.LocalPath,parent.OldCommit,target,token);op.ResultPath=target;op.Detail="旧提交已导出到新目录；原工作区未覆盖。";
        },token);
    }
    public async Task RollbackPortableAsync(long operationId,CancellationToken token)
    {
        var parent=await Op(operationId,token);if(parent.LocalProjectId is not {} id)throw new IOException("原项目已移除。");
        await Run(id,ProjectOperationKind.RollbackPortable,async(p,op)=>
        {
            op.ParentOperationId=parent.Id;
            if(p.Kind!=LocalProjectKind.Portable||!files.IsDirectory(parent.ProjectPath)||parent.OldDirectorySha256 is null)throw new IOException("仅可切回仍保留、可验证的旧便携目录。");
            if(!parent.OldDirectorySha256.Equals(await files.DirectoryHashAsync(parent.ProjectPath,token),StringComparison.OrdinalIgnoreCase))throw new IOException("旧目录在备份后发生修改；未替换或覆盖文件，请手动核对。");
            if(!await confirmation.ConfirmAsync(new("切回旧便携版本登记",p.Name,parent.ProjectPath,"仅改变项目库当前路径/版本，保留新旧两份文件；不是系统安装器回滚。",true)))
            {op.Status=ProjectOperationStatus.Cancelled;return;}
            await store.RollbackPathAsync(id,parent,token);op.ResultPath=parent.ProjectPath;op.Detail="已切回旧便携目录登记；新版本目录仍保留，未覆盖用户文件。";
        },token);
    }
    public async Task WaitForIdleAsync(){await operation.WaitAsync();operation.Release();}
}
