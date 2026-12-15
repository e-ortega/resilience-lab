using System.Net;
using Caller.Api.Downstream;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Caller.Tests;

/// <summary>
/// Prueba los clientes tal como se registran en la app (IHttpClientFactory + configuración),
/// cambiando solo el handler primario. Es el punto de partida para probar el pipeline de resiliencia
/// completo cuando exista.
/// </summary>
public class RegistrationTests
{
    [Fact]
    public async Task AddDownstreamClients_UsesConfiguredBaseUrl()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, new PriceDto("x", 1m, "USD", DateTimeOffset.UnixEpoch));
        using var provider = BuildProvider("http://localhost:5100", handler);

        await provider.GetRequiredService<IPricesClient>().GetPriceAsync("x", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(new Uri("http://localhost:5100/api/prices/x"), request.Uri);
    }

    [Fact]
    public void AddDownstreamClients_MissingBaseUrl_FailsValidation()
    {
        using var provider = BuildProvider(baseUrl: null, FakeHttpMessageHandler.Returning(HttpStatusCode.OK));

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IPricesClient>());
    }

    private static ServiceProvider BuildProvider(string? baseUrl, HttpMessageHandler handler)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Downstream:BaseUrl"] = baseUrl })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDownstreamClients(configuration);
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => handler));
        return services.BuildServiceProvider();
    }
}
