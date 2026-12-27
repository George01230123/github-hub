using GitHubHub.Infrastructure.Environments;
using Xunit;
namespace GitHubHub.Tests;
public sealed class ProjectTypeTests
{
    [Fact]
    public async Task RealMixedManifestsProduceMultipleTypesAndNoScriptIsExecuted()
    {
        using var files=new EnvironmentFiles();
        files.Write("package.json","{}");files.Write("requirements.txt","requests>=2.0.0");files.Write("src/App/App.csproj","<Project/>");
        files.Write("pom.xml","<project/>");files.Write("build.gradle.kts","plugins {}");files.Write("go.mod","module example.invalid/test\n");files.Write("Cargo.toml","[package]\nname = 'test'\n");
        files.Write("CMakeLists.txt","project(Test)");files.Write("Dockerfile","FROM scratch");files.Write("index.html","<html></html>");files.Write("setup.py","raise RuntimeError('must never run')");
        var result=await new ProjectTypeInspector().InspectAsync(files.Root,default);
        Assert.True(result.Complete);Assert.Equal(10,result.Types.Select(x=>x.Type).Distinct().Count());Assert.All(result.Types,x=>Assert.True(File.Exists(x.Evidence)));Assert.Empty(result.Warnings);
    }
    [Fact]
    public async Task UnknownInvalidAndOversizedMarkersAreNeverClaimedRecognized()
    {
        using var files=new EnvironmentFiles();var inspect=new ProjectTypeInspector();Assert.Empty((await inspect.InspectAsync(files.Root,default)).Types);
        files.Write("package.json","{broken");files.Write("pom.xml","<!DOCTYPE project [<!ENTITY x 'test'>]><project>&x;</project>");files.Write("Cargo.toml",new string('x',1048577));
        var result=await inspect.InspectAsync(files.Root,default);Assert.False(result.Complete);Assert.Empty(result.Types);Assert.Equal(3,result.Warnings.Count);
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>inspect.InspectAsync(files.Root,cancelled.Token));
    }
    [Fact][Trait("Category","Machine")]
    public async Task CurrentActualSolutionIsRecognizedFromRealFiles()
    {
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root is not null&&!File.Exists(Path.Combine(root.FullName,"GitHubHub.sln")))root=root.Parent;
        Assert.NotNull(root);var report=await new ProjectTypeInspector().InspectAsync(root.FullName,default);
        Assert.Contains(report.Types,x=>x.Type==".NET / C# / F# / VB");Assert.Contains(report.Types,x=>x.Type=="Visual Studio 解决方案");
        if(Environment.GetEnvironmentVariable("GITHUBHUB_ACCEPTANCE_EVIDENCE_DIRECTORY") is {} directory)
        {
            Directory.CreateDirectory(directory);await File.WriteAllTextAsync(Path.Combine(directory,"acceptance-project-types.json"),System.Text.Json.JsonSerializer.Serialize(report,new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));
        }
    }

}
