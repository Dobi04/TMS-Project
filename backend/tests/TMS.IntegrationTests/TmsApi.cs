using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.MySql;
using TMS.Application.Interfaces.Communication;
using TMS.Application.Interfaces.Security;
using TMS.Domain.Entities;
using TMS.Domain.Enums;
using TMS.Infrastructure.Persistence;

namespace TMS.IntegrationTests;

[CollectionDefinition(Name)]
public class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "database";
}

/// <summary>Starts one real MySQL server for all tests and applies the migrations.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private readonly MySqlContainer _container = new MySqlBuilder("mysql:8.0").Build();

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var api = new TmsApi(ConnectionString);
        await api.WithDbAsync(db => db.Database.MigrateAsync());
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

/// <summary>The real API with only the email sender replaced. Each instance has its own rate limiter.</summary>
public sealed class TmsApi(string connectionString) : WebApplicationFactory<Program>
{
    public FakeEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:DefaultConnection", connectionString);
        builder.UseSetting("Jwt:Key", "integration-tests-only-key-0123456789");
        builder.UseSetting("Jwt:Issuer", "tests");
        builder.UseSetting("Jwt:Audience", "tests");
        builder.UseSetting("Jwt:ExpiresInMinutes", "5");
        builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<IEmailSender>(Emails)));
    }

    // The auth cookie is Secure, so the client must use https.
    public HttpClient CreateHttpsClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    public HttpClient CreateClientAs(Roles role)
    {
        using var scope = Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>()
            .GenerateToken(new User { Id = 1, Username = "test", Email = "test@test.local", Role = role });
        var client = CreateHttpsClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async Task WithDbAsync(Func<AppDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}

public sealed class FakeEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<(string To, string Body)> _sent = new();

    public int Count => _sent.Count;

    public string LastCodeFor(string email) =>
        Regex.Match(_sent.Last(message => message.To == email).Body, "<b>([0-9]{6})</b>").Groups[1].Value;

    public Task SendEmailAsync(string toEmail, string subject, string htmlBody)
    {
        _sent.Enqueue((toEmail, htmlBody));
        return Task.CompletedTask;
    }
}
