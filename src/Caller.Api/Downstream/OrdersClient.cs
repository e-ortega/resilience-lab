using System.Net.Http.Json;

namespace Caller.Api.Downstream;

public interface IOrdersClient
{
    Task<DownstreamResult<OrderDto>> CreateOrderAsync(CreateOrderRequest request, string? idempotencyKey, CancellationToken cancellationToken);
}

/// <summary>
/// Cliente tipado de <c>POST /api/orders</c>. No es idempotente salvo que lleve <c>Idempotency-Key</c>.
/// </summary>
public sealed class OrdersClient(HttpClient http, ILogger<OrdersClient> logger) : IOrdersClient
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public Task<DownstreamResult<OrderDto>> CreateOrderAsync(CreateOrderRequest request, string? idempotencyKey, CancellationToken cancellationToken) =>
        OutgoingCall.ExecuteAsync<OrderDto>(
            logger,
            "POST /api/orders",
            ct =>
            {
                // El mensaje se crea dentro del delegado: un HttpRequestMessage no se puede enviar dos veces.
                var message = new HttpRequestMessage(HttpMethod.Post, "api/orders")
                {
                    Content = JsonContent.Create(request),
                };
                if (!string.IsNullOrWhiteSpace(idempotencyKey))
                    message.Headers.Add(IdempotencyKeyHeader, idempotencyKey);

                return http.SendAsync(message, ct);
            },
            cancellationToken);
}
