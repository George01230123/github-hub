using System.IO;
using System.Text;
using System.Windows;
using GitHubHub.Application.Environments;
using Microsoft.Win32;
namespace GitHubHub.App;
public sealed class EnvironmentDesktopService:IEnvironmentDesktop
{
    public Task<string?> ChooseFolderAsync()
    {
        var dialog=new OpenFolderDialog{Title="选择要只读检查的本地项目目录",Multiselect=false};
        return Task.FromResult(dialog.ShowDialog()==true?dialog.FolderName:null);
    }
    public Task<bool> ReviewProbesAsync(IReadOnlyList<RuntimeCandidate> candidates)
    {
        var detail=string.Join("\n\n",candidates.Select(x=>$"{x.Name}\n{x.Executable??"未找到，不执行"}\n来源：{x.Source}"));
        var window=new Window{Title="审阅环境版本检测",Width=760,Height=650,WindowStartupLocation=WindowStartupLocation.CenterOwner,Owner=System.Windows.Application.Current.MainWindow};
        var panel=new System.Windows.Controls.DockPanel{Margin=new Thickness(20)};
        var buttons=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};
        var yes=new System.Windows.Controls.Button{Content="确认查询上述工具版本",Margin=new Thickness(0,0,12,0)};var no=new System.Windows.Controls.Button{Content="取消",IsCancel=true};
        yes.Click+=(_,_)=>window.DialogResult=true;buttons.Children.Add(yes);buttons.Children.Add(no);System.Windows.Controls.DockPanel.SetDock(buttons,System.Windows.Controls.Dock.Bottom);panel.Children.Add(buttons);
        panel.Children.Add(new System.Windows.Controls.TextBox{Text="仅执行固定版本查询：--version、.NET --list-sdks / --list-runtimes、Python -I -S --version、Java -version。不会执行项目或包管理器脚本。请确认下列本机 EXE 来源可信。每次查询最多5秒、64Ki字符输出；工作目录与项目隔离。\n\n"+detail,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto});
        window.Content=panel;return Task.FromResult(window.ShowDialog()==true);
    }
    public async Task<bool> SaveReportAsync(string json,CancellationToken token)
    {
        var dialog=new SaveFileDialog{Title="导出环境检测快照（含本地路径）",Filter="JSON (*.json)|*.json",FileName="environment-report.json",AddExtension=true,OverwritePrompt=true};
        if(dialog.ShowDialog()!=true)return false;
        var temporary=dialog.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{await File.WriteAllTextAsync(temporary,json,new UTF8Encoding(false),token);token.ThrowIfCancellationRequested();File.Move(temporary,dialog.FileName,true);return true;}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
