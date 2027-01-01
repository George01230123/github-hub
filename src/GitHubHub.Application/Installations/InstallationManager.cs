using GitHubHub.Application.Abstractions;
using GitHubHub.Core.Entities;
namespace GitHubHub.Application.Installations;
public sealed class InstallationManager(IInstallationStore store, IPackageInspector inspector, IArchiveExtractor extractor,
    IInstallerExecutor executor, IInstallationConfirmation confirmation, IInstallationWorkspace workspace, IErrorReporter errors) : IInstallationManager
{
    private readonly SemaphoreSlim operation = new(1,1);
    private bool initialized;
    public string DefaultDirectory => workspace.DefaultDirectory;
    public async Task InitializeAsync(CancellationToken token = default) { await operation.WaitAsync(token); try { if(initialized)return; await workspace.PrepareAsync(token); await store.RecoverAsync(token); initialized=true; } finally { operation.Release(); } }
    public Task<IReadOnlyList<InstallCandidate>> CandidatesAsync(CancellationToken token = default) => store.CandidatesAsync(token);
    public Task<InstallationSnapshot> LoadAsync(CancellationToken token = default) => store.LoadAsync(token);
    private async Task<InstallCandidate> CandidateAsync(long id, CancellationToken token) =>
        (await store.CandidatesAsync(token)).SingleOrDefault(x => x.TaskId == id)
        ?? throw new InvalidOperationException("只能选择已经完成的真实 Release 资源下载。");
    public async Task<PackageInspection> InspectAsync(long id, CancellationToken token)
    {
        var source = await CandidateAsync(id,token);
        var package = await inspector.InspectAsync(source.Path,token);
        if (source.DownloadSha256 is { } hash && !hash.Equals(package.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("文件已不同于下载完成时的 SHA256；不能继续安装。");
        return package;
    }
    public async Task<Installation?> InstallAsync(long id, PackageInspection reviewedPackage, string target, CancellationToken token, Action<string>? stage = null)
    {
        if (!await operation.WaitAsync(0,token)) throw new InvalidOperationException("已有安装或解压正在进行。");
        Installation? record = null;
        try
        {
            var source = await CandidateAsync(id,token);
            stage?.Invoke("重新检查文件和摘要");
            var actual = await InspectAsync(id,token);
            if (actual != reviewedPackage) throw new InvalidDataException("包信息已变化，请重新识别并审阅。");
            if (!actual.CanExtract && !actual.CanExecute) throw new InvalidOperationException("未知或不受信文件不能执行。");
            target = actual.CanExtract ? Path.GetFullPath(target) : "";
            stage?.Invoke("等待本次操作授权");
            if (!await confirmation.ConfirmAsync(new(source,actual,target))) return null;
            token.ThrowIfCancellationRequested();
            stage?.Invoke("准备临时副本并复核完整性");
            await using var staged = await workspace.StageAsync(source.Path,actual.Sha256,token);
            var stagedPackage = await inspector.InspectAsync(staged.Path,token);
            if (stagedPackage != actual) throw new InvalidDataException("确认后文件或签名发生变化，操作已阻止。");
            var parts = new Uri(source.SourceUrl).AbsolutePath.Split('/',StringSplitOptions.RemoveEmptyEntries);
            record = new Installation
            {
                DownloadTaskId=id, Name=actual.Name, Version=actual.Version.Length>0?actual.Version:parts.Length>=6?Uri.UnescapeDataString(parts[4]):"", RepositoryFullName=string.Join("/",parts.Take(2)),
                SourceUrl=source.SourceUrl, PackagePath=source.Path, Sha256=actual.Sha256, Kind=actual.Kind,
                Publisher=actual.Publisher, Signature=actual.Signature, ProductCode=actual.ProductCode,
                TargetPath=actual.CanExtract ? target : null, Status=InstallationStatus.Running, StartedAtUtc=DateTime.UtcNow,
                LogPath=actual.CanExecute ? workspace.NewLogPath() : null, Detail="用户已明确确认；正在处理。"
            };
            await store.StartAsync(record,token); // Durable intent before any external side effect.
            var link = false;
            if (actual.CanExtract)
            {
                stage?.Invoke("正在解压并检查目标路径");
            var result = await extractor.ExtractAsync(staged.Path,target,actual.Sha256,token);
                record.TargetPath=result.TargetPath; record.ManifestSha256=result.ManifestSha256;
                record.Status=InstallationStatus.Extracted;
                record.Detail=$"已安全解压 {result.Files} 个文件、{result.Bytes:N0} 字节；未执行任何文件。" +
                    (actual.Kind==PackageKind.PortableZip ? "已登记为便携候选，未验证软件兼容性或安全性。" : "普通归档，未冒充便携软件。");
                link = actual.Kind == PackageKind.PortableZip;
            }
            else
            {
                // After launch cancellation/closing must not kill a potentially transactional installer.
                stage?.Invoke("已请求启动安装器，等待系统返回结果");
            var result = await executor.ExecuteAsync(staged.Path,actual,record.LogPath!);
                record.ExitCode=result.ExitCode; record.TargetPath=result.InstallLocation;
                record.Status=result.ExitCode is 0 or 3010 ? result.SystemVerified
                    ? result.ExitCode==3010 ? InstallationStatus.RebootRequired : InstallationStatus.VerifiedInstalled
                    : InstallationStatus.InstallerFinished
                    : result.ExitCode==1602 ? InstallationStatus.Cancelled : InstallationStatus.Failed;
                record.Detail=result.Detail;
                link=result.SystemVerified && result.ExitCode is 0 or 3010 && result.InstallLocation is not null;
            }
            record.FinishedAtUtc=DateTime.UtcNow;
            stage?.Invoke("正在保存安装记录");
            await store.SaveAsync(record,link,CancellationToken.None);
            return record;
        }
        catch (Exception ex)
        {
            if (record is not null)
            {
                record.Status=ex is OperationCanceledException ? InstallationStatus.Cancelled : InstallationStatus.Failed;
                record.Detail=ex is OperationCanceledException ? "已取消；若解压已提交但记录保存失败，请检查目标目录，不会自动重新执行。" : ex.Message;
                record.FinishedAtUtc=DateTime.UtcNow;
                try { await store.SaveAsync(record,false,CancellationToken.None); } catch(Exception saveError) { errors.Report(saveError,"保存安装失败记录"); }
            }
            if (ex is not OperationCanceledException) errors.Report(ex,"安装管理");
            throw;
        }
        finally { operation.Release(); }
    }
    public async Task RegisterInstalledDirectoryAsync(long id,string directory,CancellationToken token)
    {
        await operation.WaitAsync(token);
        try
        {
            var row=(await store.LoadAsync(token)).History.SingleOrDefault(x=>x.Id==id) ?? throw new InvalidOperationException("安装记录不存在。");
            var systemVerified=row.Status is InstallationStatus.VerifiedInstalled or InstallationStatus.RebootRequired;
            if((row.Status!=InstallationStatus.InstallerFinished && !(systemVerified && row.TargetPath is null)) || row.ExitCode is not (0 or 3010))
                throw new InvalidOperationException("只允许为成功退出但未获系统验证的安装器登记用户确认的目录。");
            await workspace.ValidateDirectoryAsync(directory,token);
            row.TargetPath=Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
            if(!systemVerified)row.Status=InstallationStatus.UserRegistered;
            row.Detail=systemVerified ? "Windows Installer 产品状态已验证；此具体目录由用户明确确认，不是系统自动发现的目录。" : "用户明确确认了该本地目录；不是系统验证的安装成功结果。";
            await store.SaveAsync(row,true,token);
        }
        finally { operation.Release(); }
    }
    public async Task WaitForIdleAsync() { await operation.WaitAsync(); operation.Release(); }
}
