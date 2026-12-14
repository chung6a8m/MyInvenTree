using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace MyInvenTree.CompatibilityTests;

public sealed class BootstrapContractTests
{
    [Fact]
    public async Task AnonymousServerInfo_MatchesCapturedShape_WithoutPersistenceOrPrivateSettings()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Authentication:PublicOrigin"] = "https://localhost",
                    ["ConnectionStrings:MyInvenTree"] = "",
                    ["Private:Password"] = "private-setting-sentinel",
                    ["Bootstrap:InstanceName"] = "Compatibility test"
                })));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/");
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        request.Headers.TryAddWithoutValidation("Accept-Language", "en");
        // A syntactically valid but stale cookie must not resolve the DB.
        request.Headers.TryAddWithoutValidation("Cookie", "sessionid=" + new string('a', 64));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var raw = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("private-setting-sentinel", raw);
        var actual = JsonNode.Parse(raw)!.AsObject();
        var fixture = JsonNode.Parse(await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "boot-auth", "auth-bootstrap-01.json"),
            TestContext.Current.CancellationToken))!["expected"]!["body"]!.AsObject();
        Assert.Equal(fixture.Select(x => x.Key).OrderBy(x => x), actual.Select(x => x.Key).OrderBy(x => x));
        foreach (var key in new[] { "customize", "settings", "system_state" })
            Assert.Equal(fixture[key]!.AsObject().Select(x => x.Key).OrderBy(x => x),
                actual[key]!.AsObject().Select(x => x.Key).OrderBy(x => x));
        Assert.Equal(fixture["apiVersion"]!.GetValue<int>(), actual["apiVersion"]!.GetValue<int>());
        // The captured shape is retained, not the oracle's environment/capability values.
        Assert.Equal("MyInvenTree", actual["server"]!.GetValue<string>());
        Assert.Equal("Compatibility test", actual["instance"]!.GetValue<string>());
        Assert.False(actual["worker_running"]!.GetValue<bool>());
        Assert.False(actual["plugins_enabled"]!.GetValue<bool>());
        Assert.True(actual["plugins_install_disabled"]!.GetValue<bool>());
        Assert.False(actual["email_configured"]!.GetValue<bool>());
        Assert.False(actual["settings"]!["password_forgotten_enabled"]!.GetValue<bool>());
        Assert.False(actual["system_state"]!["cors_allow_all"]!.GetValue<bool>());
        Assert.Null(actual["django_admin"]);
        Assert.Null(actual["database"]);
        Assert.Null(actual["platform"]);
    }
}
