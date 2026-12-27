using System.Diagnostics;
using GitHubHub.Application.Installations;
using GitHubHub.Core.Entities;
namespace GitHubHub.Infrastructure.Installations;
public sealed class InstallerExecutor(IMsiMetadataReader msi,IPackageInspector inspector,IInteractiveInstallerProcess launcher) : IInstallerExecutor
{
    public async Task<InstallerResult> ExecuteAsync(string package,PackageInspection reviewed,string logPath)
    {
        var actual=await inspector.InspectAsync(package,CancellationToken.None);
        if(actual!=reviewed||!actual.CanExecute)throw new InvalidOperationException("执行前校验不通过，拒绝启动。");
        InstallFileSafety.RejectLinks(package);
        ProcessStartInfo start;
        if(actual.Kind==PackageKind.Msi)
        {
            start=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"msiexec.exe")){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(package)};
            start.ArgumentList.Add("/i");start.ArgumentList.Add(package);
            start.ArgumentList.Add("/norestart");start.ArgumentList.Add("/L*V");start.ArgumentList.Add(logPath);
        }
        else start=new ProcessStartInfo(package){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(package)};
        // Full interactive vendor UI. Never /quiet, automatic runas or arbitrary caller arguments.
        var process=await launcher.RunAsync(start.FileName,start.ArgumentList.ToArray(),start.WorkingDirectory ?? throw new InvalidOperationException("安装器工作目录不存在。"));
        var exit=process.ExitCode;
        if(actual.Kind==PackageKind.Msi&&exit is 0 or 3010&&actual.ProductCode is {} code)
        {
            var state=await Task.Run(()=>msi.Installed(code));
            if(state.Installed)return new(exit,true,state.Location,exit==3010?"Windows Installer 报告已安装，需重启；应用不会自动重启。":"Windows Installer 产品状态确认已安装；仅有真实 InstallLocation 时联动项目库。");
        }
        var detail=exit==1602?"用户在安装器中取消。":exit is 0 or 3010
            ?"安装器已退出；尚未确认安装成功或真实目录。可在安装记录中明确登记实际目录。"
            :$"安装器退出码 {exit}；未登记为已安装。";
        if(actual.Kind!=PackageKind.Msi)await File.WriteAllTextAsync(logPath,$"UTC={DateTimeOffset.UtcNow:O}\nKind={actual.Kind}\nPID={process.Id}\nExitCode={exit}\n{detail}\n");
        return new(exit,false,null,detail);
    }
}

public sealed record InteractiveInstallerProcessResult(int Id,int ExitCode);
public interface IInteractiveInstallerProcess
{
    Task<InteractiveInstallerProcessResult> RunAsync(string executable,IReadOnlyList<string> arguments,string workingDirectory);
}
public sealed class WindowsInteractiveInstallerProcess:IInteractiveInstallerProcess
{
    public async Task<InteractiveInstallerProcessResult> RunAsync(string executable,IReadOnlyList<string> arguments,string workingDirectory)
    {
        if(!Path.IsPathFullyQualified(executable))throw new ArgumentException("安装程序路径必须是绝对路径。");
        var start=new ProcessStartInfo(executable){UseShellExecute=true,WorkingDirectory=workingDirectory};
        foreach(var argument in arguments)start.ArgumentList.Add(argument);
        using var process=Process.Start(start)??throw new IOException("Windows 未返回安装器进程，无法跟踪结果。");
        await process.WaitForExitAsync();
        return new(process.Id,process.ExitCode);
    }
}
