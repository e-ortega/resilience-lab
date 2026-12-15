using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Downstream.Tests;

public class ChaosTests
{
    [Fact]
    public async Task Healthy_ReturnsPriceWithAttemptId()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/prices/abc");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("1", Assert.Single(response.Headers.GetValues("X-Attempt-Id")));
    }

    [Fact]
    public async Task Down_Returns503()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        await factory.ApplyChaosAsync(client, new { mode = "down" });

        using var response = await client.GetAsync("/api/prices/abc");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Null(response.Headers.RetryAfter);
    }

    [Fact]
    public async Task Down_WithRetryAfter_SetsHeader()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        await factory.ApplyChaosAsync(client, new { mode = "down", retryAfterSeconds = 5 });

        using var response = await client.GetAsync("/api/prices/abc");

        Assert.Equal(TimeSpan.FromSeconds(5), response.Headers.RetryAfter?.Delta);
    }

    [Fact]
    public async Task Throttle_Returns429WithDefaultRetryAfter()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        await factory.ApplyChaosAsync(client, new { mode = "throttle" });

        using var response = await client.GetAsync("/api/prices/abc");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(2), response.Headers.RetryAfter?.Delta);
    }

    [Theory]
    [InlineData(100, HttpStatusCode.InternalServerError)]
    [InlineData(0, HttpStatusCode.OK)]
    public async Task ErrorRate_Extremes(int percent, HttpStatusCode expected)
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        await factory.ApplyChaosAsync(client, new { mode = "error-rate", errorRatePercent = percent });

        using var response = await client.GetAsync("/api/prices/abc");

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task ErrorRate_WithSeed_IsReproducible()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        var settings = new { mode = "error-rate", errorRatePercent = 50, seed = 42 };

        await factory.ApplyChaosAsync(client, settings);
        var first = await CollectStatusesAsync(client, 30);
        await factory.ApplyChaosAsync(client, settings);
        var second = await CollectStatusesAsync(client, 30);

        Assert.Equal(first, second);
        Assert.Contains(500, first);
        Assert.Contains(200, first);
    }

    [Fact]
    public async Task Latency_DelaysResponse()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        await factory.ApplyChaosAsync(client, new { mode = "latency", latencyMs = 300 });

        var start = Stopwatch.GetTimestamp();
        using var response = await client.GetAsync("/api/prices/abc");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(Stopwatch.GetElapsedTime(start) >= TimeSpan.FromMilliseconds(300));
    }

    [Fact]
    public async Task Flapping_AlternatesHealthyAndDown()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        await factory.ApplyChaosAsync(client, new { mode = "flapping", flappingIntervalSeconds = 10 });

        Assert.Equal(200, await GetStatusAsync(client));
        factory.Time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(503, await GetStatusAsync(client));
        factory.Time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(200, await GetStatusAsync(client));
    }

    [Fact]
    public async Task ConnectionReset_ClientGetsNoHttpResponse()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        await factory.ApplyChaosAsync(client, new { mode = "connection-reset" });

        await Assert.ThrowsAnyAsync<Exception>(() => client.GetAsync("/api/prices/abc"));
    }

    [Fact]
    public async Task Routes_LimitChaosToMatchingPrefix()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        await factory.ApplyChaosAsync(client, new { mode = "down", routes = new[] { "/api/prices" } });

        using var prices = await client.GetAsync("/api/prices/abc");
        using var orders = await client.PostAsJsonAsync("/api/orders", new { productId = "p-1", quantity = 1 });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, prices.StatusCode);
        Assert.Equal(HttpStatusCode.Created, orders.StatusCode);
    }

    [Fact]
    public async Task InvalidSettings_Returns400()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/chaos", new { mode = "error-rate", errorRatePercent = 150 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Stats_CountEveryAttemptIncludingFailures_AndReset()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();
        await client.GetAsync("/api/prices/a");
        await factory.ApplyChaosAsync(client, new { mode = "down" });
        await client.GetAsync("/api/prices/b");
        await client.GetAsync("/api/prices/c");

        var stats = await client.GetFromJsonAsync<JsonElement>("/chaos/stats");
        var attempts = stats.GetProperty("attempts");
        Assert.Equal(3, attempts.GetProperty("totalAttempts").GetInt64());
        Assert.Equal(3, attempts.GetProperty("byRoute").GetProperty("GET /api/prices/{id}").GetInt64());
        Assert.Equal(2, attempts.GetProperty("byOutcome").GetProperty("503").GetInt64());

        await client.PostAsync("/chaos/stats/reset", null);
        stats = await client.GetFromJsonAsync<JsonElement>("/chaos/stats");
        Assert.Equal(0, stats.GetProperty("attempts").GetProperty("totalAttempts").GetInt64());
    }

    private static async Task<int> GetStatusAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/prices/abc");
        return (int)response.StatusCode;
    }

    private static async Task<List<int>> CollectStatusesAsync(HttpClient client, int count)
    {
        var statuses = new List<int>(count);
        for (var i = 0; i < count; i++)
            statuses.Add(await GetStatusAsync(client));
        return statuses;
    }
}
