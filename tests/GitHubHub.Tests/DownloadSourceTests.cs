using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using Xunit;
namespace GitHubHub.Tests;
public sealed class DownloadSourceTests
{
    [Theory]
    [InlineData(DownloadKind.RepositoryZip)]
    [InlineData(DownloadKind.RepositoryFile)]
    [InlineData(DownloadKind.GitClone)]
    public async Task SelectedDefaultBranchResolvesToPinnedCommit(DownloadKind kind)
    {
        var api=new TestGitHubClient();var factory=new DownloadSourceFactory(api);
        var source=await factory.RepositoryAsync(kind,"owner/repo","","src/file.txt",1);
        Assert.Equal("main",source.Reference);Assert.Equal(new string('a',40),source.ExpectedCommit);
        DownloadSourceRules.Validate(source);
        if(kind==DownloadKind.RepositoryFile){Assert.Equal(10,source.ExpectedBytes);Assert.Contains("?ref="+new string('a',40),source.RequestUrl);}
        if(kind==DownloadKind.RepositoryZip)Assert.EndsWith(new string('a',40),source.RequestUrl);
        if(kind==DownloadKind.GitClone)Assert.Equal(1,source.CloneDepth);
    }
    [Theory]
    [InlineData("../bad")]
    [InlineData("https://example.com/o/r")]
    [InlineData("o/r/extra")]
    public async Task ArbitrarySourcesAreRejected(string repository)
    {
        var factory=new DownloadSourceFactory(new TestGitHubClient());
        await Assert.ThrowsAsync<ArgumentException>(()=>factory.RepositoryAsync(DownloadKind.RepositoryZip,repository,"","",0));
    }
    [Fact]
    public async Task CanonicalRepositoryIdentityPreventsCaseVariantDuplicates()
    {
        var api = new TestGitHubClient { Repository = (_,_,_) => Task.FromResult(CatalogFixtures.Details()) };
        var factory = new DownloadSourceFactory(api);
        var first = await factory.RepositoryAsync(DownloadKind.RepositoryZip, "owner/repo", "", "", 0);
        var second = await factory.RepositoryAsync(DownloadKind.RepositoryZip, "OWNER/REPO", "", "", 0);
        Assert.Equal(first.Key, second.Key);
    }
    [Fact]
    public void ExpectedHashAndReleaseDigestAreExplicit()
    {
        var asset=DownloadFixture.Asset() with {Digest="sha256:"+new string('f',64)};
        var source=DownloadSourceRules.Release(asset);
        Assert.Equal(new string('F',64),source.ExpectedSha256);Assert.Equal("GitHub API asset.digest",source.HashSource);
        Assert.Throws<ArgumentException>(()=>DownloadSourceRules.Hash("not-a-hash"));
        Assert.Null(DownloadSourceRules.Release(asset with{Digest=null}).ExpectedSha256);
    }
}
