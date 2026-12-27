using GitHubHub.Infrastructure.Projects;
using Xunit;
namespace GitHubHub.Tests;
public sealed class LocalGitProjectTests
{
    [Fact]
    public async Task RealFetchPreviewAndFastForwardTrackActualCommitsAndLeaveBackupRef()
    {
        await using var f=new DownloadFixture();var pair=await ProjectFixtures.RemotePair(f);var git=ProjectFixtures.Git(f);
        var before=await git.InspectAsync(pair.Clone,default);
        Assert.Equal(pair.OldSha,before.CommitSha);Assert.True(before.Clean);Assert.Equal("main",before.Branch);Assert.Contains("v1",before.Tags);Assert.NotNull(before.LastCommit);Assert.Single(before.Commits);
        var preview=await git.FetchAsync(pair.Clone,default);
        Assert.Equal(0,preview.Ahead);Assert.Equal(1,preview.Behind);Assert.Contains(preview.Changes,x=>x.Contains("file.txt"));Assert.Equal("old",await File.ReadAllTextAsync(Path.Combine(pair.Clone,"file.txt")));
        var reference="refs/githubhub/backups/"+Guid.NewGuid().ToString("N");
        await git.ApplyFastForwardAsync(pair.Clone,preview,reference,default);
        Assert.Equal(preview.TrackingSha,await ProjectFixtures.RunGit(pair.Clone,"rev-parse","HEAD"));
        Assert.Equal(pair.OldSha,await ProjectFixtures.RunGit(pair.Clone,"rev-parse",reference));
        Assert.Equal("new",await File.ReadAllTextAsync(Path.Combine(pair.Clone,"file.txt")));
        await File.WriteAllTextAsync(Path.Combine(pair.Clone,"file.txt"),"user after update");
        var target=Path.Combine(f.Paths.DataDirectory,"old-export");await git.ExportAsync(pair.Clone,pair.OldSha,target,default);
        Assert.Equal("old",await File.ReadAllTextAsync(Path.Combine(target,"file.txt")));
        Assert.Equal("user after update",await File.ReadAllTextAsync(Path.Combine(pair.Clone,"file.txt")));
    }
    [Theory]
    [InlineData("dirty")]
    [InlineData("untracked")]
    [InlineData("assume")]
    [InlineData("skip")]
    [InlineData("committed")]
    public async Task UserChangesOrDivergenceAreNeverOverwritten(string mode)
    {
        await using var f=new DownloadFixture();var pair=await ProjectFixtures.RemotePair(f);var git=ProjectFixtures.Git(f);var preview=await git.FetchAsync(pair.Clone,default);
        if(mode=="untracked")await File.WriteAllTextAsync(Path.Combine(pair.Clone,"user.txt"),"keep");
        else
        {
            if(mode=="assume")await ProjectFixtures.RunGit(pair.Clone,"update-index","--assume-unchanged","file.txt");
            if(mode=="skip")await ProjectFixtures.RunGit(pair.Clone,"update-index","--skip-worktree","file.txt");
            await File.WriteAllTextAsync(Path.Combine(pair.Clone,"file.txt"),"user");
            if(mode=="committed")await ProjectFixtures.Commit(pair.Clone,"local work");
        }
        var actual=await git.InspectAsync(pair.Clone,default);if(mode!="committed")Assert.False(actual.Clean);
        await Assert.ThrowsAsync<IOException>(()=>git.ApplyFastForwardAsync(pair.Clone,preview,"refs/githubhub/backups/"+Guid.NewGuid().ToString("N"),default));
        Assert.Equal(mode=="untracked"?"old":"user",await File.ReadAllTextAsync(Path.Combine(pair.Clone,"file.txt")));
        if(mode=="untracked")Assert.Equal("keep",await File.ReadAllTextAsync(Path.Combine(pair.Clone,"user.txt")));
    }
    [Fact]
    public async Task StaleRemotePreviewAndUnsafeConfigAreRejected()
    {
        await using var f=new DownloadFixture();var pair=await ProjectFixtures.RemotePair(f);var git=ProjectFixtures.Git(f);var preview=await git.FetchAsync(pair.Clone,default);
        await File.WriteAllTextAsync(Path.Combine(pair.Origin,"file.txt"),"third");await ProjectFixtures.Commit(pair.Origin,"third");await git.FetchAsync(pair.Clone,default);
        await Assert.ThrowsAsync<IOException>(()=>git.ApplyFastForwardAsync(pair.Clone,preview,"refs/githubhub/backups/"+Guid.NewGuid().ToString("N"),default));
        await ProjectFixtures.RunGit(pair.Clone,"config","include.path","untrusted.config");
        await Assert.ThrowsAsync<IOException>(()=>git.InspectAsync(pair.Clone,default));
        Assert.Equal("old",await File.ReadAllTextAsync(Path.Combine(pair.Clone,"file.txt")));
    }
}
