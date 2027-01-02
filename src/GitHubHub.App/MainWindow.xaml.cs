using System.Windows;
using GitHubHub.Application.ViewModels;
namespace GitHubHub.App;

public partial class MainWindow : Window
{
    public string AppVersion => typeof(MainWindow).Assembly.GetName().Version!.ToString(3);

    public MainWindow(ShellViewModel viewModel)
    {
        InitializeComponent(); DataContext=viewModel;
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMinutes(30)};
        timer.Tick+=async (_,_)=>{if(viewModel.Store is {} store)await store.DailyAsync();};
        Closed+=(_,_)=>timer.Stop();timer.Start();
    }
}
