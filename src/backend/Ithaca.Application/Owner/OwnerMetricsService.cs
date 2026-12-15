using System.Security.Cryptography;
using System.Text;
using Ithaca.Application.Common;
using Ithaca.Domain.Rooms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Ithaca.Application.Owner;

/// <summary>
/// The owner's daily product metrics (ADR-0046): the counts of the OPS-24 metrics script, behind a key only
/// the server knows. Without the right key it answers <see cref="OwnerErrors.Hidden"/>, the 404 of any unknown address,
/// before it reads anything, so the endpoint can't be told apart from one that doesn't exist.
/// </summary>
public sealed class OwnerMetricsService(IAppDbContext db, IOptions<OwnerOptions> options, TimeProvider time)
{
    public const int MinDays = 1;
    public const int MaxDays = 90;

    public async Task<Result<OwnerMetricsDto>> GetAsync(string? key, int days, CancellationToken ct)
    {
        var settings = options.Value;
        if (!KeyMatches(settings.MetricsKey, key))
        {
            return OwnerErrors.Hidden;
        }

        if (days is < MinDays or > MaxDays)
        {
            return Error.Validation("days", $"Pick between {MinDays} and {MaxDays} days.");
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);
        var first = today.AddDays(1 - days);
        var from = StartOf(first, zone);
        var to = StartOf(today.AddDays(1), zone);

        // One query per column, each reading only the timestamps in the window; days are cut here, in the owner's zone.
        // Fine for an owner page opened a few times a day; move to SQL grouping if a column reaches millions of rows.
        var newUsers = await db.Users.Where(u => u.CreatedAt >= from && u.CreatedAt < to).Select(u => u.CreatedAt).ToListAsync(ct);
        var accounts = await db.Users.Where(u => u.CreatedAt >= from && u.CreatedAt < to && !u.IsAnonymous).Select(u => u.CreatedAt).ToListAsync(ct);
        var soloDecks = await db.Decks.Where(d => d.CreatedAt >= from && d.CreatedAt < to && d.UserId != null).Select(d => d.CreatedAt).ToListAsync(ct);
        var swipes = await db.Swipes.Where(s => s.CreatedAt >= from && s.CreatedAt < to).Select(s => s.CreatedAt).ToListAsync(ct);
        var moodQueries = await db.MoodQueries.Where(m => m.CreatedAt >= from && m.CreatedAt < to).Select(m => m.CreatedAt).ToListAsync(ct);
        var rooms = await db.Rooms.Where(r => r.CreatedAt >= from && r.CreatedAt < to).Select(r => r.CreatedAt).ToListAsync(ct);
        var roomsTwoPlus = await db.Rooms
            .Where(r => r.CreatedAt >= from && r.CreatedAt < to && db.RoomMembers.Count(m => m.RoomId == r.Id) >= 2)
            .Select(r => r.CreatedAt)
            .ToListAsync(ct);
        var votes = await db.Votes.Where(v => v.CreatedAt >= from && v.CreatedAt < to).Select(v => v.CreatedAt).ToListAsync(ct);
        var results = await db.Rooms
            .Where(r => r.DecidedAt >= from && r.DecidedAt < to)
            .Select(r => new { DecidedAt = r.DecidedAt!.Value, r.ResultKind })
            .ToListAsync(ct);
        var guests = await db.RoomMembers.Where(m => m.JoinedAt >= from && m.JoinedAt < to && m.GuestId != null).Select(m => m.JoinedAt).ToListAsync(ct);
        var imports = await db.ImportJobs.Where(j => j.CreatedAt >= from && j.CreatedAt < to).Select(j => j.CreatedAt).ToListAsync(ct);

        DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
        int Count(IEnumerable<DateTimeOffset> stamps, DateOnly day) => stamps.Count(at => Day(at) == day);

        var rows = Enumerable.Range(0, days)
            .Select(back => today.AddDays(-back))
            .Select(day => new OwnerMetricsDayDto(day, new OwnerMetricsCountsDto(
                Count(newUsers, day),
                Count(accounts, day),
                Count(soloDecks, day),
                Count(swipes, day),
                Count(moodQueries, day),
                Count(rooms, day),
                Count(roomsTwoPlus, day),
                Count(votes, day),
                Count(results.Select(r => r.DecidedAt), day),
                Count(results.Where(r => r.ResultKind == RoomResultKind.Match).Select(r => r.DecidedAt), day),
                Count(guests, day),
                Count(imports, day))))
            .ToList();

        var total = new OwnerMetricsCountsDto(
            rows.Sum(r => r.Counts.NewUsers),
            rows.Sum(r => r.Counts.Accounts),
            rows.Sum(r => r.Counts.SoloDecks),
            rows.Sum(r => r.Counts.Swipes),
            rows.Sum(r => r.Counts.MoodQueries),
            rows.Sum(r => r.Counts.Rooms),
            rows.Sum(r => r.Counts.RoomsTwoPlus),
            rows.Sum(r => r.Counts.Votes),
            rows.Sum(r => r.Counts.Results),
            rows.Sum(r => r.Counts.Matches),
            rows.Sum(r => r.Counts.Guests),
            rows.Sum(r => r.Counts.Imports));

        return new OwnerMetricsDto(settings.TimeZone, rows, total);
    }

    /// <summary>
    /// The key check: never true while no key is configured; compares hashes in constant time, so neither the time taken nor
    /// the key's length gives anything away.
    /// </summary>
    private static bool KeyMatches(string expected, string? given) =>
        expected.Length > 0
        && given is not null
        && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
            SHA256.HashData(Encoding.UTF8.GetBytes(given)));

    /// <summary>The instant <paramref name="day"/> starts in <paramref name="zone"/>.</summary>
    private static DateTimeOffset StartOf(DateOnly day, TimeZoneInfo zone)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(midnight, zone.GetUtcOffset(midnight)).ToUniversalTime();
    }
}
