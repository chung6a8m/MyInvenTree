using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Api.Security;
using MyInvenTree.Api.Compatibility;
using MyInvenTree.Core.Contracts;

var grantCommand = args.Length > 0 && args[0] is "category-grant" or "part-grant" or "parameter-grant" or "company-grant" or "sourcing-grant";
var builder = WebApplication.CreateBuilder(grantCommand ? Array.Empty<string>() : args);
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
builder.Services.AddScoped<MyInvenTree.Infrastructure.Security.CategoryGrantManager>();
builder.Services.AddScoped<MyInvenTree.Infrastructure.Security.PartGrantManager>();
builder.Services.AddScoped<MyInvenTree.Infrastructure.Security.ParameterGrantManager>();
builder.Services.AddScoped<MyInvenTree.Infrastructure.Security.CompanyGrantManager>();
builder.Services.AddScoped<MyInvenTree.Infrastructure.Security.SourcingGrantManager>();
builder.Services.AddScoped<IOptionsMetadataProvider, PartCollectionMetadataProvider>();
builder.Services.AddScoped<LabelMetadataProvider>();
builder.Services.AddOptions<LabelMetadataSettings>()
    .BindConfiguration("Compatibility:LabelMetadata")
    .Validate(settings => settings.IsValid(), "Invalid label metadata configuration.")
    .ValidateOnStart();
builder.Services.AddOptions<PartSettings>().BindConfiguration("Compatibility:Part")
    .Validate(settings => settings.IsValid(), "Invalid Part policy.").ValidateOnStart();
var app = builder.Build();
if (grantCommand)
{
    Environment.ExitCode = args[0] switch
    {
        "company-grant" => await CompanyGrantCommand.RunAsync(app.Services, args[1..]),
        "sourcing-grant" => await SourcingGrantCommand.RunAsync(app.Services, args[1..]),
        _ => await CategoryGrantCommand.RunAsync(app.Services, args[1..], part: args[0] == "part-grant",
            parameter: args[0] == "parameter-grant")
    };
    await app.DisposeAsync();
    return;
}
app.UseMyInvenTreeFrontend();
app.UseMyInvenTreeSecurity();
app.MapMyInvenTreeAuthentication();
app.MapMyInvenTreeBootstrap();
app.MapMyInvenTreeOptions();
app.MapMyInvenTreeCategories();
app.MapMyInvenTreeParts();
app.MapMyInvenTreeParameters();
app.MapMyInvenTreeCompanies();
app.MapMyInvenTreeSourcing();

// Liveness checks the HTTP process only; future dependency checks belong to readiness.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous().WithMetadata(new SkipSessionAuthenticationMetadata());

app.Run();

// Expose the actual application entry point to WebApplicationFactory.
public partial class Program { }
