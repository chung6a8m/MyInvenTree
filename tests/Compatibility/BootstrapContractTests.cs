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

    [Fact]
    public async Task RootOptions_MatchesPublicMetadata_WithoutDatabaseOrActorLookup()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Authentication:PublicOrigin"] = "https://localhost",
                    ["ConnectionStrings:MyInvenTree"] = "",
                    ["Private:Password"] = "private-setting-sentinel"
                })));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false
        });
        var ct = TestContext.Current.CancellationToken;
        foreach (var (route, hasContext) in new[]
        {
            ("/api/", false), ("/api/?context=True", true),
            ("/api/?context=1", true), ("/api/?context=true&context=false", false)
        })
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, route);
            request.Headers.TryAddWithoutValidation("Cookie", "sessionid=" + new string('a', 64));
            using var response = await client.SendAsync(request, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            Assert.True(response.Headers.CacheControl?.NoStore == true);
            Assert.False(response.Headers.Contains("Set-Cookie"));
            Assert.Equal(new[] { "GET", "HEAD", "OPTIONS" }, response.Content.Headers.Allow.Order());
            var raw = await response.Content.ReadAsStringAsync(ct);
            Assert.DoesNotContain("private-setting-sentinel", raw);
            var body = JsonNode.Parse(raw)!.AsObject();
            Assert.Equal(hasContext ? 5 : 4, body.Count);
            Assert.Equal("Info", body["name"]!.GetValue<string>());
            Assert.Equal("JSON endpoint for InvenTree server information.\n\nUse to confirm that the server is running, etc.",
                body["description"]!.GetValue<string>());
            Assert.Equal("application/json", Assert.Single(body["renders"]!.AsArray())!.GetValue<string>());
            Assert.Equal("application/json", Assert.Single(body["parses"]!.AsArray())!.GetValue<string>());
            Assert.False(body.ContainsKey("actions"));
            Assert.False(body.ContainsKey("model"));
            Assert.Equal(hasContext, body.ContainsKey("context"));
            if (hasContext) Assert.Empty(body["context"]!.AsObject());
        }
        using var head = new HttpRequestMessage(HttpMethod.Head, "/api/");
        using var headResponse = await client.SendAsync(head, ct);
        Assert.Equal(HttpStatusCode.OK, headResponse.StatusCode);
        Assert.Equal("application/json", headResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(new[] { "GET", "HEAD", "OPTIONS" }, headResponse.Content.Headers.Allow.Order());
        Assert.Empty(await headResponse.Content.ReadAsByteArrayAsync(ct));
        using var wrongHost = new HttpRequestMessage(HttpMethod.Options, "/api/");
        wrongHost.Headers.Host = "other.invalid";
        using var denied = await client.SendAsync(wrongHost, ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task AnonymousIcons_ExposeRealPinnedCatalogueAndAllowlistedAssetsWithoutDatabase()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Authentication:PublicOrigin"] = "https://localhost",
                    ["ConnectionStrings:MyInvenTree"] = ""
                })));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false
        });
        var ct = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/icons/");
        request.Headers.TryAddWithoutValidation("Cookie", "sessionid=" + new string('a', 64));
        using var response = await client.SendAsync(request, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
        var pack = Assert.Single(JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!.AsArray())!.AsObject();
        Assert.Equal("Tabler Icons", pack["name"]!.GetValue<string>());
        Assert.Equal("ti", pack["prefix"]!.GetValue<string>());
        var icons = pack["icons"]!.AsObject();
        Assert.Equal(4744, icons.Count);
        Assert.NotNull(icons["a-b-2"]!["variants"]!["outline"]);
        foreach (var (format, mime, magic) in new[]
        {
            ("woff2", "font/woff2", "wOF2"),
            ("woff", "font/woff", "wOFF"),
            ("truetype", "font/ttf", "\0\u0001\0\0")
        })
        {
            var url = pack["fonts"]![format]!.GetValue<string>();
            Assert.StartsWith("/static/tabler-icons/tabler-icons.", url);
            using var font = await client.GetAsync(url, ct);
            Assert.Equal(HttpStatusCode.OK, font.StatusCode);
            Assert.Equal(mime, font.Content.Headers.ContentType?.MediaType);
            var data = await font.Content.ReadAsByteArrayAsync(ct);
            Assert.True(data.Length > 100_000);
            Assert.Equal(magic, System.Text.Encoding.ASCII.GetString(data, 0, 4));
        }
        using var blocked = await client.GetAsync("/static/tabler-icons/icons.json", ct);
        Assert.Equal(HttpStatusCode.NotFound, blocked.StatusCode);
    }
}
