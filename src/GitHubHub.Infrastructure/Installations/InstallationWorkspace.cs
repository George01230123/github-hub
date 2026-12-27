using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Installations;
namespace GitHubHub.Infrastructure.Installations;
public sealed class InstallationWorkspace(IAppPaths paths) : IInstallationWorkspace
{
    public string DefaultDirectory=>Path.Combine(paths.DataDirectory,"applications");
    public Task PrepareAsync(CancellationToken token)=>Task.Run(()=>{token.ThrowIfCancellationRequested();InstallFileSafety.RejectLinks(DefaultDirectory);Directory.CreateDirectory(DefaultDirectory);},token);
    public string NewLogPath()
    {
        var directory=Path.Combine(paths.LogDirectory,"installations");Directory.CreateDirectory(directory);
        return Path.Combine(directory,Guid.NewGuid().ToString("N")+".log");
    }
    public Task ValidateDirectoryAsync(string directory,CancellationToken token)=>Task.Run(()=>
    {
        token.ThrowIfCancellationRequested();
        if(!Path.IsPathFullyQualified(directory)||!Directory.Exists(directory))throw new DirectoryNotFoundException("请选择存在的绝对目录。");
        InstallFileSafety.RejectLinks(directory);
        if(Path.TrimEndingDirectorySeparator(directory)==Path.GetPathRoot(directory))throw new ArgumentException("不能登记磁盘根目录。");
    },token);
    public async Task<IInstallationPackageLease> StageAsync(string source,string expectedHash,CancellationToken token)
    {
        var staging=Path.Combine(paths.DataDirectory,"installation-staging",Guid.NewGuid().ToString("N"));
        InstallFileSafety.RejectLinks(source);InstallFileSafety.RejectLinks(staging);
        Directory.CreateDirectory(staging);
        var target=Path.Combine(staging,Path.GetFileName(source));
        FileStream? guard=null;
        try
        {
            await using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous))
            await using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous))
            {await input.CopyToAsync(output,token);await output.FlushAsync(token);}
            guard=new FileStream(target,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(!expectedHash.Equals(await InstallFileSafety.HashAsync(target,token),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("确认后源文件摘要发生变化。");
            await File.WriteAllTextAsync(target+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n",token);
            return new Lease(target,guard,staging);
        }
        catch
        {
            guard?.Dispose();
            if(File.Exists(target))File.Delete(target);
            Directory.Delete(staging,false);throw;
        }
    }
    private sealed class Lease(string path,FileStream guard,string staging):IInstallationPackageLease
    {
        public string Path=>path;
        public ValueTask DisposeAsync()
        {
            guard.Dispose();
            try{InstallFileSafety.RejectLinks(staging);File.Delete(path);Directory.Delete(staging,false);}
            catch(IOException){/* A vendor process can hold the package open; retain it, never kill the installer for cleanup. */}
            catch(UnauthorizedAccessException){}
            return ValueTask.CompletedTask;
        }
    }
}
