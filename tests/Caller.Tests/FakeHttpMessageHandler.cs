using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

namespace Caller.Tests;

public sealed record RecordedRequest(HttpMethod Method, Uri? Uri, IReadOnlyDictionary<string, string[]> Headers, string? Body);

/// <summary>
/// Handler falso para probar los clientes sin red. Guarda cada request que recibe, así una prueba
/// puede contar intentos (por ejemplo, para comprobar que un POST sin llave no se reintenta).
/// </summary>
public sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler
{
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();

    public IReadOnlyCollection<RecordedRequest> Requests => _requests;

    public static FakeHttpMessageHandler Returning(HttpStatusCode status, object? body = null) =>
        new((_, _) => Task.FromResult(CreateResponse(status, body)));

    /// <summary>Responde en orden la secuencia dada; el último valor se repite.</summary>
    public static FakeHttpMessageHandler Sequence(params HttpStatusCode[] statuses)
    {
        var index = -1;
        return new((_, _) =>
        {
            var i = Math.Min(Interlocked.Increment(ref index), statuses.Length - 1);
            return Task.FromResult(CreateResponse(statuses[i]));
        });
    }

    public static HttpResponseMessage CreateResponse(HttpStatusCode status, object? body = null) =>
        new(status) { Content = body is null ? null : JsonContent.Create(body) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = request.Headers.ToDictionary(h => h.Key, h => h.Value.ToArray(), StringComparer.OrdinalIgnoreCase);
        _requests.Enqueue(new RecordedRequest(request.Method, request.RequestUri, headers, body));

        return await respond(request, cancellationToken);
    }
}
