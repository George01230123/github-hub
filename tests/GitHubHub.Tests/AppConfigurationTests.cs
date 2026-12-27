using GitHubHub.App;
using Xunit;
namespace GitHubHub.Tests;
public sealed class AppConfigurationTests
{
    [Fact]
    public void EmbeddedDefaultsWorkWhenNoSidecarConfigurationExists()
    {
        using var files=new EnvironmentFiles();
        var config=AppConfiguration.Load(files.Root);using var lifetime=config as IDisposable;
        Assert.Equal("GitHub Hub",config["Application:Name"]);
        Assert.Equal("2026-03-10",config["GitHub:ApiVersion"]);
        Assert.Equal("3",config["GitHub:MaxConcurrency"]);
        Assert.Null(config["GitHub:Token"]);
        Assert.Empty(Directory.GetFiles(files.Root));
    }
    [Fact]
    public void ExistingSidecarCanOverrideDefaultsWithoutLosingOtherValues()
    {
        using var files=new EnvironmentFiles();files.Write("appsettings.json","""{"GitHub":{"MaxConcurrency":1}}""");
        var config=AppConfiguration.Load(files.Root);using var lifetime=config as IDisposable;
        Assert.Equal("1",config["GitHub:MaxConcurrency"]);
        Assert.Equal("2026-03-10",config["GitHub:ApiVersion"]);
    }
    [Fact]
    public void MalformedExistingSidecarStillFailsExplicitly()
    {
        using var files=new EnvironmentFiles();files.Write("appsettings.json","{broken");
        Assert.Throws<InvalidDataException>(()=>AppConfiguration.Load(files.Root));
    }
}

