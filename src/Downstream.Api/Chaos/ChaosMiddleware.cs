namespace Downstream.Api.Chaos;

/// <summary>
/// Cuenta cada intento que llega a <c>/api</c>, le pone <c>X-Attempt-Id</c> y, si el modo de caos
/// aplica a la ruta, inyecta la falla antes de que llegue al endpoint.
/// </summary>
public sealed class ChaosMiddleware(RequestDelegate next, ChaosState chaos, AttemptStats stats, ILogger<ChaosMiddleware> logger)
{
    public const string AttemptIdHeader = "X-Attempt-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        var route = DescribeRoute(context);
        var idempotencyKey = context.Request.Headers["Idempotency-Key"].FirstOrDefault();
        var attemptId = stats.RecordAttempt(route, idempotencyKey, HttpMethods.IsPost(context.Request.Method));
        context.Response.Headers[AttemptIdHeader] = attemptId.ToString();

        var settings = chaos.Settings;
        if (AppliesTo(settings, path) && await TryInjectFailureAsync(context, settings))
        {
            logger.LogDebug("Caos {Mode} aplicado al intento {AttemptId} ({Route})", settings.Mode, attemptId, route);
            stats.RecordOutcome(context.RequestAborted.IsCancellationRequested ? "aborted" : context.Response.StatusCode.ToString());
            return;
        }

        await next(context);
        stats.RecordOutcome(context.RequestAborted.IsCancellationRequested ? "aborted" : context.Response.StatusCode.ToString());
    }

    /// <summary>Devuelve true si el caos ya respondió (o cortó) y el request no debe seguir.</summary>
    private async Task<bool> TryInjectFailureAsync(HttpContext context, ChaosSettings settings)
    {
        switch (settings.Mode)
        {
            case ChaosMode.ErrorRate when chaos.ShouldFail(settings.ErrorRatePercent):
                await WriteProblemAsync(context, StatusCodes.Status500InternalServerError, "Caos: error inyectado");
                return true;

            case ChaosMode.Latency:
                try
                {
                    await Task.Delay(chaos.NextLatencyMs(settings), context.RequestAborted);
                }
                catch (OperationCanceledException)
                {
                    // El cliente se fue (timeout o cancelación). No hay a quién responder.
                    return true;
                }
                return false; // Después del retraso, el request sigue normal.

            case ChaosMode.Down:
                SetRetryAfter(context, settings.RetryAfterSeconds);
                await WriteProblemAsync(context, StatusCodes.Status503ServiceUnavailable, "Caos: servicio caído");
                return true;

            case ChaosMode.Throttle:
                SetRetryAfter(context, settings.RetryAfterSeconds ?? ChaosSettings.DefaultThrottleRetryAfterSeconds);
                await WriteProblemAsync(context, StatusCodes.Status429TooManyRequests, "Caos: demasiados requests");
                return true;

            case ChaosMode.Flapping when chaos.IsFlappingDown(settings):
                SetRetryAfter(context, settings.RetryAfterSeconds);
                await WriteProblemAsync(context, StatusCodes.Status503ServiceUnavailable, "Caos: fase caída del flapping");
                return true;

            case ChaosMode.ConnectionReset:
                context.Abort();
                return true;

            default:
                return false;
        }
    }

    private static bool AppliesTo(ChaosSettings settings, PathString path) =>
        settings.Mode != ChaosMode.None
        && (settings.Routes is not { Count: > 0 } routes
            || routes.Any(r => path.StartsWithSegments(r, StringComparison.OrdinalIgnoreCase)));

    private static void SetRetryAfter(HttpContext context, int? seconds)
    {
        if (seconds is { } s)
            context.Response.Headers.RetryAfter = s.ToString();
    }

    private static Task WriteProblemAsync(HttpContext context, int status, string title) =>
        Results.Problem(statusCode: status, title: title).ExecuteAsync(context);

    /// <summary>Agrupa por plantilla de ruta (<c>GET /api/prices/{id}</c>) y no por URL concreta.</summary>
    private static string DescribeRoute(HttpContext context)
    {
        var pattern = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var path = pattern is null ? context.Request.Path.Value : "/" + pattern.TrimStart('/');
        return $"{context.Request.Method} {path}";
    }
}
