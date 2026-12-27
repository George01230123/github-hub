using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using GitHubHub.Application.Installations;
namespace GitHubHub.Infrastructure.Installations;
public sealed record ArchivePolicy(int MaxEntries=10000,long MaxExpandedBytes=2L*1024*1024*1024,int MaxRatio=1000);
public sealed class SafeZipExtractor(ArchivePolicy policy) : IArchiveExtractor
{
    public sealed record ArchiveInfo(int Entries,long Bytes,bool PortableCandidate);
    public Task<ArchiveInfo> InspectAsync(string path,CancellationToken token)=>Task.Run(async()=>
    {
        InstallFileSafety.RejectLinks(path);
        ValidateEnvelope(path);
        using var archive=ZipFile.OpenRead(path);
        var entries=Validate(archive);
        var portable=false;
        foreach(var (entry,_) in entries.Where(x=>!x.Entry.FullName.EndsWith('/')))
        {
            token.ThrowIfCancellationRequested();
            if(!entry.FullName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))continue;
            await using var input=entry.Open();
            var bytes=new byte[(int)Math.Min(entry.Length,65536)];
            var count=0;while(count<bytes.Length){var n=await input.ReadAsync(bytes.AsMemory(count),token);if(n==0)break;count+=n;}
            if(InstallFileSafety.IsPe(bytes.AsSpan(0,count)))portable=true;
        }
        return new ArchiveInfo(entries.Count,entries.Sum(x=>x.Entry.Length),portable);
    },token);
    private void ValidateEnvelope(string source)
    {
        using var stream=File.OpenRead(source);
        if(stream.Length<22||stream.Length>2L*1024*1024*1024)throw new InvalidDataException("ZIP 文件大小不在支持范围。");
        var tail=new byte[(int)Math.Min(stream.Length,65557)];
        stream.Position=stream.Length-tail.Length;stream.ReadExactly(tail);
        var end=-1;
        for(var i=tail.Length-22;i>=0;i--)
            if(System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i,4))==0x06054b50
                &&System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(i+20,2))==tail.Length-i-22){end=i;break;}
        if(end<0)throw new InvalidDataException("ZIP 结束记录缺失。");
        ushort U16(int offset)=>System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(end+offset,2));
        uint U32(int offset)=>System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(end+offset,4));
        var entries=U16(10);var size=U32(12);var offset=U32(16);
        if(U16(4)!=0||U16(6)!=0||U16(8)!=entries||entries==0||entries>policy.MaxEntries||size>32*1024*1024
            ||(long)offset+size>stream.Length-tail.Length+end)
            throw new InvalidDataException("不支持多卷/超限 ZIP 或无效中央目录。");
        stream.Position=offset;var stop=(long)offset+size;var count=0;var header=new byte[46];
        while(stream.Position<stop)
        {
            if(stop-stream.Position<46||++count>policy.MaxEntries)throw new InvalidDataException("ZIP 中央目录文件数超限。");
            stream.ReadExactly(header);
            if(System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header)!=0x02014b50)throw new InvalidDataException("ZIP 中央目录结构无效。");
            var flags=System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(8,2));
            if((flags&1)!=0)throw new InvalidDataException("不支持加密 ZIP；不会索取或绕过密码。");
            var variable=System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28,2))+
                System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(30,2))+
                System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(32,2));
            if(stream.Position+variable>stop)throw new InvalidDataException("ZIP 中央目录长度无效。");
            stream.Position+=variable;
        }
        if(count!=entries)throw new InvalidDataException("ZIP 声明的文件数量与中央目录不符。");
    }
    private List<(ZipArchiveEntry Entry,string Relative)> Validate(ZipArchive archive)
    {
        if(archive.Entries.Count==0||archive.Entries.Count>policy.MaxEntries)throw new InvalidDataException("归档为空或文件数量超过安全上限。");
        long total=0;var seen=new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        var result=new List<(ZipArchiveEntry Entry,string Relative)>();
        foreach(var entry in archive.Entries)
        {
            var relative=InstallFileSafety.SafeEntry(entry.FullName);
            var directory=entry.FullName.EndsWith('/')||entry.FullName.EndsWith('\\');
            var unixType=(entry.ExternalAttributes>>16)&0xf000;
            if(unixType is not (0 or 0x8000 or 0x4000) || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("归档包含链接、设备或特殊文件。");
            if(directory&&entry.Length!=0)throw new InvalidDataException("目录条目包含数据。");
            if(!seen.TryAdd(relative,directory))throw new InvalidDataException("归档含大小写冲突或重复路径。");
            total=checked(total+entry.Length);
            if(total>policy.MaxExpandedBytes||entry.Length>policy.MaxExpandedBytes
                ||entry.Length>0&&(entry.CompressedLength==0||entry.Length/(double)entry.CompressedLength>policy.MaxRatio))
                throw new InvalidDataException("归档展开大小或压缩比超过安全上限。");
            result.Add((entry,relative));
        }
        foreach(var (_,relative) in result)
        {
            var parent=Path.GetDirectoryName(relative);
            while(!string.IsNullOrEmpty(parent))
            {
                if(seen.TryGetValue(parent,out var directory)&&!directory)throw new InvalidDataException("归档中文件与目录路径冲突。");
                parent=Path.GetDirectoryName(parent);
            }
        }
        return result;
    }
    public Task<ExtractionResult> ExtractAsync(string source,string target,string expectedHash,CancellationToken token)=>Task.Run(async()=>
    {
        if(!Path.IsPathFullyQualified(target))throw new ArgumentException("解压目标必须为绝对路径。");
        target=Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        if(Path.GetPathRoot(target)==target||File.Exists(target)||Directory.Exists(target))throw new IOException("目标必须是尚不存在的新目录，不覆盖已有文件。");
        InstallFileSafety.RejectLinks(target);
        var parent=Path.GetDirectoryName(target)!;
        if(!Directory.Exists(parent))throw new DirectoryNotFoundException("请先选择已存在的目标父目录。");
        if(!expectedHash.Equals(await InstallFileSafety.HashAsync(source,token),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("归档摘要已变化。");
        ValidateEnvelope(source);
        using var archive=ZipFile.OpenRead(source);
        var entries=Validate(archive);
        var required=entries.Sum(x=>x.Entry.Length);
        var driveRoot=Path.GetPathRoot(target)!;
        if(!driveRoot.StartsWith(@"\\",StringComparison.Ordinal)&&new DriveInfo(driveRoot).AvailableFreeSpace<required)
            throw new IOException("解压所需磁盘空间不足。");
        var stage=Path.Combine(parent,".githubhub-extract-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        var files=0;long written=0;
        using var manifest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            foreach(var (entry,relative) in entries.OrderBy(x=>x.Relative,StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                var destination=Path.GetFullPath(Path.Combine(stage,relative));
                if(!destination.StartsWith(stage+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("路径超出解压目录。");
                InstallFileSafety.RejectLinks(destination);
                if(entry.FullName.EndsWith('/')||entry.FullName.EndsWith('\\')){Directory.CreateDirectory(destination);continue;}
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                await using(var input=entry.Open())
                await using(var output=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous))
                {
                    var buffer=new byte[65536];long length=0;int read;var crc=new ZipCrc32();
                    while((read=await input.ReadAsync(buffer,token))>0)
                    {
                        length+=read;written+=read;crc.Append(buffer.AsSpan(0,read));
                        if(length>entry.Length||written>policy.MaxExpandedBytes)throw new InvalidDataException("展开数据超过声明大小。");
                        await output.WriteAsync(buffer.AsMemory(0,read),token);
                    }
                    if(crc.Value!=entry.Crc32)throw new InvalidDataException("归档条目 CRC32 校验失败。");
                    if(length!=entry.Length)throw new InvalidDataException("归档条目长度不匹配。");
                    await output.FlushAsync(token);
                }
                // Windows attachment manager/SmartScreen provenance is retained for extracted files too.
                await File.WriteAllTextAsync(destination+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n",token);
                var digest=await InstallFileSafety.HashAsync(destination,token);
                manifest.AppendData(Encoding.UTF8.GetBytes(relative.Replace('\\','/')+"\0"+digest+"\n"));files++;
            }
            token.ThrowIfCancellationRequested();InstallFileSafety.RejectLinks(target);
            Directory.Move(stage,target);
            return new ExtractionResult(target,Convert.ToHexString(manifest.GetHashAndReset()),files,written);
        }
        finally
        {
            if(Directory.Exists(stage))
            {
                // Only this operation's generated staging sibling can be removed.
                if(Path.GetDirectoryName(Path.GetFullPath(stage))!=parent||!Path.GetFileName(stage).StartsWith(".githubhub-extract-",StringComparison.Ordinal))throw new IOException("临时目录归属检查失败。");
                RejectTreeLinks(stage);Directory.Delete(stage,true);
            }
        }
    },token);
    private static void RejectTreeLinks(string directory)
    {
        InstallFileSafety.RejectLinks(directory);
        foreach(var child in Directory.EnumerateDirectories(directory)){InstallFileSafety.RejectLinks(child);RejectTreeLinks(child);}
    }
}
