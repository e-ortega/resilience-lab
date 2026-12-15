using System.Collections.Concurrent;

namespace Downstream.Api.Orders;

public sealed record CreateOrderRequest(string ProductId, int Quantity);

public sealed record Order(Guid Id, string ProductId, int Quantity, string? IdempotencyKey, DateTimeOffset CreatedAt);

public enum CreateOrderOutcome
{
    Created,

    /// <summary>La llave ya existía con el mismo contenido: se devuelve el pedido original.</summary>
    Replayed,

    /// <summary>La llave ya existía pero con otro contenido: es un error del cliente.</summary>
    KeyConflict,
}

/// <summary>
/// Pedidos en memoria. Con <c>Idempotency-Key</c>, la misma llave nunca crea dos pedidos,
/// aunque lleguen dos intentos en paralelo. Sin llave, cada llamada crea uno nuevo.
/// </summary>
public sealed class OrderStore(TimeProvider time)
{
    private readonly ConcurrentDictionary<Guid, Order> _orders = new();
    private readonly ConcurrentDictionary<string, Lazy<Order>> _byKey = new();
    private long _created;
    private long _replayed;
    private long _conflicts;

    public (Order Order, CreateOrderOutcome Outcome) Create(CreateOrderRequest request, string? idempotencyKey)
    {
        if (string.IsNullOrEmpty(idempotencyKey))
            return (Add(request, null), CreateOrderOutcome.Created);

        // Lazy con ExecutionAndPublication: si dos intentos llegan a la vez, solo uno crea el pedido.
        var candidate = new Lazy<Order>(() => Add(request, idempotencyKey));
        var stored = _byKey.GetOrAdd(idempotencyKey, candidate);
        var order = stored.Value;

        if (ReferenceEquals(stored, candidate))
            return (order, CreateOrderOutcome.Created);

        if (order.ProductId != request.ProductId || order.Quantity != request.Quantity)
        {
            Interlocked.Increment(ref _conflicts);
            return (order, CreateOrderOutcome.KeyConflict);
        }

        Interlocked.Increment(ref _replayed);
        return (order, CreateOrderOutcome.Replayed);
    }

    public Order? Find(Guid id) => _orders.GetValueOrDefault(id);

    public object Snapshot() => new
    {
        created = Interlocked.Read(ref _created),
        replayed = Interlocked.Read(ref _replayed),
        keyConflicts = Interlocked.Read(ref _conflicts),
        stored = _orders.Count,
    };

    /// <summary>Reinicia los contadores, no los pedidos guardados (las llaves siguen valiendo).</summary>
    public void ResetCounters()
    {
        Interlocked.Exchange(ref _created, 0);
        Interlocked.Exchange(ref _replayed, 0);
        Interlocked.Exchange(ref _conflicts, 0);
    }

    private Order Add(CreateOrderRequest request, string? idempotencyKey)
    {
        var order = new Order(Guid.NewGuid(), request.ProductId, request.Quantity, idempotencyKey, time.GetUtcNow());
        _orders[order.Id] = order;
        Interlocked.Increment(ref _created);
        return order;
    }
}
