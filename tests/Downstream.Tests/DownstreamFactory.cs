using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Downstream.Tests;

/// <summary>
/// Downstream en memoria. Cada prueba crea el suyo, así el estado del caos no se comparte.
/// </summary>
public sealed class DownstreamFactory : WebApplicationFactory<Program>
{
    public ManualTimeProvider Time { get; } = new();

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) =>
        builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(Time));

    public async Task ApplyChaosAsync(HttpClient client, object settings)
    {
        using var response = await client.PostAsJsonAsync("/chaos", settings);
        response.EnsureSuccessStatusCode();
    }
}
