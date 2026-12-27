using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Projects;
using GitHubHub.Infrastructure.Downloads;
using GitHubHub.Infrastructure.Installations;
namespace GitHubHub.Infrastructure.Projects;
public sealed record ProjectGitOptions(string? Executable=null,bool AllowLocalRemotesForTests=false,int TimeoutSeconds=120);
public sealed class LocalGitService(ISecureTokenStore tokens,ProjectGitOptions options,SafeZipExtractor archives,IAppPaths paths):IProjectGit
{
    private sealed record Result(int Code,string Output,string Error);
    private string GitExecutable()
    {
        if(options.Executable is {} p){if(!Path.IsPathFullyQualified(p)||!File.Exists(p))throw new IOException("Git 可执行文件路径无效。");return p;}
        foreach(var directory in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator))
        {if(!Path.IsPathFullyQualified(directory))continue;var file=Path.Combine(directory.Trim('"'),"git.exe");if(File.Exists(file))return Path.GetFullPath(file);}
        throw new IOException("未找到 Git for Windows；没有自动下载或执行其他 Git 程序。");
    }
    private async Task<Result> Run(string directory,IReadOnlyList<string> args,CancellationToken token,bool allowFailure=false,bool network=false)
    {
        InstallFileSafety.RejectLinks(directory);
        var hooks=Path.Combine(paths.DataDirectory,"git-empty-hooks",Guid.NewGuid().ToString("N"));InstallFileSafety.RejectLinks(hooks);if(Directory.Exists(hooks)||File.Exists(hooks))throw new IOException("Git hooks 隔离路径已被占用。");
        var start=new ProcessStartInfo(GitExecutable()){WorkingDirectory=directory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var key in start.Environment.Keys.Where(k=>k.StartsWith("GIT_",StringComparison.OrdinalIgnoreCase)||k.StartsWith("GCM_",StringComparison.OrdinalIgnoreCase)||k is "SSH_ASKPASS").ToArray())start.Environment.Remove(key);
        start.Environment["GIT_CONFIG_NOSYSTEM"]="1";start.Environment["GIT_CONFIG_GLOBAL"]="NUL";
        start.Environment["GIT_TERMINAL_PROMPT"]="0";start.Environment["GCM_INTERACTIVE"]="never";start.Environment["GIT_LFS_SKIP_SMUDGE"]="1";start.Environment["LC_ALL"]="C";
        var config=new List<(string,string)>{("core.hooksPath",hooks),("core.fsmonitor","false"),("core.symlinks","false"),("credential.helper",""),
            ("credential.interactive","false"),("protocol.allow","never"),("protocol.https.allow","always"),
            ("protocol.file.allow",options.AllowLocalRemotesForTests?"always":"never"),("http.followRedirects","false"),("http.sslVerify","true"),
            ("submodule.recurse","false"),("fetch.recurseSubmodules","false"),("maintenance.auto","false"),("gc.auto","0"),("commit.gpgsign","false"),("merge.autostash","false"),("fetch.fsckObjects","true")};
        if(network)
        {
            var credential=await tokens.ReadAsync(token);
            if(credential.Secret is {} secret)
            {
                if(secret.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c=='_')))throw new IOException("GitHub Token 格式无效。");
                config.Add(("http.https://github.com/.extraHeader","Authorization: Basic "+Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:"+secret))));
            }
        }
        start.Environment["GIT_CONFIG_COUNT"]=config.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for(var i=0;i<config.Count;i++){start.Environment["GIT_CONFIG_KEY_"+i]=config[i].Item1;start.Environment["GIT_CONFIG_VALUE_"+i]=config[i].Item2;}
        start.ArgumentList.Add("--no-optional-locks");
        foreach(var arg in args)start.ArgumentList.Add(arg);
        using var process=Process.Start(start)??throw new IOException("无法启动 Git。");
        using var job=GitCloneTransfer.ProtectProcess(process);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);deadline.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        async Task<string> Drain(StreamReader reader)
        {
            var text=new StringBuilder();var buffer=new char[4096];int read;
            while((read=await reader.ReadAsync(buffer,deadline.Token))>0)
            {if(text.Length+read>2*1024*1024){try{process.Kill(true);}catch(InvalidOperationException){}throw new IOException("Git 输出超过 2 MiB 上限。");}text.Append(buffer,0,read);}
            return text.ToString();
        }
        var stdout=Drain(process.StandardOutput);var stderr=Drain(process.StandardError);
        try{await process.WaitForExitAsync(deadline.Token);await Task.WhenAll(stdout,stderr);}
        catch
        {
            try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}
            await process.WaitForExitAsync(CancellationToken.None);
            try{await Task.WhenAll(stdout,stderr);}catch(Exception ex) when(ex is IOException or OperationCanceledException){}
            token.ThrowIfCancellationRequested();if(deadline.IsCancellationRequested)throw new TimeoutException("Git 操作超时，进程已终止；未宣称更新成功。");throw;
        }
        var result=new Result(process.ExitCode,(await stdout).TrimEnd(),Regex.Replace(await stderr,@"(?i)(github_pat_|gh[pousr]_)[a-zA-Z0-9_]+","[REDACTED]"));
        if(result.Code!=0&&!allowFailure)throw new IOException($"Git {args[0]} 失败（{result.Code}）：{result.Error[..Math.Min(result.Error.Length,2000)]}");
        return result;
    }
    private async Task Validate(string path,CancellationToken token)
    {
        InstallFileSafety.RejectLinks(path);
        if(!Directory.Exists(Path.Combine(path,".git")))throw new IOException("不是受支持的 Git 根目录；暂不修改 gitdir 文件形式的 worktree/submodule。");
        InstallFileSafety.RejectLinks(Path.Combine(path,".git","config"));
        var result=await Run(path,["config","--local","--no-includes","--null","--list"],token);
        foreach(var item in result.Output.Split('\0',StringSplitOptions.RemoveEmptyEntries))
        {
            var key=item.Split('\n',2)[0].ToLowerInvariant();
            if(key.StartsWith("include",StringComparison.Ordinal)||key.StartsWith("url.",StringComparison.Ordinal)||key.StartsWith("filter.",StringComparison.Ordinal)
                ||key.StartsWith("credential.",StringComparison.Ordinal)||key.StartsWith("tar.",StringComparison.Ordinal)
                ||key is "core.sshcommand" or "core.gitproxy" or "extensions.partialclone" or "extensions.worktreeconfig" or "core.worktree"
                ||key.StartsWith("http.",StringComparison.Ordinal)&&(key.Contains("extraheader",StringComparison.Ordinal)||key.Contains("proxy",StringComparison.Ordinal)||key.Contains("cookie",StringComparison.Ordinal))
                ||key.StartsWith("branch.",StringComparison.Ordinal)&&key.EndsWith(".mergeoptions",StringComparison.Ordinal)
                ||key.StartsWith("remote.",StringComparison.Ordinal)&&(key.EndsWith(".uploadpack",StringComparison.Ordinal)||key.EndsWith(".proxy",StringComparison.Ordinal)||key.EndsWith(".vcs",StringComparison.Ordinal)||key.EndsWith(".promisor",StringComparison.Ordinal)))
                throw new IOException("仓库存在可能调用外部程序、重写 URL 或隐式联网的本地配置；已拒绝操作："+key);
        }
        var top=(await Run(path,["rev-parse","--show-toplevel"],token)).Output;
        if(!ProjectRegistration.Normalize(top).Equals(ProjectRegistration.Normalize(path),StringComparison.OrdinalIgnoreCase))throw new IOException("Git 根目录与项目路径不一致。");
    }
    private static string DisplayRemote(string remote)
    {
        if(Uri.TryCreate(remote,UriKind.Absolute,out var uri)&&uri.Scheme is "http" or "https")
        {var clean=new UriBuilder(uri){UserName="",Password="",Query="",Fragment=""};return clean.Uri.AbsoluteUri;}
        return remote.Length>1024?remote[..1024]:remote;
    }
    private async Task<string> RawRemote(string path,CancellationToken token)=>(await Run(path,["config","--local","--no-includes","--get","remote.origin.url"],token,true)).Output.Trim();
    private async Task<string?> Commit(string path,string reference,CancellationToken token)
    {
        var result=await Run(path,["rev-parse","--verify","--end-of-options",reference+"^{commit}"],token,true);
        return result.Code==0&&result.Output.Length is 40 or 64&&result.Output.All(Uri.IsHexDigit)?result.Output:null;
    }
    public async Task<GitProjectInfo> InspectAsync(string path,CancellationToken token)
    {
        await Validate(path,token);
        var branch=(await Run(path,["symbolic-ref","--quiet","--short","HEAD"],token,true)).Output;
        if(branch.Length==0)branch="(detached)";
        var head=await Commit(path,"HEAD",token)??"";
        var clean=(await Run(path,["status","--porcelain=v1","--untracked-files=all"],token)).Output.Length==0;
        var flags=(await Run(path,["ls-files","-v","-z"],token)).Output.Split('\0',StringSplitOptions.RemoveEmptyEntries);
        var hidden=flags.Any(x=>x.Length>0&&(char.IsAsciiLetterLower(x[0])||x[0]=='S'));if(hidden)clean=false;
        var branches=(await Run(path,["for-each-ref","--format=%(refname:short)","refs/heads"],token)).Output.Split('\n',StringSplitOptions.RemoveEmptyEntries);
        var tags=(await Run(path,["for-each-ref","--format=%(refname:short)","refs/tags"],token)).Output.Split('\n',StringSplitOptions.RemoveEmptyEntries);
        var commits=new List<GitCommitInfo>();DateTimeOffset? last=null;
        if(head.Length>0)
        {
            var log=(await Run(path,["log","-50","--no-show-signature","--format=%H%x1f%an%x1f%cI%x1f%s","HEAD"],token)).Output;
            foreach(var line in log.Split('\n',StringSplitOptions.RemoveEmptyEntries))
            {var fields=line.Split('\x1f',4);if(fields.Length==4)commits.Add(new(fields[0],fields[1],DateTimeOffset.TryParse(fields[2],out var date)?date:null,fields[3]));}
            last=commits.FirstOrDefault()?.Date;
        }
        string? tracking=null;int? ahead=null,behind=null;string[] changes=[];
        if(head.Length>0&&branch!="(detached)")
        {
            tracking=await Commit(path,"refs/remotes/githubhub/"+branch,token);
            if(tracking is not null)
            {
                var count=(await Run(path,["rev-list","--left-right","--count",head+"..."+tracking],token)).Output.Split(['\t',' '],StringSplitOptions.RemoveEmptyEntries);
                if(count.Length==2&&int.TryParse(count[0],out var a)&&int.TryParse(count[1],out var b)){ahead=a;behind=b;}
                changes=(await Run(path,["diff","--no-ext-diff","--no-textconv","--name-status",head,tracking,"--"],token)).Output.Split('\n',StringSplitOptions.RemoveEmptyEntries);
            }
        }
        if(hidden)changes=[..changes,"存在 assume-unchanged/skip-worktree 标记，不能保证工作区干净；已阻止自动更新。"];
        return new(branch,head,clean,DisplayRemote(await RawRemote(path,token)),last,branches,tags,commits,tracking,ahead,behind,changes,DateTimeOffset.UtcNow);
    }
    public async Task<GitProjectInfo> FetchAsync(string path,CancellationToken token)
    {
        await Validate(path,token);var info=await InspectAsync(path,token);
        if(info.Branch=="(detached)"||info.CommitSha.Length==0)throw new IOException("分离 HEAD/空仓库不能自动选择远程分支。");
        await Run(path,["check-ref-format","--branch",info.Branch],token);
        var remote=await RawRemote(path,token);string url;
        if(options.AllowLocalRemotesForTests&&Uri.TryCreate(remote,UriKind.Absolute,out var local)&&local.IsFile)url=local.AbsoluteUri;
        else
        {
            if(remote.StartsWith("git@github.com:",StringComparison.OrdinalIgnoreCase))remote="https://github.com/"+remote[15..];
            if(!Uri.TryCreate(remote,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.Host!="github.com"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||uri.Query.Length!=0||uri.Fragment.Length!=0)
                throw new IOException("Fetch 仅使用明确的 GitHub HTTPS 远程；其他远程只展示，不执行。");
            var parts=uri.AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries);if(parts.Length!=2)throw new IOException("远程仓库路径无效。");
            url=uri.AbsoluteUri;
        }
        await Run(path,["fetch","--no-tags","--no-recurse-submodules","--no-write-fetch-head","--no-auto-maintenance","--",url,
            "+refs/heads/"+info.Branch+":refs/remotes/githubhub/"+info.Branch],token,network:true);
        return await InspectAsync(path,token);
    }
    public async Task ApplyFastForwardAsync(string path,GitProjectInfo preview,string backupRef,CancellationToken token)
    {
        var current=await InspectAsync(path,token);
        if(!current.Clean||!preview.Clean||current.Branch!=preview.Branch||current.CommitSha!=preview.CommitSha||current.TrackingSha!=preview.TrackingSha)
            throw new IOException("工作区有修改或预览已过期；未执行更新。");
        if(current.Ahead!=0||current.Behind is not >0||current.TrackingSha is null)throw new IOException("没有可安全快进的更新；分叉/本地提交不会被覆盖。");
        if(!Regex.IsMatch(backupRef,@"^refs/githubhub/backups/[a-f0-9]{32}$"))throw new IOException("备份引用无效。");
        await Task.Run(()=>ValidateWorkingTree(path,token),token);
        await Run(path,["update-ref",backupRef,current.CommitSha],token);
        await Run(path,["merge","--ff-only","--no-edit","--no-gpg-sign","--no-verify-signatures","--no-autostash","--no-overwrite-ignore","--",current.TrackingSha],token);
        var actual=await Commit(path,"HEAD",token);
        if(actual!=current.TrackingSha)throw new IOException("Git 未到达预览提交，不能记录更新成功。");
    }
    private static void ValidateWorkingTree(string path,CancellationToken token)
    {
        var count=0;
        void Walk(string directory)
        {
            foreach(var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();if(Path.GetFileName(entry).Equals(".git",StringComparison.OrdinalIgnoreCase))continue;
                if(++count>100000)throw new IOException("工作树超过 100000 条安全检查上限，未执行更新。");
                InstallFileSafety.RejectLinks(entry);if(Directory.Exists(entry))Walk(entry);
            }
        }
        Walk(path);
    }
    public async Task ExportAsync(string path,string sha,string destination,CancellationToken token)
    {
        await Validate(path,token);
        if(sha.Length is not (40 or 64)||!sha.All(Uri.IsHexDigit)||await Commit(path,sha,token)!=sha)throw new IOException("恢复提交不存在。");
        var directory=Path.Combine(paths.DataDirectory,"git-exports",Guid.NewGuid().ToString("N"));InstallFileSafety.RejectLinks(directory);Directory.CreateDirectory(directory);
        var zip=Path.Combine(directory,"snapshot.zip");
        try
        {
            await Run(path,["archive","--format=zip","--output="+zip,sha],token);
            await archives.ExtractAsync(zip,destination,await InstallFileSafety.HashAsync(zip,token),token);
        }
        finally{if(File.Exists(zip))File.Delete(zip);Directory.Delete(directory,false);}
    }
}
