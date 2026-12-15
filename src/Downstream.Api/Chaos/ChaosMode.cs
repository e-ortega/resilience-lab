namespace Downstream.Api.Chaos;

/// <summary>
/// Modos de falla que el Downstream puede simular. En JSON se escriben en kebab-case
/// (por ejemplo <c>"error-rate"</c> o <c>"connection-reset"</c>).
/// </summary>
public enum ChaosMode
{
    /// <summary>Sin caos: el servicio responde normal.</summary>
    None,

    /// <summary>Un porcentaje de requests responde 500.</summary>
    ErrorRate,

    /// <summary>Agrega un retraso fijo o aleatorio antes de responder.</summary>
    Latency,

    /// <summary>Responde 503 siempre (con <c>Retry-After</c> si se configura).</summary>
    Down,

    /// <summary>Responde 429 con <c>Retry-After</c>.</summary>
    Throttle,

    /// <summary>Alterna entre sano y caído (503) cada N segundos. Empieza sano.</summary>
    Flapping,

    /// <summary>Aborta la conexión sin respuesta HTTP: el cliente ve una falla de red.</summary>
    ConnectionReset,
}
