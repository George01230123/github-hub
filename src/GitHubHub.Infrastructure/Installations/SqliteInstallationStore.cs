using GitHubHub.Application.Installations;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace GitHubHub.Infrastructure.Installations;
public sealed class SqliteInstallationStore(IDbContextFactory<HubDbContext> factory):IInstallationStore
{
    public Task<IReadOnlyList<InstallCandidate>> CandidatesAsync(CancellationToken token)=>Task.Run(async()=>
    {
        await using var db=await factory.CreateDbContextAsync(token);
        var rows=await db.DownloadTasks.AsNoTracking().Where(x=>x.Status==DownloadStatus.Completed&&x.Kind==DownloadKind.ReleaseAsset).OrderByDescending(x=>x.Id).ToArrayAsync(token);
        return (IReadOnlyList<InstallCandidate>)rows.Where(x=>Uri.TryCreate(x.SourceUrl,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.Host=="github.com"&&uri.AbsolutePath.Contains("/releases/download/",StringComparison.Ordinal))
            .Select(x=>new InstallCandidate(x.Id,x.FileName,x.TargetPath,x.SourceUrl,x.Sha256)).ToArray();
    },token);
    public Task<InstallationSnapshot> LoadAsync(CancellationToken token)=>Task.Run(async()=>
    {
        await using var db=await factory.CreateDbContextAsync(token);
        var history=await db.Installations.AsNoTracking().OrderByDescending(x=>x.Id).ToArrayAsync(token);
        var projects=await db.LocalProjects.AsNoTracking().OrderByDescending(x=>x.Id).ToArrayAsync(token);
        var versions=await db.ProjectVersions.AsNoTracking().ToArrayAsync(token);
        return new InstallationSnapshot(history,projects.Select(p=>
        {
            var linked=history.FirstOrDefault(x=>x.LocalProjectId==p.Id);
            var version=versions.Where(x=>x.LocalProjectId==p.Id).OrderByDescending(x=>x.Id).FirstOrDefault()?.Version??"";
            return new LocalProjectItem(p.Id,p.Name,p.LocalPath,version,linked?.Detail??"既有本地项目记录");
        }).ToArray());
    },token);
    public Task StartAsync(Installation record,CancellationToken token)=>Task.Run(async()=>
    {
        await using var db=await factory.CreateDbContextAsync(token);
        db.Installations.Add(record);await db.SaveChangesAsync(token);
    },token);
    public Task SaveAsync(Installation record,bool registerProject,CancellationToken token)=>Task.Run(async()=>
    {
        await using var db=await factory.CreateDbContextAsync(token);
        await using var transaction=await db.Database.BeginTransactionAsync(token);
        if(record.DownloadTaskId is {} downloadId && !await db.DownloadTasks.AnyAsync(x=>x.Id==downloadId,token))record.DownloadTaskId=null;
        if(registerProject)
        {
            if(record.TargetPath is null||!Directory.Exists(record.TargetPath))throw new DirectoryNotFoundException("项目联动目录不存在。");
            InstallFileSafety.RejectLinks(record.TargetPath);
            var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(record.TargetPath));
            var projects=await db.LocalProjects.ToArrayAsync(token);
            var project=projects.FirstOrDefault(x=>string.Equals(x.LocalPath,full,StringComparison.OrdinalIgnoreCase));
            if(project is null)
            {
                var parts=record.RepositoryFullName.Split('/');
                long? repoId=null;
                if(parts.Length==2)repoId=await db.Repositories.Where(x=>x.Owner.ToLower()==parts[0].ToLower()&&x.Name.ToLower()==parts[1].ToLower()).Select(x=>(long?)x.Id).FirstOrDefaultAsync(token);
                project=new LocalProject{Name=record.Name,LocalPath=full,RepositoryId=repoId,AddedAtUtc=DateTime.UtcNow};
                db.LocalProjects.Add(project);await db.SaveChangesAsync(token);
            }
            GitHubHub.Infrastructure.Projects.ProjectRegistration.EnrichInstallation(project,record);
            record.LocalProjectId=project.Id;
            if(!await db.ProjectVersions.AnyAsync(x=>x.LocalProjectId==project.Id&&x.Version==record.Version,token))
                db.ProjectVersions.Add(new ProjectVersion{LocalProjectId=project.Id,Version=record.Version,InstalledAtUtc=DateTime.UtcNow});
        }
        db.Installations.Update(record);await db.SaveChangesAsync(token);await transaction.CommitAsync(token);
    },token);
    public Task RecoverAsync(CancellationToken token)=>Task.Run(async()=>
    {
        await using var db=await factory.CreateDbContextAsync(token);
        var interrupted=await db.Installations.Where(x=>x.Status==InstallationStatus.Running).ToArrayAsync(token);
        foreach(var row in interrupted)
        {
            row.Status=InstallationStatus.Interrupted;row.FinishedAtUtc=DateTime.UtcNow;
            row.Detail="上次操作未提交最终结果。请检查目录/Windows 安装状态；不会自动重新执行，也不依据旧 PID 终止进程。";
        }
        await db.SaveChangesAsync(token);
    },token);
}
