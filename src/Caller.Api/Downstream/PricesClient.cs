namespace Caller.Api.Downstream;

public interface IPricesClient
{
    Task<DownstreamResult<PriceDto>> GetPriceAsync(string id, CancellationToken cancellationToken);
}

/// <summary>Cliente tipado de <c>GET /api/prices/{id}</c>. Operación de lectura, idempotente.</summary>
public sealed class PricesClient(HttpClient http, ILogger<PricesClient> logger) : IPricesClient
{
    public Task<DownstreamResult<PriceDto>> GetPriceAsync(string id, CancellationToken cancellationToken) =>
        OutgoingCall.ExecuteAsync<PriceDto>(
            logger,
            "GET /api/prices/{id}",
            ct => http.GetAsync($"api/prices/{Uri.EscapeDataString(id)}", ct),
            cancellationToken);
}
