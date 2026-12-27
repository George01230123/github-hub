using System.Collections;
using System.Windows;
using System.Windows.Media;
using GitHubHub.Application.Downloads;
namespace GitHubHub.App.Controls;
public sealed class SpeedChart : FrameworkElement
{
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(nameof(Samples), typeof(IEnumerable), typeof(SpeedChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public IEnumerable? Samples { get => (IEnumerable?)GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(17, 29, 43)), null, new Rect(RenderSize));
        var points = Samples?.Cast<SpeedSample>().ToArray() ?? [];
        if (points.Length < 2) return;
        var max = Math.Max(1, points.Max(x => x.BytesPerSecond));
        var duration = Math.Max(.001, (points[^1].At - points[0].At).TotalSeconds);
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            for (var i = 0; i < points.Length; i++)
            {
                var point = new Point((points[i].At - points[0].At).TotalSeconds / duration * ActualWidth, (1 - points[i].BytesPerSecond / max) * (ActualHeight - 8) + 4);
                if (i == 0) context.BeginFigure(point, false, false); else context.LineTo(point, true, false);
            }
        }
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(96, 217, 189)), 1.5), geometry);
    }
}
