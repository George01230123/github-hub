using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using GitHubHub.Application.Environments;
using GitHubHub.Infrastructure.Installations;
namespace GitHubHub.Infrastructure.Environments;
internal static class DotNetDependencies
{
    public static async Task<List<DependencyResult>> SdkAsync(string file,IReadOnlyList<RuntimeResult> runtimes,CancellationToken token)
    {
        using var doc=await ManifestFiles.JsonAsync(file,token);
        if(!doc.RootElement.TryGetProperty("sdk",out var sdk)||ManifestFiles.String(sdk,"version") is not {} required)throw new InvalidDataException("没有 SDK version 声明。");
        var tool=runtimes.FirstOrDefault(x=>x.Kind==RuntimeKind.DotNetSdk);var installed=tool?.Versions.FirstOrDefault(x=>x==required);
        var state=installed is not null?DependencyState.Satisfied:tool?.State==DetectionState.Missing?DependencyState.Missing:DependencyState.Unknown;
        return [new(".NET SDK","global.json SDK",required,installed??tool?.VersionText,state,file,"只核对精确 SDK 是否在实际列表；不模拟 rollForward、allowPrerelease 或全局 SDK 选择策略。")];
    }
    public static async Task<List<DependencyResult>> ProjectAsync(string file,IReadOnlyList<RuntimeResult> runtimes,CancellationToken token)
    {
        var text=await ManifestFiles.ReadAsync(file,token);
        using var xml=XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576});
        var doc=XDocument.Load(xml);var rows=new List<DependencyResult>();
        if(doc.Root?.Name.LocalName!="Project")throw new InvalidDataException();
        var frameworks=doc.Descendants().Where(x=>x.Name.LocalName is "TargetFramework" or "TargetFrameworks").ToArray();
        foreach(var element in frameworks)
        {
            foreach(var tfm in element.Value.Split(';',StringSplitOptions.RemoveEmptyEntries).Take(20))
            {
                var match=Regex.Match(tfm,@"\Anet(\d{1,2})\.(\d{1,2})(?:-windows(?:[0-9.]+)?)?\z");var tool=runtimes.FirstOrDefault(x=>x.Kind==RuntimeKind.DotNetRuntime);
                var conditional=element.AncestorsAndSelf().Any(x=>x.Attribute("Condition") is not null)||doc.Descendants().Where(x=>x.Name.LocalName is "UseWPF" or "UseWindowsForms").Any(x=>x.Value.Contains('$')||x.AncestorsAndSelf().Any(a=>a.Attribute("Condition") is not null));
                var wantsDesktop=doc.Descendants().Any(x=>x.Name.LocalName is "UseWPF" or "UseWindowsForms"&&x.Value.Equals("true",StringComparison.OrdinalIgnoreCase));
                var prefix=wantsDesktop?"Microsoft.WindowsDesktop.App ":"Microsoft.NETCore.App ";
                var version=match.Success?tool?.Versions.FirstOrDefault(x=>x.StartsWith(prefix+match.Groups[1].Value+"."+match.Groups[2].Value+".",StringComparison.Ordinal)):null;
                var state=!match.Success||conditional?DependencyState.Unknown:version is not null?DependencyState.Satisfied:tool is null||tool.State is DetectionState.Unknown or DetectionState.Failed?DependencyState.Unknown:DependencyState.Missing;
                rows.Add(new(".NET Runtime",tfm,prefix.Trim(),version,state,file,"只核对同主/次版本共享 Runtime 的存在；不等于项目能构建/运行，不模拟运行时 roll-forward 或 MSBuild 条件/导入。"));
            }
        }
        if(frameworks.Length==0)rows.Add(new(".NET","目标框架","MSBuild 导入/属性",null,DependencyState.Unknown,file,"本文件未提供可静态读取的 TargetFramework；不执行 MSBuild。"));
        var references=doc.Descendants().Where(x=>x.Name.LocalName=="PackageReference").Take(501).ToArray();if(references.Length>500)throw new InvalidDataException();
        var assets=Path.Combine(Path.GetDirectoryName(file)!,"obj","project.assets.json");JsonDocument? restored=null;
        try
        {
            try{EnvironmentSafePath.RejectLinks(assets);if(File.Exists(assets))
                {
                    restored=await ManifestFiles.JsonAsync(assets,token);
                    if(restored.RootElement.ValueKind!=JsonValueKind.Object||!restored.RootElement.TryGetProperty("libraries",out var libs)||libs.ValueKind!=JsonValueKind.Object||!restored.RootElement.TryGetProperty("packageFolders",out var folders)||folders.ValueKind!=JsonValueKind.Object){restored.Dispose();restored=null;}
                }}catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException){/* Unknown evidence below. */}
            foreach(var reference in references)
            {
                token.ThrowIfCancellationRequested();var name=reference.Attribute("Include")?.Value??reference.Attribute("Update")?.Value??"未命名引用";
                var required=reference.Attribute("Version")?.Value??reference.Elements().FirstOrDefault(x=>x.Name.LocalName=="Version")?.Value??"集中管理/未指定";
                if(!ManifestFiles.SafePackage(name)||reference.Attribute("Include") is null||reference.Attribute("VersionOverride") is not null||reference.Elements().Any(x=>x.Name.LocalName=="VersionOverride")||reference.AncestorsAndSelf().Any(x=>x.Attribute("Condition") is not null)||required.Contains('$'))
                {rows.Add(new("NuGet",name,required,null,DependencyState.Unknown,file,"属性、条件、更新项或包名无法静态确定。"));continue;}
                string? version=null,packagePath=null;
                if(restored is not null&&restored.RootElement.TryGetProperty("libraries",out var libraries))
                {
                    var candidates=libraries.EnumerateObject().Where(x=>x.Name.StartsWith(name+"/",StringComparison.OrdinalIgnoreCase)&&ManifestFiles.String(x.Value,"type")=="package").ToArray();
                    if(candidates.Length==1){version=candidates[0].Name[(name.Length+1)..];packagePath=ManifestFiles.String(candidates[0].Value,"path");}
                }
                var packageExists=false;
                if(version is not null&&packagePath is not null&&restored is not null&&restored.RootElement.TryGetProperty("packageFolders",out var folders))
                {
                    var expected=name.ToLowerInvariant()+"/"+version;
                    if(packagePath.Equals(expected,StringComparison.OrdinalIgnoreCase)&&Regex.IsMatch(version,@"\A[0-9]+\.[0-9]+\.[0-9]+(?:[-+][A-Za-z0-9.-]+)?\z"))foreach(var folder in folders.EnumerateObject().Take(10))
                    {
                        var standard=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".nuget","packages");
                        if(!Path.GetFullPath(folder.Name).TrimEnd(Path.DirectorySeparatorChar).Equals(standard,StringComparison.OrdinalIgnoreCase))continue;
                        var path=Path.Combine(standard,name.ToLowerInvariant(),version);
                        try{EnvironmentSafePath.RejectLinks(path);packageExists=Directory.Exists(path);}catch(IOException){}
                        if(packageExists)break;
                    }
                }
                var state=restored is null?DependencyState.Unknown:version is null?DependencyState.Missing:!packageExists?DependencyState.Unknown:required==version||required=="["+version+"]"?DependencyState.Satisfied:DependencyState.Unknown;
                if(restored is not null&&File.GetLastWriteTimeUtc(file)>File.GetLastWriteTimeUtc(assets))state=DependencyState.Unknown;
                rows.Add(new("NuGet",name,required,version,state,file,"只比较 obj/project.assets.json 和默认用户 NuGet 缓存目录；未证明还原完整性，不解析 NuGet 范围、中央版本或自定义缓存。"));
            }
        }
        finally{restored?.Dispose();}
        return rows;
    }
}
