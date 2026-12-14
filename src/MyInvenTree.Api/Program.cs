using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();
// Resolve configuration only when a scope needs persistence. Liveness is DB-independent.
builder.Services.AddDbContext<MyInvenTreeDbContext>((services, options) =>
{
    var connectionString = services.GetRequiredService<IConfiguration>().GetConnectionString("MyInvenTree");
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("Configure ConnectionStrings:MyInvenTree before using persistence.");

    options.UseNpgsql(connectionString);
});

var app = builder.Build();

// Liveness checks the HTTP process only; future dependency checks belong to readiness.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();

app.Run();

// Expose the actual application entry point to WebApplicationFactory.
public partial class Program { }
