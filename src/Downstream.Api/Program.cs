using System.Text.Json;
using System.Text.Json.Serialization;
using Downstream.Api.Chaos;
using Downstream.Api.Orders;
using Downstream.Api.Prices;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower)));
builder.Services.AddProblemDetails();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ChaosState>();
builder.Services.AddSingleton<AttemptStats>();
builder.Services.AddSingleton<OrderStore>();

var app = builder.Build();

// Va después del routing implícito, así sabe la plantilla de ruta para agrupar los contadores.
app.UseMiddleware<ChaosMiddleware>();

app.MapPrices();
app.MapOrders();
app.MapChaos();

app.Run();

// Expuesto para WebApplicationFactory en Downstream.Tests.
public partial class Program;
