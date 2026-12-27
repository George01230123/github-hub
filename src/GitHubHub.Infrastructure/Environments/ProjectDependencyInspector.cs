using GitHubHub.Application.Environments;
namespace GitHubHub.Infrastructure.Environments;
public sealed class ProjectDependencyInspector:IProjectDependencyInspector
{
    public Task<IReadOnlyList<DependencyResult>> InspectAsync(string projectPath,IReadOnlyList<RuntimeResult> runtimes,CancellationToken token)=>Task.Run<IReadOnlyList<DependencyResult>>(async()=>
    {
        ManifestFiles.ValidateRoot(projectPath);var root=Path.GetFullPath(projectPath);var rows=new List<DependencyResult>();var files=new List<string>();
        foreach(var name in new[]{"package.json","requirements.txt","global.json"})
        {
            var file=Path.Combine(root,name);
            try{EnvironmentSafePath.RejectLinks(file);if(File.Exists(file))files.Add(file);}
            catch(IOException){rows.Add(new("清单",name,"",null,DependencyState.Invalid,file,"根清单包含链接或不可读取，不追踪目标。"));}
            catch(UnauthorizedAccessException){rows.Add(new("清单",name,"",null,DependencyState.Invalid,file,"根清单访问被拒绝。"));}
        }
        var queue=new Queue<(string Path,int Depth)>();queue.Enqueue((root,0));var scanned=0;
        var excluded=new HashSet<string>(new[]{".git","node_modules",".venv","venv","bin","obj","artifacts","packages",".githubhub-trash"},StringComparer.OrdinalIgnoreCase);
        var csproj=0;
        while(queue.TryDequeue(out var directory))
        {
            token.ThrowIfCancellationRequested();
            if(++scanned>200){rows.Add(new("扫描","目录上限","最多200目录",null,DependencyState.Unknown,root,"扫描达到目录上限，结果不完整。"));break;}
            try
            {
                EnvironmentSafePath.RejectLinks(directory.Path);
                foreach(var file in Directory.EnumerateFiles(directory.Path,"*.csproj").Take(31))
                {
                    if(++csproj>30){rows.Add(new("扫描","项目文件上限","最多30个csproj",null,DependencyState.Unknown,root,"部分项目未扫描。"));break;}
                    files.Add(file);
                }
                if(csproj>30)break;
                if(directory.Depth<3)foreach(var child in Directory.EnumerateDirectories(directory.Path).Where(x=>!excluded.Contains(Path.GetFileName(x))).Take(201))
                {
                    if(queue.Count>=200){rows.Add(new("扫描","目录上限","最多200目录",null,DependencyState.Unknown,root,"部分子目录未扫描。"));break;}
                    queue.Enqueue((child,directory.Depth+1));
                }
            }
            catch(IOException){rows.Add(new("扫描","不可读取目录","",null,DependencyState.Unknown,directory.Path,"目录包含链接、已失效或不可读取；已跳过。"));}
            catch(UnauthorizedAccessException){rows.Add(new("扫描","不可读取目录","",null,DependencyState.Unknown,directory.Path,"目录访问被拒绝；已跳过。"));}
        }
        foreach(var file in files)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var local=Path.GetFileName(file) switch
                {
                    "package.json"=>await NodePythonDependencies.NodeAsync(file,runtimes,token),
                    "requirements.txt"=>await NodePythonDependencies.PythonAsync(file,token),
                    "global.json"=>await DotNetDependencies.SdkAsync(file,runtimes,token),
                    _=>await DotNetDependencies.ProjectAsync(file,runtimes,token)
                };
                rows.AddRange(local);
            }
            catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
            catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or System.Xml.XmlException or ArgumentException or InvalidOperationException)
            {rows.Add(new("清单",Path.GetFileName(file),"",null,DependencyState.Invalid,file,"文件无效、超出限制、包含链接或无法读取；不推断依赖满足。"));}
            if(rows.Count>500){rows=rows.Take(500).ToList();rows.Add(new("扫描","依赖上限","最多500条",null,DependencyState.Unknown,root,"已达到结果上限；结果不完整。"));break;}
        }
        if(files.Count==0)rows.Add(new("扫描","无受支持清单","package.json / requirements.txt / global.json / csproj",null,DependencyState.Unknown,root,"没有可检测声明；不会声称项目依赖满足。"));
        return rows;
    },token);
}
