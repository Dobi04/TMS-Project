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

    /// <summary>Creates a real account with the role, because every request checks the account in the database.</summary>
    public async Task<(HttpClient Client, User User)> CreateUserAsync(Roles role)
    {
        var name = "t" + Guid.NewGuid().ToString("N")[..12];
        var user = new User { Username = name, Email = $"{name}@test.local", PasswordHash = "x", Role = role, IsEmailVerified = true };
        await WithDbAsync(async db =>
        {
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });

        using var scope = Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>().GenerateToken(user);
        var client = CreateHttpsClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, user);
    }

    public async Task<HttpClient> CreateClientAsAsync(Roles role) => (await CreateUserAsync(role)).Client;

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

    /// <summary>The number of next sends that fail, like a mail server that is down for a moment.</summary>
    public int FailuresLeft;

    /// <summary>Emails are sent in the background, so this waits for one to arrive.</summary>
    public async Task<string> WaitForCodeAsync(string email)
    {
        for (var i = 0; i < 100; i++)
        {
            var body = _sent.LastOrDefault(message => message.To == email).Body;
            if (body != null)
                return Regex.Match(body, "<b>([0-9]{6})</b>").Groups[1].Value;
            await Task.Delay(100);
        }
        throw new TimeoutException("The email was not sent.");
    }

    public Task SendEmailAsync(string toEmail, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Decrement(ref FailuresLeft) >= 0)
            throw new InvalidOperationException("Mail server is not available.");

        _sent.Enqueue((toEmail, htmlBody));
        return Task.CompletedTask;
    }
}
