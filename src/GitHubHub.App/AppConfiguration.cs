using Microsoft.Extensions.Configuration;
namespace GitHubHub.App;

public static class AppConfiguration
{
    public static IConfigurationRoot Load(string? baseDirectory=null)
    {
        using var defaults=typeof(AppConfiguration).Assembly.GetManifestResourceStream("GitHubHub.App.appsettings.json")
            ??throw new InvalidOperationException("缺少内置默认配置资源。");
        return new ConfigurationBuilder().AddJsonStream(defaults)
            .SetBasePath(baseDirectory??AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json",optional:true,reloadOnChange:false).Build();
    }
}
