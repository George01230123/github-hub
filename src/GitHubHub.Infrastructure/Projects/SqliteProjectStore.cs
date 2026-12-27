using System.Text.Json;
using GitHubHub.Application.Projects;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace GitHubHub.Infrastructure.Projects;
public sealed class SqliteProjectStore(IDbContextFactory<HubDbContext> factory):IProjectStore
{
    private readonly SemaphoreSlim writes=new(1,1);
    private Task Write(Func<HubDbContext,Task> action,CancellationToken token)=>Task.Run(async()=>
    {
        await writes.WaitAsync(token);
        try{await using var db=await factory.CreateDbContextAsync(token);await using var tx=await db.Database.BeginTransactionAsync(token);
            await action(db);await db.SaveChangesAsync(token);await tx.CommitAsync(token);}
        finally{writes.Release();}
    },token);
    private Task<T> Read<T>(Func<HubDbContext,Task<T>> action,CancellationToken token)=>Task.Run(async()=>{await using var db=await factory.CreateDbContextAsync(token);return await action(db);},token);
    private static async Task<LocalProject> Find(HubDbContext db,long id,CancellationToken token)=>
        await db.LocalProjects.FindAsync([id],token)??throw new InvalidOperationException("项目记录不存在。");
    public Task SynchronizeAsync(CancellationToken token)=>Write(async db=>
    {
        foreach(var task in await db.DownloadTasks.Where(x=>x.Status==DownloadStatus.Completed).ToArrayAsync(token))
            await ProjectRegistration.RegisterDownloadAsync(db,task,token);
        foreach(var install in await db.Installations.Where(x=>x.LocalProjectId!=null).OrderBy(x=>x.Id).ToArrayAsync(token))
        {var p=await db.LocalProjects.FindAsync([install.LocalProjectId],token);if(p is not null&&p.SourceUrl.Length==0)ProjectRegistration.EnrichInstallation(p,install);}
    },token);
    public Task<IReadOnlyList<LocalProject>> LoadAsync(CancellationToken token)=>Read<IReadOnlyList<LocalProject>>(async db=>await db.LocalProjects.AsNoTracking().ToArrayAsync(token),token);
    public Task<LocalProject> GetAsync(long id,CancellationToken token)=>Read(async db=>await db.LocalProjects.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,token)??throw new InvalidOperationException("项目不存在。"),token);
    public async Task<long> ImportAsync(LocalProject project,CancellationToken token)
    {
        await Write(async db=>
        {
            project.LocalPath=ProjectRegistration.Normalize(project.LocalPath);
            if((await db.LocalProjects.ToArrayAsync(token)).Any(x=>ProjectRegistration.Normalize(x.LocalPath).Equals(project.LocalPath,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("同一路径的项目已存在。");
            var hidden=await db.AppSettings.SingleOrDefaultAsync(x=>x.Key==ProjectRegistration.HiddenKey(project.LocalPath),token);
            if(hidden is not null)db.AppSettings.Remove(hidden);
            db.LocalProjects.Add(project);
        },token);return project.Id;
    }
    public Task SaveMetadataAsync(long id,ProjectMetadata data,CancellationToken token)=>Write(async db=>
    {
        var p=await Find(db,id,token);p.Category=data.Category;p.TagsJson=JsonSerializer.Serialize(data.Tags);p.Notes=data.Notes;p.IsFavorite=data.Favorite;
        p.State=data.State;p.ScheduledChecks=data.ScheduledChecks;p.CheckIntervalHours=data.CheckIntervalHours;
    },token);
    public Task RelocateAsync(long id,string path,CancellationToken token)=>Write(async db=>
    {
        path=ProjectRegistration.Normalize(path);
        if((await db.LocalProjects.ToArrayAsync(token)).Any(x=>x.Id!=id&&ProjectRegistration.Normalize(x.LocalPath).Equals(path,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("新路径已登记到另一个项目，未合并或覆盖。");
        var p=await Find(db,id,token);var old=p.LocalPath;p.LocalPath=path;
        if(p.PackagePath is not null&&ProjectRegistration.Normalize(p.PackagePath).Equals(ProjectRegistration.Normalize(old),StringComparison.OrdinalIgnoreCase))p.PackagePath=path;
    },token);
    public Task MarkRelocationUnverifiedAsync(long id,CancellationToken token)=>Write(async db=>{var p=await Find(db,id,token);p.VersionEvidence=VersionEvidence.UserConfirmed;p.DirectorySha256=null;},token);
    public Task ForgetAsync(long id,CancellationToken token)=>Write(async db=>
    {
        var p=await Find(db,id,token);
        var key=ProjectRegistration.HiddenKey(p.LocalPath);
        if(!await db.AppSettings.AnyAsync(x=>x.Key==key,token))db.AppSettings.Add(new AppSetting{Key=key,Value="true"});
        db.LocalProjects.Remove(p);
    },token);
    public Task TouchCheckAsync(long id,DateTime utc,CancellationToken token)=>Write(async db=>(await Find(db,id,token)).LastCheckAttemptUtc=utc,token);
    public Task TouchFetchAsync(long id,DateTime utc,CancellationToken token)=>Write(async db=>(await Find(db,id,token)).LastFetchedUtc=utc,token);
    public Task IgnoreAsync(long id,string tag,CancellationToken token)=>Write(async db=>
    {
        var p=await Find(db,id,token);var ignored=JsonSerializer.Deserialize<List<string>>(p.IgnoredTagsJson)??[];
        if(!ignored.Contains(tag,StringComparer.Ordinal))ignored.Add(tag);
        p.IgnoredTagsJson=JsonSerializer.Serialize(ignored.TakeLast(100));
    },token);
    public Task SaveOperationAsync(ProjectOperation op,CancellationToken token)=>Write(async db=>
    {
        if(op.LocalProjectId is {} id&&!await db.LocalProjects.AnyAsync(x=>x.Id==id,token))op.LocalProjectId=null;
        if(op.Id==0)db.ProjectOperations.Add(op);else db.ProjectOperations.Update(op);
    },token);
    public Task<IReadOnlyList<ProjectOperation>> OperationsAsync(CancellationToken token)=>Read<IReadOnlyList<ProjectOperation>>(async db=>await db.ProjectOperations.AsNoTracking().OrderByDescending(x=>x.Id).ToArrayAsync(token),token);
    public Task RecoverAsync(CancellationToken token)=>Write(async db=>
    {
        foreach(var row in await db.ProjectOperations.Where(x=>x.Status==ProjectOperationStatus.Running).ToArrayAsync(token))
        {row.Status=ProjectOperationStatus.Interrupted;row.Detail="上次操作未提交最终结果；请核实实际状态，不会自动重做更新/覆盖文件。";row.FinishedAtUtc=DateTime.UtcNow;}
    },token);
    public Task SetGitVersionAsync(long id,string expectedPath,string sha,CancellationToken token)=>Write(async db=>
    {
        var p=await Find(db,id,token);if(p.LocalPath!=expectedPath)throw new InvalidOperationException("项目路径已改变，未改写版本记录。");
        p.CommitSha=sha;p.LocalVersion=sha;p.VersionEvidence=VersionEvidence.GitCommit;
    },token);
    public Task AdoptInstallationAsync(long id,long installationId,CancellationToken token)=>Write(async db=>
    {
        var p=await Find(db,id,token);
        var install=await db.Installations.FindAsync([installationId],token)??throw new InvalidOperationException("安装记录不存在。");
        if(install.Status is not (InstallationStatus.Extracted or InstallationStatus.VerifiedInstalled or InstallationStatus.RebootRequired or InstallationStatus.UserRegistered)
            ||install.LocalProjectId is null||install.TargetPath is null||!Directory.Exists(install.TargetPath))
            throw new InvalidOperationException("安装结果/目录未经确认，未登记更新成功。");
        if(install.LocalProjectId!=id)
        {
            var other=await db.LocalProjects.FindAsync([install.LocalProjectId],token)??throw new InvalidOperationException("新项目不存在。");
            if(other.LocalPath!=install.TargetPath)throw new InvalidOperationException("新项目路径已被修改，未自动合并。");
            var versions=await db.ProjectVersions.Where(x=>x.LocalProjectId==other.Id).ToArrayAsync(token);
            foreach(var v in versions)if(!await db.ProjectVersions.AnyAsync(x=>x.LocalProjectId==id&&x.Version==v.Version,token))
                db.ProjectVersions.Add(new ProjectVersion{LocalProjectId=id,Version=v.Version,InstalledAtUtc=v.InstalledAtUtc,CommitSha=v.CommitSha,ReleaseId=v.ReleaseId});
            foreach(var row in await db.Installations.Where(x=>x.LocalProjectId==other.Id).ToArrayAsync(token))row.LocalProjectId=id;
            db.LocalProjects.Remove(other);await db.SaveChangesAsync(token);
        }
        p.LocalPath=ProjectRegistration.Normalize(install.TargetPath);ProjectRegistration.EnrichInstallation(p,install);install.LocalProjectId=id;
    },token);
    public Task RollbackPathAsync(long id,ProjectOperation op,CancellationToken token)=>Write(async db=>
    {
        var p=await Find(db,id,token);
        if(p.Kind!=LocalProjectKind.Portable||op.ResultPath!=p.LocalPath||op.InstallationId is null)
            throw new InvalidOperationException("仅允许把当前便携版本的登记路径切回仍保留的旧目录。");
        p.LocalPath=op.ProjectPath;p.LocalVersion=op.OldVersion;p.VersionEvidence=op.OldEvidence;p.DirectorySha256=op.OldDirectorySha256;p.ContentSha256=op.OldContentSha256;p.PackagePath=op.OldPackagePath;p.SourceUrl=op.OldSourceUrl??"";
        p.DownloadTaskId=op.OldDownloadTaskId is {} oldId&&await db.DownloadTasks.AnyAsync(x=>x.Id==oldId,token)?oldId:null;
    },token);
    public Task<IReadOnlyList<string>> DatabaseIssuesAsync(CancellationToken token)=>Read<IReadOnlyList<string>>(async db=>
    {
        var issues=new List<string>();
        await db.Database.OpenConnectionAsync(token);
        using var command=db.Database.GetDbConnection().CreateCommand();command.CommandText="PRAGMA foreign_key_check";
        await using(var reader=await command.ExecuteReaderAsync(token)){while(await reader.ReadAsync(token))issues.Add("外键错误："+reader.GetString(0));}
        command.CommandText="PRAGMA integrity_check";
        var value=Convert.ToString(await command.ExecuteScalarAsync(token));if(value!="ok")issues.Add("SQLite 完整性："+value);
        return issues;
    },token);
}
