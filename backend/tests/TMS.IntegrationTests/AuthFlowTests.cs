using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace TMS.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class AuthFlowTests(DatabaseFixture database)
{
    private const string Password = "Password1!";

    [Fact]
    public async Task RegisterVerifyAndLogin_SetsProtectedCookie()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var client = api.CreateHttpsClient();
        var name = await RegisterAsync(client);
        var verify = await VerifyAsync(client, name, api.Emails.LastCodeFor(Email(name)));
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);

        var login = await client.PostAsJsonAsync("/api/auth/login", new { username = name, password = Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.DoesNotContain("authtoken=;", cookie);

        var me = await client.GetFromJsonAsync<Dictionary<string, string?>>("/api/auth/me");
        Assert.Equal(name, me!["username"]);
        Assert.Equal("Guest", me["role"]);
    }

    [Fact]
    public async Task FiveWrongCodes_BlockTheCorrectCodeAndNewCodes()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var client = api.CreateHttpsClient();
        var name = await RegisterAsync(client);
        var code = api.Emails.LastCodeFor(Email(name));
        var wrongCode = code == "000000" ? "111111" : "000000";

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await VerifyAsync(client, name, wrongCode)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyAsync(client, name, code)).StatusCode);
        await client.PostAsJsonAsync("/api/auth/resend-code", new { email = Email(name) });
        Assert.Equal(1, api.Emails.Count);
        await api.WithDbAsync(async db => Assert.False(await db.Users.AnyAsync(user => user.Username == name)));
    }

    [Fact]
    public async Task ParallelWrongCodes_CannotExceedTheLimit()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var client = api.CreateHttpsClient();
        var name = await RegisterAsync(client);
        var code = api.Emails.LastCodeFor(Email(name));
        var wrongCode = code == "000000" ? "111111" : "000000";

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => VerifyAsync(client, name, wrongCode)));

        await api.WithDbAsync(async db => Assert.Equal(
            5, (await db.PendingUserRegistrations.SingleAsync(pending => pending.Username == name)).FailedVerificationAttempts));
    }

    [Fact]
    public async Task TooManyLoginRequests_AreRateLimited()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var client = api.CreateHttpsClient();
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 11; i++)
            statuses.Add((await client.PostAsJsonAsync("/api/auth/login", new { username = "nobody", password = "x" })).StatusCode);

        Assert.All(statuses.Take(10), status => Assert.Equal(HttpStatusCode.Unauthorized, status));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[10]);
    }

    [Fact]
    public async Task ReloadingThePage_DoesNotUseUpTheLoginLimit()
    {
        await using var api = new TmsApi(database.ConnectionString);
        var client = api.CreateHttpsClient();

        for (var i = 0; i < 15; i++)
            (await client.GetAsync("/api/auth/me")).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "nobody", password = "x" });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    private static string Email(string name) => $"{name}@test.local";

    private static async Task<string> RegisterAsync(HttpClient client)
    {
        var name = "u" + Guid.NewGuid().ToString("N")[..12];
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Test", surname = "User", username = name, email = Email(name), password = Password
        });
        response.EnsureSuccessStatusCode();
        return name;
    }

    private static Task<HttpResponseMessage> VerifyAsync(HttpClient client, string name, string code) =>
        client.PostAsJsonAsync("/api/auth/verify-email", new { email = Email(name), code });
}
