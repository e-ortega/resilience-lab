using Caller.Api.Downstream;
using Microsoft.AspNetCore.Mvc;

namespace Caller.Api.Endpoints;

public static class CallerEndpoints
{
    public static IEndpointRouteBuilder MapCallerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/quotes/{id}", async (string id, IPricesClient prices, CancellationToken cancellationToken) =>
        {
            var result = await prices.GetPriceAsync(id, cancellationToken);
            return ToHttpResult(result);
        });

        app.MapPost("/api/orders", async (
            CreateOrderRequest request,
            [FromHeader(Name = OrdersClient.IdempotencyKeyHeader)] string? idempotencyKey,
            IOrdersClient orders,
            CancellationToken cancellationToken) =>
        {
            var result = await orders.CreateOrderAsync(request, idempotencyKey, cancellationToken);
            return ToHttpResult(result);
        });

        return app;
    }

    /// <summary>
    /// Base sin protección: el código del Downstream se reenvía tal cual (incluidos 429, 500 y 503).
    /// Las excepciones (red, cancelación) no se atrapan aquí y terminan en el manejador global.
    /// </summary>
    private static IResult ToHttpResult<T>(DownstreamResult<T> result) =>
        result.IsSuccess
            ? Results.Json(result.Value, statusCode: result.StatusCode)
            : Results.Problem(statusCode: result.StatusCode, title: $"El Downstream respondió {result.StatusCode}.");
}
