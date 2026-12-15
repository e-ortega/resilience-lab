using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Downstream.Tests;

public class OrderTests
{
    private static readonly object Body = new { productId = "p-1", quantity = 2 };

    [Fact]
    public async Task SameKeyTwice_ReturnsSameOrderWithoutDuplicating()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();

        using var first = await PostOrderAsync(client, Body, "key-1");
        using var second = await PostOrderAsync(client, Body, "key-1");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("true", Assert.Single(second.Headers.GetValues("Idempotent-Replayed")));
        Assert.Equal(await OrderIdAsync(first), await OrderIdAsync(second));

        var stats = await client.GetFromJsonAsync<JsonElement>("/chaos/stats");
        Assert.Equal(1, stats.GetProperty("orders").GetProperty("created").GetInt64());
        Assert.Equal(2, (await client.GetFromJsonAsync<JsonElement>("/chaos/stats/keys/key-1")).GetProperty("attempts").GetInt64());
    }

    [Fact]
    public async Task SameKeyInParallel_CreatesOnlyOneOrder()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => PostOrderAsync(client, Body, "key-par")));
        var ids = await Task.WhenAll(responses.Select(OrderIdAsync));

        Assert.Single(ids.Distinct());
        var stats = await client.GetFromJsonAsync<JsonElement>("/chaos/stats");
        Assert.Equal(1, stats.GetProperty("orders").GetProperty("created").GetInt64());
    }

    [Fact]
    public async Task WithoutKey_EveryCallCreatesANewOrder()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();

        using var first = await PostOrderAsync(client, Body, null);
        using var second = await PostOrderAsync(client, Body, null);

        Assert.NotEqual(await OrderIdAsync(first), await OrderIdAsync(second));
    }

    [Fact]
    public async Task SameKeyDifferentBody_Returns422()
    {
        await using var factory = new DownstreamFactory();
        var client = factory.CreateClient();

        await PostOrderAsync(client, Body, "key-2");
        using var conflict = await PostOrderAsync(client, new { productId = "p-2", quantity = 2 }, "key-2");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, conflict.StatusCode);
    }

    private static Task<HttpResponseMessage> PostOrderAsync(HttpClient client, object body, string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders") { Content = JsonContent.Create(body) };
        if (key is not null)
            request.Headers.Add("Idempotency-Key", key);
        return client.SendAsync(request);
    }

    private static async Task<Guid> OrderIdAsync(HttpResponseMessage response)
    {
        var order = await response.Content.ReadFromJsonAsync<JsonElement>();
        return order.GetProperty("id").GetGuid();
    }
}
