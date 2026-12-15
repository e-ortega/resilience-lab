namespace Downstream.Api.Chaos;

/// <summary>
/// Cuenta los intentos que llegan de verdad al Downstream. Del lado del cliente no se ven los
/// intentos intermedios de un retry, así que la cuenta confiable es esta.
/// </summary>
public sealed class AttemptStats(TimeProvider time)
{
    private readonly Lock _gate = new();
    private long _total;
    private DateTimeOffset _since = time.GetUtcNow();
    private readonly Dictionary<string, long> _byRoute = [];
    private readonly Dictionary<string, long> _byOutcome = [];
    private readonly Dictionary<string, long> _byIdempotencyKey = [];
    private long _postsWithoutKey;

    /// <summary>Registra un intento entrante y devuelve su número (el valor de <c>X-Attempt-Id</c>).</summary>
    public long RecordAttempt(string route, string? idempotencyKey, bool isPost)
    {
        lock (_gate)
        {
            _total++;
            Increment(_byRoute, route);

            if (!string.IsNullOrEmpty(idempotencyKey))
                Increment(_byIdempotencyKey, idempotencyKey);
            else if (isPost)
                _postsWithoutKey++;

            return _total;
        }
    }

    /// <summary>Registra cómo terminó el intento: código HTTP, o "aborted" si se cortó la conexión.</summary>
    public void RecordOutcome(string outcome)
    {
        lock (_gate) Increment(_byOutcome, outcome);
    }

    public long AttemptsForKey(string idempotencyKey)
    {
        lock (_gate) return _byIdempotencyKey.GetValueOrDefault(idempotencyKey);
    }

    public object Snapshot()
    {
        lock (_gate)
        {
            return new
            {
                since = _since,
                totalAttempts = _total,
                byRoute = new Dictionary<string, long>(_byRoute),
                byOutcome = new Dictionary<string, long>(_byOutcome),
                idempotencyKeys = new
                {
                    distinct = _byIdempotencyKey.Count,
                    withMoreThanOneAttempt = _byIdempotencyKey.Count(kv => kv.Value > 1),
                    maxAttemptsForOneKey = _byIdempotencyKey.Count == 0 ? 0 : _byIdempotencyKey.Values.Max(),
                },
                postsWithoutIdempotencyKey = _postsWithoutKey,
            };
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _total = 0;
            _since = time.GetUtcNow();
            _byRoute.Clear();
            _byOutcome.Clear();
            _byIdempotencyKey.Clear();
            _postsWithoutKey = 0;
        }
    }

    private static void Increment(Dictionary<string, long> counts, string key) =>
        counts[key] = counts.GetValueOrDefault(key) + 1;
}
