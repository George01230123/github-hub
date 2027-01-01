using GitHubHub.Infrastructure.Projects;
using GitHubHub.Application.Projects;
using GitHubHub.Infrastructure.Installations;
using GitHubHub.Application.Installations;
using GitHubHub.Infrastructure.GitHub;
using GitHubHub.Infrastructure.Security;
using GitHubHub.Infrastructure.Markdown;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.Downloads;
using GitHubHub.Infrastructure.Downloads;
using GitHubHub.Application.Abstractions;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
namespace GitHubHub.Infrastructure;

public sealed class AppPaths : IAppPaths
{
    public string DataDirectory { get; } = Path.GetFullPath(Environment.GetEnvironmentVariable("GITHUBHUB_DATA_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitHubHub"));
    public string DatabasePath => Path.Combine(DataDirectory, "hub.db");
    public string LogDirectory => Path.Combine(DataDirectory, "logs");
}
public sealed class DatabaseInitializer(IDbContextFactory<HubDbContext> factory, IAppPaths paths) : IDatabaseInitializer
{
    public async Task<DatabaseStatus> InitializeAsync(CancellationToken cancellationToken = default)
    {
        // SQLite may perform synchronous native I/O even through async EF APIs. Isolate startup migration from the dispatcher.
        return await Task.Run(async () =>
        {
            Directory.CreateDirectory(paths.DataDirectory);
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await db.Database.MigrateAsync(cancellationToken);
            return new DatabaseStatus(paths.DatabasePath, (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Count(), await db.Repositories.CountAsync(cancellationToken));
        }, cancellationToken);
    }
}
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, GitHubApiOptions? apiOptions = null)
    {
        services.AddSingleton<GitHubHub.Application.Collections.ICollectionStore,SqliteCollectionStore>();
        services.AddSingleton(new GitHubHub.Infrastructure.Environments.EnvironmentProbeOptions());
        services.AddSingleton<GitHubHub.Infrastructure.Environments.IVersionProcess,GitHubHub.Infrastructure.Environments.VersionProcess>();
        services.AddSingleton<GitHubHub.Application.Environments.IRuntimeInspector,GitHubHub.Infrastructure.Environments.RuntimeInspector>();
        services.AddSingleton<GitHubHub.Application.Environments.IProjectDependencyInspector,GitHubHub.Infrastructure.Environments.ProjectDependencyInspector>();
        services.AddSingleton<GitHubHub.Application.Projects.IProjectTypeInspector,GitHubHub.Infrastructure.Environments.ProjectTypeInspector>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new ProjectGitOptions());
        services.AddSingleton<IProjectGit,LocalGitService>();
        services.AddSingleton<IProjectStore,SqliteProjectStore>();
        services.AddSingleton<IProjectFileSystem,ProjectFileSystem>();
        services.AddSingleton(new ArchivePolicy());
        services.AddSingleton<SafeZipExtractor>();
        services.AddSingleton<IArchiveExtractor>(sp=>sp.GetRequiredService<SafeZipExtractor>());
        services.AddSingleton<IWindowsPackageTrust,WindowsPackageTrust>();
        services.AddSingleton<IMsiMetadataReader,MsiMetadataReader>();
        services.AddSingleton<IPackageInspector,PackageInspector>();
        services.AddSingleton<IInstallationStore,SqliteInstallationStore>();
        services.AddSingleton<IInstallationWorkspace,InstallationWorkspace>();
        services.AddSingleton<IInteractiveInstallerProcess,WindowsInteractiveInstallerProcess>();
        services.AddSingleton<IInstallerExecutor,InstallerExecutor>();
        services.AddSingleton<IAppPaths, AppPaths>();
        services.AddDbContextFactory<HubDbContext>((sp, o) => o.UseSqlite($"Data Source={sp.GetRequiredService<IAppPaths>().DatabasePath};Foreign Keys=True"));
        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();
        apiOptions ??= new GitHubApiOptions();
        if (apiOptions.MaxConcurrency is < 1 or > 8 || apiOptions.TimeoutSeconds < 1 || apiOptions.CacheSeconds < 0
            || apiOptions.MaxRetries is < 0 or > 5 || apiOptions.MaxAutomaticDelaySeconds is < 0 or > 60 || apiOptions.SearchSpacingMilliseconds < 0
            || !DateTime.TryParseExact(apiOptions.ApiVersion, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _))
            throw new ArgumentException("GitHub API 配置无效。");
        services.AddSingleton(apiOptions);
        services.AddHttpClient<IPublicReleaseReader, PublicReleaseReader>(c =>
        {
            c.Timeout = TimeSpan.FromSeconds(18);
            c.MaxResponseContentBufferSize = 4 * 1024 * 1024;
            c.DefaultRequestHeaders.UserAgent.ParseAdd("GitHubHub/0.13.1");
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddSingleton<IInstalledCatalog,WindowsInstalledCatalog>();
        services.AddSingleton<ApiSessionState>();
        services.AddSingleton<IApiSessionState>(sp => sp.GetRequiredService<ApiSessionState>());
        services.AddSingleton<ApiResponseCache>();
        services.AddSingleton<IApiCacheControl>(sp => sp.GetRequiredService<ApiResponseCache>());
        services.AddSingleton<IApiDelay, ApiDelay>();
        services.AddSingleton<ApiRequestQueue>();
        services.AddSingleton<ISecureTokenStore>(_ => new WindowsCredentialTokenStore());
        services.AddSingleton<IDiscoveryLibrary, DiscoveryLibrary>();
        services.AddSingleton<ISafeMarkdownService, SafeMarkdownService>();
        services.AddHttpClient<GitHubApiTransport>(c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddTransient<IGitHubClient>(sp => new GitHubApiClient(sp.GetRequiredService<GitHubApiTransport>()));
        services.AddSingleton<IDownloadStore, SqliteDownloadStore>();
        services.AddSingleton<IDownloadStorage, DownloadStorage>();
        services.AddSingleton<IDownloadSessionLock, DownloadSessionLock>();
        services.AddSingleton(new DownloadEngineOptions());
        services.AddSingleton<IDownloadLogReader, DownloadLogReader>();
        services.AddSingleton<IDownloadFileIo, DownloadFileIo>();
        services.AddTransient<IDownloadSourceFactory, DownloadSourceFactory>();
        services.AddSingleton<GitCloneTransfer>();
        services.AddTransient<IDownloadTransfer, DownloadTransferRouter>();
        services.AddHttpClient<HttpDownloadTransfer>(c =>
        {
            c.Timeout = Timeout.InfiniteTimeSpan; // Explicit per-header / idle-read deadlines in the streaming adapter.
            c.DefaultRequestHeaders.UserAgent.ParseAdd("GitHubHub/0.5");
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.None,
            AllowAutoRedirect = false,
            MaxAutomaticRedirections = 10
        });
        return services;
    }
}
