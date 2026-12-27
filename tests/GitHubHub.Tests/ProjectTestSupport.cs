using System.Diagnostics;
using GitHubHub.Application.Projects;
using GitHubHub.Infrastructure.GitHub;
using GitHubHub.Infrastructure.Installations;
using GitHubHub.Infrastructure.Projects;
namespace GitHubHub.Tests;
internal sealed class ProjectTestConfirmation(bool approve):IProjectConfirmation
{
    public List<ProjectReview> Reviews {get;}=[];public int? RejectAt {get;set;}public Action? DuringReview {get;set;}
    public Task<bool> ConfirmAsync(ProjectReview review){Reviews.Add(review);DuringReview?.Invoke();return Task.FromResult(approve&&RejectAt!=Reviews.Count);}
}
internal sealed class ProjectTestLauncher:IProjectLauncher {public Task OpenAsync(string path,ProjectOpenTarget target)=>Task.CompletedTask;}
internal static class ProjectFixtures
{
    public static LocalGitService Git(DownloadFixture f)=>new(new AnonymousTokenStore(),new(AllowLocalRemotesForTests:true),new SafeZipExtractor(new()),f.Paths);
    public static ProjectLibrary Library(DownloadFixture f,ProjectTestConfirmation? confirm=null)=>new(new SqliteProjectStore(f.Factory),new ProjectFileSystem(f.Paths),Git(f),confirm??new(true),f.Errors);
    public static async Task<string> RunGit(string directory,params string[] args)
    {
        var start=new ProcessStartInfo("git.exe"){WorkingDirectory=directory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        start.Environment["GIT_CONFIG_NOSYSTEM"]="1";start.Environment["GIT_CONFIG_GLOBAL"]="NUL";start.Environment["GIT_TERMINAL_PROMPT"]="0";
        foreach(var arg in args)start.ArgumentList.Add(arg);
        using var process=Process.Start(start)!;var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();var error=await stderr;if(process.ExitCode!=0)throw new IOException(error);return(await stdout).Trim();
    }
    public static async Task Commit(string directory,string text)
    {
        await RunGit(directory,"add",".");
        await RunGit(directory,"-c","user.name=Project Test","-c","user.email=test@example.invalid","-c","commit.gpgsign=false","commit","-m",text);
    }
    public static async Task<(string Origin,string Clone,string OldSha)> RemotePair(DownloadFixture f)
    {
        var origin=Path.Combine(f.Paths.DataDirectory,"origin");Directory.CreateDirectory(origin);
        await RunGit(origin,"init","--initial-branch=main");
        await File.WriteAllTextAsync(Path.Combine(origin,"file.txt"),"old");await Commit(origin,"first");await RunGit(origin,"tag","v1");
        var sha=await RunGit(origin,"rev-parse","HEAD");var clone=Path.Combine(f.Paths.DataDirectory,"clone");
        await RunGit(f.Paths.DataDirectory,"clone","--no-local",new Uri(origin+Path.DirectorySeparatorChar).AbsoluteUri,clone);
        await File.WriteAllTextAsync(Path.Combine(origin,"file.txt"),"new");await Commit(origin,"second");return(origin,clone,sha);
    }
}
