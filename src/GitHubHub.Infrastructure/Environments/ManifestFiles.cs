using System.Text;
using System.Text.Json;
using GitHubHub.Infrastructure.Installations;
namespace GitHubHub.Infrastructure.Environments;
internal static class ManifestFiles
{
    public static void ValidateRoot(string root)
    {
        if(!Path.IsPathFullyQualified(root)||root.StartsWith(@"\\",StringComparison.Ordinal))throw new IOException("请选择存在的本地绝对目录；不读取 UNC 网络路径。");
        EnvironmentSafePath.RejectLinks(root);
        if(!Directory.Exists(root))throw new DirectoryNotFoundException("本地项目目录不存在。");
    }
    public static async Task<string> ReadAsync(string path,CancellationToken token,int limit=1048576,bool prefixOnly=false)
    {
        EnvironmentSafePath.RejectLinks(path);
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,true);
        if(!prefixOnly&&stream.Length>limit)throw new InvalidDataException("清单文件超过大小上限。");
        var bytes=new byte[limit+1];var count=0;
        while(count<bytes.Length){var n=await stream.ReadAsync(bytes.AsMemory(count),token);if(n==0)break;count+=n;}
        if(!prefixOnly&&count>limit)throw new InvalidDataException("清单文件超过大小上限。");
        return new UTF8Encoding(false,true).GetString(bytes,0,Math.Min(count,limit)).TrimStart('﻿');
    }
    public static async Task<JsonDocument> JsonAsync(string path,CancellationToken token)
    {
        var doc=JsonDocument.Parse(await ReadAsync(path,token),new JsonDocumentOptions{MaxDepth=32});
        try{RejectDuplicateKeys(doc.RootElement);return doc;}catch{doc.Dispose();throw;}
    }
    private static void RejectDuplicateKeys(JsonElement element)
    {
        if(element.ValueKind==JsonValueKind.Object)
        {
            var names=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in element.EnumerateObject()){if(!names.Add(p.Name))throw new InvalidDataException("清单包含重复 JSON 字段。");RejectDuplicateKeys(p.Value);}
        }
        else if(element.ValueKind==JsonValueKind.Array)foreach(var e in element.EnumerateArray())RejectDuplicateKeys(e);
    }
    public static string? String(JsonElement element,string name)=>element.TryGetProperty(name,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString():null;
    public static bool SafePackage(string name,bool scoped=false)
    {
        var pattern=scoped?@"\A(?:@[A-Za-z0-9_.-]{1,100}/)?[A-Za-z0-9_][A-Za-z0-9_.-]{0,99}\z":@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,99}\z";
        return System.Text.RegularExpressions.Regex.IsMatch(name,pattern)&&name is not "." and not "..";
    }
}
