namespace GitHubHub.Application.Projects;
public sealed record ProjectTypeFinding(string Type,string Evidence);
public sealed record ProjectTypeReport(string Path,DateTimeOffset CheckedAtUtc,IReadOnlyList<ProjectTypeFinding> Types,IReadOnlyList<string> Warnings,bool Complete);
public interface IProjectTypeInspector
{
    Task<ProjectTypeReport> InspectAsync(string path,CancellationToken token);
}
