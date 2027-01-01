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
