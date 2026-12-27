using System.Diagnostics;
using System.Security.Cryptography;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Downloads;
using GitHubHub.Infrastructure.GitHub;
using Xunit;
namespace GitHubHub.Tests;
public sealed class GitCloneTransferTests
{
    [Theory]
    [InlineData(0,"main")]
    [InlineData(1,"feature")]
    [InlineData(1,"v1")]
    public async Task ActualGitCloneVerifiesSelectedReferenceAndDepth(int depth,string reference)
    {
        await using var f=new DownloadFixture();
        var origin=await OriginAsync(f.Paths.DataDirectory);
        var sha=await GitAsync(origin,"rev-parse",reference);
        var target=Path.Combine(f.Paths.DataDirectory,"result");
        var request=new TransferRequest(new Uri(origin+Path.DirectorySeparatorChar).AbsoluteUri,target,null,null,null,
            DownloadKind.GitClone,Reference:reference,ExpectedCommit:sha,CloneDepth:depth);
        var transfer=new GitCloneTransfer(new AnonymousTokenStore(),new(AllowLocalGitForTests:true));
        var progress=new List<TransferProgress>();
        var result=await transfer.DownloadAsync(request,p=>{progress.Add(p);return Task.CompletedTask;},default);
        Assert.Equal(sha,await GitAsync(target,"rev-parse","HEAD"));
        Assert.Equal(depth>0?"true":"false",await GitAsync(target,"rev-parse","--is-shallow-repository"));
        Assert.NotEmpty(progress);Assert.All(progress,p=>Assert.Null(p.TotalBytes));
        Assert.NotNull(result.Sha256);Assert.Contains("未验证发布者身份",result.Verification);
        Assert.True(File.Exists(DownloadArtifacts.GitLog(target)));
        Assert.False(Directory.Exists(DownloadArtifacts.CloneStage(target)));
        var recovered=await transfer.RecoverAsync(request,default);Assert.True(recovered.Completed);
        await File.AppendAllTextAsync(Path.Combine(target,"README.txt"),"edited");
        Assert.False((await transfer.RecoverAsync(request,default)).Completed);
        await Assert.ThrowsAsync<IOException>(()=>transfer.DownloadAsync(request,_=>Task.CompletedTask,default));
        Assert.DoesNotContain("Authorization",await File.ReadAllTextAsync(Path.Combine(target,".git","config")));
    }
    [Fact]
    public async Task CommitMismatchLeavesOnlyStagingAndNeverPublishesWrongRepository()
    {
        await using var f=new DownloadFixture();var origin=await OriginAsync(f.Paths.DataDirectory);
        var target=Path.Combine(f.Paths.DataDirectory,"mismatch");
        var r=new TransferRequest(new Uri(origin+Path.DirectorySeparatorChar).AbsoluteUri,target,null,null,null,DownloadKind.GitClone,Reference:"main",ExpectedCommit:new string('0',40),CloneDepth:1);
        var transfer=new GitCloneTransfer(new AnonymousTokenStore(),new(AllowLocalGitForTests:true));
        await Assert.ThrowsAsync<InvalidDataException>(()=>transfer.DownloadAsync(r,_=>Task.CompletedTask,default));
        Assert.False(Directory.Exists(target));await transfer.ResetAsync(r,default);
        Assert.False(Directory.Exists(DownloadArtifacts.CloneStage(target)));
    }
    [Fact]
    public async Task GitCancellationStopsOwnedProcessAndRestartUsesCleanClone()
    {
        await using var f=new DownloadFixture();var origin=await OriginAsync(f.Paths.DataDirectory);
        await File.WriteAllBytesAsync(Path.Combine(origin,"large.bin"),RandomNumberGenerator.GetBytes(24*1024*1024));
        await GitAsync(origin,"add",".");await CommitAsync(origin,"large");
        var sha=await GitAsync(origin,"rev-parse","main");var target=Path.Combine(f.Paths.DataDirectory,"cancel");
        var r=new TransferRequest(new Uri(origin+Path.DirectorySeparatorChar).AbsoluteUri,target,null,null,null,DownloadKind.GitClone,Reference:"main",ExpectedCommit:sha,CloneDepth:1);
        var transfer=new GitCloneTransfer(new AnonymousTokenStore(),new(AllowLocalGitForTests:true));
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>transfer.DownloadAsync(r,_=>{cancel.Cancel();return Task.CompletedTask;},cancel.Token));
        Assert.False(Directory.Exists(target));
        var log=await File.ReadAllTextAsync(DownloadArtifacts.GitLog(target));
        foreach(System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(log,@"pid=(\d+)"))
        {
            var id=int.Parse(match.Groups[1].Value);
            try{using var process=Process.GetProcessById(id);Assert.True(process.HasExited);}catch(ArgumentException){}
        }
        await transfer.ResetAsync(r,default);Assert.False(Directory.Exists(DownloadArtifacts.CloneStage(target)));
        var result=await transfer.DownloadAsync(r,_=>Task.CompletedTask,default);
        Assert.True(result.Bytes>0);Assert.Equal(sha,await GitAsync(target,"rev-parse","HEAD"));
    }
    [Fact]
    public async Task RefusesUnownedStagingAndProductionLocalSource()
    {
        await using var f=new DownloadFixture();
        var target=Path.Combine(f.Paths.DataDirectory,"owned");
        var stage=DownloadArtifacts.CloneStage(target);Directory.CreateDirectory(stage);
        var sentinel=Path.Combine(stage,"keep.txt");await File.WriteAllTextAsync(sentinel,"keep");
        var r=new TransferRequest("https://github.com/o/r.git",target,null,null,null,DownloadKind.GitClone);
        var transfer=new GitCloneTransfer(new AnonymousTokenStore(),new());
        await Assert.ThrowsAsync<IOException>(()=>transfer.ResetAsync(r,default));Assert.True(File.Exists(sentinel));
        await Assert.ThrowsAsync<DownloadExecutionException>(()=>transfer.DownloadAsync(r with{SourceUrl=new Uri(stage+Path.DirectorySeparatorChar).AbsoluteUri},_=>Task.CompletedTask,default));
    }
    private static async Task<string> OriginAsync(string root)
    {
        var origin=Path.Combine(root,"origin");Directory.CreateDirectory(origin);
        await GitAsync(origin,"init","--initial-branch=main");
        await File.WriteAllTextAsync(Path.Combine(origin,"README.txt"),"one");await GitAsync(origin,"add",".");await CommitAsync(origin,"one");
        await GitAsync(origin,"tag","v1");
        await File.AppendAllTextAsync(Path.Combine(origin,"README.txt"),"two");await GitAsync(origin,"add",".");await CommitAsync(origin,"two");
        await GitAsync(origin,"branch","feature");return origin;
    }
    private static Task<string> CommitAsync(string directory,string message)=>GitAsync(directory,"-c","user.name=GitHubHub Test","-c","user.email=test@example.invalid","-c","commit.gpgsign=false","commit","-m",message);
    private static async Task<string> GitAsync(string directory,params string[] args)
    {
        var start=new ProcessStartInfo("git.exe"){WorkingDirectory=directory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        start.Environment["GIT_CONFIG_NOSYSTEM"]="1";start.Environment["GIT_CONFIG_GLOBAL"]="NUL";start.Environment["GIT_TERMINAL_PROMPT"]="0";
        foreach(var arg in args)start.ArgumentList.Add(arg);
        using var process=Process.Start(start)!;var output=process.StandardOutput.ReadToEndAsync();var error=process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();Assert.True(process.ExitCode==0,await error);return(await output).Trim();
    }
}
