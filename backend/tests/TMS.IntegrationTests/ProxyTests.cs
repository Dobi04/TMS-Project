using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TMS.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class ProxyTests(DatabaseFixture database)
{
    private const string Proxy = "10.0.0.1";

    [Theory]
    [InlineData("ForwardedHeaders:KnownProxies:0", Proxy)]
    [InlineData("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/24")]
    public async Task TrustedProxy_GivesEachVisitorTheirOwnLoginLimitAndAuditAddress(string setting, string value)
    {
        await using var api = new TmsApi(database.ConnectionString);
        var client = CreateClient(api, connectingFrom: Proxy, (setting, value));
        var username = "p" + Guid.NewGuid().ToString("N")[..12];

        for (var i = 0; i < 10; i++)
            await LoginAsync(client, "203.0.113.1");

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "203.0.113.2", username));
        await api.WithDbAsync(async db =>
            Assert.Equal("203.0.113.2", (await db.AuditLogs.SingleAsync(log => log.Username == username)).IpAddress));
    }

    [Fact]
    public async Task FakedHeader_FromAnyoneElse_DoesNotAvoidTheLoginLimit()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var client = CreateClient(api, connectingFrom: "198.51.100.7", ("ForwardedHeaders:KnownProxies:0", Proxy));

        for (var i = 0; i < 10; i++)
            await LoginAsync(client, $"203.0.113.{i}");

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "203.0.113.99"));
    }

    [Theory]
    [InlineData("https://tms.example.com", true)]
    [InlineData("http://localhost:5173", false)]
    public async Task Cors_AllowsOnlyTheConfiguredOrigin(string origin, bool allowed)
    {
        await using var api = new TmsApi(database.ConnectionString);
        var client = CreateClient(api, connectingFrom: Proxy, ("Cors:AllowedOrigins:0", "https://tms.example.com"));
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Add("Origin", origin);

        var response = await client.SendAsync(request);

        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private static HttpClient CreateClient(TmsApi api, string connectingFrom, (string Key, string Value) setting) =>
        api.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(setting.Key, setting.Value);
            builder.ConfigureServices(services =>
                services.AddSingleton<IStartupFilter>(new ConnectingAddress(IPAddress.Parse(connectingFrom))));
        }).CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task<HttpStatusCode> LoginAsync(HttpClient client, string forwardedFor, string username = "nobody")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = JsonContent.Create(new { username, password = "x" })
        };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return (await client.SendAsync(request)).StatusCode;
    }

    /// <summary>The test server has no network connection, so the connecting address is set here.</summary>
    private sealed class ConnectingAddress(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = address;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
