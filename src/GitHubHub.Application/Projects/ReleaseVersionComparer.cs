using System.Numerics;
using System.Text.RegularExpressions;
namespace GitHubHub.Application.Projects;
public enum ReleaseVersionOrder { Older=-1,Same=0,Newer=1,Unknown=2 }
public static class ReleaseVersionComparer
{
    private sealed record Version(BigInteger[] Numbers,string[] Pre);
    private static Version? Parse(string text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>128)return null;
        text=text.Trim();
        if(text.StartsWith('v')||text.StartsWith('V'))text=text[1..];
        var match=Regex.Match(text,@"^(0|[1-9][0-9]*)(?:\.(0|[1-9][0-9]*)){0,3}(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$",RegexOptions.CultureInvariant);
        if(!match.Success)return null;
        var main=text.Split('+')[0].Split('-',2);
        var pre=main.Length>1?main[1].Split('.'):[];
        if(pre.Any(x=>x.Length>1&&x.All(char.IsAsciiDigit)&&x[0]=='0'))return null;
        return new(main[0].Split('.').Select(BigInteger.Parse).Concat(Enumerable.Repeat(BigInteger.Zero,4)).Take(4).ToArray(),pre);
    }
    public static ReleaseVersionOrder Compare(string remote,string local)
    {
        var a=Parse(remote);var b=Parse(local);if(a is null||b is null)return ReleaseVersionOrder.Unknown;
        for(var i=0;i<4;i++){var n=a.Numbers[i].CompareTo(b.Numbers[i]);if(n!=0)return (ReleaseVersionOrder)Math.Sign(n);}
        if(a.Pre.Length==0||b.Pre.Length==0)return a.Pre.Length==b.Pre.Length?ReleaseVersionOrder.Same:a.Pre.Length==0?ReleaseVersionOrder.Newer:ReleaseVersionOrder.Older;
        for(var i=0;i<Math.Min(a.Pre.Length,b.Pre.Length);i++)
        {
            var an=BigInteger.TryParse(a.Pre[i],out var av);var bn=BigInteger.TryParse(b.Pre[i],out var bv);
            var n=an&&bn?av.CompareTo(bv):an!=bn?an?-1:1:string.CompareOrdinal(a.Pre[i],b.Pre[i]);
            if(n!=0)return (ReleaseVersionOrder)Math.Sign(n);
        }
        return (ReleaseVersionOrder)Math.Sign(a.Pre.Length.CompareTo(b.Pre.Length));
    }
}
