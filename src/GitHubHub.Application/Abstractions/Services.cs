namespace GitHubHub.Application.Abstractions;

public interface IAppPaths { string DataDirectory { get; } string DatabasePath { get; } string LogDirectory { get; } }
public sealed record DatabaseStatus(string Path, int AppliedMigrations, int RepositoryCount);
public interface IDatabaseInitializer { Task<DatabaseStatus> InitializeAsync(CancellationToken cancellationToken = default); }
public interface IErrorReporter { void Report(Exception exception, string context); }
