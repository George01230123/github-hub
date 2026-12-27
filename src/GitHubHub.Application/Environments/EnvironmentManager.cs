using System.Runtime.InteropServices;
using System.Text.Json;
namespace GitHubHub.Application.Environments;
public sealed class EnvironmentManager(IRuntimeInspector runtimes,IProjectDependencyInspector dependencies,TimeProvider clock,GitHubHub.Application.Projects.IProjectTypeInspector? types=null)
{
    public Task<IReadOnlyList<RuntimeCandidate>> DiscoverAsync(CancellationToken token)=>runtimes.DiscoverAsync(token);
    public async Task<EnvironmentSnapshot> ProbeAsync(IReadOnlyList<RuntimeCandidate> candidates,CancellationToken token)
    {
        var rows=await runtimes.ProbeAsync(candidates,token);
        return new(1,clock.GetUtcNow(),RuntimeInformation.OSDescription,RuntimeInformation.OSArchitecture.ToString(),null,rows,[]);
    }
    public async Task<EnvironmentSnapshot> InspectProjectAsync(string path,EnvironmentSnapshot? previous,CancellationToken token)
    {
        var tools=previous?.Runtimes??[];var rows=await dependencies.InspectAsync(path,tools,token);
        var kind=types is null?null:await types.InspectAsync(path,token);
        return new(1,clock.GetUtcNow(),RuntimeInformation.OSDescription,RuntimeInformation.OSArchitecture.ToString(),Path.GetFullPath(path),tools,rows){ProjectTypes=kind?.Types??[],TypeWarnings=kind?.Warnings??[]};
    }
    public static string Export(EnvironmentSnapshot snapshot)=>JsonSerializer.Serialize(snapshot,new JsonSerializerOptions{WriteIndented=true,Converters={new System.Text.Json.Serialization.JsonStringEnumConverter()}});
}
