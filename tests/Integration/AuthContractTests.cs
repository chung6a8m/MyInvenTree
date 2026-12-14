using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyInvenTree.Infrastructure.Persistence;
using Testcontainers.PostgreSql;
using Xunit;

namespace MyInvenTree.IntegrationTests;

public sealed class AuthContractTests
{
    [Fact]
    public async Task AnonymousSessionMatchesCapturedContract()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:17-bookworm")
            .WithDatabase("myinventree").WithUsername("myinventree")
            .WithPassword(Guid.NewGuid().ToString("N")).Build();
        await postgres.StartAsync(ct);
        using var factory = new WebApplicationFactory<Program>();
        using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:MyInvenTree"] = postgres.GetConnectionString()
                })));
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>().Database.MigrateAsync(ct);
        }
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, HandleCookies = false, BaseAddress = new Uri("https://localhost")
        });
        using var response = await client.GetAsync("/api/auth/v1/auth/session", ct);
        var fixture = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "boot-auth", "auth-session-anonymous-01.json"), ct))!;
        Assert.Equal((HttpStatusCode)fixture["expected"]!["status"]!.GetValue<int>(), response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var actual = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.True(JsonNode.DeepEquals(fixture["expected"]!["body"], actual),
            "Anonymous session body does not match the reviewed upstream fixture.");
    }
}
