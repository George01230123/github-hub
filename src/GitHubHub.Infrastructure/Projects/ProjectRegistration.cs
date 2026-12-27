using System.Security.Cryptography;
using System.Text;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace GitHubHub.Infrastructure.Projects;
public static class ProjectRegistration
{
    public static string Normalize(string path)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    public static bool SamePath(string first,string second){try{return Normalize(first).Equals(Normalize(second),StringComparison.OrdinalIgnoreCase);}catch(Exception ex)when(ex is ArgumentException or IOException or NotSupportedException){return false;}}
    public static string HiddenKey(string path)=>"project-hidden:"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(path).ToUpperInvariant())));
    public static string RepositoryName(string source)
    {
        if(!Uri.TryCreate(source,UriKind.Absolute,out var uri)||uri.Host!="github.com")return "";
        var parts=uri.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length<2)return "";
        return parts[0]+"/"+(parts[1].EndsWith(".git",StringComparison.OrdinalIgnoreCase)?parts[1][..^4]:parts[1]);
    }
    public static string ReleaseTag(string source)
    {
        if(!Uri.TryCreate(source,UriKind.Absolute,out var uri))return "";
        var parts=uri.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries);
        return parts.Length>=6&&parts[2]=="releases"&&parts[3]=="download"?Uri.UnescapeDataString(parts[4]):"";
    }
    public static async Task RegisterDownloadAsync(HubDbContext db,DownloadTask task,CancellationToken token)
    {
        if(task.Status!=DownloadStatus.Completed||!File.Exists(task.TargetPath)&&!Directory.Exists(task.TargetPath))return;
        var path=Normalize(task.TargetPath);
        if(await db.AppSettings.AnyAsync(x=>x.Key==HiddenKey(path),token))return;
        var found=db.LocalProjects.Local.FirstOrDefault(x=>SamePath(x.LocalPath,path))
            ??(await db.LocalProjects.ToArrayAsync(token)).FirstOrDefault(x=>Normalize(x.LocalPath).Equals(path,StringComparison.OrdinalIgnoreCase));
        if(found is not null)return;
        var tag=ReleaseTag(task.SourceUrl);
        db.LocalProjects.Add(new LocalProject
        {
            Name=task.FileName,LocalPath=path,DownloadTaskId=task.Id,AddedAtUtc=DateTime.UtcNow,SourceUrl=task.SourceUrl,
            RepositoryFullName=RepositoryName(task.SourceUrl),ContentSha256=task.Sha256,PackagePath=File.Exists(path)?path:null,CommitSha=task.ExpectedCommit,
            Kind=task.Kind switch{DownloadKind.GitClone=>LocalProjectKind.GitRepository,DownloadKind.RepositoryZip=>LocalProjectKind.SourceArchive,_=>LocalProjectKind.DownloadedAsset},
            LocalVersion=task.Kind==DownloadKind.GitClone?task.ExpectedCommit??"":tag.Length>0?tag:task.Reference,
            VersionEvidence=task.Kind==DownloadKind.GitClone?VersionEvidence.GitCommit:tag.Length>0?VersionEvidence.DownloadTag:VersionEvidence.SourceReference
        });
    }
    public static void EnrichInstallation(LocalProject project,Installation record)
    {
        project.Kind=record.Kind==PackageKind.PortableZip?LocalProjectKind.Portable:LocalProjectKind.Installed;
        project.SourceUrl=record.SourceUrl;project.RepositoryFullName=record.RepositoryFullName;
        project.LocalVersion=record.Version;project.VersionEvidence=record.Status==InstallationStatus.UserRegistered?VersionEvidence.UserConfirmed:
            record.Kind==PackageKind.PortableZip?VersionEvidence.ExtractedRelease:VersionEvidence.InstallerMetadata;
        project.DirectorySha256=record.ManifestSha256;project.PackagePath=record.PackagePath;project.ContentSha256=record.Sha256;
        project.DownloadTaskId=record.DownloadTaskId;
    }
}
