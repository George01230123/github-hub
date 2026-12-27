using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;
namespace GitHubHub.Application.Collections;

public sealed class CollectionManager(ICollectionStore store, IGitHubClient api)
{
    public const int MaxBytes = 1048576;
    public const int MaxRepositories = 200;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, WriteIndented = true, MaxDepth = 8 };
    public static string ValidateName(string name)
    {
        name = name.Trim();
        if(name.Length is < 1 or > 100 || name.Any(char.IsControl)) throw new ArgumentException("合集名称须为 1–100 个字符，不能含控制字符。");
        return name;
    }
    public static string? ValidateDescription(string? text)
    {
        if(text?.Length > 2000) throw new ArgumentException("描述最多 2000 字符。");
        return text;
    }
    public static (string Owner,string Name) ParseRepository(string value)
    {
        var parts=value.Trim().Split('/');
        if(parts.Length!=2 || parts.Any(x=>!Regex.IsMatch(x,@"\A[A-Za-z0-9_.-]{1,100}\z") || x is "." or "..")) throw new ArgumentException("请输入 owner/repository，不接受 URL 或路径。");
        return(parts[0],parts[1]);
    }
    public Task<long> SaveAsync(long? id,string name,string? description,CancellationToken token=default) => store.SaveAsync(id,ValidateName(name),ValidateDescription(description),token);
    private async Task<RepositorySummary> ResolveAsync(string fullName,CancellationToken token)
    {
        var (owner,name)=ParseRepository(fullName);
        return (await api.GetRepositoryAsync(owner,name,token)).Repository;
    }
    public async Task AddAsync(long id,string fullName,CancellationToken token=default) => await store.AddAsync(id,await ResolveAsync(fullName,token),token);
    public async Task SubscribeAsync(string fullName,bool prereleases,bool scheduled,int hours,CancellationToken token=default)
    {
        if(hours is <1 or >168)throw new ArgumentException("检查间隔须为 1–168 小时。");
        await store.SubscribeAsync(await ResolveAsync(fullName,token),prereleases,scheduled,hours,token);
    }
    public async Task<long> ImportAsync(string json,CancellationToken token=default)
    {
        if(Encoding.UTF8.GetByteCount(json)>MaxBytes)throw new ArgumentException("导入文件超过 1 MiB。");
        // Reject repeated JSON keys instead of accepting an ambiguous last value.
        using(var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=8}))
        {
            if(doc.RootElement.ValueKind!=JsonValueKind.Object || doc.RootElement.EnumerateObject().GroupBy(x=>x.Name).Any(x=>x.Count()>1))throw new ArgumentException("JSON 对象或字段无效。");
        }
        var data=JsonSerializer.Deserialize<CollectionTransfer>(json,Json)??throw new ArgumentException("导入内容为空。");
        if(data.SchemaVersion!=1 || data.Name is null || data.Repositories is null || data.Repositories.Length>MaxRepositories)throw new ArgumentException("仅支持 schemaVersion 1，最多 200 个仓库。");
        var name=ValidateName(data.Name);var description=ValidateDescription(data.Description);
        if(data.Repositories.Any(x=>x is null))throw new ArgumentException("仓库标识不能为空。");
        foreach(var repo in data.Repositories)ParseRepository(repo);
        if(data.Repositories.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=data.Repositories.Length)throw new ArgumentException("导入含重复仓库。");
        var resolved=new List<RepositorySummary>();
        foreach(var repo in data.Repositories){token.ThrowIfCancellationRequested();resolved.Add(await ResolveAsync(repo,token));}
        if(resolved.Select(x=>x.Id).Distinct().Count()!=resolved.Count)throw new ArgumentException("多个标识解析为同一 GitHub 仓库。");
        return await store.ImportAsync(name,description,resolved,token);
    }
    public async Task<string> ExportAsync(long id,CancellationToken token=default)
    {
        var collection=(await store.ListAsync("",CollectionSort.Name,token)).Single(x=>x.Id==id);
        var items=await store.ItemsAsync(id,token);
        if(items.Count>MaxRepositories)throw new InvalidOperationException("超过导出上限 200 个仓库。");
        return JsonSerializer.Serialize(new CollectionTransfer(1,collection.Name,collection.Description,items.Select(x=>x.FullName).ToArray()),Json);
    }
}
