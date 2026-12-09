using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ithaca.Application.Auth;
using Ithaca.Infrastructure.Email;
using Ithaca.Tests.Harness;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Users;

/// <summary>Soft email verification (api-contract.md §4) end to end on the real API with the Fake email sender.</summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed partial class EmailVerificationTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Password = "CorrectHorse1!";

    private readonly ShiftableClock _clock = new();
    private IthacaApiFactory _base = null!;
    private WebApplicationFactory<Program> _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _base = await IthacaApiFactory.StartAsync(postgres.ConnectionString);
        _factory = _base.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(_clock)));
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _base.DisposeAsync();
    }

    [Fact]
    public async Task Register_SendsVerificationEmail_AndStartsUnverified()
    {
        var (email, client) = await RegisterAsync("Lina");

        var message = Outbox.Sent.Single(m => m.To == email && m.Subject == "Verify your Ithaca email");
        message.Text.ShouldContain("Hi Lina,");
        message.Text.ShouldContain("expires in 24 hours");
        message.Text.ShouldContain("http://localhost:5273/verify-email?token=");
        message.Html.ShouldContain("http://localhost:5273/verify-email?token=");

        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct);
        me.GetProperty("emailVerified").GetBoolean().ShouldBeFalse();
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/profile", Ct);
        profile.GetProperty("emailVerified").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task VerifyEmail_WithValidToken_MarksAccountVerified_AndIsIdempotent()
    {
        var (email, client) = await RegisterAsync("Lina");
        var token = LatestToken(email);

        // Verification works even from an anonymous browser (e.g. clicking the link on another device).
        using var visitor = await BrowserClient.StartAsync(_factory, Ct);
        using var first = await visitor.PostAsJsonAsync("/api/auth/verify-email", new { token }, Ct);
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent, await first.Content.ReadAsStringAsync(Ct));

        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me", Ct);
        me.GetProperty("emailVerified").GetBoolean().ShouldBeTrue();
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/profile", Ct);
        profile.GetProperty("emailVerified").GetBoolean().ShouldBeTrue();

        using var second = await visitor.PostAsJsonAsync("/api/auth/verify-email", new { token }, Ct);
        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task VerifyEmail_ExpiredOrTamperedToken_IsInvalid()
    {
        var (email, _) = await RegisterAsync("Lina");
        var token = LatestToken(email);
        using var visitor = await BrowserClient.StartAsync(_factory, Ct);

        await ShouldBeInvalidAsync(await visitor.PostAsJsonAsync("/api/auth/verify-email", new { token = "not-a-valid-token" }, Ct));

        _clock.Offset = EmailVerificationTicket.Lifetime + TimeSpan.FromMinutes(1);
        try
        {
            await ShouldBeInvalidAsync(await visitor.PostAsJsonAsync("/api/auth/verify-email", new { token }, Ct));
        }
        finally
        {
            _clock.Offset = TimeSpan.Zero;
        }
    }

    [Fact]
    public async Task ResendVerification_RequiresUser_SendsWhenUnverified_AndNoopsWhenVerified()
    {
        using var anon = await BrowserClient.StartAsync(_factory, Ct);
        (await anon.PostAsync("/api/auth/resend-verification", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var (email, client) = await RegisterAsync("Lina");
        var countAfterRegister = Outbox.Sent.Count(m => m.To == email && m.Subject == "Verify your Ithaca email");
        countAfterRegister.ShouldBe(1);

        (await client.PostAsync("/api/auth/resend-verification", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Outbox.Sent.Count(m => m.To == email && m.Subject == "Verify your Ithaca email").ShouldBe(2);

        var token = LatestToken(email);
        (await client.PostAsJsonAsync("/api/auth/verify-email", new { token }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await client.PostAsync("/api/auth/resend-verification", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Outbox.Sent.Count(m => m.To == email && m.Subject == "Verify your Ithaca email").ShouldBe(2);
    }

    private FakeEmailSender Outbox => _factory.Services.GetRequiredService<FakeEmailSender>();

    private async Task<(string Email, HttpClient Client)> RegisterAsync(string displayName)
    {
        var email = BrowserClient.UniqueEmail();
        var client = await BrowserClient.StartAsync(_factory, Ct);
        (await client.PostAsJsonAsync("/api/auth/register", new { email, password = Password, displayName }, Ct)).EnsureSuccessStatusCode();
        return (email, client);
    }

    private string LatestToken(string email)
    {
        var message = Outbox.Sent.Last(m => m.To == email && m.Subject == "Verify your Ithaca email");
        return Uri.UnescapeDataString(TokenInLink().Match(message.Text).Groups[1].Value);
    }

    private static async Task ShouldBeInvalidAsync(HttpResponseMessage response)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync(Ct));
            (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("auth.invalid_verification_token");
        }
    }

    [GeneratedRegex(@"/verify-email\?token=(\S+)")]
    private static partial Regex TokenInLink();
}
