namespace GitHubHub.Infrastructure.Installations;
internal sealed class ZipCrc32
{
    private static readonly uint[] Table=Enumerable.Range(0,256).Select(i=>
    {var c=(uint)i;for(var bit=0;bit<8;bit++)c=(c&1)!=0?0xedb88320u^(c>>1):c>>1;return c;}).ToArray();
    private uint state=0xffffffff;
    public void Append(ReadOnlySpan<byte> bytes){foreach(var value in bytes)state=Table[(state^value)&255]^(state>>8);}
    public uint Value=>~state;
}
