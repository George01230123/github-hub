using System.Windows;
using GitHubHub.Application.ViewModels;
namespace GitHubHub.App;

public partial class MainWindow : Window
{
    public string AppVersion => typeof(MainWindow).Assembly.GetName().Version!.ToString(3);

    public MainWindow(ShellViewModel viewModel) { InitializeComponent(); DataContext = viewModel; }
}
