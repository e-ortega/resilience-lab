using System.Net;
using Caller.Api.Downstream;

namespace Caller.Tests;

public class PricesClientTests
{
    [Fact]
    public async Task GetPrice_Success_ReturnsPrice()
    {
        var price = new PriceDto("abc", 12.34m, "USD", DateTimeOffset.UnixEpoch);
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, price);

        var result = await TestClients.Prices(handler).GetPriceAsync("abc", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(price, result.Value);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(new Uri(TestClients.BaseAddress, "api/prices/abc"), request.Uri);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task GetPrice_ErrorStatus_ReturnsStatusWithoutThrowing(HttpStatusCode status)
    {
        var handler = FakeHttpMessageHandler.Returning(status);

        var result = await TestClients.Prices(handler).GetPriceAsync("abc", CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal((int)status, result.StatusCode);
    }

    /// <summary>
    /// Prueba de caracterización de la línea base: sin resiliencia, un 503 produce un solo intento.
    /// Cuando se agregue el retry (fase 2), esta prueba debe cambiar a propósito.
    /// </summary>
    [Fact]
    public async Task GetPrice_Baseline_ServerErrorIsNotRetried()
    {
        var handler = FakeHttpMessageHandler.Sequence(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);

        var result = await TestClients.Prices(handler).GetPriceAsync("abc", CancellationToken.None);

        Assert.Equal(503, result.StatusCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task GetPrice_NetworkFailure_Throws()
    {
        var handler = new FakeHttpMessageHandler((_, _) => throw new HttpRequestException("connection reset"));

        await Assert.ThrowsAsync<HttpRequestException>(
            () => TestClients.Prices(handler).GetPriceAsync("abc", CancellationToken.None));
    }

    [Fact]
    public async Task GetPrice_PropagatesCancellationTokenToHandler()
    {
        var handlerSawCancellation = false;
        var handler = new FakeHttpMessageHandler(async (_, ct) =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                handlerSawCancellation = true;
                throw;
            }
            return FakeHttpMessageHandler.CreateResponse(HttpStatusCode.OK);
        });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => TestClients.Prices(handler).GetPriceAsync("abc", cts.Token));
        Assert.True(handlerSawCancellation);
    }
}
