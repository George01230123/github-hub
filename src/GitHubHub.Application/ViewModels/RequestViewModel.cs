using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GitHubHub.Application.Abstractions;
using GitHubHub.Application.Catalog;

namespace GitHubHub.Application.ViewModels;

/// <summary>One active request per page. Late responses never overwrite a newer request.</summary>
public abstract partial class RequestViewModel(IErrorReporter errors) : ObservableObject, IDisposable
{
    protected IErrorReporter ErrorReporter => errors;
    private CancellationTokenSource? active;
    private long version;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool isBusy;
    [ObservableProperty] private string message = "";
    protected sealed record Request(long Version, CancellationTokenSource Source)
    {
        public CancellationToken Token => Source.Token;
    }
    protected Request BeginRequest(CancellationToken cancellationToken)
    {
        active?.Cancel();
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        active = source;
        var request = new Request(++version, source);
        IsBusy = true;
        return request;
    }
    protected bool IsCurrent(Request request) => request.Version == version;
    protected void EndRequest(Request request)
    {
        if (IsCurrent(request)) { active = null; IsBusy = false; }
        request.Source.Dispose();
    }
    partial void OnIsBusyChanged(bool value) => OnRequestStateChanged();
    protected virtual void OnRequestStateChanged() { }
    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel() { active?.Cancel(); OnCancellationRequested(); }
    protected virtual void OnCancellationRequested() { }
    protected void ReportFailure(Exception exception, string context)
    {
        errors.Report(exception, context);
        Message = exception switch
        {
            GitHubApiException api => api.Message,
            OperationCanceledException or TimeoutException => "请求超时，请重试。",
            HttpRequestException => "无法连接 GitHub，请检查网络或代理设置后重试。",
            _ => "加载失败，请重试；详细信息已写入日志。"
        };
    }
    public void Dispose()
    {
        // The outstanding request owns disposal of its CancellationTokenSource.
        ++version;
        active?.Cancel();
        active = null;
        GC.SuppressFinalize(this);
    }
}
