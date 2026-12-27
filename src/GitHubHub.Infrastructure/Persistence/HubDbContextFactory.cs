using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
namespace GitHubHub.Infrastructure.Persistence;

public sealed class HubDbContextFactory : IDesignTimeDbContextFactory<HubDbContext>
{
    public HubDbContext CreateDbContext(string[] args)
    {
        var file = Environment.GetEnvironmentVariable("GITHUBHUB_DATABASE") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GitHubHub", "hub.db");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        return new(new DbContextOptionsBuilder<HubDbContext>().UseSqlite($"Data Source={file}").Options);
    }
}