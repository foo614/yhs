using System.Net;
using Microsoft.Extensions.Configuration;
using Xunit;
using YSHeng.Api.Features;

namespace YSHeng.Api.Tests;

public sealed class FacebookReelAnalyticsTests
{
    [Fact]
    public async Task Official_page_lookup_checks_each_page_without_following_provider_urls()
    {
        int calls = 0;
        using var http = new HttpClient(new GraphHandler(request =>
        {
            calls++;
            Assert.Equal("GET", request.Method.Method);
            Assert.Equal("graph.facebook.com", request.RequestUri!.Host);
            Assert.EndsWith("/123/video_reels", request.RequestUri.AbsolutePath);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("test-page-token", request.Headers.Authorization?.Parameter);
            Assert.DoesNotContain("test-page-token", request.RequestUri.Query);
            if (calls == 1)
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                        {"data":[{"id":"20"}],"paging":{"next":"https://untrusted.test/","cursors":{"after":"cursor+/="}}}
                        """)
                };

            Assert.Contains("after=cursor%2B%2F%3D", request.RequestUri.Query);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"data":[{"id":"456"}]}""") };
        }));
        var client = new FacebookReelClient(http, Config());

        Assert.True(await client.IsPublishedPageReelAsync("456", CancellationToken.None));
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData("""{"data":[{"name":"fb_reels_total_plays","period":"lifetime","values":[{"value":0}]}]}""", HttpStatusCode.OK, 0L, null)]
    [InlineData("""{"data":[{"name":"fb_reels_total_plays","period":"lifetime","values":[{"value":8922}]}]}""", HttpStatusCode.OK, 8922L, null)]
    [InlineData("""{"data":[]}""", HttpStatusCode.OK, null, "MetricUnavailable")]
    [InlineData("""{"data":[{"name":"fb_reels_total_plays","period":"lifetime","values":[{"value":null}]}]}""", HttpStatusCode.OK, null, "MetricUnavailable")]
    [InlineData("""{"error":{"code":190,"message":"Sensitive upstream details"}}""", HttpStatusCode.BadRequest, null, "AuthorizationFailed")]
    public async Task Lifetime_metric_keeps_missing_values_and_auth_errors_distinct_from_zero(string json, HttpStatusCode status,
        long? expectedPlays, string? expectedError)
    {
        using var http = new HttpClient(new GraphHandler(request =>
        {
            Assert.EndsWith("/456/video_insights", request.RequestUri!.AbsolutePath);
            Assert.Contains("metric=fb_reels_total_plays&period=lifetime", request.RequestUri.Query);
            return new HttpResponseMessage(status) { Content = new StringContent(json) };
        }));
        var client = new FacebookReelClient(http, Config());

        if (expectedError is null)
        {
            Assert.Equal(expectedPlays, await client.GetLifetimePlaysAsync("456", CancellationToken.None));
            return;
        }

        var error = await Assert.ThrowsAsync<FacebookReelException>(() => client.GetLifetimePlaysAsync("456", CancellationToken.None));
        Assert.Equal(expectedError, error.Status);
    }

    private static IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["FacebookReels:PageId"] = "123",
        ["FacebookReels:PageAccessToken"] = "test-page-token"
    }).Build();

    private sealed class GraphHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
