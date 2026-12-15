namespace Caller.Api.Downstream;

public sealed record PriceDto(string Id, decimal Price, string Currency, DateTimeOffset GeneratedAt);

public sealed record CreateOrderRequest(string ProductId, int Quantity);

public sealed record OrderDto(Guid Id, string ProductId, int Quantity, string? IdempotencyKey, DateTimeOffset CreatedAt);
