using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GitHubHub.Application.ViewModels;

namespace GitHubHub.App.Views;

public partial class StoreView : UserControl
{
    private readonly System.Windows.Threading.DispatcherTimer rotation=new(){Interval=TimeSpan.FromSeconds(8)};
    public StoreView()
    {
        InitializeComponent();
        rotation.Tick+=(_,_)=>{
            if(IsVisible && Window.GetWindow(this)?.IsActive==true && !Banner.IsMouseOver &&
               (!Banner.IsKeyboardFocusWithin || Keyboard.FocusedElement==RotationSwitch) && HomeScroll.VerticalOffset<100 && DataContext is StoreViewModel vm)
                vm.TickBanner();
        };
        Loaded+=(_,_)=>rotation.Start();
        Unloaded+=(_,_)=>rotation.Stop();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape && DataContext is StoreViewModel {DetailOpen:true} vm)
            { vm.BackToStoreCommand.Execute(null);e.Handled=true; }
        };
    }
    private void ResizeCards(object sender,SizeChangedEventArgs e)
    {
        if(sender is System.Windows.Controls.Primitives.UniformGrid grid)
            grid.Columns=Math.Clamp((int)(e.NewSize.Width/277),2,5);
    }
    private void OpenDetail(object sender,RoutedEventArgs e)=>DetailScroll.ScrollToHome();
    private void ResetScroll(object sender,RoutedEventArgs e)=>HomeScroll?.ScrollToHome();
    private void FocusBack(object sender,DependencyPropertyChangedEventArgs e)
    {
        if(e.NewValue is true && sender is Button back)
            Dispatcher.InvokeAsync(()=>{if(back.IsVisible)back.Focus();});
    }
    private async void ReviewBatch(object sender,RoutedEventArgs e)
    {
        if(DataContext is not StoreViewModel vm||vm.CheckUpdatesCommand.IsRunning)return;
        var choices=vm.BatchChoices();
        if(choices.Count==0)
        {
            MessageBox.Show(Window.GetWindow(this),"请先检查更新。只有唯一匹配本机且带 SHA-256 的 EXE 或 MSI 才能批量下载，其余项目请单独核对。","批量更新");
            return;
        }
        var dialog=new Window {Owner=Window.GetWindow(this),Title="选择更新包",Width=600,Height=440,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=new SolidColorBrush(Color.FromRgb(19,31,49))};
        var panel=new DockPanel {Margin=new Thickness(18)};
        var note=new TextBlock{Text="仅下载所选安装包，安装前逐项确认。未列出的更新请单独核对。",Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)};
        DockPanel.SetDock(note,Dock.Top);panel.Children.Add(note);
        var accept=new Button{Content="加入下载队列",Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,10,0,0)};
        DockPanel.SetDock(accept,Dock.Bottom);panel.Children.Add(accept);
        var stack=new StackPanel();
        var boxes=choices.Select(x=>new CheckBox{IsChecked=true,Foreground=Brushes.White,Margin=new Thickness(0,9,0,9),
            Content=new TextBlock{Text=$"{x.App.Name}   {x.App.InstalledVersion} → {x.App.AvailableVersion}\n{x.Asset.Name}",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.White},ToolTip=x.Asset.DownloadUrl}).ToArray();
        foreach(var box in boxes)stack.Children.Add(box);
        panel.Children.Add(new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.Content=panel;accept.Click+=(_,_)=>dialog.DialogResult=true;
        if(dialog.ShowDialog()==true)await vm.DownloadBatchAsync(choices.Where((_,i)=>boxes[i].IsChecked==true).Select(x=>x.Asset).ToArray());
    }
    private void ManageApps(object sender,RoutedEventArgs e)
    {
        if(DataContext is not StoreViewModel { Selected: { SystemManaged:true } item })return;
        var owner=Window.GetWindow(this);
        if(MessageBox.Show(owner,$"打开 Windows 设置后，请搜索 {item.Name}，核对发布者并在系统内确认卸载。完成后点击软件管理刷新。","管理已安装的应用",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true}); }
        catch(Exception ex){MessageBox.Show(owner,"请手动打开设置 → 应用 → 已安装的应用。"+ex.Message);}
    }
    private void ScrollTop(object sender, RoutedEventArgs e) => DetailScroll.ScrollToHome();
    private void PreviewClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not StoreViewModel { Preview: { } path } store) return;
        var image = new Image { Source = new BitmapImage(new Uri("pack://application:,,," + path)), Stretch = Stretch.Uniform };
        var dialog = new Window
        {
            Owner = Window.GetWindow(this), Title = store.Selected?.Name + " · 应用预览",
            WindowStartupLocation=WindowStartupLocation.CenterOwner, Background=Brushes.Black,
            Width=Math.Min(1100,SystemParameters.WorkArea.Width*.9),
            Height=Math.Min(780,SystemParameters.WorkArea.Height*.88), Content=image
        };
        dialog.KeyDown += (_,args) => { if(args.Key == Key.Escape) dialog.Close(); };
        dialog.ShowDialog();
    }
}
