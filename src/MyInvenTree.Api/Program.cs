using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();

var app = builder.Build();

// Liveness checks the HTTP process only; future dependency checks belong to readiness.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();

app.Run();

// Expose the actual application entry point to WebApplicationFactory.
public partial class Program { }
