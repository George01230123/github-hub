using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;
using GitHubHub.Core.Entities;
using Microsoft.Win32.SafeHandles;

namespace GitHubHub.Infrastructure.Downloads;

public sealed class GitCloneTransfer(ISecureTokenStore tokens, DownloadEngineOptions options) : IDownloadTransfer
{
    private static string Executable(DownloadEngineOptions options)
    {
        if (options.GitExecutable is { } configured)
        {
            if (!Path.IsPathFullyQualified(configured) || !File.Exists(configured)) throw new FileNotFoundException("配置的 Git 可执行文件不存在。");
            return configured;
        }
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (!Path.IsPathFullyQualified(directory)) continue;
            var candidate = Path.Combine(directory.Trim('"'), "git.exe");
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        }
        throw new FileNotFoundException("未找到 Git for Windows；请安装后重试，不会自动下载或安装 Git。");
    }
    public async Task<TransferRecovery> RecoverAsync(TransferRequest request, CancellationToken token)
    {
        var receipt = await DownloadArtifacts.ReadAsync(request.TargetPath, token);
        if (receipt?.Ready == true && receipt.SourceKey == DownloadArtifacts.Key(request) && Directory.Exists(Path.Combine(request.TargetPath, ".git")))
        {
            var head = (await RunAsync(request, request.TargetPath, ["rev-parse", "--verify", "HEAD"], token)).Output.Trim();
            if (request.ExpectedCommit is not null && head != request.ExpectedCommit) return new(false, 0, Detail: "Git HEAD 与选择的提交不符。");
            await RunAsync(request, request.TargetPath, ["fsck", "--full", "--no-reflogs"], token);
            var manifest = await ManifestAsync(request.TargetPath, token);
            await ResetAsync(request, token);
            if (manifest == receipt.Sha256) return new(true, receipt.Length, manifest, receipt.Verification, "Git HEAD、对象和本地清单已重新验证。");
        }
        return new(false, 0, Detail: "Git Clone 不作 HTTP 断点拼接；恢复时重新克隆到隔离临时目录。");
    }
    public async Task ResetAsync(TransferRequest request, CancellationToken token)
    {
        var stage = DownloadArtifacts.CloneStage(request.TargetPath);
        var marker = Path.Combine(stage, ".githubhub-owned");
        if (!Directory.Exists(stage)) return;
        var full = Path.GetFullPath(stage);
        var expected = Path.GetFullPath(request.TargetPath) + ".githubhub.clone.partial";
        if (!full.Equals(expected, StringComparison.OrdinalIgnoreCase) || !File.Exists(marker) || await File.ReadAllTextAsync(marker, token) != DownloadArtifacts.Key(request))
            throw new IOException("Git 临时目录不属于当前任务，已拒绝删除。");
        await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            // The checked path is a task-owned sibling staging directory, never the final repository.
            RejectLinks(full);
            foreach (var file in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(full, true);
        }, token);
    }
    public async Task<TransferResult> DownloadAsync(TransferRequest request, Func<TransferProgress, Task> progress, CancellationToken token)
    {
        var source = new Uri(request.SourceUrl);
        if (!(source.Scheme == "https" && source.Host == "github.com" && source.UserInfo.Length == 0 && source.IsDefaultPort)
            && !(options.AllowLocalGitForTests && source.IsFile)) throw new DownloadExecutionException("Git Clone 只接受明确的 GitHub HTTPS 仓库。");
        var recovered = await RecoverAsync(request, token);
        if (recovered.Completed) return new(recovered.Bytes, recovered.Sha256, recovered.Verification);
        if (Directory.Exists(request.TargetPath) || File.Exists(request.TargetPath)) throw new IOException("Clone 目标已经存在，不会覆盖。");
        await ResetAsync(request, token);
        var stage = DownloadArtifacts.CloneStage(request.TargetPath);
        Directory.CreateDirectory(stage);
        await File.WriteAllTextAsync(Path.Combine(stage, ".githubhub-owned"), DownloadArtifacts.Key(request), token);
        var repository = Path.Combine(stage, "repo");
        var arguments = new List<string> { "clone", "--progress", "--no-local" };
        if (!string.IsNullOrWhiteSpace(request.Reference)) arguments.Add("--branch=" + request.Reference);
        if (request.CloneDepth > 0) { arguments.Add("--depth=" + request.CloneDepth); arguments.Add("--single-branch"); }
        else arguments.Add("--no-single-branch");
        arguments.Add("--"); arguments.Add(source.AbsoluteUri); arguments.Add(repository);
        using var cloneCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var clone = RunAsync(request, stage, arguments, cloneCancellation.Token);
        try
        {
        var previousBytes = 0L; var clock = Stopwatch.StartNew(); var sampled = clock.Elapsed;
        while (!clone.IsCompleted)
        {
            await Task.WhenAny(clone, Task.Delay(250, CancellationToken.None));
            var bytes = ObjectBytes(repository);
            var elapsed = Math.Max(.001, (clock.Elapsed - sampled).TotalSeconds);
            var speed = Math.Max(0, bytes - previousBytes) / elapsed;
            await progress(new(bytes, null, null, null, speed, "Git 正在运行；显示实际对象落盘字节，网络总长及 ETA 未知。", LogPath: DownloadArtifacts.GitLog(request.TargetPath)));
            previousBytes = bytes; sampled = clock.Elapsed;
        }
        await clone;
        }
        finally { if (!clone.IsCompleted) { cloneCancellation.Cancel(); try { await clone; } catch (OperationCanceledException) { } } }
        token.ThrowIfCancellationRequested();
        await progress(new(ObjectBytes(repository), null, null, null, 0, "正在执行 Git HEAD 和对象完整性检查。", DownloadStatus.Verifying, DownloadArtifacts.GitLog(request.TargetPath)));
        var actualHead = (await RunAsync(request, repository, ["rev-parse", "--verify", "HEAD"], token)).Output.Trim();
        if (request.ExpectedCommit is not null && !actualHead.Equals(request.ExpectedCommit, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Git 引用在解析和克隆之间发生变化；HEAD 不匹配，请重新选择来源添加。");
        await RunAsync(request, repository, ["fsck", "--full", "--no-reflogs"], token);
        var manifest = await ManifestAsync(repository, token);
        var length = ObjectBytes(repository);
        const string verification = "Git HEAD/对象检查通过；本地工作树清单 SHA256，未验证发布者身份";
        await DownloadArtifacts.WriteAsync(request.TargetPath, new(DownloadArtifacts.Key(request), length, manifest, null, null, false, true, verification), token);
        token.ThrowIfCancellationRequested();
        Directory.Move(repository, request.TargetPath);
        await ResetAsync(request, token);
        return new(length, manifest, verification);
    }
    private static long ObjectBytes(string repository)
    {
        var root = Path.Combine(repository, ".git", "objects");
        if (!Directory.Exists(root)) return 0;
        long bytes = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                if (Path.GetExtension(file) is ".idx" or ".rev") continue;
                try { bytes += new FileInfo(file).Length; } catch (IOException) { }
            }
        }
        catch (IOException) { }
        return bytes;
    }
    private static async Task<string> ManifestAsync(string directory, CancellationToken token)
    {
        RejectLinks(directory);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(x => !Path.GetRelativePath(directory, x).Split(Path.DirectorySeparatorChar).Contains(".git", StringComparer.OrdinalIgnoreCase)).OrderBy(x => x, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
            var digest = await DownloadArtifacts.HashAsync(file, token);
            hash.AppendData(Encoding.UTF8.GetBytes(relative + "\0" + digest + "\n"));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    private static void RejectLinks(string directory)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) throw new IOException("任务目录包含重解析点，已停止以防访问目录外的文件。");
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("任务目录包含重解析点，已停止以防访问目录外的文件。");
            if ((attributes & FileAttributes.Directory) != 0) RejectLinks(entry);
        }
    }
    private sealed record GitResult(string Output);
    private async Task<GitResult> RunAsync(TransferRequest request, string directory, IReadOnlyList<string> arguments, CancellationToken token)
    {
        var logPath = DownloadArtifacts.GitLog(request.TargetPath);
        var infrastructure = DownloadArtifacts.CloneStage(request.TargetPath);
        var marker = Path.Combine(infrastructure, ".githubhub-owned");
        if (Directory.Exists(infrastructure))
        {
            if (!File.Exists(marker) || await File.ReadAllTextAsync(marker, token) != DownloadArtifacts.Key(request)) throw new IOException("Git 临时目录归属不匹配。");
            RejectLinks(infrastructure);
        }
        else { Directory.CreateDirectory(infrastructure); await File.WriteAllTextAsync(marker, DownloadArtifacts.Key(request), token); }
        var emptyConfig = Path.Combine(infrastructure, "empty-config");
        await File.WriteAllTextAsync(emptyConfig, "", token);
        var hooks = Path.Combine(infrastructure, "empty-hooks"); Directory.CreateDirectory(hooks);
        var start = new ProcessStartInfo(Executable(options)) { WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var key in start.Environment.Keys.Where(x => x.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase) || x.StartsWith("GCM_", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(key);
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1"; start.Environment["GIT_CONFIG_GLOBAL"] = emptyConfig;
        start.Environment["GIT_TERMINAL_PROMPT"] = "0"; start.Environment["GCM_INTERACTIVE"] = "never";
        start.Environment["GIT_LFS_SKIP_SMUDGE"] = "1"; start.Environment["LC_ALL"] = "C";
        var config = new List<(string, string)> { ("core.hooksPath", hooks), ("core.fsmonitor", "false"), ("core.symlinks", "false"), ("protocol.ext.allow", "never"),
            ("protocol.file.allow", options.AllowLocalGitForTests ? "always" : "never"), ("http.followRedirects", "false"), ("submodule.recurse", "false") };
        if (new Uri(request.SourceUrl).Host == "github.com")
        {
            var credential = await tokens.ReadAsync(token);
            if (credential.Secret is { } secret)
            {
                if (secret.Any(x => !(char.IsAsciiLetterOrDigit(x) || x == '_'))) throw new DownloadExecutionException("保存的 GitHub Token 格式无效。");
                config.Add(("http.https://github.com/.extraHeader", "Authorization: Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + secret))));
            }
        }
        start.Environment["GIT_CONFIG_COUNT"] = config.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (var index = 0; index < config.Count; index++) { start.Environment["GIT_CONFIG_KEY_" + index] = config[index].Item1; start.Environment["GIT_CONFIG_VALUE_" + index] = config[index].Item2; }
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        if (!process.Start()) throw new DownloadExecutionException("无法启动 Git。");
        using var job = new KillOnCloseJob(process);
        await using var log = new StreamWriter(new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.Read, 8192, FileOptions.Asynchronous));
        await log.WriteLineAsync($"[{DateTimeOffset.UtcNow:O}] pid={process.Id} git {arguments[0]} (参数和环境中的凭据不记录)");
        var output = new StringBuilder(); var tail = new StringBuilder(); var logGate = new SemaphoreSlim(1, 1);
        async Task DrainAsync(StreamReader reader, bool stdout)
        {
            while (await reader.ReadLineAsync() is { } line)
            {
                line = Regex.Replace(line, @"(?i)(github_pat_|gh[pousr]_)[a-zA-Z0-9_]+", "[REDACTED]");
                line = Regex.Replace(line, @"(?i)Authorization:.*", "Authorization: [REDACTED]");
                await logGate.WaitAsync();
                try
                {
                    if (stdout && output.Length < 65536) output.AppendLine(line);
                    if (tail.Length > 16384) tail.Remove(0, tail.Length - 8192);
                    tail.AppendLine(line);
                    if (log.BaseStream.Length < 4 * 1024 * 1024) { await log.WriteLineAsync(line); await log.FlushAsync(); }
                }
                finally { logGate.Release(); }
            }
        }
        var drains = Task.WhenAll(DrainAsync(process.StandardOutput, true), DrainAsync(process.StandardError, false));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        try { await process.WaitForExitAsync(deadline.Token); }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch (InvalidOperationException) { }
            await process.WaitForExitAsync(CancellationToken.None);
            await drains;
            if (!token.IsCancellationRequested) throw new DownloadExecutionException("Git 进程超过 10 分钟超时限制；可手动重试。", true);
            throw;
        }
        await drains;
        if (process.ExitCode != 0)
        {
            var text = tail.ToString();
            var transient = Regex.IsMatch(text, "timed out|connection (reset|closed)|Could not resolve host|remote end hung up", RegexOptions.IgnoreCase);
            throw new DownloadExecutionException($"Git 退出码 {process.ExitCode}；请查看任务日志。", transient);
        }
        return new(output.ToString());
    }
    internal static IDisposable ProtectProcess(Process process)=>new KillOnCloseJob(process);
    private sealed class KillOnCloseJob : IDisposable
    {
        private readonly SafeFileHandle handle;
        public KillOnCloseJob(Process process)
        {
            handle = CreateJobObject(IntPtr.Zero, null);
            var info = new ExtendedLimit { Basic = new BasicLimit { Flags = 0x2000 } };
            if (handle.IsInvalid || !SetInformationJobObject(handle, 9, ref info, (uint)Marshal.SizeOf<ExtendedLimit>()) || !AssignProcessToJobObject(handle, process.Handle))
            {
                try { process.Kill(true); } catch (InvalidOperationException) { }
                throw new IOException("无法为 Git 建立退出即终止的进程作业。");
            }
        }
        public void Dispose() => handle.Dispose();
        [StructLayout(LayoutKind.Sequential)] private struct BasicLimit { public long ProcessTime, JobTime; public uint Flags; public UIntPtr MinWorking, MaxWorking; public uint ActiveLimit; public UIntPtr Affinity; public uint Priority, Scheduling; }
        [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong A, B, C, D, E, F; }
        [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimit { public BasicLimit Basic; public IoCounters Io; public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref ExtendedLimit info, uint length);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
    }
}

public sealed class DownloadTransferRouter(HttpDownloadTransfer http, GitCloneTransfer git) : IDownloadTransfer
{
    private IDownloadTransfer For(TransferRequest request) => request.Kind == DownloadKind.GitClone ? git : http;
    public Task<TransferResult> DownloadAsync(TransferRequest request, Func<TransferProgress, Task> progress, CancellationToken token) => For(request).DownloadAsync(request, progress, token);
    public Task<TransferRecovery> RecoverAsync(TransferRequest request, CancellationToken token) => For(request).RecoverAsync(request, token);
    public Task ResetAsync(TransferRequest request, CancellationToken token) => For(request).ResetAsync(request, token);
}
