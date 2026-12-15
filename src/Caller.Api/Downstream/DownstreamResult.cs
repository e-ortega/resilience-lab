using System.Net.Http.Json;

namespace Caller.Api.Downstream;

/// <summary>
/// Resultado de una llamada al Downstream que respondió algo (éxito o error HTTP).
/// Las fallas sin respuesta (red, cancelación) no llegan aquí: salen como excepción.
/// </summary>
public sealed record DownstreamResult<T>(int StatusCode, T? Value)
{
    public bool IsSuccess => StatusCode is >= 200 and < 300;

    public static async Task<DownstreamResult<T>> FromResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        if (!response.IsSuccessStatusCode)
            return new DownstreamResult<T>(status, default);

        var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
        return new DownstreamResult<T>(status, value);
    }
}
