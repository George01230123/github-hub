using System.Diagnostics;
using System.Text;
using GitHubHub.Application.Environments;
using GitHubHub.Infrastructure.Installations;
using GitHubHub.Infrastructure.Downloads;
namespace GitHubHub.Infrastructure.Environments;
public sealed record VersionProcessResult(int? ExitCode,string Output,string Error,string? Failure);
public sealed record EnvironmentProbeOptions(int TimeoutMilliseconds=5000,int MaximumOutputCharacters=65536);
public interface IVersionProcess
{
    Task<VersionProcessResult> RunAsync(RuntimeCandidate candidate,CancellationToken token);
}
public sealed class VersionProcess(EnvironmentProbeOptions options):IVersionProcess
{
    public static ProcessStartInfo CreateStartInfo(RuntimeCandidate candidate,string workingDirectory)
    {
        var tool=RuntimeCatalog.Tools.Single(x=>x.Kind==candidate.Kind);
        var executable=candidate.Executable??throw new ArgumentException("没有可执行文件。");
        if(!Path.IsPathFullyQualified(executable)||executable.StartsWith(@"\\",StringComparison.Ordinal)||!string.Equals(Path.GetFileName(executable),tool.File,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("只允许目录明确、名称匹配的本地 EXE。");
        EnvironmentSafePath.RejectLinks(executable);
        var start=new ProcessStartInfo(executable){WorkingDirectory=workingDirectory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var arg in tool.Args)start.ArgumentList.Add(arg);
        start.Environment.Clear();
        foreach(var key in new[]{"SystemRoot","WINDIR","TEMP","TMP","USERPROFILE","LOCALAPPDATA","APPDATA","ProgramFiles","ProgramFiles(x86)"})
            if(Environment.GetEnvironmentVariable(key) is {} value)start.Environment[key]=value;
        start.Environment["PATH"]=Path.GetDirectoryName(executable)+Path.PathSeparator+Environment.GetFolderPath(Environment.SpecialFolder.System);
        start.Environment["DOTNET_CLI_HOME"]=workingDirectory;
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
        start.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"]="1";
        start.Environment["DOTNET_NOLOGO"]="1";
        start.Environment["GIT_CONFIG_NOSYSTEM"]="1";start.Environment["GIT_CONFIG_GLOBAL"]=Path.Combine(workingDirectory,"empty-git-config");start.Environment["GIT_TERMINAL_PROMPT"]="0";
        return start;
    }
    public Task<VersionProcessResult> RunAsync(RuntimeCandidate candidate,CancellationToken token)=>Task.Run<VersionProcessResult>(async()=>
    {
        if(options.TimeoutMilliseconds is <1 or >30000||options.MaximumOutputCharacters is <1 or >65536)throw new ArgumentException("检测资源限制无效。");
        token.ThrowIfCancellationRequested();
        var working=Path.Combine(Path.GetTempPath(),"GitHubHub.Environment",Guid.NewGuid().ToString("N"));
        EnvironmentSafePath.RejectLinks(working);Directory.CreateDirectory(working);EnvironmentSafePath.RejectLinks(working);
        using var process=new Process();
        Task<string>? output=null,error=null;var total=0;var overflow=0;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(options.TimeoutMilliseconds);
        async Task<string> Drain(StreamReader reader)
        {
            var text=new StringBuilder();var buffer=new char[1024];
            while(true)
            {
                var count=await reader.ReadAsync(buffer.AsMemory(),deadline.Token);if(count==0)break;
                if(Interlocked.Add(ref total,count)>options.MaximumOutputCharacters){Interlocked.Exchange(ref overflow,1);deadline.Cancel();throw new IOException("版本输出超限。");}
                text.Append(buffer,0,count);
            }
            return text.ToString();
        }
        try
        {
            process.StartInfo=CreateStartInfo(candidate,working);
            if(!process.Start())return new(null,"","","进程未能启动。");
            using var job=GitCloneTransfer.ProtectProcess(process);
            process.StandardInput.Close();output=Drain(process.StandardOutput);error=Drain(process.StandardError);
            await Task.WhenAll(process.WaitForExitAsync(deadline.Token),output,error).WaitAsync(deadline.Token);
            return new(process.ExitCode,await output,await error,null);
        }
        catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
        catch(OperationCanceledException){return new(null,"","",Volatile.Read(ref overflow)!=0?"版本输出超过安全上限。":"版本检测超时。");}
        catch(Exception ex)when(ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {return new(null,"","","无法读取或执行版本检测（路径、权限、作业或输出无效）。");}
        finally
        {
            deadline.Cancel();
            try{if(process.Id>0&&!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            try{if(process.Id>0)await process.WaitForExitAsync();}catch(InvalidOperationException){}
            if(output is not null)try{await output;}catch(Exception){}
            if(error is not null)try{await error;}catch(Exception){}
            try{EnvironmentSafePath.RejectLinks(working);Directory.Delete(working,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    },token);
}
