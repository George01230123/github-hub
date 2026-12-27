using System.IO.Compression;
using GitHubHub.Infrastructure.Installations;
using Xunit;
namespace GitHubHub.Tests;
public sealed class SafeArchiveTests
{
    [Theory]
    [InlineData("../outside.exe")]
    [InlineData("/absolute.exe")]
    [InlineData("C:/absolute.exe")]
    [InlineData("safe/../../bad.exe")]
    [InlineData(@"..\evil.exe")]
    [InlineData("file.exe:payload")]
    [InlineData("CON.txt")]
    [InlineData("COM¹.txt")]
    [InlineData("CONOUT$")]
    [InlineData("dir./file")]
    [InlineData("space /file")]
    public async Task RejectsUnsafeNamesWithoutWritingOutsideTarget(string entry)
    {
        await using var f=new DownloadFixture();var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,(entry,new byte[]{1,2,3}));
        var target=Path.Combine(f.Paths.DataDirectory,"target");var extractor=new SafeZipExtractor(new());
        await Assert.ThrowsAsync<InvalidDataException>(()=>extractor.ExtractAsync(zip,target,awaitHash(zip),default));
        Assert.False(Directory.Exists(target));Assert.Empty(Directory.GetDirectories(f.Paths.DataDirectory,".githubhub-extract-*"));
        string awaitHash(string file)=>InstallFileSafety.HashAsync(file,default).GetAwaiter().GetResult();
    }
    [Theory]
    [InlineData("A.txt","a.txt")]
    [InlineData("dir","dir/file.txt")]
    [InlineData("same","same")]
    public async Task DuplicateAndFileDirectoryConflictsAreRejected(string a,string b)
    {
        await using var f=new DownloadFixture();var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,(a,new byte[]{1}),(b,new byte[]{2}));
        await Assert.ThrowsAsync<InvalidDataException>(()=>new SafeZipExtractor(new()).InspectAsync(zip,default));
    }
    [Fact]
    public async Task SpoofedEntryCountIsRejectedBeforeZipLibraryAllocation()
    {
        await using var f=new DownloadFixture();var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("one",new byte[]{1}),("two",new byte[]{2}));
        var bytes=await File.ReadAllBytesAsync(zip);var end=bytes.Length-22;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(end+8,2),1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(end+10,2),1);
        await File.WriteAllBytesAsync(zip,bytes);
        await Assert.ThrowsAsync<InvalidDataException>(()=>new SafeZipExtractor(new()).InspectAsync(zip,default));
    }
    [Fact]
    public async Task SymlinkEntryIsRejected()
    {
        await using var f=new DownloadFixture();var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("link",new byte[]{1}));
        using(var archive=ZipFile.Open(zip,ZipArchiveMode.Update))archive.Entries[0].ExternalAttributes=unchecked((int)0xA1FF0000);
        await Assert.ThrowsAsync<InvalidDataException>(()=>new SafeZipExtractor(new()).InspectAsync(zip,default));
    }
    [Theory]
    [InlineData(1,1000)]
    [InlineData(10,2)]
    public async Task EnforcesEntryAndExpandedSizeLimits(int count,long bytes)
    {
        await using var f=new DownloadFixture();var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("a",new byte[10]),("b",new byte[10]));
        await Assert.ThrowsAsync<InvalidDataException>(()=>new SafeZipExtractor(new(count,bytes)).InspectAsync(zip,default));
    }
    [Fact]
    public async Task CompressionBombIsRejected()
    {
        await using var f=new DownloadFixture();var file=Path.Combine(f.Paths.DataDirectory,"bomb.zip");
        using(var archive=ZipFile.Open(file,ZipArchiveMode.Create)){await using var stream=archive.CreateEntry("large",CompressionLevel.SmallestSize).Open();await stream.WriteAsync(new byte[100000]);}
        await Assert.ThrowsAsync<InvalidDataException>(()=>new SafeZipExtractor(new(MaxRatio:10)).InspectAsync(file,default));
    }
    [Fact]
    public async Task CorruptCrcAndChangedHashNeverPublishDirectory()
    {
        await using var f=new DownloadFixture();var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("a.txt",new byte[]{1,2,3,4}));
        var data=await File.ReadAllBytesAsync(zip);
        var central=Array.FindIndex(Enumerable.Range(0,data.Length-3).ToArray(),i=>data[i]==0x50&&data[i+1]==0x4b&&data[i+2]==1&&data[i+3]==2);
        Assert.True(central>0);data[central+16]^=0xff;await File.WriteAllBytesAsync(zip,data);
        var target=Path.Combine(f.Paths.DataDirectory,"corrupt");var extractor=new SafeZipExtractor(new());
        await Assert.ThrowsAsync<InvalidDataException>(()=>extractor.ExtractAsync(zip,target,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)),default));
        Assert.False(Directory.Exists(target));Assert.Empty(Directory.GetDirectories(f.Paths.DataDirectory,".githubhub-extract-*"));
        await Assert.ThrowsAsync<InvalidDataException>(()=>extractor.ExtractAsync(zip,target,new string('0',64),default));
    }
    [Fact]
    public async Task ActualExtractionIsAtomicPreservesMotwAndRefusesOverwrite()
    {
        await using var f=new DownloadFixture();var bytes=InstallationFixtures.Pe();
        var zip=await InstallationFixtures.ZipAsync(f.Paths.DataDirectory,("bin/tool.exe",bytes),("README.txt",new byte[]{1,2}));
        var extractor=new SafeZipExtractor(new());var inspection=await extractor.InspectAsync(zip,default);Assert.True(inspection.PortableCandidate);
        var target=Path.Combine(f.Paths.DataDirectory,"portable");var hash=await InstallFileSafety.HashAsync(zip,default);
        var result=await extractor.ExtractAsync(zip,target,hash,default);
        Assert.Equal(2,result.Files);Assert.NotEmpty(result.ManifestSha256);
        Assert.Equal(bytes,await File.ReadAllBytesAsync(Path.Combine(target,"bin","tool.exe")));
        Assert.Contains("ZoneId=3",await File.ReadAllTextAsync(Path.Combine(target,"bin","tool.exe")+":Zone.Identifier"));
        await Assert.ThrowsAsync<IOException>(()=>extractor.ExtractAsync(zip,target,hash,default));
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>extractor.ExtractAsync(zip,Path.Combine(f.Paths.DataDirectory,"cancel"),hash,cancelled.Token));
        Assert.False(Directory.Exists(Path.Combine(f.Paths.DataDirectory,"cancel")));
    }
}
