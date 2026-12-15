namespace Downstream.Api.Chaos;

/// <summary>
/// Configuración de caos que se envía a <c>POST /chaos</c>. Cada modo usa solo los campos que le aplican.
/// </summary>
public sealed record ChaosSettings
{
    public ChaosMode Mode { get; init; } = ChaosMode.None;

    /// <summary><c>error-rate</c>: porcentaje (0 a 100) de requests que responden 500.</summary>
    public int ErrorRatePercent { get; init; }

    /// <summary><c>latency</c>: retraso fijo en ms, o mínimo del rango si se define <see cref="LatencyMaxMs"/>.</summary>
    public int LatencyMs { get; init; }

    /// <summary><c>latency</c>: si se define, el retraso es aleatorio entre <see cref="LatencyMs"/> y este valor.</summary>
    public int? LatencyMaxMs { get; init; }

    /// <summary>
    /// <c>throttle</c>: segundos del header <c>Retry-After</c> (2 si no se define).
    /// <c>down</c> y <c>flapping</c>: si se define, el 503 también lleva <c>Retry-After</c>.
    /// </summary>
    public int? RetryAfterSeconds { get; init; }

    /// <summary><c>flapping</c>: duración en segundos de cada fase (sano, luego caído, y así).</summary>
    public int FlappingIntervalSeconds { get; init; } = 10;

    /// <summary>
    /// Semilla del generador aleatorio del caos (<c>error-rate</c> y latencia aleatoria).
    /// Con la misma semilla, la secuencia de decisiones se repite entre corridas.
    /// </summary>
    public int? Seed { get; init; }

    /// <summary>
    /// Prefijos de ruta afectados, por ejemplo <c>["/api/prices"]</c>. Vacío o nulo: todas las rutas <c>/api</c>.
    /// </summary>
    public IReadOnlyList<string>? Routes { get; init; }

    public const int DefaultThrottleRetryAfterSeconds = 2;

    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();

        if (!Enum.IsDefined(Mode))
            errors[nameof(Mode)] = ["Modo desconocido."];
        if (ErrorRatePercent is < 0 or > 100)
            errors[nameof(ErrorRatePercent)] = ["Debe estar entre 0 y 100."];
        if (LatencyMs < 0)
            errors[nameof(LatencyMs)] = ["No puede ser negativo."];
        if (LatencyMaxMs is { } max && max < LatencyMs)
            errors[nameof(LatencyMaxMs)] = ["Debe ser mayor o igual que LatencyMs."];
        if (RetryAfterSeconds is < 0)
            errors[nameof(RetryAfterSeconds)] = ["No puede ser negativo."];
        if (FlappingIntervalSeconds < 1)
            errors[nameof(FlappingIntervalSeconds)] = ["Debe ser al menos 1."];
        if (Routes?.Any(r => !r.StartsWith("/api", StringComparison.OrdinalIgnoreCase)) == true)
            errors[nameof(Routes)] = ["Cada ruta debe empezar con /api."];

        return errors;
    }
}
