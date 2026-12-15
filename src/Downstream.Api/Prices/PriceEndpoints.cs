namespace Downstream.Api.Prices;

public sealed record PriceResponse(string Id, decimal Price, string Currency, DateTimeOffset GeneratedAt);

public static class PriceEndpoints
{
    public static IEndpointRouteBuilder MapPrices(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/prices/{id}", async (string id, TimeProvider time, CancellationToken cancellationToken) =>
        {
            // Latencia base de un servicio sano: 20 a 50 ms.
            await Task.Delay(Random.Shared.Next(20, 51), cancellationToken);
            return Results.Ok(new PriceResponse(id, PriceFor(id), "USD", time.GetUtcNow()));
        });

        return app;
    }

    /// <summary>Precio estable por id (FNV-1a), para que el mismo id siempre devuelva el mismo precio.</summary>
    private static decimal PriceFor(string id)
    {
        var hash = 2166136261u;
        foreach (var c in id)
            hash = (hash ^ c) * 16777619u;

        return 10m + hash % 9000 / 100m;
    }
}
