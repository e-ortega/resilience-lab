namespace Downstream.Api.Chaos;

public static class ChaosEndpoints
{
    public static IEndpointRouteBuilder MapChaos(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/chaos");

        group.MapGet("/", (ChaosState chaos) => Results.Ok(chaos.Describe()));

        group.MapPost("/", (ChaosSettings settings, ChaosState chaos, ILogger<ChaosState> logger) =>
        {
            var errors = settings.Validate();
            if (errors.Count > 0)
                return Results.ValidationProblem(errors);

            chaos.Apply(settings);
            logger.LogInformation("Modo de caos cambiado a {Mode}", settings.Mode);
            return Results.Ok(chaos.Describe());
        });

        group.MapGet("/stats", (AttemptStats stats, Orders.OrderStore orders) =>
            Results.Ok(new { attempts = stats.Snapshot(), orders = orders.Snapshot() }));

        group.MapGet("/stats/keys/{key}", (string key, AttemptStats stats) =>
            Results.Ok(new { idempotencyKey = key, attempts = stats.AttemptsForKey(key) }));

        group.MapPost("/stats/reset", (AttemptStats stats, Orders.OrderStore orders) =>
        {
            stats.Reset();
            orders.ResetCounters();
            return Results.NoContent();
        });

        return app;
    }
}
