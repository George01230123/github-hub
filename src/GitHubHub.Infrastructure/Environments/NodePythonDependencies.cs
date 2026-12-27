using System.Text.Json;
using System.Text.RegularExpressions;
using GitHubHub.Application.Environments;
using GitHubHub.Infrastructure.Installations;
namespace GitHubHub.Infrastructure.Environments;
internal static class NodePythonDependencies
{
    private static string Display(string requirement)=>requirement.Length>200||requirement.Contains("://",StringComparison.Ordinal)||requirement.StartsWith("file:",StringComparison.OrdinalIgnoreCase)||requirement.StartsWith("git+",StringComparison.OrdinalIgnoreCase)?"外部地址或复杂声明（原文不导出）":requirement;
    public static async Task<List<DependencyResult>> NodeAsync(string file,IReadOnlyList<RuntimeResult> runtimes,CancellationToken token)
    {
        using var doc=await ManifestFiles.JsonAsync(file,token);var root=doc.RootElement;var rows=new List<DependencyResult>();var directory=Path.GetDirectoryName(file)!;
        if(root.ValueKind!=JsonValueKind.Object)throw new InvalidDataException();
        if(root.TryGetProperty("engines",out var engineLimit)&&engineLimit.EnumerateObject().Take(51).Count()>50)throw new InvalidDataException();
        if(root.TryGetProperty("engines",out var engines))foreach(var engine in engines.EnumerateObject().Take(51))
        {
            var tool=engine.Name=="node"?runtimes.FirstOrDefault(x=>x.Kind==RuntimeKind.Node):null;
            var required=engine.Value.GetString()??"";var installed=tool?.Versions.FirstOrDefault();
            var state=tool is null?DependencyState.Unknown:tool.State==DetectionState.Missing?DependencyState.Missing:tool.State!=DetectionState.Detected?DependencyState.Unknown:VersionRequirement.Evaluate(installed,required);
            rows.Add(new("Node引擎",engine.Name,Display(required),installed,state,file,engine.Name=="node"?"与最近一次 Node 版本探测比较；复杂表达式不猜测。":"本阶段不执行包管理器包装脚本，此引擎未验证。"));
        }
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var group in new[]{"dependencies","devDependencies","optionalDependencies","peerDependencies"})
        {
            if(!root.TryGetProperty(group,out var dependencies))continue;
            foreach(var dependency in dependencies.EnumerateObject())
            {
                token.ThrowIfCancellationRequested();if(rows.Count>=500)throw new InvalidDataException("依赖数量超过上限。");
                var name=dependency.Name;var required=dependency.Value.GetString()??"";
                if(!ManifestFiles.SafePackage(name,true)){rows.Add(new("Node包","无效包名",Display(required),null,DependencyState.Invalid,file,"包名无效，不按该名称读取磁盘。"));continue;}
                if(!names.Add(group+":"+name))throw new InvalidDataException();
                var metadata=Path.Combine(directory,"node_modules",name.Replace('/',Path.DirectorySeparatorChar),"package.json");
                try
                {
                    EnvironmentSafePath.RejectLinks(metadata);
                    if(!File.Exists(metadata)){rows.Add(new("Node包 / "+group,name,Display(required),null,DependencyState.Missing,file,"指定项目 node_modules 中未找到；不检查或猜测全局包。"));continue;}
                    using var installed=await ManifestFiles.JsonAsync(metadata,token);var version=ManifestFiles.String(installed.RootElement,"version");var identity=ManifestFiles.String(installed.RootElement,"name");
                    var state=identity!=name||version is null?DependencyState.Unknown:VersionRequirement.Evaluate(version,required);
                    rows.Add(new("Node包 / "+group,name,Display(required),version,state,file,"读取 "+metadata+"；元数据证据不保证文件完整、平台兼容或脚本可运行。"));
                }
                catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
                {rows.Add(new("Node包 / "+group,name,Display(required),null,DependencyState.Unknown,file,"安装元数据包含链接、无效或不可读取；未执行任何包脚本。"));}
            }
        }
        if(ManifestFiles.String(root,"packageManager") is {} manager)rows.Add(new("包管理器","packageManager",Display(manager),null,DependencyState.Unknown,file,"只读取声明；不执行 Corepack 或 npm/pnpm/yarn 包装脚本。"));
        if(rows.Count==0)rows.Add(new("Node","无依赖声明","",null,DependencyState.Unknown,file,"清单有效，但没有本阶段支持的依赖字段。"));
        return rows;
    }
    private static string Normalize(string name)=>Regex.Replace(name.ToLowerInvariant(),"[-_.]+","-");
    public static async Task<List<DependencyResult>> PythonAsync(string file,CancellationToken token)
    {
        var lines=(await ManifestFiles.ReadAsync(file,token)).Split('\n');if(lines.Length>1000)throw new InvalidDataException("requirements 行数超限。");
        var directory=Path.GetDirectoryName(file)!;var site=Path.Combine(directory,".venv","Lib","site-packages");var installed=new Dictionary<string,string?>(StringComparer.OrdinalIgnoreCase);var metadataUnknown=false;
        try
        {
            EnvironmentSafePath.RejectLinks(site);
            if(Directory.Exists(site))
            {
                var folders=Directory.EnumerateDirectories(site,"*.dist-info").Take(501).ToArray();if(folders.Length>500)metadataUnknown=true;
                foreach(var folder in folders.Take(500))
                {
                    token.ThrowIfCancellationRequested();var metadata=Path.Combine(folder,"METADATA");
                    try
                    {
                        var text=await ManifestFiles.ReadAsync(metadata,token,32768,true);var header=new Regex(@"\r?\n\r?\n").Split(text,2)[0];
                        var name=Regex.Match(header,@"(?m)^Name: ([^\r\n]+)").Groups[1].Value.Trim();var version=Regex.Match(header,@"(?m)^Version: ([^\r\n]+)").Groups[1].Value.Trim();
                        if(name.Length==0||version.Length==0){metadataUnknown=true;continue;}
                        var key=Normalize(name);if(!installed.TryAdd(key,version))installed[key]=null;
                    }
                    catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){metadataUnknown=true;}
                }
            }
        }
        catch(IOException){metadataUnknown=true;}catch(UnauthorizedAccessException){metadataUnknown=true;}
        var rows=new List<DependencyResult>();
        foreach(var raw in lines)
        {
            token.ThrowIfCancellationRequested();var line=raw.Trim();if(line.Length==0||line.StartsWith('#'))continue;
            if(rows.Count>=500)throw new InvalidDataException("依赖数量超限。");
            var match=Regex.Match(line,@"\A([A-Za-z0-9][A-Za-z0-9._-]{0,99})\s*((?:(?:==|>=|<=|>|<)\s*\d+(?:\.\d+){0,3})(?:\s*,\s*(?:==|>=|<=|>|<)\s*\d+(?:\.\d+){0,3})*)?\s*(?:\s+#.*)?\z");
            if(!match.Success){rows.Add(new("Python包","不支持的需求行","复杂或外部声明",null,DependencyState.Unknown,file,"不跟随 -r/-e、URL、标记、extras 或哈希声明；不执行 pip。"));continue;}
            var name=match.Groups[1].Value;var required=Regex.Replace(match.Groups[2].Value,@"([<>=]+)\s+","$1");
            var found=installed.TryGetValue(Normalize(name),out var version);
            var state=found&&version is not null?VersionRequirement.Evaluate(version,required):found||metadataUnknown?DependencyState.Unknown:DependencyState.Missing;
            rows.Add(new("Python包",name,required.Length==0?"*":required,version,state,file,"仅检查项目 .venv/Lib/site-packages 的 dist-info/METADATA；不推断全局或其他虚拟环境。"));
        }
        if(rows.Count==0)rows.Add(new("Python","无依赖声明","",null,DependencyState.Unknown,file,"清单为空或仅包含注释。"));
        return rows;
    }
}
