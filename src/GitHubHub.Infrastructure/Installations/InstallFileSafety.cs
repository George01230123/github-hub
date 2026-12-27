using System.Security.Cryptography;
namespace GitHubHub.Infrastructure.Installations;
public static class InstallFileSafety
{
    public static void RejectLinks(string path)
    {
        var current=Path.GetFullPath(path);
        while(!string.IsNullOrEmpty(current))
        {
            if((File.Exists(current)||Directory.Exists(current)) && (File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("路径包含链接或重解析点，已拒绝操作。");
            current=Path.GetDirectoryName(current)!;
        }
    }
    public static async Task<string> HashAsync(string path,CancellationToken token)
    {
        RejectLinks(path);
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream,token));
    }
    public static bool IsPe(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length<64 || bytes[0]!='M'||bytes[1]!='Z')return false;
        var offset=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(60,4));
        return offset>=64 && offset<=bytes.Length-24 && bytes.Slice(offset,4).SequenceEqual("PE\0\0"u8);
    }
    public static string SafeEntry(string name)
    {
        name=name.Replace('\\','/');
        if(string.IsNullOrWhiteSpace(name)||name.StartsWith('/')||name.Contains(':')||name.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
            throw new InvalidDataException("归档包含绝对路径、ADS 或控制字符。");
        var parts=name.TrimEnd('/').Split('/');
        foreach(var part in parts)
        {
            var stem=part.Split('.')[0].ToUpperInvariant();
            if(part.Length==0||part is "." or ".."||part.EndsWith(' ')||part.EndsWith('.')||part.IndexOfAny(Path.GetInvalidFileNameChars())>=0
                ||stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or "CLOCK$"||stem.Length==4&&(stem.StartsWith("COM",StringComparison.Ordinal)||stem.StartsWith("LPT",StringComparison.Ordinal))&&stem[3] is >= '0' and <= '9' or '\u00b9' or '\u00b2' or '\u00b3')
                throw new InvalidDataException("归档包含路径穿越或无效 Windows 名称。");
        }
        if(name.Length>220)throw new InvalidDataException("归档路径过长。");
        return string.Join(Path.DirectorySeparatorChar,parts);
    }
}
