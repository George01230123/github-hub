using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace GitHubHub.Core.Distribution;

public enum DevicePlatform { Unknown, Windows, Android, Other }
public enum PackageType { Unknown, Exe, Msi, Apk, Portable, Archive, Source, Metadata }
public enum Compatibility { Unknown, Match, Incompatible, NotApplicable }

public readonly record struct DeviceProfile(DevicePlatform Platform, Architecture Cpu)
{
    public static DeviceProfile Current => new(OperatingSystem.IsAndroid() ? DevicePlatform.Android :
        OperatingSystem.IsWindows() ? DevicePlatform.Windows : DevicePlatform.Other, RuntimeInformation.OSArchitecture);
}

public sealed record PackageAssessment(PackageType Type, DevicePlatform Platform, Architecture? Cpu,
    Compatibility Compatibility, string Reason, bool Universal = false);

public static class PackageAdvisor
{
    public static PackageAssessment Assess(string name, DeviceProfile device)
    {
        var file = name.ToLowerInvariant();
        var tokens = Regex.Split(file.Replace("x86_64", "x64").Replace("x86-64", "x64")
            .Replace("arm64-v8a", "arm64").Replace("armeabi-v7a", "arm"), "[^a-z0-9]+").ToHashSet();
        bool Has(params string[] values) => values.Any(tokens.Contains);
        var ext = Path.GetExtension(file);
        var type = ext switch
        {
            ".exe" => PackageType.Exe,
            ".msi" => PackageType.Msi,
            ".apk" => PackageType.Apk,
            ".sha256" or ".sha512" or ".sha1" or ".sig" or ".asc" or ".md5" => PackageType.Metadata,
            ".zip" or ".7z" or ".rar" or ".tar" or ".gz" or ".xz" or ".bz2" or ".zst" =>
                Has("source", "sources", "src", "sourcecode") ? PackageType.Source :
                Has("portable", "standalone") ? PackageType.Portable : PackageType.Archive,
            _ => PackageType.Unknown
        };
        var platforms = new List<DevicePlatform>();
        if (type is PackageType.Exe or PackageType.Msi || Has("windows","win","win32","win64","winx64","winx86","winarm64","msvc","mingw"))
            platforms.Add(DevicePlatform.Windows);
        if (type == PackageType.Apk || Has("android")) platforms.Add(DevicePlatform.Android);
        if (Has("linux","darwin","osx","mac","macos","ios","freebsd")) platforms.Add(DevicePlatform.Other);
        var platform = platforms.Count == 1 ? platforms[0] : DevicePlatform.Unknown;
        var cpus = new List<Architecture>();
        if (Has("x64","amd64","win64","winx64","x8664")) cpus.Add(Architecture.X64);
        if (Has("x86","i386","i686","winx86")) cpus.Add(Architecture.X86);
        if (Has("arm64","aarch64","winarm64")) cpus.Add(Architecture.Arm64);
        if (Has("arm","armv7","armv7a","armhf")) cpus.Add(Architecture.Arm);
        Architecture? cpu = cpus.Count == 1 ? cpus[0] : null;
        var universal = type == PackageType.Apk && Has("universal");
        PackageAssessment Result(Compatibility status, string reason) => new(type, platform, cpu, status, reason, universal);

        if (type == PackageType.Apk && device.Platform == DevicePlatform.Android)
        {
            var reason = ApkRules.Assess(file, device.Cpu.ToString());
            return Result(ApkRules.Matches(reason) ? Compatibility.Match :
                reason == "与本机原生架构不匹配" ? Compatibility.Incompatible : Compatibility.Unknown, reason);
        }
        if (type is PackageType.Metadata or PackageType.Source)
            return Result(Compatibility.NotApplicable, "不能直接安装");
        if (platforms.Count > 1 || cpus.Count > 1 || universal && cpu.HasValue)
            return Result(Compatibility.Unknown, "平台或架构标记冲突");
        if (type == PackageType.Unknown) return Result(Compatibility.Unknown, "无法识别资源类型");
        if (platform == DevicePlatform.Unknown) return Result(Compatibility.Unknown, "未标明系统");
        if (platform != device.Platform || platform == DevicePlatform.Other)
            return Result(Compatibility.Incompatible, "不适用于当前系统");
        if (type == PackageType.Archive || platform == DevicePlatform.Android && type != PackageType.Apk)
            return Result(Compatibility.Unknown, "需核对压缩包内容");
        if (Has("debug","unsigned","nightly","preview","alpha","beta","rc","symbols","pdb","test","dev","delta","patch"))
            return Result(Compatibility.Unknown, "调试、预览或辅助包，请核对用途");
        if (!universal && cpu is null) return Result(Compatibility.Unknown, "未标明架构");
        if (!universal && cpu != device.Cpu)
            return Result(Compatibility.Incompatible, "与本机原生架构不匹配");
        return Result(Compatibility.Match, universal ? "文件名标注通用 APK" : "文件名与本机系统和架构匹配");
    }
}
public sealed record ReleaseCandidate(long Id, DateTimeOffset? PublishedAt, bool IsPrerelease, bool IsDraft,
    IReadOnlyList<(long Id, string Name)> Assets);

public static class ReleaseAdvisor
{
    public static (long ReleaseId, long AssetId)? Recommend(IEnumerable<ReleaseCandidate> releases, DeviceProfile device)
    {
        foreach (var release in releases.Where(r => !r.IsDraft && !r.IsPrerelease && r.PublishedAt.HasValue)
                     .OrderByDescending(r => r.PublishedAt))
        {
            foreach (var asset in release.Assets)
                if (PackageAdvisor.Assess(asset.Name, device).Compatibility == Compatibility.Match)
                    return (release.Id, asset.Id);
        }
        return null;
    }
}
