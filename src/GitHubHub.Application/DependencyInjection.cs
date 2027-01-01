using GitHubHub.Application.Projects;
using GitHubHub.Application.Installations;
using GitHubHub.Application.Downloads;
using GitHubHub.Application.Navigation;
using GitHubHub.Application.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace GitHubHub.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services) =>
        services.AddSingleton<INavigationService, NavigationService>()
            .AddSingleton<GitHubHub.Application.Collections.CollectionManager>()
            .AddSingleton<GitHubHub.Application.Collections.SubscriptionChecker>()
            .AddSingleton<GitHubHub.Application.Collections.SubscriptionScheduler>()
            .AddSingleton<CollectionCenterViewModel>()
            .AddSingleton<GitHubHub.Application.Environments.EnvironmentManager>()
            .AddSingleton<EnvironmentViewModel>()
            .AddSingleton<ProjectSelection>()
            .AddSingleton<IProjectLibrary,ProjectLibrary>()
            .AddSingleton<IProjectUpdates,ProjectUpdates>()
            .AddSingleton<IUpdateScheduler,UpdateScheduler>()
            .AddSingleton<UpdateCenterViewModel>()
            .AddSingleton<IInstallationManager,InstallationManager>()
            .AddSingleton<InstallationViewModel>()
            .AddSingleton<LocalLibraryViewModel>()
            .AddSingleton<DiscoveryViewModel>()
            .AddSingleton<StoreViewModel>()
            .AddSingleton<RepositoryExplorerViewModel>()
            .AddSingleton<RepositoryBrowserViewModel>()
            .AddSingleton<ApiSettingsViewModel>()
            .AddSingleton(new DownloadQueueOptions())
            .AddSingleton<IDownloadQueue, DownloadQueueService>()
            .AddSingleton<DownloadQueueViewModel>()
            .AddSingleton<ShellViewModel>();
}
