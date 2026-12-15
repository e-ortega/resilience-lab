using System.Net;
using Caller.Api.Downstream;

namespace Caller.Tests;

public class OrdersClientTests
{
    private static readonly OrderDto SampleOrder = new(Guid.NewGuid(), "p-1", 2, null, DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task CreateOrder_WithKey_ForwardsIdempotencyKeyHeader()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.Created, SampleOrder);

        var result = await TestClients.Orders(handler)
            .CreateOrderAsync(new CreateOrderRequest("p-1", 2), "key-123", CancellationToken.None);

        Assert.Equal(201, result.StatusCode);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(["key-123"], request.Headers[OrdersClient.IdempotencyKeyHeader]);
        Assert.Contains("\"productId\":\"p-1\"", request.Body);
    }

    [Fact]
    public async Task CreateOrder_WithoutKey_DoesNotSendHeader()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.Created, SampleOrder);

        await TestClients.Orders(handler).CreateOrderAsync(new CreateOrderRequest("p-1", 2), null, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.False(request.Headers.ContainsKey(OrdersClient.IdempotencyKeyHeader));
    }
}
