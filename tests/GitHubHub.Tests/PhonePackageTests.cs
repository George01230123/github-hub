using GitHubHub.Core.Distribution;
using Xunit;
namespace GitHubHub.Tests;
public class PhonePackageTests
{
    [Theory]
    [InlineData("arm64v8",true)]
    [InlineData("arm32v7",false)]
    public void LocalSendArchitecture(string arch,bool match) =>
        Assert.Equal(match,ApkRules.Matches(ApkRules.Assess($"LocalSend-1.19.1-android-{arch}.apk","Arm64")));
}
