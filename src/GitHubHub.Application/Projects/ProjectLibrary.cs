using System.Text.Json;
using GitHubHub.Application.Abstractions;
using GitHubHub.Core.Entities;
namespace GitHubHub.Application.Projects;
public static class ProjectAudit
{
    public static ProjectOperation New(LocalProject p,ProjectOperationKind kind)=>new()
    {LocalProjectId=p.Id,Kind=kind,Status=ProjectOperationStatus.Running,ProjectName=p.Name,ProjectPath=p.LocalPath,
        OldVersion=p.LocalVersion,OldEvidence=p.VersionEvidence,OldPackagePath=p.PackagePath,OldSourceUrl=p.SourceUrl,OldDownloadTaskId=p.DownloadTaskId,OldDirectorySha256=p.DirectorySha256,OldContentSha256=p.ContentSha256,OldCommit=p.CommitSha,StartedAtUtc=DateTime.UtcNow};
    public static async Task Finish(IProjectStore store,ProjectOperation op,CancellationToken token)
    {op.FinishedAtUtc=DateTime.UtcNow;await store.SaveOperationAsync(op,token);}
    public static async Task Failed(IProjectStore store,ProjectOperation op,Exception ex,IErrorReporter errors)
    {
        op.Status=ex is OperationCanceledException?ProjectOperationStatus.Cancelled:ProjectOperationStatus.Failed;op.Detail=ex.Message;
        try{await Finish(store,op,CancellationToken.None);}catch(Exception save){errors.Report(save,"保存项目操作记录");}
    }
}
public sealed class ProjectLibrary(IProjectStore store,IProjectFileSystem files,IProjectGit git,IProjectConfirmation confirmation,IErrorReporter errors):IProjectLibrary
{
    private readonly SemaphoreSlim mutations=new(1,1);
    private bool initialized;
    public async Task InitializeAsync(CancellationToken token=default)
    {
        await mutations.WaitAsync(token);
        try{if(initialized)return;await store.RecoverAsync(token);await store.SynchronizeAsync(token);initialized=true;}
        finally{mutations.Release();}
    }
    private static string[] Tags(string json){try{return JsonSerializer.Deserialize<string[]>(json)??[];}catch(JsonException){return [];}}
    public async Task<IReadOnlyList<ProjectRow>> ListAsync(ProjectFilter filter,CancellationToken token=default)
    {
        var projects=await store.LoadAsync(token);
        return await Task.Run<IReadOnlyList<ProjectRow>>(()=>
        {
            var rows=projects.Select(p=>new ProjectRow(p,files.Exists(p.LocalPath))).Where(r=>
                (filter.Search.Length==0||(r.Name+" "+r.Path+" "+r.Project.RepositoryFullName+" "+r.Project.Notes+" "+string.Join(" ",Tags(r.Project.TagsJson))).Contains(filter.Search,StringComparison.OrdinalIgnoreCase))
                &&(filter.Category.Length==0||r.Project.Category.Equals(filter.Category,StringComparison.OrdinalIgnoreCase))
                &&(filter.Tag.Length==0||Tags(r.Project.TagsJson).Contains(filter.Tag,StringComparer.OrdinalIgnoreCase))
                &&(!filter.State.HasValue||r.Project.State==filter.State)&&(!filter.Kind.HasValue||r.Project.Kind==filter.Kind)
                &&(!filter.FavoritesOnly||r.Project.IsFavorite)&&(!filter.MissingOnly||!r.Exists));
            return filter.Sort switch
            {
                ProjectSort.RecentlyAdded=>rows.OrderByDescending(x=>x.Project.AddedAtUtc).ToArray(),
                ProjectSort.RecentlyChecked=>rows.OrderByDescending(x=>x.Project.LastCheckAttemptUtc).ToArray(),
                _=>rows.OrderByDescending(x=>x.Project.IsFavorite).ThenBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToArray()
            };
        },token);
    }
    public Task SaveMetadataAsync(long id,ProjectMetadata data,CancellationToken token)
    {
        if(!Enum.IsDefined(data.State)||data.Category.Length>100||data.Notes.Length>10000||data.Tags.Length>32||data.Tags.Any(x=>x.Length is 0 or >64)||data.CheckIntervalHours is <1 or >168)
            throw new ArgumentException("分类≤100 字符，备注≤10000 字符，标签≤32 个且各≤64 字符，定时检查间隔 1..168 小时。");
        return store.SaveMetadataAsync(id,data with{Tags=data.Tags.Distinct(StringComparer.OrdinalIgnoreCase).ToArray()},token);
    }
    public async Task<long> ImportAsync(string path,string name,CancellationToken token)
    {
        await files.ValidateProjectPathAsync(path,token);path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var project=new LocalProject{Name=string.IsNullOrWhiteSpace(name)?Path.GetFileName(path):name.Trim(),LocalPath=path,AddedAtUtc=DateTime.UtcNow,Kind=LocalProjectKind.Imported};
        if(project.Name.Length>200)throw new ArgumentException("项目名称过长。");
        if(files.IsGit(path))
        {var info=await git.InspectAsync(path,token);project.Kind=LocalProjectKind.GitRepository;project.CommitSha=info.CommitSha;project.LocalVersion=info.CommitSha;project.VersionEvidence=VersionEvidence.GitCommit;
            project.SourceUrl=info.Remote;project.RepositoryFullName=Repository(info.Remote);}
        else if(!files.IsDirectory(path))project.ContentSha256=await files.HashAsync(path,token);
        if(!await confirmation.ConfirmAsync(new("登记现有项目",project.Name,path,"只登记实际路径，不执行其中的文件。")))return 0;
        var id=await store.ImportAsync(project,token);project.Id=id;
        var op=ProjectAudit.New(project,ProjectOperationKind.Import);op.Status=ProjectOperationStatus.Completed;op.Detail="用户明确登记实际路径；未执行文件。";await ProjectAudit.Finish(store,op,token);return id;
    }
    public static string Repository(string remote)
    {
        if(remote.StartsWith("git@github.com:",StringComparison.OrdinalIgnoreCase))remote="https://github.com/"+remote[15..];
        if(!Uri.TryCreate(remote,UriKind.Absolute,out var uri)||uri.Host!="github.com")return "";
        var parts=uri.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length!=2)return "";return parts[0]+"/"+(parts[1].EndsWith(".git",StringComparison.OrdinalIgnoreCase)?parts[1][..^4]:parts[1]);
    }
    public async Task RelocateAsync(long id,string path,CancellationToken token)
    {
        await mutations.WaitAsync(token);
        ProjectOperation? op=null;
        try
        {
            var p=await store.GetAsync(id,token);op=ProjectAudit.New(p,ProjectOperationKind.Relocate);await store.SaveOperationAsync(op,token);
            await files.ValidateProjectPathAsync(path,token);path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            GitProjectInfo? info=null;var verified=false;
            if(p.Kind==LocalProjectKind.GitRepository)
            {
                info=await git.InspectAsync(path,token);
                if(p.RepositoryFullName.Length>0&&!Repository(info.Remote).Equals(p.RepositoryFullName,StringComparison.OrdinalIgnoreCase))throw new IOException("新 Git 目录远程身份与项目不符。");
                verified=p.RepositoryFullName.Length>0;
            }
            else if(!files.IsDirectory(path)&&p.ContentSha256 is {} hash)
            {if(!hash.Equals(await files.HashAsync(path,token),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("新文件摘要与原项目不符。");verified=true;}
            else if(files.IsDirectory(path)&&p.DirectorySha256 is {} directoryHash)
                verified=directoryHash.Equals(await files.DirectoryHashAsync(path,token),StringComparison.OrdinalIgnoreCase);
            var warning=verified?"目录/文件身份检查通过；只修改登记路径，不搬移或覆盖文件。":"无法证明新目录与旧内容完全一致；确认后标为用户核实，不冒充原内容校验通过。";
            if(!await confirmation.ConfirmAsync(new("重新定位",p.Name,path,warning,!verified)))
            {op.Status=ProjectOperationStatus.Cancelled;op.Detail="用户未确认重新定位。";}
            else
            {
                await store.RelocateAsync(id,path,token);
                if(!verified)await store.MarkRelocationUnverifiedAsync(id,token);
                if(info is not null)await store.SetGitVersionAsync(id,path,info.CommitSha,token);
                op.Status=ProjectOperationStatus.Completed;op.ResultPath=path;op.Detail=warning;
            }
            await ProjectAudit.Finish(store,op,token);
        }
        catch(Exception ex){if(op is not null)await ProjectAudit.Failed(store,op,ex,errors);throw;}
        finally{mutations.Release();}
    }
    public Task ForgetAsync(long id,CancellationToken token)=>Remove(id,false,token);
    public Task RecycleAsync(long id,CancellationToken token)=>Remove(id,true,token);
    private async Task Remove(long id,bool physical,CancellationToken token)
    {
        await mutations.WaitAsync(token);ProjectOperation? op=null;
        try
        {
            var p=await store.GetAsync(id,token);op=ProjectAudit.New(p,physical?ProjectOperationKind.RecycleFiles:ProjectOperationKind.ForgetRecord);await store.SaveOperationAsync(op,token);
            var detail=physical?"将实际文件/目录移动到同盘 .githubhub-trash 隔离备份，再删除登记。没有永久删除或自动清空。":"只删除数据库记录；实际文件和下载/安装历史保留，自动同步不会重新加入该路径。";
            if(physical&&p.Kind==LocalProjectKind.Installed)throw new IOException("已安装软件请使用系统卸载功能；这里只允许删除登记记录。");
            if(physical){await files.ValidateProjectPathAsync(p.LocalPath,token);if(files.IsGit(p.LocalPath)){var info=await git.InspectAsync(p.LocalPath,token);detail+="\n"+info.Summary;}}
            if(!await confirmation.ConfirmAsync(new(physical?"隔离备份实际文件":"删除项目记录",p.Name,p.LocalPath,detail))
                ||!await confirmation.ConfirmAsync(new("二次确认",p.Name,p.LocalPath,detail,true)))
            {op.Status=ProjectOperationStatus.Cancelled;op.Detail="用户取消二次确认；文件和项目记录未删除。";}
            else
            {
                if(physical){op.BackupPath=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(p.LocalPath))!,".githubhub-trash");await store.SaveOperationAsync(op,token);op.ResultPath=await files.RecycleAsync(p.LocalPath,token);}
                await store.ForgetAsync(id,token);op.LocalProjectId=null;op.Status=ProjectOperationStatus.Completed;
                op.Detail=physical?"文件已移动到隔离备份："+op.ResultPath+"。可手动恢复到未占用位置；不会自动清空。":"已仅删除项目记录，文件保留。";
            }
            await ProjectAudit.Finish(store,op,token);
        }
        catch(Exception ex){if(op is not null)await ProjectAudit.Failed(store,op,ex,errors);throw;}
        finally{mutations.Release();}
    }
    public async Task WaitForIdleAsync(){await mutations.WaitAsync();mutations.Release();}
    public async Task<ProjectConsistency> CheckConsistencyAsync(CancellationToken token)
    {
        var projects=await store.LoadAsync(token);var operations=await store.OperationsAsync(token);
        var issues=(await store.DatabaseIssuesAsync(token)).ToList();
        foreach(var p in projects.Where(x=>files.Exists(x.LocalPath)&&!files.IsDirectory(x.LocalPath)&&x.ContentSha256 is not null))
            try{if(!p.ContentSha256!.Equals(await files.HashAsync(p.LocalPath,token),StringComparison.OrdinalIgnoreCase))issues.Add("文件与登记摘要不同，需重新核实版本："+p.Name);}catch(IOException ex){issues.Add("文件校验失败："+p.Name+" · "+ex.Message);}
        await Task.Run(()=>
        {
            foreach(var p in projects){token.ThrowIfCancellationRequested();if(!files.Exists(p.LocalPath))issues.Add("路径失效："+p.Name+" · "+p.LocalPath);}
            var canonical=new List<(string Path,long Id)>();
            foreach(var p in projects)try{canonical.Add((Path.TrimEndingDirectorySeparator(Path.GetFullPath(p.LocalPath)),p.Id));}catch(Exception ex)when(ex is ArgumentException or IOException or NotSupportedException){issues.Add("路径格式无效："+p.Name);}
            foreach(var group in canonical.GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1))issues.Add("重复路径："+group.Key);
            foreach(var group in projects.Where(x=>x.RepositoryFullName.Length>0).GroupBy(x=>x.RepositoryFullName,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1))
                issues.Add("同一仓库存在多个本地项目（不自动合并）："+group.Key);
        },token);
        return new(issues,projects.Count,operations.Count);
    }
}
