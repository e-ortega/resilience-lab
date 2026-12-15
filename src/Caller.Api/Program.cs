using Caller.Api.Downstream;
using Caller.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddDownstreamClients(builder.Configuration);

var app = builder.Build();

// Cualquier excepción no atrapada (por ejemplo, el Downstream cortó la conexión) sale como 500 ProblemDetails.
app.UseExceptionHandler();

app.MapCallerEndpoints();

app.Run();

// Expuesto por si las pruebas necesitan WebApplicationFactory<Program>.
public partial class Program;
