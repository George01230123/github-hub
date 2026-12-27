using GitHubHub.Application.Catalog;
using GitHubHub.Infrastructure.Markdown;
using GitHubHub.Infrastructure.Persistence;
using GitHubHub.Infrastructure.Security;
using Xunit;
namespace GitHubHub.Tests;

public sealed class DiscoveryCenterTests
{
    [Fact]
    public void FiltersAreExplicitAndHistoryCanBeReusedWithoutDuplicatePublicQualifier()
    {
        var query = SearchQueryBuilder.Build("editor", new("C#", 100, new DateTime(2026, 1, 2), "mit", RepositoryKind.Source, 1000));
        Assert.Contains("language:\"C#\"", query);
        Assert.Contains("stars:>=100", query); Assert.Contains("stars:<=1000", query);
        Assert.Contains("pushed:>=2026-01-02", query); Assert.Contains("license:mit", query); Assert.Contains("fork:false", query);
        Assert.EndsWith("is:public", query);
        Assert.Equal(query, SearchQueryBuilder.Build(query, new()));
        Assert.Throws<ArgumentException>(() => SearchQueryBuilder.Build("", new()));
        Assert.Throws<ArgumentException>(() => SearchQueryBuilder.Build("test", new(MinimumStars: 100, MaximumStars: 10)));
    }

    [Fact]
    public async Task SearchHistoryAndFavoritesSurviveDatabaseReopening()
    {
        await using var fixture = new DownloadFixture(); await fixture.MigrateAsync();
        var library = new DiscoveryLibrary(fixture.Factory);
        await library.RememberAsync("wpf is:public", RepositorySort.Stars);
        await library.RememberAsync("wpf is:public", RepositorySort.Stars);
        await library.SaveFavoriteAsync(CatalogFixtures.Summary());
        await library.SaveFavoriteAsync(CatalogFixtures.Summary());
        var reopened = new DiscoveryLibrary(fixture.Factory);
        Assert.Single(await reopened.GetHistoryAsync());
        Assert.Equal("owner/repo", Assert.Single(await reopened.GetFavoritesAsync()).FullName);
        await reopened.RemoveFavoriteAsync(1);
        Assert.Empty(await reopened.GetFavoritesAsync());
        await reopened.ClearHistoryAsync();
        Assert.Empty(await reopened.GetHistoryAsync());
    }

    [Fact]
    public async Task MarkdownUsesNativeSafeBlocksWithoutImageFetchingOrExecutableLinks()
    {
        var text = """
            # Heading
            **bold** and [safe](https://github.com/dotnet/wpf) [bad](javascript:alert(1))
            ![tracking image](https://tracker.example/pixel.png)
            <script>alert('x')</script>
            <img src="file:///C:/secret" onerror="alert(1)">
            [relative](docs/readme.md)
            """;
        var blocks = await new SafeMarkdownService().ParseAsync(text, "https://github.com/owner/repo", "main", "README.md", CancellationToken.None);
        Assert.Contains(blocks, x => x.Kind == "heading");
        var spans = blocks.SelectMany(x => x.Spans).ToArray();
        Assert.Contains(spans, x => x.Bold && x.Text == "bold");
        Assert.Contains(spans, x => x.Text.Contains("图片已阻止"));
        Assert.DoesNotContain(spans, x => x.Link?.Contains("javascript:", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(spans, x => x.Link?.Contains("tracker.example", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(spans, x => x.Link == "https://github.com/owner/repo/blob/main/docs/readme.md");
        Assert.Null(SafeMarkdownService.SafeUrl("file:///C:/secret"));
        Assert.Null(SafeMarkdownService.SafeUrl("https://user:pass@example.com/"));
        Assert.Null(SafeMarkdownService.SafeUrl("https://example.com/%0aevil"));
    }

    [Fact]
    public async Task LargeMarkdownHasBoundedNativeRenderWork()
    {
        var text = string.Concat(Enumerable.Repeat("**text** [safe](https://github.com/) ", 8000));
        var blocks = await new SafeMarkdownService().ParseAsync(text, "https://github.com/o/r", "main", "README.md", CancellationToken.None);
        Assert.True(blocks.Sum(x => x.Spans.Count) <= 6001);
        Assert.True(blocks.SelectMany(x => x.Spans).Sum(x => x.Text.Length) <= 128 * 1024 + 50);
    }
    [Fact]
    public async Task WindowsVaultRoundTripsOnlyItsOwnUniqueTestCredential()
    {
        var targetForTest = "GitHubHub.Tests/" + Guid.NewGuid().ToString("N");
        var vault = new WindowsCredentialTokenStore(targetForTest);
        using var secret = ApiPipelineTests.Secure("github_pat_unit_test_value");
        try
        {
            Assert.Null((await vault.ReadAsync()).Secret);
            var priorRevision = vault.Revision;
            var externalWriter = new WindowsCredentialTokenStore(targetForTest);
            await externalWriter.SaveAsync(secret);
            Assert.Equal("github_pat_unit_test_value", (await vault.ReadAsync()).Secret);
            Assert.True(vault.Revision > priorRevision);
            await vault.SaveAsync(secret);
            var snapshot = await vault.ReadAsync();
            Assert.Equal("github_pat_unit_test_value", snapshot.Secret);
            Assert.DoesNotContain("github_pat_unit_test_value", snapshot.ToString());
            await vault.DeleteAsync();
            Assert.Null((await vault.ReadAsync()).Secret);
        }
        finally { await vault.DeleteAsync(); }
    }
}
