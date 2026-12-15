using Microsoft.Extensions.Options;

namespace Caller.Api.Downstream;

public static class DownstreamServiceCollectionExtensions
{
    /// <summary>
    /// Registra los clientes tipados del Downstream con <c>IHttpClientFactory</c>.
    /// A propósito sin resiliencia: el comportamiento es el de un <c>HttpClient</c> normal
    /// (incluido su <c>Timeout</c> por defecto de 100 s).
    /// </summary>
    public static IServiceCollection AddDownstreamClients(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DownstreamOptions>()
            .Bind(configuration.GetSection(DownstreamOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient<IPricesClient, PricesClient>(ConfigureBaseAddress);
        services.AddHttpClient<IOrdersClient, OrdersClient>(ConfigureBaseAddress);

        return services;
    }

    private static void ConfigureBaseAddress(IServiceProvider services, HttpClient client)
    {
        var options = services.GetRequiredService<IOptions<DownstreamOptions>>().Value;
        // La barra final hace que las rutas relativas ("api/prices/1") se sumen a la base.
        client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
    }
}
