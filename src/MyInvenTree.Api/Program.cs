using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Api.Security;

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

builder.Services.AddMyInvenTreeAuthentication();
var app = builder.Build();
app.UseRouting();
// IP-only endpoint limits run before authentication can query PostgreSQL.
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.Use(AuthTransport.ValidateUnsafeRequest);
app.MapMyInvenTreeAuthentication();

// Liveness checks the HTTP process only; future dependency checks belong to readiness.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous().WithMetadata(new SkipSessionAuthenticationMetadata());

app.Run();

// Expose the actual application entry point to WebApplicationFactory.
public partial class Program { }
