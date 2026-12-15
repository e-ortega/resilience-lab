using Caller.Api.Downstream;
using Microsoft.Extensions.Logging.Abstractions;

namespace Caller.Tests;

internal static class TestClients
{
    public static readonly Uri BaseAddress = new("http://downstream.test/");

    public static PricesClient Prices(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = BaseAddress }, NullLogger<PricesClient>.Instance);

    public static OrdersClient Orders(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = BaseAddress }, NullLogger<OrdersClient>.Instance);
}
