using System.Text.RegularExpressions;
namespace GitHubHub.Application.Environments;

// Deliberately bounded subset, not an npm, PEP 440 or NuGet resolver.
public static class VersionRequirement
{
    private static readonly Regex Number=new(@"\A(?:v)?([0-9]{1,8})(?:\.([0-9]{1,8}))?(?:\.([0-9]{1,8}))?(?:\.([0-9]{1,8}))?\z",RegexOptions.CultureInvariant);
    public static bool TryVersion(string text,out Version version)
    {
        var m=Number.Match(text.Trim());version=new Version(0,0,0,0);if(!m.Success)return false;
        var n=Enumerable.Range(1,4).Select(i=>m.Groups[i].Success?int.Parse(m.Groups[i].Value,System.Globalization.CultureInfo.InvariantCulture):0).ToArray();version=new Version(n[0],n[1],n[2],n[3]);return true;
    }
    public static DependencyState Evaluate(string? installed,string required)
    {
        if(installed is null)return DependencyState.Missing;
        if(!TryVersion(installed,out var actual))return DependencyState.Unknown;
        required=required.Trim();if(required is "*" or "")return DependencyState.Satisfied;
        if(required.Length>200)return DependencyState.Unknown;
        var clauses=required.Replace(","," ").Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(clauses.Length==0||clauses.Length>8)return DependencyState.Unknown;
        var matched=true;
        foreach(var clause in clauses)
        {
            var m=Regex.Match(clause,@"\A(>=|<=|==|=|>|<|\^|~)?(v?[0-9]{1,8}(?:\.[0-9]{1,8}){0,3})\z");
            if(!m.Success||!TryVersion(m.Groups[2].Value,out var expected))return DependencyState.Unknown;
            var cmp=actual.CompareTo(expected);var op=m.Groups[1].Value;
            if((op is "" or "=" or "==" or "^" or "~")&&m.Groups[2].Value.Count(x=>x=='.')<2)return DependencyState.Unknown;
            matched &= op switch
            {
                ">="=>cmp>=0,">"=>cmp>0,"<="=>cmp<=0,"<"=>cmp<0,
                "^"=>cmp>=0&&actual.CompareTo(expected.Major>0?new Version(expected.Major+1,0,0,0):expected.Minor>0?new Version(0,expected.Minor+1,0,0):new Version(0,0,expected.Build+1,0))<0,
                "~"=>cmp>=0&&actual.CompareTo(m.Groups[2].Value.TrimStart('v').Contains('.')?new Version(expected.Major,expected.Minor+1,0,0):new Version(expected.Major+1,0,0,0))<0,
                _=>cmp==0
            };
        }
        return matched?DependencyState.Satisfied:DependencyState.VersionMismatch;
    }
}
