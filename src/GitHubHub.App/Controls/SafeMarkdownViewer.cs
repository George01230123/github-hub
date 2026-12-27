using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using GitHubHub.Application.Catalog;

namespace GitHubHub.App.Controls;

public sealed class SafeMarkdownViewer : FlowDocumentScrollViewer
{
    public static readonly DependencyProperty BlocksProperty = DependencyProperty.Register(nameof(Blocks), typeof(IReadOnlyList<MarkdownBlock>), typeof(SafeMarkdownViewer), new PropertyMetadata(null, Changed));
    public static readonly DependencyProperty LinkCommandProperty = DependencyProperty.Register(nameof(LinkCommand), typeof(ICommand), typeof(SafeMarkdownViewer));
    public IReadOnlyList<MarkdownBlock>? Blocks { get => (IReadOnlyList<MarkdownBlock>?)GetValue(BlocksProperty); set => SetValue(BlocksProperty, value); }
    public ICommand? LinkCommand { get => (ICommand?)GetValue(LinkCommandProperty); set => SetValue(LinkCommandProperty, value); }
    public SafeMarkdownViewer() { IsToolBarVisible = false; VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Background = Brushes.Transparent; }
    private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs args) => ((SafeMarkdownViewer)target).Render();
    private void Render()
    {
        var document = new FlowDocument { Foreground = new SolidColorBrush(Color.FromRgb(231, 237, 245)), Background = Brushes.Transparent, FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"), FontSize = 14, PagePadding = new Thickness(12) };
        foreach (var block in Blocks ?? [])
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 12) };
            if (block.Kind == "heading") { paragraph.FontSize = Math.Max(17, 29 - block.Level * 2); paragraph.FontWeight = FontWeights.SemiBold; }
            if (block.Kind == "code") { paragraph.Background = new SolidColorBrush(Color.FromRgb(27, 40, 59)); paragraph.Padding = new Thickness(10); }
            foreach (var span in block.Spans)
            {
                var run = new Run(span.Text);
                if (span.Bold) run.FontWeight = FontWeights.Bold;
                if (span.Italic) run.FontStyle = FontStyles.Italic;
                if (span.Code) run.FontFamily = new FontFamily("Consolas");
                if (span.Link is { } url)
                {
                    var hyperlink = new Hyperlink(run) { Foreground = new SolidColorBrush(Color.FromRgb(96, 217, 189)), ToolTip = url };
                    hyperlink.Click += (_, _) => { if (LinkCommand?.CanExecute(url) == true) LinkCommand.Execute(url); };
                    paragraph.Inlines.Add(hyperlink);
                }
                else paragraph.Inlines.Add(run);
            }
            document.Blocks.Add(paragraph);
        }
        Document = document;
    }
}
