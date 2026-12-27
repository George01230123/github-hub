using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;
using GitHubHub.Infrastructure.Downloads;
using GitHubHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace GitHubHub.Tests;
// Test assembly entry point for an owned child process. Never included in the product runtime package.
public static class AcceptanceWorker
{
    public static async Task<int> Main(string[] args)
    {
        if(args.Length!=3||args[0]!="--crash-download-worker")return 64;
        var root=Path.GetFullPath(args[1]);
        var allowed=Path.Combine(Path.GetTempPath(),"GitHubHub.Tests")+Path.DirectorySeparatorChar;
        if(!root.StartsWith(allowed,StringComparison.OrdinalIgnoreCase)||!Directory.Exists(root))return 65;
        if(!Uri.TryCreate(args[2],UriKind.Absolute,out var uri)||uri.Scheme!="http"||uri.Host!="127.0.0.1")return 66;
        var factory=new TestDbFactory(new DbContextOptionsBuilder<HubDbContext>().UseSqlite($"Data Source={Path.Combine(root,"test.db")};Foreign Keys=True").Options);
        var store=new SqliteDownloadStore(factory);var paths=new WorkerPaths(root);using var session=new DownloadSessionLock(paths);
        using var client=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false}){Timeout=Timeout.InfiniteTimeSpan};
        using var queue=new DownloadQueueService(store,new HttpDownloadTransfer(client),new DownloadStorage(paths),session,new RecordingErrors(),new());
        await queue.InitializeAsync();var id=(await store.LoadAsync(default)).Tasks.Single().Id;await queue.ResumeAsync(id);
        while(true)
        {
            var state=await queue.GetSnapshotAsync();
            if(state.Tasks.Any(x=>x.Status==GitHubHub.Core.Entities.DownloadStatus.Running&&File.Exists(DownloadArtifacts.Part(x.TargetPath))&&new FileInfo(DownloadArtifacts.Part(x.TargetPath)).Length>0))
            {await File.WriteAllTextAsync(Path.Combine(root,"worker-ready.json"),System.Text.Json.JsonSerializer.Serialize(new{pid=System.Environment.ProcessId,bytes=new FileInfo(DownloadArtifacts.Part(state.Tasks[0].TargetPath)).Length}));break;}
            if(state.Tasks.Any(x=>x.Status==GitHubHub.Core.Entities.DownloadStatus.Failed))return 67;
            await Task.Delay(25);
        }
        await Task.Delay(Timeout.Infinite);return 0;
    }
    private sealed class WorkerPaths(string directory):IAppPaths
    {
        public string DataDirectory=>directory;
        public string DatabasePath=>Path.Combine(directory,"test.db");
        public string LogDirectory=>Path.Combine(directory,"logs");
    }
}
