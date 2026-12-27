using GitHubHub.Application.Projects;
using Xunit;
namespace GitHubHub.Tests;
public sealed class ReleaseVersionTests
{
    [Theory]
    [InlineData("v1.2.3","1.2.2",ReleaseVersionOrder.Newer)]
    [InlineData("1.2","1.2.0",ReleaseVersionOrder.Same)]
    [InlineData("v1.2.3+build9","1.2.3+build2",ReleaseVersionOrder.Same)]
    [InlineData("1.2.3-beta.10","1.2.3-beta.2",ReleaseVersionOrder.Newer)]
    [InlineData("1.2.3-rc.1","1.2.3",ReleaseVersionOrder.Older)]
    [InlineData("1.2.3","1.2.3-rc.1",ReleaseVersionOrder.Newer)]
    [InlineData("1.2.3-alpha","1.2.3-beta",ReleaseVersionOrder.Older)]
    [InlineData("1.2.3-alpha.1","1.2.3-alpha",ReleaseVersionOrder.Newer)]
    [InlineData("1.2.3-1","1.2.3-a",ReleaseVersionOrder.Older)]
    [InlineData("1.2.3.4","1.2.3.3",ReleaseVersionOrder.Newer)]
    [InlineData("999999999999999999999.0","999999999999999999998.9",ReleaseVersionOrder.Newer)]
    [InlineData("nightly","1.0",ReleaseVersionOrder.Unknown)]
    [InlineData("1.2","",ReleaseVersionOrder.Unknown)]
    [InlineData("1.02","1.2",ReleaseVersionOrder.Unknown)]
    [InlineData("1.2.3-01","1.2.3",ReleaseVersionOrder.Unknown)]
    [InlineData("١.٢","1.2",ReleaseVersionOrder.Unknown)]
    public void ComparesOnlyRecognizedVersionsWithoutInventingOrder(string remote,string local,ReleaseVersionOrder expected)
        =>Assert.Equal(expected,ReleaseVersionComparer.Compare(remote,local));
}
