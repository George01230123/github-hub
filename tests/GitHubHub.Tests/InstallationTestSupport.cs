using GitHubHub.Application.Installations;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Installations;
namespace GitHubHub.Tests;
internal sealed class TestInstallConfirmation(bool approve):IInstallationConfirmation
{
    public int Calls;public Action? DuringReview {get;set;}
    public Task<bool> ConfirmAsync(InstallationReview review){Calls++;DuringReview?.Invoke();return Task.FromResult(approve);}
}
internal sealed class NeverExecuteInstaller:IInstallerExecutor
{
    public int Calls;public InstallerResult Result=new(0,false,null,"仅测试进程边界，不代表真实安装。");
    public Task<InstallerResult> ExecuteAsync(string package,PackageInspection inspection,string logPath){Calls++;return Task.FromResult(Result);}
}
internal sealed class TestInstallLocations:IDownloadLocationService {public Task OpenAsync(string path)=>Task.CompletedTask;}
internal sealed class TestPackageTrust(bool valid):IWindowsPackageTrust {public PackageTrust Inspect(string path)=>new(valid,"测试签名适配器",valid?"测试：签名有效":"测试：签名无效");}
internal sealed class TestMsiReader:IMsiMetadataReader
{
    public MsiMetadata? Metadata {get;set;}
    public MsiMetadata? Read(string path)=>Metadata;
    public (bool Installed,string? Location) Installed(string productCode)=>(false,null);
}
internal static class InstallationFixtures
{
    public static PackageInspector Inspector(bool trust=false)=>new(new(new()),new TestPackageTrust(trust),new TestMsiReader());
    public static async Task<long> CompletedReleaseAsync(DownloadFixture f,string path,DownloadKind kind=DownloadKind.ReleaseAsset)
    {
        var task=new DownloadTask{FileName=Path.GetFileName(path),TargetPath=path,Kind=kind,SourceKey=kind.ToString(),SourceUrl="https://github.com/test/repo/releases/download/v1/"+Path.GetFileName(path),
            Status=DownloadStatus.Completed,Sha256=await InstallFileSafety.HashAsync(path,default),CreatedAtUtc=DateTime.UtcNow};
        await f.Store.AddAsync([task],default);return task.Id;
    }
    public static byte[] Pe(string overlay="")
    {
        var bytes=new byte[512+System.Text.Encoding.Latin1.GetByteCount(overlay)];
        bytes[0]=(byte)'M';bytes[1]=(byte)'Z';System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(60,4),64);
        "PE\0\0"u8.CopyTo(bytes.AsSpan(64));bytes[70]=1; // One section with raw data ending at offset 512.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(64+24+16,4),256);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(64+24+20,4),256);
        System.Text.Encoding.Latin1.GetBytes(overlay).CopyTo(bytes,512);return bytes;
    }
    public static async Task<string> ZipAsync(string directory,params (string Name,byte[] Bytes)[] entries)
    {
        var path=Path.Combine(directory,Guid.NewGuid().ToString("N")+".zip");
        using var zip=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Create);
        foreach(var (name,bytes) in entries){var entry=zip.CreateEntry(name,System.IO.Compression.CompressionLevel.NoCompression);await using var stream=entry.Open();await stream.WriteAsync(bytes);}
        return path;
    }
}
