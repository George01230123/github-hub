using System.Text.RegularExpressions;
using GitHubHub.Application.Environments;
using GitHubHub.Infrastructure.Installations;
namespace GitHubHub.Infrastructure.Environments;
public sealed class RuntimeInspector(IVersionProcess process,TimeProvider clock):IRuntimeInspector
{
    public Task<IReadOnlyList<RuntimeCandidate>> DiscoverAsync(CancellationToken token)=>Task.Run<IReadOnlyList<RuntimeCandidate>>(()=>
    {
        var folders=new List<(string Path,string Source)>();
        foreach(var segment in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator))
        {
            var dir=segment.Trim().Trim('"');if(Path.IsPathFullyQualified(dir))folders.Add((dir,"PATH"));
        }
        var programFiles=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach(var relative in new[]{@"Git\cmd",@"Git\bin","dotnet","nodejs",@"CMake\bin",@"Docker\Docker\resources\bin",@"PowerShell\7"})folders.Add((Path.Combine(programFiles,relative),"标准安装目录"));
        foreach(var root in new[]{Path.Combine(local,"Programs","Python"),Path.Combine(programFiles,"Java"),Path.Combine(programFiles,"Eclipse Adoptium")})
        {
            token.ThrowIfCancellationRequested();
            try
            {
                EnvironmentSafePath.RejectLinks(root);
                if(Directory.Exists(root))foreach(var dir in Directory.EnumerateDirectories(root).Take(30)){folders.Add((dir,"标准安装目录"));folders.Add((Path.Combine(dir,"bin"),"标准安装目录"));}
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        var rows=new List<RuntimeCandidate>();
        foreach(var tool in RuntimeCatalog.Tools)
        {
            token.ThrowIfCancellationRequested();RuntimeCandidate? found=null;
            foreach(var entry in folders.DistinctBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).Take(256))
            {
                try
                {
                    var path=Path.GetFullPath(Path.Combine(entry.Path,tool.File));
                    if(path.StartsWith(@"\\",StringComparison.Ordinal)||path.Contains(@"\Microsoft\WindowsApps\",StringComparison.OrdinalIgnoreCase))continue;
                    EnvironmentSafePath.RejectLinks(path);
                    if(File.Exists(path)){found=new(tool.Kind,tool.Name,path,entry.Source);break;}
                }
                catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){}
            }
            rows.Add(found??new(tool.Kind,tool.Name,null,"PATH 和受支持标准安装目录未找到；不表示全盘未安装"));
        }
        return rows;
    },token);
    public async Task<IReadOnlyList<RuntimeResult>> ProbeAsync(IReadOnlyList<RuntimeCandidate> candidates,CancellationToken token)
    {
        if(candidates.Count>RuntimeCatalog.Tools.Count||candidates.Select(x=>x.Kind).Distinct().Count()!=candidates.Count)throw new ArgumentException("工具检测列表无效。");
        var rows=new List<RuntimeResult>();
        foreach(var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            if(candidate.Executable is null){rows.Add(new(candidate.Kind,candidate.Name,null,DetectionState.Missing,[],candidate.Source,clock.GetUtcNow()));continue;}
            var result=await process.RunAsync(candidate,token);
            if(result.Failure is not null||result.ExitCode!=0){rows.Add(new(candidate.Kind,candidate.Name,candidate.Executable,DetectionState.Failed,[],result.Failure??$"版本命令退出码 {result.ExitCode}。",clock.GetUtcNow()));continue;}
            var versions=ParseVersions(candidate.Kind,result.Output+"\n"+result.Error);
            var state=versions.Count>0?DetectionState.Detected:DetectionState.Unknown;
            rows.Add(new(candidate.Kind,candidate.Name,candidate.Executable,state,versions,versions.Count>0?"实际版本命令退出码 0；仅证明该工具可响应版本查询，不代表服务或项目可运行。":"版本命令成功，但输出未匹配受支持格式或列表为空。",clock.GetUtcNow()));
        }
        return rows;
    }
    public static IReadOnlyList<string> ParseVersions(RuntimeKind kind,string output)
    {
        if(output.Length>65536)return [];
        if(kind==RuntimeKind.DotNetSdk)return Regex.Matches(output,@"(?m)^([0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9.-]+)?)\s+\[").Select(x=>x.Groups[1].Value).Distinct().ToArray();
        if(kind==RuntimeKind.DotNetRuntime)return Regex.Matches(output,@"(?m)^(Microsoft\.[A-Za-z.]+)\s+([0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9.-]+)?)\s+\[").Select(x=>x.Groups[1].Value+" "+x.Groups[2].Value).Distinct().ToArray();
        var pattern=kind switch
        {
            RuntimeKind.Git=>@"(?m)^git version ([0-9]+\.[0-9]+\.[0-9]+)(?:\.windows\.[0-9]+)?\s*$",
            RuntimeKind.Node=>@"(?m)^v([0-9]+\.[0-9]+\.[0-9]+)\s*$",
            RuntimeKind.Python=>@"(?m)^Python ([0-9]+\.[0-9]+\.[0-9]+)\s*$",
            RuntimeKind.CMake=>@"(?m)^cmake version ([0-9]+\.[0-9]+\.[0-9]+)\s*$",
            RuntimeKind.Docker=>@"(?m)^Docker version ([0-9]+\.[0-9]+\.[0-9]+),",
            RuntimeKind.PowerShell=>@"(?m)^PowerShell ([0-9]+\.[0-9]+\.[0-9]+)\s*$",
            RuntimeKind.Java=>"(?m)^(?:openjdk|java) version \"([0-9]+(?:\\.[0-9]+){1,3})\"",
            _=>"(?!)"
        };
        var match=Regex.Match(output,pattern,RegexOptions.CultureInvariant);return match.Success?[match.Groups[1].Value]:[];
    }
}
