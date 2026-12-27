using System.Windows;
using GitHubHub.Application.ViewModels;
namespace GitHubHub.App;

public partial class MainWindow : Window { public MainWindow(ShellViewModel viewModel) { InitializeComponent(); DataContext = viewModel; } }
