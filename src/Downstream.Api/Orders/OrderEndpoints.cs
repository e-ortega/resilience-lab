using Microsoft.AspNetCore.Mvc;

namespace Downstream.Api.Orders;

public static class OrderEndpoints
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string ReplayedHeader = "Idempotent-Replayed";

    public static IEndpointRouteBuilder MapOrders(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders", (
            CreateOrderRequest request,
            [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
            OrderStore store,
            HttpContext context) =>
        {
            if (string.IsNullOrWhiteSpace(request.ProductId) || request.Quantity <= 0)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["order"] = ["productId es obligatorio y quantity debe ser mayor que 0."],
                });
            }

            var (order, outcome) = store.Create(request, idempotencyKey);
            switch (outcome)
            {
                case CreateOrderOutcome.Created:
                    return Results.Created($"/api/orders/{order.Id}", order);
                case CreateOrderOutcome.Replayed:
                    context.Response.Headers[ReplayedHeader] = "true";
                    return Results.Ok(order);
                default:
                    return Results.Problem(
                        statusCode: StatusCodes.Status422UnprocessableEntity,
                        title: "La Idempotency-Key ya se usó con otro contenido.");
            }
        });

        app.MapGet("/api/orders/{id:guid}", (Guid id, OrderStore store) =>
            store.Find(id) is { } order ? Results.Ok(order) : Results.NotFound());

        return app;
    }
}
