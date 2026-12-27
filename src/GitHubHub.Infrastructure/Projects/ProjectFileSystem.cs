using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Projects;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Installations;
namespace GitHubHub.Infrastructure.Projects;
public sealed class ProjectFileSystem(IAppPaths paths):IProjectFileSystem
{
    private sealed record SavedFile(string Relative,string Sha256,long Bytes);
    private sealed record SavedBackup(string ProjectPath,string Version,List<SavedFile> Files);
    private string BackupRoot=>Path.Combine(paths.DataDirectory,"project-backups");
    public bool Exists(string path)=>File.Exists(path)||Directory.Exists(path);
    public bool IsDirectory(string path)=>Directory.Exists(path);
    public bool IsGit(string path)=>Directory.Exists(Path.Combine(path,".git"));
    public Task<string> HashAsync(string path,CancellationToken token)=>InstallFileSafety.HashAsync(path,token);
    private static IEnumerable<string> Files(string directory)
    {
        InstallFileSafety.RejectLinks(directory);
        foreach(var file in Directory.EnumerateFiles(directory)){InstallFileSafety.RejectLinks(file);yield return file;}
        foreach(var child in Directory.EnumerateDirectories(directory)){InstallFileSafety.RejectLinks(child);foreach(var file in Files(child))yield return file;}
    }
    public Task<string> DirectoryHashAsync(string path,CancellationToken token)=>Task.Run(async()=>
    {
        InstallFileSafety.RejectLinks(path);using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);long total=0;var count=0;
        foreach(var file in Files(path).OrderBy(x=>x,StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();if(++count>10000||(total+=new FileInfo(file).Length)>2L*1024*1024*1024)throw new IOException("目录摘要超过 10000 文件/2 GiB 检查上限。");
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(path,file).Replace('\\','/')+"\0"+await HashAsync(file,token)+"\n"));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    },token);
    public Task ValidateProjectPathAsync(string path,CancellationToken token)=>Task.Run(()=>
    {
        token.ThrowIfCancellationRequested();
        if(!Path.IsPathFullyQualified(path)||!Exists(path))throw new IOException("项目路径不存在或不是绝对路径。");
        InstallFileSafety.RejectLinks(path);
        var full=ProjectRegistration.Normalize(path);
        var windows=ProjectRegistration.Normalize(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        if(full.StartsWith(windows+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Windows 系统目录不能作为项目管理目标。");
        var protectedPaths=new[]{Path.GetPathRoot(full),Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),paths.DataDirectory,paths.DatabasePath,AppContext.BaseDirectory};
        if(protectedPaths.Where(x=>!string.IsNullOrWhiteSpace(x)).Any(x=>
            ProjectRegistration.Normalize(x!).Equals(full,StringComparison.OrdinalIgnoreCase)||
            ProjectRegistration.Normalize(x!).StartsWith(full+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
            throw new IOException("不能把磁盘/系统/用户根目录或应用数据的上级目录作为项目操作目标。");
    },token);
    public Task<BackupReference> BackupAsync(LocalProject project,IReadOnlyList<string> configPaths,CancellationToken token)=>Task.Run(async()=>
    {
        await ValidateProjectPathAsync(project.LocalPath,token);
        var root=Path.Combine(BackupRoot,Guid.NewGuid().ToString("N"));InstallFileSafety.RejectLinks(root);Directory.CreateDirectory(root);
        var saved=new List<SavedFile>();long total=0;
        async Task Copy(string source,string relative)
        {
            token.ThrowIfCancellationRequested();InstallFileSafety.RejectLinks(source);
            var length=new FileInfo(source).Length;
            if(saved.Count>=5000||(total+=length)>512L*1024*1024)throw new IOException("备份超过 5000 文件/512 MiB 限额。");
            relative=InstallFileSafety.SafeEntry(relative);
            if(saved.Any(x=>x.Relative.Equals(relative,StringComparison.OrdinalIgnoreCase)))return;
            var target=Path.Combine(root,relative);Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous))
            await using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous))
                await input.CopyToAsync(output,token);
            saved.Add(new(relative,await HashAsync(target,token),new FileInfo(target).Length));
        }
        try
        {
            var package=File.Exists(project.LocalPath)?project.LocalPath:project.PackagePath;
            if(string.IsNullOrWhiteSpace(package)||!File.Exists(package))throw new IOException("旧版本安装包/下载文件不存在；未开始下载更新。请先保留旧版本资源。");
            if(project.ContentSha256 is not null&&!project.ContentSha256.Equals(await HashAsync(package,token),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("旧安装包摘要已变化，未开始更新。");
            await Copy(package,"old-package/"+Path.GetFileName(package));
            var baseDirectory=Directory.Exists(project.LocalPath)?project.LocalPath:Path.GetDirectoryName(project.LocalPath)!;
            foreach(var value in configPaths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var relative=InstallFileSafety.SafeEntry(value);
                if(relative.Split(Path.DirectorySeparatorChar).Any(x=>x.Equals(".git",StringComparison.OrdinalIgnoreCase)))throw new IOException("配置备份不包含 .git；Git 恢复使用提交引用。");
                var selected=Path.GetFullPath(Path.Combine(baseDirectory,relative));
                if(!selected.StartsWith(baseDirectory+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("配置路径超出项目目录。");
                if(File.Exists(selected))await Copy(selected,"configs/"+relative);
                else if(Directory.Exists(selected))
                    foreach(var file in Files(selected))await Copy(file,"configs/"+Path.GetRelativePath(baseDirectory,file));
                else throw new FileNotFoundException("所选配置路径不存在："+relative);
            }
            var manifest=Path.Combine(root,"manifest.json");
            await File.WriteAllTextAsync(manifest,JsonSerializer.Serialize(new SavedBackup(project.LocalPath,project.LocalVersion,saved)),token);
            return new BackupReference(root,await HashAsync(manifest,token));
        }
        catch
        {
            // Generated backup root only. No user source is deleted.
            if(root.StartsWith(Path.GetFullPath(BackupRoot)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)){foreach(var file in Files(root))File.SetAttributes(file,FileAttributes.Normal);Directory.Delete(root,true);}
            throw;
        }
    },token);
    public Task<string> RestoreAsync(BackupReference backup,string newDirectory,CancellationToken token)=>Task.Run(async()=>
    {
        var root=Path.GetFullPath(backup.Path);
        if(!root.StartsWith(Path.GetFullPath(BackupRoot)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("备份不属于应用备份目录。");
        InstallFileSafety.RejectLinks(root);
        var manifest=Path.Combine(root,"manifest.json");
        if(new FileInfo(manifest).Length>2*1024*1024||!backup.Sha256.Equals(await HashAsync(manifest,token),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("备份清单摘要不匹配。");
        var data=JsonSerializer.Deserialize<SavedBackup>(await File.ReadAllTextAsync(manifest,token))??throw new InvalidDataException("备份清单无效。");
        if(data.Files.Count>5000||data.Files.Sum(x=>x.Bytes)>512L*1024*1024)throw new InvalidDataException("备份资源超限。");
        var target=Path.GetFullPath(newDirectory);
        if(!Path.IsPathFullyQualified(newDirectory)||Exists(target))throw new IOException("恢复只能写入尚不存在的新目录，不覆盖当前文件。");
        var parent=Path.GetDirectoryName(target)??throw new IOException("恢复父目录无效。");
        if(!Directory.Exists(parent))throw new IOException("恢复父目录不存在。");
        InstallFileSafety.RejectLinks(target);
        var stage=Path.Combine(parent,".githubhub-restore-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
        try
        {
            foreach(var item in data.Files)
            {
                var relative=InstallFileSafety.SafeEntry(item.Relative);var source=Path.Combine(root,relative);
                if(new FileInfo(source).Length!=item.Bytes||!item.Sha256.Equals(await HashAsync(source,token),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("备份文件已损坏："+relative);
                var output=Path.Combine(stage,relative);Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                await using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous))
                await using(var destination=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous))
                    await input.CopyToAsync(destination,token);
                if(!item.Sha256.Equals(await HashAsync(output,token),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("恢复写入校验失败。");
                await File.WriteAllTextAsync(output+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n",token);
            }
            token.ThrowIfCancellationRequested();InstallFileSafety.RejectLinks(target);Directory.Move(stage,target);return target;
        }
        finally{if(Directory.Exists(stage)){foreach(var file in Files(stage))File.SetAttributes(file,FileAttributes.Normal);Directory.Delete(stage,true);}}
    },token);
    public async Task<string> RecycleAsync(string path,CancellationToken token)
    {
        await ValidateProjectPathAsync(path,token);
        return await Task.Run(async()=>
        {
            token.ThrowIfCancellationRequested();
            path=ProjectRegistration.Normalize(path);
            var protectedRoots=new[]{Environment.GetFolderPath(Environment.SpecialFolder.Windows),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),AppContext.BaseDirectory,BackupRoot,paths.LogDirectory};
            if(protectedRoots.Where(x=>!string.IsNullOrWhiteSpace(x)).Any(x=>path.Equals(ProjectRegistration.Normalize(x),StringComparison.OrdinalIgnoreCase)||path.StartsWith(ProjectRegistration.Normalize(x)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))||path.Split(Path.DirectorySeparatorChar).Contains(".githubhub-trash",StringComparer.OrdinalIgnoreCase))throw new IOException("系统/程序/备份目录不允许隔离删除；安装程序请使用系统卸载功能。");
            var parent=Path.GetDirectoryName(path)??throw new IOException("项目父目录无效。");
            var bin=Path.Combine(parent,".githubhub-trash");InstallFileSafety.RejectLinks(bin);Directory.CreateDirectory(bin);
            var container=Path.Combine(bin,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(container);
            var destination=Path.Combine(container,Path.GetFileName(path));
            if(Directory.Exists(path)){foreach(var file in Files(path)){token.ThrowIfCancellationRequested();}}
            await File.WriteAllTextAsync(Path.Combine(container,"restore-info.json"),JsonSerializer.Serialize(new{OriginalPath=path,SavedPath=destination,AtUtc=DateTime.UtcNow}),token);
            token.ThrowIfCancellationRequested();InstallFileSafety.RejectLinks(path);InstallFileSafety.RejectLinks(destination);
            // Same-parent, same-volume move: no permanent deletion and no shell recycle-bin fallback.
            if(Directory.Exists(path))Directory.Move(path,destination);else File.Move(path,destination,false);
            if(Exists(path)||!Exists(destination))throw new IOException("隔离备份未完成，未删除项目记录。");
            return destination;
        },token);
    }
}
