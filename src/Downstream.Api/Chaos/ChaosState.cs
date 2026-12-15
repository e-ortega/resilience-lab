namespace Downstream.Api.Chaos;

/// <summary>
/// Estado del caos en memoria. Se cambia en caliente con <c>POST /chaos</c>, sin reiniciar el servicio.
/// </summary>
public sealed class ChaosState(TimeProvider time)
{
    private readonly Lock _gate = new();
    private ChaosSettings _settings = new();
    private Random _random = new();
    private DateTimeOffset _appliedAt = time.GetUtcNow();

    public ChaosSettings Settings
    {
        get { lock (_gate) return _settings; }
    }

    public void Apply(ChaosSettings settings)
    {
        lock (_gate)
        {
            _settings = settings;
            _random = settings.Seed is { } seed ? new Random(seed) : new Random();
            _appliedAt = time.GetUtcNow();
        }
    }

    /// <summary>Decide con el generador del caos (con semilla si se configuró) si este request falla.</summary>
    public bool ShouldFail(int percent)
    {
        lock (_gate) return _random.Next(100) < percent;
    }

    public int NextLatencyMs(ChaosSettings settings)
    {
        if (settings.LatencyMaxMs is not { } max || max == settings.LatencyMs)
            return settings.LatencyMs;

        lock (_gate) return _random.Next(settings.LatencyMs, max + 1);
    }

    /// <summary>En modo flapping: false durante la fase sana, true durante la fase caída. Empieza sano.</summary>
    public bool IsFlappingDown(ChaosSettings settings)
    {
        DateTimeOffset appliedAt;
        lock (_gate) appliedAt = _appliedAt;

        var elapsed = time.GetUtcNow() - appliedAt;
        var phase = (long)(elapsed.TotalSeconds / settings.FlappingIntervalSeconds);
        return phase % 2 == 1;
    }

    public object Describe()
    {
        ChaosSettings settings;
        DateTimeOffset appliedAt;
        lock (_gate)
        {
            settings = _settings;
            appliedAt = _appliedAt;
        }

        return new
        {
            settings,
            appliedAt,
            flappingPhase = settings.Mode == ChaosMode.Flapping
                ? (IsFlappingDown(settings) ? "down" : "healthy")
                : null,
        };
    }
}
