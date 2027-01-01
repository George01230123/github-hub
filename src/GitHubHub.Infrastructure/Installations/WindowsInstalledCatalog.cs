using GitHubHub.Application.Catalog;
using Microsoft.Win32;

namespace GitHubHub.Infrastructure.Installations;

public sealed class WindowsInstalledCatalog : IInstalledCatalog
{
    public static string Normalize(string display)
    {
        var name=System.Text.RegularExpressions.Regex.Replace(display.Trim(),
            @"(?:\s+(?:\((?:x64|x86|64-bit|32-bit|ARM64|User|Machine|Preview|en-US|zh-CN)\)|(?:x64|x86|ARM64|64-bit|32-bit)|(?:version\s+)?v?\d+(?:\.\d+){1,4}))+$",
            "",System.Text.RegularExpressions.RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100));
        return name.ToLowerInvariant() switch
        {
            "microsoft powertoys"=>"PowerToys","mozilla firefox"=>"Firefox",
            "obs studio"=>"OBS Studio","vlc media player"=>"VLC",
            "calibre 64bit"=>"calibre","dbeaver community"=>"DBeaver",
            "githubdesktop"=>"GitHub Desktop","telegram desktop"=>"Telegram Desktop",
            "brave browser"=>"Brave","onlyoffice desktop editors"=>"ONLYOFFICE",
            _=>name
        };
    }

    public Task<IReadOnlyDictionary<string,string>> ReadAsync(CancellationToken token) =>
        Task.Run<IReadOnlyDictionary<string,string>>(() =>
        {
            var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            if(!OperatingSystem.IsWindows())return result;
            foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
            foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
            {
                using var root=RegistryKey.OpenBaseKey(hive,view);
                using var list=root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if(list is null)continue;
                foreach(var key in list.GetSubKeyNames())
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using var entry=list.OpenSubKey(key);
                        if(entry?.GetValue("DisplayName") is not string display || entry.GetValue("SystemComponent") is 1)continue;
                        var name=Normalize(display);
                        var version=entry.GetValue("DisplayVersion") as string ?? "未知";
                        if(!result.TryAdd(name,version) && result[name]!=version)result[name]="多版本";
                    }
                    catch(UnauthorizedAccessException) { }
                    catch(System.Security.SecurityException) { }
                }
            }
            return result;
        },token);
}
