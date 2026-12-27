namespace GitHubHub.Infrastructure.Environments;
internal static class EnvironmentSafePath
{
    // Walk from the volume downward: do not touch a child through a linked parent first.
    public static void RejectLinks(string path)
    {
        var full=Path.GetFullPath(path);
        if(!Path.IsPathFullyQualified(path)||full.StartsWith(@"\\",StringComparison.Ordinal))throw new IOException("只检查本地绝对路径。");
        var current=Path.GetPathRoot(full)!;
        foreach(var segment in full[current.Length..].Split(Path.DirectorySeparatorChar,StringSplitOptions.RemoveEmptyEntries))
        {
            current=Path.Combine(current,segment);
            try{if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)throw new IOException("拒绝读取链接或重解析路径。");}
            catch(FileNotFoundException){return;}
            catch(DirectoryNotFoundException){return;}
        }
    }
}
