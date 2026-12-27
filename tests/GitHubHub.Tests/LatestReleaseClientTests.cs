using System.Net;
using GitHubHub.Application.Catalog;
using GitHubHub.Infrastructure.GitHub;
using Xunit;
namespace GitHubHub.Tests;
public sealed class LatestReleaseClientTests
{
    [Theory]
    [InlineData(200,false)]
    [InlineData(404,false)]
    [InlineData(200,true)]
    public async Task OfficialLatestEndpointPreservesActualTagAndRejectsInvalidResponse(int status,bool prerelease)
    {
        using var http=new HttpClient(new Handler(request=>
        {
            Assert.EndsWith("/repos/owner/repo/releases/latest",request.RequestUri!.AbsolutePath);
            Assert.Contains("GitHubHub",request.Headers.UserAgent.ToString());
            return new((HttpStatusCode)status){Content=new StringContent($$"""{"id":42,"tag_name":"v9.2","name":"release","body":"notes","draft":false,"prerelease":{{prerelease.ToString().ToLowerInvariant()}},"assets":[]}""")};
        }));
        var api=new GitHubApiClient(http);
        if(prerelease){await Assert.ThrowsAsync<GitHubApiException>(()=>api.GetLatestReleaseAsync("owner","repo"));return;}
        var value=await api.GetLatestReleaseAsync("owner","repo");
        if(status==404)Assert.Null(value);else{Assert.NotNull(value);Assert.Equal("v9.2",value.TagName);Assert.Equal(42,value.Id);}
    }
    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>Task.FromResult(respond(request));}
}
