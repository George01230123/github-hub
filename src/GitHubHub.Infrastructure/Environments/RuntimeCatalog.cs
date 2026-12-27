using GitHubHub.Application.Environments;
namespace GitHubHub.Infrastructure.Environments;
public static class RuntimeCatalog
{
    public static readonly IReadOnlyList<(RuntimeKind Kind,string Name,string File,string[] Args)> Tools=[
        (RuntimeKind.Git,"Git","git.exe",["--version"]),
        (RuntimeKind.DotNetSdk,".NET SDK","dotnet.exe",["--list-sdks"]),
        (RuntimeKind.DotNetRuntime,".NET Runtime","dotnet.exe",["--list-runtimes"]),
        (RuntimeKind.Node,"Node.js","node.exe",["--version"]),
        (RuntimeKind.Python,"Python","python.exe",["-I","-S","--version"]),
        (RuntimeKind.Java,"Java","java.exe",["-version"]),
        (RuntimeKind.CMake,"CMake","cmake.exe",["--version"]),
        (RuntimeKind.Docker,"Docker CLI","docker.exe",["--version"]),
        (RuntimeKind.PowerShell,"PowerShell","pwsh.exe",["--version"])];
    public static string[] Arguments(RuntimeKind kind)=>Tools.Single(x=>x.Kind==kind).Args.ToArray();
}
