using System.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Downloads;
namespace GitHubHub.Application.ViewModels;

public sealed partial class ApiSettingsViewModel : ObservableObject, IDisposable
{
    private readonly ISecureTokenStore tokens;
    private readonly IApiCacheControl cache;
    private readonly IApiSessionState state;
    private readonly IUiDispatcher dispatcher;
    private readonly IErrorReporter errors;
    public string ApiVersion { get; }
    [ObservableProperty] private SecureString tokenInput = new();
    [ObservableProperty] private string message = "未登录也可使用所有公开仓库功能。";
    [ObservableProperty] private string credentialStatus = "正在检查 Windows 凭据…";
    [ObservableProperty] private string statusText = "GitHub API：尚未请求";
    [ObservableProperty] private bool isBusy;
    public ApiSettingsViewModel(ISecureTokenStore tokens, IApiCacheControl cache, IApiSessionState state, GitHubApiOptions options, IUiDispatcher dispatcher, IErrorReporter errors)
    {
        this.tokens = tokens; this.cache = cache; this.state = state; this.dispatcher = dispatcher; this.errors = errors;
        ApiVersion = options.ApiVersion;
        state.Changed += OnState;
        Apply(state.Snapshot);
    }
    partial void OnTokenInputChanged(SecureString? oldValue, SecureString newValue) { if (!ReferenceEquals(oldValue, newValue)) oldValue?.Dispose(); }
    public async Task InitializeAsync()
    {
        try { var token = await tokens.ReadAsync(); CredentialStatus = token.Secret is null ? "匿名模式 · 未保存 Token" : "Token 已保存在 Windows 凭据管理器（不显示内容）"; }
        catch (Exception ex) { errors.Report(ex, "检查 GitHub 凭据"); CredentialStatus = "无法访问 Windows 凭据，请检查当前用户环境。"; }
    }
    [RelayCommand]
    private async Task SaveTokenAsync()
    {
        IsBusy = true;
        try
        {
            using var copy = TokenInput.Copy(); copy.MakeReadOnly();
            await tokens.SaveAsync(copy); cache.Clear();
            TokenInput = new SecureString();
            Message = "Token 已写入 Windows 安全凭据；缓存已清理，下次请求更新额度。";
            await InitializeAsync();
        }
        catch (Exception ex) { errors.Report(ex, "保存 GitHub 凭据"); Message = ex is ArgumentException ? ex.Message : "Token 保存失败，请检查 Windows 凭据管理器。"; }
        finally { IsBusy = false; }
    }
    [RelayCommand]
    private async Task DeleteTokenAsync()
    {
        IsBusy = true;
        try
        {
            await tokens.DeleteAsync(); cache.Clear(); TokenInput.Dispose(); TokenInput = new SecureString();
            Message = "Token 已删除，下次请求使用匿名模式。"; await InitializeAsync();
        }
        catch (Exception ex) { errors.Report(ex, "删除 GitHub 凭据"); Message = "删除凭据失败，请重试。"; }
        finally { IsBusy = false; }
    }
    [RelayCommand] private void ClearCache() { cache.Clear(); Message = "API 内存缓存已清空，下次访问重新请求。"; }
    private void OnState(ApiUsageSnapshot snapshot) => dispatcher.Post(() => Apply(snapshot));
    private void Apply(ApiUsageSnapshot snapshot)
    {
        var limits = snapshot.Limits.Count == 0 ? "额度等待服务器响应" : string.Join("；", snapshot.Limits.Select(x =>
            $"{x.Resource} 剩余 {x.Remaining?.ToString() ?? "?"}/{x.Limit?.ToString() ?? "?"}，重置 {x.ResetUtc?.ToLocalTime().ToString("HH:mm:ss") ?? "未知"}"));
        StatusText = $"{limits} · 排队 {snapshot.Queued} / 请求中 {snapshot.InFlight} · {snapshot.LastSource}";
    }
    public void Dispose() { state.Changed -= OnState; TokenInput.Dispose(); GC.SuppressFinalize(this); }
}
