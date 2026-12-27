using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using GitHubHub.Application.Projects;
using GitHubHub.Infrastructure.Installations;
namespace GitHubHub.App;
public sealed class ProjectDesktopLauncher:IProjectLauncher
{
    public Task OpenAsync(string path,ProjectOpenTarget target)=>Task.Run(()=>
    {
        if(!Path.IsPathFullyQualified(path))throw new IOException("项目路径无效。");
        InstallFileSafety.RejectLinks(path);
        var directory=Directory.Exists(path)?path:File.Exists(path)?Path.GetDirectoryName(path):null;
        if(directory is null||!Directory.Exists(directory))throw new DirectoryNotFoundException("项目路径已失效，请重新定位。");
        ProcessStartInfo start;
        if(target==ProjectOpenTarget.Folder){start=new("explorer.exe"){UseShellExecute=false};start.ArgumentList.Add(directory);}
        else if(target==ProjectOpenTarget.Terminal)
        {
            var executable=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"WindowsPowerShell","v1.0","powershell.exe");
            start=new(executable){UseShellExecute=true,WorkingDirectory=directory};
            start.ArgumentList.Add("-NoLogo");start.ArgumentList.Add("-NoProfile");start.ArgumentList.Add("-NoExit");
        }
        else
        {
            var candidates=new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Microsoft VS Code","Code.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Microsoft VS Code","Code.exe")};
            var executable=candidates.FirstOrDefault(File.Exists)??throw new FileNotFoundException("未找到 VS Code 标准安装路径；不会通过任意脚本或下载程序替代。");
            start=new(executable){UseShellExecute=false,WorkingDirectory=directory};
            start.ArgumentList.Add("--new-window");start.ArgumentList.Add("--");start.ArgumentList.Add(directory);
        }
        Process.Start(start)?.Dispose();
    });
}
public sealed class ProjectConfirmationService:IProjectConfirmation
{
    public async Task<bool> ConfirmAsync(ProjectReview review)=>await System.Windows.Application.Current.Dispatcher.InvokeAsync(()=>
    {
        var window=new Window{Title=review.Action,Width=740,Height=640,Owner=System.Windows.Application.Current.MainWindow,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=System.Windows.Media.Brushes.White,Foreground=System.Windows.Media.Brushes.Black};
        var panel=new StackPanel{Margin=new Thickness(24)};
        panel.Children.Add(new TextBlock{Text=review.Action+" · "+review.Name,FontSize=21,TextWrapping=TextWrapping.Wrap,Foreground=System.Windows.Media.Brushes.Black});
        panel.Children.Add(new TextBox{Text=review.Path+"\n\n"+review.Detail,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Height=310,
            Margin=new Thickness(0,14,0,10),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=System.Windows.Media.Brushes.White,Foreground=System.Windows.Media.Brushes.Black});
        var typed=new TextBox{Foreground=System.Windows.Media.Brushes.Black,Background=System.Windows.Media.Brushes.White};
        if(review.RequireName)
        {
            panel.Children.Add(new TextBlock{Text="再次输入完整项目名："+review.Name,Foreground=System.Windows.Media.Brushes.Black,TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(typed);
        }
        var accept=new CheckBox{Content="我已核对实际路径、变更与恢复方式，明确同意本次操作",Foreground=System.Windows.Media.Brushes.Black,Margin=new Thickness(0,14,0,12)};
        panel.Children.Add(accept);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};
        var approve=new Button{Content="确认本次操作",IsEnabled=false,Margin=new Thickness(0,0,12,0)};
        var cancel=new Button{Content="取消",IsCancel=true};
        void Changed()=>approve.IsEnabled=accept.IsChecked==true&&(!review.RequireName||typed.Text==review.Name);
        accept.Checked+=(_,_)=>Changed();accept.Unchecked+=(_,_)=>Changed();typed.TextChanged+=(_,_)=>Changed();
        approve.Click+=(_,_)=>window.DialogResult=true;
        buttons.Children.Add(approve);buttons.Children.Add(cancel);panel.Children.Add(buttons);window.Content=new ScrollViewer{Content=panel};
        return window.ShowDialog()==true;
    });
}
