using System.Diagnostics;

namespace Caller.Api.Downstream;

/// <summary>
/// Ejecuta una llamada saliente y deja en el log su duración y resultado.
/// Mide la operación completa vista por el cliente tipado, no cada intento individual.
/// </summary>
internal static class OutgoingCall
{
    public static async Task<DownstreamResult<T>> ExecuteAsync<T>(
        ILogger logger,
        string operation,
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            using var response = await send(cancellationToken);
            var result = await DownstreamResult<T>.FromResponseAsync(response, cancellationToken);

            logger.LogInformation(
                "Downstream {Operation} -> {StatusCode} en {ElapsedMs:F0} ms",
                operation, result.StatusCode, Stopwatch.GetElapsedTime(start).TotalMilliseconds);

            return result;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                "Downstream {Operation} -> {ExceptionType} en {ElapsedMs:F0} ms: {Message}",
                operation, ex.GetType().Name, Stopwatch.GetElapsedTime(start).TotalMilliseconds, ex.Message);
            throw;
        }
    }
}
