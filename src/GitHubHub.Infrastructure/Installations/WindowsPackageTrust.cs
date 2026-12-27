using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
namespace GitHubHub.Infrastructure.Installations;
public sealed record PackageTrust(bool Valid,string Publisher,string Description);
public interface IWindowsPackageTrust { PackageTrust Inspect(string path); }
public sealed class WindowsPackageTrust : IWindowsPackageTrust
{
    public PackageTrust Inspect(string path)
    {
        var file=new TrustFile{Size=(uint)Marshal.SizeOf<TrustFile>(),Path=path};
        var pointer=Marshal.AllocHGlobal(Marshal.SizeOf<TrustFile>());
        try
        {
            Marshal.StructureToPtr(file,pointer,false);
            var data=new TrustData{Size=(uint)Marshal.SizeOf<TrustData>(),UiChoice=2,RevocationChecks=1,UnionChoice=1,File=pointer,StateAction=1,ProviderFlags=0x1000|0x80};
            var action=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            try
            {
                var status=WinVerifyTrust(new IntPtr(-1),ref action,ref data);
                if(status!=0)return new(false,"未知或未验证",$"Windows 签名验证未通过（0x{unchecked((uint)status):X8}，含缓存不足/吊销状态未知）；不代表文件安全。");
                var provider=WTHelperProvDataFromStateData(data.StateData);
                var signerPointer=WTHelperGetProvSignerFromChain(provider,0,false,0);
                if(signerPointer==IntPtr.Zero)return new(false,"未知","无法解析签名者，不启用 EXE 执行。");
                var signer=Marshal.PtrToStructure<Signer>(signerPointer);
                if(signer.Count==0||signer.Chain==IntPtr.Zero)return new(false,"未知","签名者证书链为空。");
                var certificatePointer=Marshal.ReadIntPtr(signer.Chain,IntPtr.Size==8?8:4);
                var context=Marshal.PtrToStructure<CertificateContext>(certificatePointer);
                if(context.Length is 0 or >1048576)return new(false,"未知","证书大小无效。");
                var encoded=new byte[context.Length];Marshal.Copy(context.Encoded,encoded,0,encoded.Length);
                using var certificate=X509CertificateLoader.LoadCertificate(encoded);
                return new(true,certificate.GetNameInfo(X509NameType.SimpleName,false),"Windows Authenticode 验证通过（仅使用本机缓存的证书/吊销信息）；不代表软件无恶意行为。");
            }
            finally{data.StateAction=2;WinVerifyTrust(new IntPtr(-1),ref action,ref data);}
        }
        catch(System.Security.Cryptography.CryptographicException){return new(false,"未知","无法读取签名证书。");}
        finally{Marshal.DestroyStructure<TrustFile>(pointer);Marshal.FreeHGlobal(pointer);}
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] private struct TrustFile {public uint Size;[MarshalAs(UnmanagedType.LPWStr)]public string Path;public IntPtr File,KnownSubject;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] private struct TrustData
    {
        public uint Size;public IntPtr PolicyCallback,SipClient;public uint UiChoice,RevocationChecks,UnionChoice;public IntPtr File;public uint StateAction;public IntPtr StateData;public IntPtr UrlReference;public uint ProviderFlags,UiContext;public IntPtr SignatureSettings;
    }
    [StructLayout(LayoutKind.Sequential)]private struct Signer {public uint Size,TimeLow,TimeHigh,Count;public IntPtr Chain;}
    [StructLayout(LayoutKind.Sequential)]private struct CertificateContext {public uint Encoding;public IntPtr Encoded;public uint Length;public IntPtr Info,Store;}
    [DllImport("wintrust.dll",ExactSpelling=true)]private static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
    [DllImport("wintrust.dll",ExactSpelling=true)]private static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr provider,uint signer,[MarshalAs(UnmanagedType.Bool)]bool counter,uint counterSigner);
    [DllImport("wintrust.dll",ExactSpelling=true,SetLastError=true)]private static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref TrustData data);
}
public sealed record MsiMetadata(string Name,string Version,string Manufacturer,string ProductCode);
public interface IMsiMetadataReader { MsiMetadata? Read(string path); (bool Installed,string? Location) Installed(string productCode); }
public sealed class MsiMetadataReader : IMsiMetadataReader
{
    public MsiMetadata? Read(string path)
    {
        if(MsiOpenDatabase(path,IntPtr.Zero,out var db)!=0)return null;
        try
        {
            string Property(string property)
            {
                if(MsiDatabaseOpenView(db,"SELECT `Value` FROM `Property` WHERE `Property`='"+property+"'",out var view)!=0)return "";
                try
                {
                    if(MsiViewExecute(view,0)!=0||MsiViewFetch(view,out var row)!=0)return "";
                    try{var length=4096u;var text=new StringBuilder(4097);return MsiRecordGetString(row,1,text,ref length)==0?text.ToString():"";}
                    finally{MsiCloseHandle(row);}
                }
                finally{MsiCloseHandle(view);}
            }
            var name=Property("ProductName");var version=Property("ProductVersion");var code=Property("ProductCode");
            return name.Length>0&&version.Length>0&&Guid.TryParse(code,out _)?new(name,version,Property("Manufacturer"),code):null;
        }
        finally{MsiCloseHandle(db);}
    }
    public (bool Installed,string? Location) Installed(string productCode)
    {
        if(MsiQueryProductState(productCode)!=5)return(false,null);
        var length=32767u;var text=new StringBuilder(32768);
        var location=MsiGetProductInfo(productCode,"InstallLocation",text,ref length)==0?text.ToString():null;
        return(true,location is not null&&Directory.Exists(location)?Path.GetFullPath(location):null);
    }
    [DllImport("msi.dll",EntryPoint="MsiOpenDatabaseW",CharSet=CharSet.Unicode)]private static extern uint MsiOpenDatabase(string path,IntPtr mode,out uint db);
    [DllImport("msi.dll",EntryPoint="MsiDatabaseOpenViewW",CharSet=CharSet.Unicode)]private static extern uint MsiDatabaseOpenView(uint db,string query,out uint view);
    [DllImport("msi.dll")]private static extern uint MsiViewExecute(uint view,uint record);
    [DllImport("msi.dll")]private static extern uint MsiViewFetch(uint view,out uint record);
    [DllImport("msi.dll",EntryPoint="MsiRecordGetStringW",CharSet=CharSet.Unicode)]private static extern uint MsiRecordGetString(uint record,uint field,StringBuilder text,ref uint length);
    [DllImport("msi.dll")]private static extern uint MsiCloseHandle(uint handle);
    [DllImport("msi.dll",EntryPoint="MsiQueryProductStateW",CharSet=CharSet.Unicode)]private static extern int MsiQueryProductState(string product);
    [DllImport("msi.dll",EntryPoint="MsiGetProductInfoW",CharSet=CharSet.Unicode)]private static extern uint MsiGetProductInfo(string product,string property,StringBuilder value,ref uint length);
}
