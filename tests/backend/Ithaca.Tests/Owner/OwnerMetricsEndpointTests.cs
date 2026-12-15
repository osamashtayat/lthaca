using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ithaca.Application.Owner;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Rooms;
using Ithaca.Domain.Users;
using Ithaca.Infrastructure.Identity;
using Ithaca.Infrastructure.Persistence;
using Ithaca.Tests.Harness;
using Microsoft.Extensions.DependencyInjection;

namespace Ithaca.Tests.Owner;

/// <summary>BE-35 (ADR-0046): the owner's metrics answer only with the server's key; everyone else gets a plain 404.</summary>
[Collection(DatabaseCollectionDefinition.Name)]
public sealed class OwnerMetricsEndpointTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Key = "owner-test-key-0123456789abcdef0123456789";
    private static readonly TimeZoneInfo Amman = TimeZoneInfo.FindSystemTimeZoneById("Asia/Amman");
    private IthacaApiFactory _factory = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() =>
        _factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString, new Dictionary<string, string> { ["Owner:MetricsKey"] = Key });

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong")]
    [InlineData(Key + "x")]
    public async Task Metrics_WithoutTheRightKey_AnswersLikeAnUnknownAddress(string? key)
    {
        var client = _factory.CreateClient();

        var hidden = await GetAsync(client, "/api/owner/metrics/14", key);
        var unknown = await GetAsync(client, "/api/no-such-endpoint", key);

        hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await BodyWithoutTraceIdAsync(hidden)).ShouldBe(await BodyWithoutTraceIdAsync(unknown));
        (await BodyWithoutTraceIdAsync(hidden)).ShouldContain("\"code\":\"not_found\"");
        hidden.Content.Headers.ContentType?.ToString().ShouldBe(unknown.Content.Headers.ContentType?.ToString());
        HeaderNames(hidden).ShouldBe(HeaderNames(unknown));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("91")]
    [InlineData("abc")]
    public async Task Metrics_WithABadNumberOfDays_Answers404EvenWithoutAKey(string days)
    {
        var response = await GetAsync(_factory.CreateClient(), $"/api/owner/metrics/{days}", key: null);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Metrics_WhenNoKeyIsConfigured_AnswersNotFoundEvenToAnEmptyKey()
    {
        await using var factory = await IthacaApiFactory.StartAsync(postgres.ConnectionString);

        var response = await GetAsync(factory.CreateClient(), "/api/owner/metrics/14", key: "");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Metrics_WithTheKey_CountsByDayInAmmanTime_NewestFirst_WithATotal()
    {
        var client = _factory.CreateClient();
        var before = await MetricsAsync(client, days: 2);

        // Just after midnight today and just before it, in Amman: the first counts today, the second yesterday.
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Amman).DateTime);
        var midnight = today.ToDateTime(TimeOnly.MinValue);
        var startOfToday = new DateTimeOffset(midnight, Amman.GetUtcOffset(midnight)).ToUniversalTime();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Users.Add(NewUser(startOfToday.AddMinutes(1), anonymous: false));
            db.Users.Add(NewUser(startOfToday.AddMinutes(-1), anonymous: true));
            await db.SaveChangesAsync(Ct);
        }

        var after = await MetricsAsync(client, days: 2);

        after.TimeZone.ShouldBe("Asia/Amman");
        after.Days.Select(d => d.Day).ShouldBe([today, today.AddDays(-1)]);
        (after.Days[0].Counts.NewUsers - before.Days[0].Counts.NewUsers).ShouldBe(1);
        (after.Days[0].Counts.Accounts - before.Days[0].Counts.Accounts).ShouldBe(1);
        (after.Days[1].Counts.NewUsers - before.Days[1].Counts.NewUsers).ShouldBe(1);
        (after.Days[1].Counts.Accounts - before.Days[1].Counts.Accounts).ShouldBe(0);
        after.Total.NewUsers.ShouldBe(after.Days.Sum(d => d.Counts.NewUsers));
        after.Total.Swipes.ShouldBe(after.Days.Sum(d => d.Counts.Swipes));
    }

    [Fact]
    public async Task Metrics_WithTheKey_CountsDecksRoomsAndGuests()
    {
        var client = _factory.CreateClient();
        var before = (await MetricsAsync(client, days: 1)).Days[0].Counts;
        var now = DateTimeOffset.UtcNow;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var host = NewUser(now, anonymous: false);
            db.Users.Add(host);
            db.Decks.Add(Deck.Create(host.Id, DeckSource.JustSwipe, moodQueryId: null, now));

            var alone = Room.Create(RoomCode.New(), "Alone", RoomMode.JustSwipe, null, now);
            var together = Room.Create(RoomCode.New(), "Together", RoomMode.JustSwipe, null, now);
            var guest = Guest.Create("Sam", now);
            db.Rooms.AddRange(alone, together);
            db.Guests.Add(guest);
            db.RoomMembers.AddRange(
                RoomMember.ForUser(alone.Id, host.Id, 1, now),
                RoomMember.ForUser(together.Id, host.Id, 1, now),
                RoomMember.ForGuest(together.Id, guest.Id, 2, now));
            await db.SaveChangesAsync(Ct);
        }

        var after = (await MetricsAsync(client, days: 1)).Days[0].Counts;

        (after.SoloDecks - before.SoloDecks).ShouldBe(1);
        (after.Rooms - before.Rooms).ShouldBe(2);
        (after.RoomsTwoPlus - before.RoomsTwoPlus).ShouldBe(1);
        (after.Guests - before.Guests).ShouldBe(1);
    }

    private static ApplicationUser NewUser(DateTimeOffset createdAt, bool anonymous)
    {
        var id = Guid.NewGuid();
        var email = anonymous ? null : $"owner-{id:N}@example.com";
        return new ApplicationUser
        {
            Id = id,
            UserName = id.ToString("N"),
            NormalizedUserName = id.ToString("N").ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email?.ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            DisplayName = "Owner test",
            CreatedAt = createdAt,
            IsAnonymous = anonymous,
            LastSeenAt = anonymous ? DateTimeOffset.UtcNow : null,
        };
    }

    private static async Task<OwnerMetricsDto> MetricsAsync(HttpClient client, int days)
    {
        var response = await GetAsync(client, $"/api/owner/metrics/{days}", Key);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<OwnerMetricsDto>(JsonSerializerOptions.Web, Ct))!;
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (key is not null)
        {
            request.Headers.Add("X-Owner-Key", key);
        }

        return await client.SendAsync(request, Ct);
    }

    private static async Task<string> BodyWithoutTraceIdAsync(HttpResponseMessage response)
    {
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!.AsObject();
        body.Remove("traceId");
        return body.ToJsonString();
    }

    private static string[] HeaderNames(HttpResponseMessage response) =>
        response.Headers.Concat(response.Content.Headers).Select(h => h.Key).Order(StringComparer.OrdinalIgnoreCase).ToArray();
}
