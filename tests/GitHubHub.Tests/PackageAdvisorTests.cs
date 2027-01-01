using System.Runtime.InteropServices;
using GitHubHub.Application.Catalog;
using GitHubHub.Application.ViewModels;
using GitHubHub.Core.Distribution;
using Xunit;

namespace GitHubHub.Tests;

public sealed class PackageAdvisorTests
{
    private static readonly DeviceProfile Windows = new(DevicePlatform.Windows, Architecture.X64);
    private static readonly DeviceProfile Android = new(DevicePlatform.Android, Architecture.Arm64);

    // Names from George01230123/github-hub v0.10.0, v0.10.1 and QiduReader-Android v0.4.2.
    [Theory]
    [InlineData("GitHubHub-0.10.1-win-x64.exe", PackageType.Exe, Compatibility.Match, Compatibility.Incompatible)]
    [InlineData("GitHubHub-0.10.0-win-x64.msi", PackageType.Msi, Compatibility.Match, Compatibility.Incompatible)]
    [InlineData("GitHubHub-0.10.0-Portable-win-x64.zip", PackageType.Portable, Compatibility.Match, Compatibility.Incompatible)]
    [InlineData("GitHubHub-0.10.0-Source.zip", PackageType.Source, Compatibility.NotApplicable, Compatibility.NotApplicable)]
    [InlineData("GitHubHub-0.10.0-Setup.zip", PackageType.Archive, Compatibility.Unknown, Compatibility.Unknown)]
    [InlineData("QiduReader-Full-0.4.2.apk", PackageType.Apk, Compatibility.Incompatible, Compatibility.Unknown)]
    [InlineData("QiduReader-Lite-0.3.6.apk", PackageType.Apk, Compatibility.Incompatible, Compatibility.Unknown)]
    [InlineData("QiduReader-Full-0.4.2.apk.sha256", PackageType.Metadata, Compatibility.NotApplicable, Compatibility.NotApplicable)]
    public void RealReleaseNames(string name, PackageType type, Compatibility windows, Compatibility android)
    {
        Assert.Equal(type, PackageAdvisor.Assess(name, Windows).Type);
        Assert.Equal(windows, PackageAdvisor.Assess(name, Windows).Compatibility);
        Assert.Equal(android, PackageAdvisor.Assess(name, Android).Compatibility);
    }

    [Theory]
    [InlineData("app-arm64-v8a.apk", Compatibility.Match)]
    [InlineData("app-universal.apk", Compatibility.Match)]
    [InlineData("app-armeabi-v7a.apk", Compatibility.Incompatible)]
    [InlineData("app-x86_64.apk", Compatibility.Incompatible)]
    [InlineData("app-debug-arm64.apk", Compatibility.Unknown)]
    [InlineData("app-x64-arm64.apk", Compatibility.Unknown)]
    [InlineData("app-win-arm64.apk", Compatibility.Unknown)]
    public void AndroidAbi(string file, Compatibility expected) =>
        Assert.Equal(expected, PackageAdvisor.Assess(file, Android).Compatibility);

    [Theory]
    [InlineData("app.AMD64.MSI", Compatibility.Match)]
    [InlineData("app-x86_64.exe", Compatibility.Match)]
    [InlineData("app-aarch64.exe", Compatibility.Incompatible)]
    [InlineData("app-win-x64.zip", Compatibility.Unknown)]
    [InlineData("app-windows-x64-debug.exe", Compatibility.Unknown)]
    [InlineData("app-win-x64.exe.txt", Compatibility.Unknown)]
    [InlineData("app-linux-x64.exe", Compatibility.Unknown)]
    [InlineData("app-x86.exe", Compatibility.Incompatible)]
    [InlineData("setup.exe", Compatibility.Unknown)]
    public void ConservativeWindowsMatching(string file, Compatibility expected) =>
        Assert.Equal(expected, PackageAdvisor.Assess(file, Windows).Compatibility);

    [Fact]
    public void LatestPublishedMatchingStableWinsRegardlessOfListOrder()
    {
        var day = DateTimeOffset.UnixEpoch;
        ReleaseCandidate[] candidates = [
            new(1, day, false, false, [(1, "old-x64.exe")]),
            new(2, day.AddDays(4), true, false, [(2, "preview-x64.exe")]),
            new(3, day.AddDays(3), false, true, [(3, "draft-x64.exe")]),
            new(4, day.AddDays(2), false, false, [(4, "arm64.apk")]),
            new(5, day.AddDays(1), false, false, [(5, "setup.exe"), (6, "app-x64.exe")]),
            new(6, null, false, false, [(7, "unknown-x64.exe")])];
        Assert.Equal((5L, 6L), ReleaseAdvisor.Recommend(candidates, Windows));
        Assert.Equal((4L, 4L), ReleaseAdvisor.Recommend(candidates, Android));
        Assert.Null(ReleaseAdvisor.Recommend(candidates, new(DevicePlatform.Windows, Architecture.Arm64)));
    }

    [Fact]
    public void RecommendedReleaseDoesNotSelectOrQueueAssets()
    {
        var cpu = DeviceProfile.Current.Cpu.ToString();
        ReleaseInfo release = new(7, "Hub", "v1", "", false, false, DateTimeOffset.UtcNow, "",
            [new(1, $"app-{cpu}.exe", 10, "", 0), new(2, "unknown", 10, "", 0)]);
        var vm = Assert.Single(ReleaseSelectionViewModel.CreatePage([release]));
        Assert.True(vm.HasRecommendation);
        Assert.Contains("推荐", vm.Recommendation!.Guidance);
        Assert.Contains("待核实", vm.Assets[1].Guidance);
        Assert.All(vm.Assets, a => Assert.False(a.IsSelected));
        Assert.False(Assert.Single(ReleaseSelectionViewModel.CreatePage([release with { IsPrerelease = true }])).HasRecommendation);
    }
}
