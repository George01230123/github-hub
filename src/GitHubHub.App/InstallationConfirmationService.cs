using System.Windows;
using System.Windows.Controls;
using GitHubHub.Application.Installations;
namespace GitHubHub.App;
public sealed class InstallationConfirmationService:IInstallationConfirmation
{
    public async Task<bool> ConfirmAsync(InstallationReview review)
    {
        if(!review.Package.CanExtract&&!review.Package.CanExecute)return false;
        return await System.Windows.Application.Current.Dispatcher.InvokeAsync(()=>
        {
            var window=new Window{Title="明确确认安装操作",Width=720,Height=660,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Owner=System.Windows.Application.Current.MainWindow,Background=System.Windows.Media.Brushes.White,Foreground=System.Windows.Media.Brushes.Black};
            var panel=new StackPanel{Margin=new Thickness(24)};
            panel.Children.Add(new TextBlock{Text=review.Package.ActionText,FontSize=22,Foreground=System.Windows.Media.Brushes.Black,Margin=new Thickness(0,0,0,16)});
            panel.Children.Add(new TextBox{Text=$"名称：{review.Package.Name}  版本：{review.Package.Version}\n类型：{review.Package.Kind}\n来源：{review.Candidate.SourceUrl}\n文件：{review.Candidate.Path}\nSHA256：{review.Package.Sha256}\n发布者：{review.Package.Publisher}\n签名：{review.Package.Signature}\n目标：{(review.Package.CanExtract?review.TargetPath:"由交互安装器选择，不预先声明安装目录")}\n\n{review.Package.Detail}\n\nMSI/EXE 可执行任意安装代码，可能请求系统 UAC。不会静默安装。ZIP 仅解压并保留网络来源标记，不运行其中任何程序。",
                IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Height=385,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=System.Windows.Media.Brushes.White,Foreground=System.Windows.Media.Brushes.Black});
            var accept=new CheckBox{Content="我已核对来源、发布者与操作，明确同意本次操作",Foreground=System.Windows.Media.Brushes.Black,Margin=new Thickness(0,18,0,12)};
            panel.Children.Add(accept);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal};
            var approve=new Button{Content="确认，仅执行本次操作",IsEnabled=false,Margin=new Thickness(0,0,12,0)};
            var cancel=new Button{Content="取消",IsCancel=true};
            accept.Checked+=(_,_)=>approve.IsEnabled=true;accept.Unchecked+=(_,_)=>approve.IsEnabled=false;
            approve.Click+=(_,_)=>window.DialogResult=true;
            buttons.Children.Add(approve);buttons.Children.Add(cancel);panel.Children.Add(buttons);window.Content=new ScrollViewer{Content=panel};
            return window.ShowDialog()==true;
        });
    }
}
