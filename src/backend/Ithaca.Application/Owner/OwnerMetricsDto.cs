namespace Ithaca.Application.Owner;

/// <summary>
/// The owner's daily product metrics (ADR-0046; the same counts as the OPS-24 metrics script): one row per
/// day, newest first, today included, cut in <see cref="TimeZone"/>; and the total over those days.
/// </summary>
public sealed record OwnerMetricsDto(string TimeZone, IReadOnlyList<OwnerMetricsDayDto> Days, OwnerMetricsCountsDto Total);

/// <summary>One day's counts.</summary>
public sealed record OwnerMetricsDayDto(DateOnly Day, OwnerMetricsCountsDto Counts);

/// <summary>
/// The counts for a day or a total. <see cref="NewUsers"/>: users created (anonymous starts plus new accounts; anonymous
/// users are deleted after 30 idle days, so older days undercount). <see cref="Accounts"/>: of those, the ones that are
/// accounts now. <see cref="SoloDecks"/>: Just swipe decks. <see cref="Swipes"/>: solo swipes; <see cref="Votes"/>: room
/// swipes. <see cref="MoodQueries"/>: By mood requests, solo and rooms. <see cref="Rooms"/>: rooms created;
/// <see cref="RoomsTwoPlus"/>: of those, rooms someone besides the host joined. <see cref="Results"/>: rooms that reached a
/// result that day; <see cref="Matches"/>: of those, a real match. <see cref="Guests"/>: guests who joined a room.
/// <see cref="Imports"/>: Letterboxd imports started.
/// </summary>
public sealed record OwnerMetricsCountsDto(
    int NewUsers,
    int Accounts,
    int SoloDecks,
    int Swipes,
    int MoodQueries,
    int Rooms,
    int RoomsTwoPlus,
    int Votes,
    int Results,
    int Matches,
    int Guests,
    int Imports);
