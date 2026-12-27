using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using GitHubHub.Application.Projects;
namespace GitHubHub.Infrastructure.Environments;
public sealed class ProjectTypeInspector:IProjectTypeInspector
{
    public Task<ProjectTypeReport> InspectAsync(string path,CancellationToken token)=>Task.Run(async()=>
    {
        ManifestFiles.ValidateRoot(path);var root=Path.GetFullPath(path);var types=new List<ProjectTypeFinding>();var warnings=new List<string>();var complete=true;
        async Task Marker(string relative,string type,Func<string,bool>? validate=null,bool json=false)
        {
            token.ThrowIfCancellationRequested();var file=Path.Combine(root,relative);
            try
            {
                EnvironmentSafePath.RejectLinks(file);if(!File.Exists(file))return;
                if(json){using var data=await ManifestFiles.JsonAsync(file,token);if(data.RootElement.ValueKind!=System.Text.Json.JsonValueKind.Object)throw new InvalidDataException();}
                else{var text=await ManifestFiles.ReadAsync(file,token);if(validate is not null&&!validate(text))throw new InvalidDataException();}
                types.Add(new(type,file));
            }
            catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
            catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or XmlException or ArgumentException)
            {warnings.Add(relative+"：标记无效、超限或包含链接，未据此识别。");complete=false;}
        }
        await Marker("package.json","Node.js",json:true);
        await Marker("requirements.txt","Python");await Marker("pyproject.toml","Python");await Marker("setup.py","Python");
        await Marker("pom.xml","Java / Maven",text=>
        {
            using var reader=XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576});
            return XDocument.Load(reader).Root?.Name.LocalName=="project";
        });
        await Marker("build.gradle","Java / Kotlin / Gradle");await Marker("build.gradle.kts","Java / Kotlin / Gradle");
        await Marker("go.mod","Go",text=>Regex.IsMatch(text,@"(?m)^\s*module\s+\S+"));
        await Marker("Cargo.toml","Rust / Cargo",text=>Regex.IsMatch(text,@"(?m)^\s*\[(?:package|workspace)\]\s*(?:#.*)?\r?$"));
        await Marker("CMakeLists.txt","C / C++ / CMake");
        foreach(var name in new[]{"Dockerfile","compose.yml","compose.yaml","docker-compose.yml","docker-compose.yaml"})await Marker(name,"Docker / Compose 配置");
        await Marker("index.html","静态 Web 资源");
        var queue=new Queue<(string Path,int Depth)>();queue.Enqueue((root,0));var visited=0;var matches=0;
        var excluded=new HashSet<string>(new[]{".git","node_modules",".venv","venv","bin","obj","artifacts","packages",".githubhub-trash"},StringComparer.OrdinalIgnoreCase);
        while(queue.TryDequeue(out var current))
        {
            token.ThrowIfCancellationRequested();if(++visited>200){complete=false;warnings.Add("达到200目录上限，类型识别可能不完整。");break;}
            try
            {
                EnvironmentSafePath.RejectLinks(current.Path);
                var candidates=Directory.EnumerateFiles(current.Path).Take(2001).ToArray();
                if(candidates.Length>2000){complete=false;warnings.Add("单目录超过2000文件，结果可能不完整。");}
                foreach(var file in candidates.Take(2000))
                {
                    token.ThrowIfCancellationRequested();var extension=Path.GetExtension(file);
                    if(extension is not (".csproj" or ".fsproj" or ".vbproj" or ".sln" or ".slnx"))continue;
                    if(++matches>30){complete=false;warnings.Add("达到30个.NET标记上限。");break;}
                    try
                    {
                        EnvironmentSafePath.RejectLinks(file);var text=await ManifestFiles.ReadAsync(file,token);
                        if(extension is ".csproj" or ".fsproj" or ".vbproj" or ".slnx")
                        {
                            using var reader=XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576});
                            var name=XDocument.Load(reader).Root?.Name.LocalName;
                            if(name!=(extension==".slnx"?"Solution":"Project"))throw new InvalidDataException();
                        }
                        else if(!text.Contains("Microsoft Visual Studio Solution File",StringComparison.Ordinal))throw new InvalidDataException();
                        types.Add(new(extension is ".sln" or ".slnx"?"Visual Studio 解决方案":".NET / C# / F# / VB",file));
                    }
                    catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or XmlException or ArgumentException){warnings.Add(Path.GetFileName(file)+"：无法安全识别.NET标记。");complete=false;}
                }
                if(matches>30)break;
                if(current.Depth<3)foreach(var folder in Directory.EnumerateDirectories(current.Path).Where(x=>!excluded.Contains(Path.GetFileName(x))).Take(201))
                {
                    if(queue.Count>=200){warnings.Add("待扫描目录达到上限。");complete=false;break;}
                    queue.Enqueue((folder,current.Depth+1));
                }
            }
            catch(IOException){warnings.Add("跳过链接或不可读取目录："+current.Path);complete=false;}
            catch(UnauthorizedAccessException){warnings.Add("目录访问被拒绝："+current.Path);complete=false;}
        }
        return new ProjectTypeReport(root,DateTimeOffset.UtcNow,types.Distinct().ToArray(),warnings,complete);
    },token);
}
