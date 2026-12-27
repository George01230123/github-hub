using GitHubHub.Application.Projects;
using GitHubHub.Application.Installations;
using GitHubHub.Application.Downloads;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GitHubHub.Application;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.ViewModels;
using GitHubHub.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Serilog;
namespace GitHubHub.App;

public partial class App : System.Windows.Application
{
    private ServiceProvider? services;
    private bool closing;
    private bool canClose;
    private bool handlingDispatcherError;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var config = new ConfigurationBuilder().SetBasePath(AppContext.BaseDirectory).AddJsonFile("appsettings.json", optional: false).Build();
            var registry = new ServiceCollection().AddApplication().AddInfrastructure(new GitHubApiOptions
            {
                ApiVersion = config["GitHub:ApiVersion"] ?? "2026-03-10",
                MaxConcurrency = int.TryParse(config["GitHub:MaxConcurrency"], out var concurrency) ? concurrency : 3,
                TimeoutSeconds = int.TryParse(config["GitHub:TimeoutSeconds"], out var timeout) ? timeout : 30,
                CacheSeconds = int.TryParse(config["GitHub:CacheSeconds"], out var cache) ? cache : 60,
                MaxRetries = int.TryParse(config["GitHub:MaxRetries"], out var retries) ? retries : 2,
                SearchSpacingMilliseconds = int.TryParse(config["GitHub:SearchSpacingMilliseconds"], out var spacing) ? spacing : 6500
            });
            registry.AddSingleton<GitHubHub.Application.Collections.ICollectionDesktop,CollectionDesktopService>();
            registry.AddSingleton<GitHubHub.Application.Environments.IEnvironmentDesktop,EnvironmentDesktopService>();
            registry.AddSingleton<IConfiguration>(config);
            registry.AddSingleton<IProjectConfirmation,ProjectConfirmationService>();
            registry.AddSingleton<IProjectLauncher,ProjectDesktopLauncher>();
            registry.AddSingleton<IDownloadLocationService, DownloadLocationService>();
            registry.AddSingleton<IInstallationConfirmation,InstallationConfirmationService>();
            registry.AddSingleton<IUiDispatcher, WpfUiDispatcher>();
            registry.AddSingleton<GitHubHub.Application.Catalog.IExternalLinkService, ExternalLinkService>();
            registry.AddSingleton<IErrorReporter, ErrorReporter>(); registry.AddSingleton<MainWindow>();
            services = registry.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
            var paths = services.GetRequiredService<IAppPaths>(); Directory.CreateDirectory(paths.LogDirectory);
            Log.Logger = new LoggerConfiguration().MinimumLevel.Information().WriteTo.File(System.IO.Path.Combine(paths.LogDirectory, "hub-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14).CreateLogger();
            DispatcherUnhandledException += OnDispatcherError; AppDomain.CurrentDomain.UnhandledException += OnDomainError; TaskScheduler.UnobservedTaskException += OnTaskError;
            var window = services.GetRequiredService<MainWindow>(); MainWindow = window; window.Closing += OnWindowClosing; window.Show();
            await services.GetRequiredService<ShellViewModel>().InitializeCommand.ExecuteAsync(null);
            if(services.GetRequiredService<ShellViewModel>().Downloads.IsReady)services.GetRequiredService<IUpdateScheduler>().Start();
            if(services.GetRequiredService<ShellViewModel>().IsReady)services.GetRequiredService<GitHubHub.Application.Collections.SubscriptionScheduler>().Start();
            Log.Information("GitHub Hub started");
        }
        catch (Exception ex) { Log.Fatal(ex, "Startup failed"); MessageBox.Show("启动失败：" + ex.Message, "GitHub Hub"); Shutdown(1); }
    }
    private async void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (canClose || services is null) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        try
        {
            MainWindow.IsEnabled=false;
            await Task.WhenAll(services.GetRequiredService<GitHubHub.Application.Collections.SubscriptionScheduler>().StopAsync(),
                services.GetRequiredService<CollectionCenterViewModel>().StopAsync(),services.GetRequiredService<EnvironmentViewModel>().StopAsync(),services.GetRequiredService<LocalLibraryViewModel>().StopTypeInspectionAsync());
            await services.GetRequiredService<IUpdateScheduler>().StopAsync();
            await services.GetRequiredService<IProjectUpdates>().WaitForIdleAsync();
            await services.GetRequiredService<IProjectLibrary>().WaitForIdleAsync();
            services.GetRequiredService<ShellViewModel>().Status = "正在暂停下载并保存队列…";
            await services.GetRequiredService<IDownloadQueue>().StopAsync();
            services.GetRequiredService<ShellViewModel>().Status = "正在等待已授权的安装/解压结束；请在安装器界面完成或取消。";
            await services.GetRequiredService<IInstallationManager>().WaitForIdleAsync();
        }
        catch (Exception ex) { Log.Error(ex, "关闭下载队列"); }
        finally { canClose = true; MainWindow.Close(); }
    }
    private void OnDispatcherError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (handlingDispatcherError) return;
        handlingDispatcherError = true;
        canClose = true;
        services?.GetRequiredService<IErrorReporter>().Report(e.Exception, "UI 未处理异常");
        MainWindow?.Hide();
        MessageBox.Show("发生异常，请查看日志。应用将退出；未完成下载可在重启后恢复。", "GitHub Hub");
        Shutdown(1);
    }
    private void OnDomainError(object sender, UnhandledExceptionEventArgs e) => Log.Fatal(e.ExceptionObject as Exception, "Unhandled domain exception");
    private void OnTaskError(object? sender, UnobservedTaskExceptionEventArgs e) { Log.Error(e.Exception, "Unobserved task exception"); e.SetObserved(); }
    protected override void OnExit(ExitEventArgs e) { services?.Dispose(); Log.CloseAndFlush(); base.OnExit(e); }
}
public sealed class ErrorReporter : IErrorReporter { public void Report(Exception exception, string context) => Log.Error(exception, "{Context}", context); }

