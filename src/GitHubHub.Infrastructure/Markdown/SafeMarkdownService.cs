using GitHubHub.Application.Catalog;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace GitHubHub.Infrastructure.Markdown;

public sealed class SafeMarkdownService : ISafeMarkdownService
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().Build();
    public Task<IReadOnlyList<MarkdownBlock>> ParseAsync(string markdown, string repositoryUrl, string reference, string readmePath, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<MarkdownBlock>>(() =>
        {
            if (markdown.Length > 512 * 1024) throw new ArgumentException("README 太大，已停止渲染。");
            MarkdownDocument document;
            try { document = Markdig.Markdown.Parse(markdown, Pipeline); }
            catch (ArgumentException)
            {
                return new List<MarkdownBlock> { new("paragraph", [new("Markdown 结构过于复杂，以下仅显示安全文本预览（最多 64K 字符），不执行 HTML。")]), new("code", [new(markdown[..Math.Min(markdown.Length, 65536)], Code: true)]) };
            }
            var blocks = new List<MarkdownBlock>();
            var directory = readmePath.Contains('/') ? readmePath[..(readmePath.LastIndexOf('/') + 1)] : "";
            var baseUri = new Uri(repositoryUrl.TrimEnd('/') + "/blob/" + Uri.EscapeDataString(reference) + "/" + directory);
            void Walk(ContainerBlock container, string prefix = "")
            {
                foreach (var block in container)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (blocks.Count >= 2000) { blocks.Add(new("paragraph", [new("README 已达到显示块数上限。")])); return; }
                    if (block is CodeBlock code)
                        blocks.Add(new("code", [new(code.Lines.ToString()[..Math.Min(code.Lines.ToString().Length, 65536)], Code: true)]));
                    else if (block is LeafBlock leaf)
                    {
                        var spans = new List<MarkdownSpan>();
                        if (prefix.Length > 0) spans.Add(new(prefix));
                        Add(leaf.Inline, spans, baseUri, false, false, null);
                        if (block is ThematicBreakBlock) spans.Add(new("────────────────"));
                        blocks.Add(new(block is HeadingBlock ? "heading" : "paragraph", spans, block is HeadingBlock heading ? heading.Level : 0));
                    }
                    else if (block is ContainerBlock nested) Walk(nested, block is ListItemBlock ? "• " : block is QuoteBlock ? "│ " : prefix);
                }
            }
            Walk(document);
            var bounded = new List<MarkdownBlock>();
            var capped = blocks.Count >= 2000 || blocks.Any(x => x.Spans.Count > 5000);
            var markerAdded = false;
            var remainingCharacters = 128 * 1024;
            var remainingSpans = 6000;
            foreach (var block in blocks)
            {
                var spans = new List<MarkdownSpan>();
                foreach (var span in block.Spans)
                {
                    if (remainingSpans <= 0 || remainingCharacters <= 0) break;
                    var text = span.Text[..Math.Min(span.Text.Length, remainingCharacters)];
                    spans.Add(span with { Text = text });
                    --remainingSpans; remainingCharacters -= text.Length;
                }
                bounded.Add(block with { Spans = spans });
                if (remainingSpans <= 0 || remainingCharacters <= 0)
                {
                    bounded.Add(new("paragraph", [new("README 已达到安全显示上限；其余内容未渲染。")]));
                    markerAdded = true;
                    break;
                }
            }
            if (capped && !markerAdded) bounded.Add(new("paragraph", [new("README 已达到安全显示上限；其余内容未渲染。")]));
            return bounded;
        }, cancellationToken);
    private static void Add(ContainerInline? container, List<MarkdownSpan> spans, Uri baseUri, bool bold, bool italic, string? link)
    {
        if (container is null) return;
        foreach (var item in container)
        {
            if (spans.Count > 5000) return;
            switch (item)
            {
                case LiteralInline literal: spans.Add(new(literal.Content.ToString(), bold, italic, Link: link)); break;
                case CodeInline code: spans.Add(new(code.Content, bold, italic, true, link)); break;
                case LineBreakInline: spans.Add(new("\n")); break;
                case EmphasisInline emphasis: Add(emphasis, spans, baseUri, bold || emphasis.DelimiterCount >= 2, italic || emphasis.DelimiterCount == 1, link); break;
                case LinkInline hyperlink when hyperlink.IsImage:
                    var alt = new List<MarkdownSpan>(); Add(hyperlink, alt, baseUri, false, false, null);
                    spans.Add(new("[图片已阻止：" + string.Concat(alt.Select(x => x.Text)) + "]"));
                    break;
                case LinkInline hyperlink:
                    Add(hyperlink, spans, baseUri, bold, italic, SafeUrl(hyperlink.Url, baseUri)); break;
                case AutolinkInline auto:
                    spans.Add(new(auto.Url, bold, italic, Link: SafeUrl(auto.Url, baseUri))); break;
                case ContainerInline nested: Add(nested, spans, baseUri, bold, italic, link); break;
            }
        }
    }
    public static string? SafeUrl(string? value, Uri? baseUri = null)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096 || value.Any(char.IsControl)) return null;
        if (Uri.UnescapeDataString(value).Any(char.IsControl)) return null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) && (baseUri is null || !Uri.TryCreate(baseUri, value, out uri))) return null;
        return uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 ? uri.AbsoluteUri : null;
    }
}
