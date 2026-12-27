using System.Diagnostics;
using System.Text;
using GitHubHub.Application.Installations;
using GitHubHub.Core.Entities;
namespace GitHubHub.Infrastructure.Installations;
public sealed class PackageInspector(SafeZipExtractor archives,IWindowsPackageTrust trust,IMsiMetadataReader msi) : IPackageInspector
{
    public Task<PackageInspection> InspectAsync(string path,CancellationToken token)=>Task.Run<PackageInspection>(async()=>
    {
        InstallFileSafety.RejectLinks(path);
        var file=new FileInfo(path);
        if(!file.Exists||file.Length==0||file.Length>2L*1024*1024*1024)throw new IOException("文件不存在、为空或超过 2 GiB 检查上限。");
        var hash=await InstallFileSafety.HashAsync(path,token);
        var extension=Path.GetExtension(path).ToLowerInvariant();
        var name=Path.GetFileNameWithoutExtension(path);
        if(extension==".zip")
        {
            var info=await archives.InspectAsync(path,token);
            return new(info.PortableCandidate?PackageKind.PortableZip:PackageKind.ZipArchive,hash,name,"","未验证","归档无可验证的整体发布者签名；SHA256 仅标识本地文件。",false,null,info.Entries,info.Bytes,
                info.PortableCandidate?"发现 PE 可执行文件：便携候选，不保证无需安装或安全；仅解压，不运行。":"普通 ZIP 归档；只解压，不当作已安装软件。");
        }
        if(extension==".msi")
        {
            var metadata=msi.Read(path);
            if(metadata is not null)
            {
                var signature=trust.Inspect(path);
                return new(PackageKind.Msi,hash,metadata.Name,metadata.Version,signature.Valid?signature.Publisher:metadata.Manufacturer,
                    signature.Description,signature.Valid,metadata.ProductCode,0,0,"Windows Installer 只读解析通过；MSI 可包含任意自定义操作，仍需用户明确确认。厂商属性不是身份认证。");
            }
        }
        if(extension==".exe")
        {
            await using var stream=File.OpenRead(path);
            var buffer=new byte[(int)Math.Min(file.Length,32*1024*1024)];
            await stream.ReadExactlyAsync(buffer,token);
            if(InstallFileSafety.IsPe(buffer))
            {
                var signature=trust.Inspect(path);
                var version=FileVersionInfo.GetVersionInfo(path);
                var peOffset=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(60,4));
                var sections=System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(peOffset+6,2));
                var optional=System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(peOffset+20,2));
                long overlay=peOffset+24+optional+(long)sections*40;
                if(sections is >0 and <97 && overlay<=buffer.Length)
                {
                    for(var i=0;i<sections;i++)
                    {
                        var section=peOffset+24+optional+i*40;
                        var size=System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(section+16,4));
                        var offset=System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(section+20,4));
                        overlay=Math.Max(overlay,(long)offset+size);
                    }
                    if(overlay<buffer.Length)
                    {
                        var data=Encoding.Latin1.GetString(buffer,(int)overlay,buffer.Length-(int)overlay);
                        var kind=data.Contains("Inno Setup Setup Data (",StringComparison.Ordinal)?PackageKind.InnoSetup
                            :data.Contains("\u00ef\u00be\u00ad\u00deNullsoftInst",StringComparison.Ordinal)?PackageKind.Nsis:PackageKind.Unknown;
                        return new(kind,hash,string.IsNullOrWhiteSpace(version.ProductName)?name:version.ProductName,version.ProductVersion??"",
                            signature.Publisher,signature.Description,signature.Valid,null,0,0,
                            kind==PackageKind.Unknown?"有效 PE，但未识别为受支持安装器，禁止执行。":"识别到安装器格式标记；仍须签名验证及明确确认，不承诺安全。");
                    }
                }
                return new(PackageKind.Unknown,hash,name,version.ProductVersion??"",signature.Publisher,signature.Description,signature.Valid,null,0,0,"PE 不含受支持安装器结构，禁止执行。");
            }
        }
        return new(PackageKind.Unknown,hash,name,"","未知","未验证",false,null,0,0,"未识别为 MSI、受支持签名 EXE 或 ZIP；不会执行、不会自动关联系统打开。");
    },token);
}
