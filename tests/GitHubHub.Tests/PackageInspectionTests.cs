using System.Runtime.InteropServices;
using GitHubHub.Core.Entities;
using GitHubHub.Infrastructure.Installations;
using Xunit;
namespace GitHubHub.Tests;
public sealed class PackageInspectionTests
{
    [Theory]
    [InlineData(true,"Inno Setup Setup Data (6.4)",PackageKind.InnoSetup,true)]
    [InlineData(false,"Inno Setup Setup Data (6.4)",PackageKind.InnoSetup,false)]
    [InlineData(true,"\u00ef\u00be\u00ad\u00deNullsoftInst",PackageKind.Nsis,true)]
    [InlineData(true,"ordinary application",PackageKind.Unknown,false)]
    public async Task ExecutableNeedsBothRecognizedOverlayAndValidatedSignature(bool trust,string overlay,PackageKind kind,bool allowed)
    {
        await using var f=new DownloadFixture();var file=Path.Combine(f.Paths.DataDirectory,"test.exe");await File.WriteAllBytesAsync(file,InstallationFixtures.Pe(overlay));
        var result=await InstallationFixtures.Inspector(trust).InspectAsync(file,default);
        Assert.Equal(kind,result.Kind);Assert.Equal(allowed,result.CanExecute);
        Assert.Equal(trust,result.SignatureValid);
    }
    [Theory]
    [InlineData(".exe")]
    [InlineData(".msi")]
    [InlineData(".ps1")]
    [InlineData(".bat")]
    public async Task ExtensionAloneNeverMakesFileExecutable(string extension)
    {
        await using var f=new DownloadFixture();var file=Path.Combine(f.Paths.DataDirectory,"file"+extension);await File.WriteAllTextAsync(file,"not an installer");
        var result=await new PackageInspector(new(new()),new WindowsPackageTrust(),new MsiMetadataReader()).InspectAsync(file,default);
        Assert.Equal(PackageKind.Unknown,result.Kind);Assert.False(result.CanExecute);
    }
    [Fact]
    public async Task NativeMsiReaderUsesActualReadonlyDatabaseAndDoesNotInstall()
    {
        await using var f=new DownloadFixture();var file=Path.Combine(f.Paths.DataDirectory,"native.msi");
        Assert.Equal(0u,MsiOpenDatabase(file,new IntPtr(3),out var db));
        try
        {
            var q=(char)96;
            Execute($"CREATE TABLE {q}Property{q} ({q}Property{q} CHAR(72) NOT NULL, {q}Value{q} CHAR(0) LOCALIZABLE PRIMARY KEY {q}Property{q})");
            void Insert(string name,string value)=>Execute($"INSERT INTO {q}Property{q} ({q}Property{q},{q}Value{q}) VALUES ('{name}','{value}')");
            Insert("ProductName","GitHub Hub metadata test");Insert("ProductVersion","1.2.3");Insert("Manufacturer","Test only");Insert("ProductCode","{BD2275D1-B1AA-44E5-8C70-18CA547BE021}");
            Assert.Equal(0u,MsiDatabaseCommit(db));
            void Execute(string sql)
            {
                Assert.Equal(0u,MsiDatabaseOpenView(db,sql,out var view));
                try{Assert.Equal(0u,MsiViewExecute(view,0));}finally{MsiCloseHandle(view);}
            }
        }
        finally{MsiCloseHandle(db);}
        var before=await File.ReadAllBytesAsync(file);
        var reader=new MsiMetadataReader();var metadata=reader.Read(file);
        Assert.NotNull(metadata);Assert.Equal("1.2.3",metadata.Version);
        Assert.False(reader.Installed(metadata.ProductCode).Installed);
        var inspected=await new PackageInspector(new(new()),new WindowsPackageTrust(),reader).InspectAsync(file,default);
        Assert.Equal(PackageKind.Msi,inspected.Kind);Assert.True(inspected.CanExecute);Assert.False(inspected.SignatureValid);
        Assert.Equal(before,await File.ReadAllBytesAsync(file));Assert.False(reader.Installed(metadata.ProductCode).Installed);
    }
    [Fact]
    public void ActualWindowsSignatureInspectionDoesNotExecuteFile()
    {
        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"msiexec.exe");
        var trust=new WindowsPackageTrust().Inspect(path);
        Assert.NotEmpty(trust.Description);Assert.NotEmpty(trust.Publisher);
        if(trust.Valid)Assert.Contains("Authenticode",trust.Description);
    }
    [DllImport("msi.dll",EntryPoint="MsiOpenDatabaseW",CharSet=CharSet.Unicode)]private static extern uint MsiOpenDatabase(string path,IntPtr mode,out uint db);
    [DllImport("msi.dll",EntryPoint="MsiDatabaseOpenViewW",CharSet=CharSet.Unicode)]private static extern uint MsiDatabaseOpenView(uint db,string query,out uint view);
    [DllImport("msi.dll")]private static extern uint MsiViewExecute(uint view,uint record);
    [DllImport("msi.dll")]private static extern uint MsiDatabaseCommit(uint db);
    [DllImport("msi.dll")]private static extern uint MsiCloseHandle(uint handle);
}
