using GitHubHub.Application.Downloads;
namespace GitHubHub.App;

public sealed class WpfUiDispatcher : IUiDispatcher
{
    public void Post(Action action)
    {
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(action);
    }
}
