using Ithaca.Domain.Common;
using Ithaca.Domain.Decks;
using Ithaca.Domain.Errors;

namespace Ithaca.Domain.Rooms;

/// <summary>
/// A group session joined by link or code (glossary: <c>Room</c>). Its people are <see cref="RoomMember"/>s, at most
/// <see cref="MaxMembers"/> at a time. The host isn't stored: it is the member who has been in the room longest
/// (earliest <see cref="RoomMember.JoinedAt"/>, then id), so the creator hosts while present and hosting passes on when they leave.
/// </summary>
public sealed class Room
{
    public const int NameMaxLength = 40;

    /// <summary>"ADMIT 2–8".</summary>
    public const int MaxMembers = 8;

    private Room(string code, string name, RoomMode mode, DateTimeOffset? startsAt, DateTimeOffset now)
    {
        Id = SequentialGuid.NewV7(now);
        Code = code;
        Name = name;
        Mode = mode;
        Status = RoomStatus.Lobby;
        StartsAt = startsAt;
        CreatedAt = now;
    }

    /// <summary>For persistence materialization only.</summary>
    private Room()
    {
        Code = "";
        Name = "";
    }

    public Guid Id { get; private set; }

    /// <summary>Upper case, unique (<see cref="RoomCode"/>).</summary>
    public string Code { get; private set; }

    public string Name { get; private set; }

    public RoomMode Mode { get; private set; }

    public RoomStatus Status { get; private set; }

    public DateTimeOffset? StartsAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Set once the room is decided (BE-12); kept when the room is closed afterwards.</summary>
    public RoomResultKind? ResultKind { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>The picked deck items, best first: one for a match, up to <see cref="RoomResultRules.MaxCompromisePicks"/> for a compromise.</summary>
    public Guid[] ResultPicks { get; private set; } = [];

    /// <summary>
    /// Films outside the deck recommended on a close call, best first, after <see cref="ResultPicks"/> (ADR-0034); empty
    /// otherwise.
    /// </summary>
    public Guid[] ResultRecommendations { get; private set; } = [];

    /// <summary>
    /// A taste room's blend (ADR-0035): each pick's match (1–99), aligned with <see cref="ResultRecommendations"/>; empty
    /// otherwise.
    /// </summary>
    public int[] ResultMatches { get; private set; } = [];

    /// <summary>
    /// A taste room's blend: <see cref="RoomResultRules.MaxBlendBecause"/> slots per pick, in pick order, each the TMDB id
    /// of a pooled film nearest to that pick or 0 when there is none; empty otherwise.
    /// </summary>
    public int[] ResultBecause { get; private set; } = [];

    /// <summary>A taste room's blend: 1, plus one per host refresh (ADR-0036); 1 for every other result.</summary>
    public int ResultRound { get; private set; } = 1;

    /// <summary>
    /// A taste room's blend: every film shown in any round, first round first (ADR-0036), so a refresh never repeats one;
    /// empty otherwise.
    /// </summary>
    public Guid[] ResultShownFilms { get; private set; } = [];

    /// <summary>The members present when the room was decided: whose votes the result shows, so it doesn't change when people leave.</summary>
    public Guid[] ResultMembers { get; private set; } = [];

    /// <summary>
    /// The votes on the picks that the decision saw. The result shows only these, so a vote that was in flight when the
    /// room was decided (committed just after) can't change it.
    /// </summary>
    public Guid[] ResultVotes { get; private set; } = [];

    /// <summary>
    /// One reason per pick, aligned with <see cref="ResultPicks"/> then <see cref="ResultRecommendations"/> (null where there is none), written once by the AI after
    /// the decision (BE-13). Null until then, so everyone in the room sees the same reasons.
    /// </summary>
    public string?[]? ResultReasons { get; private set; }

    /// <summary>
    /// The film the host said the group is watching (ADR-0044), one of the result's films; null until then. Cleared when the
    /// result changes (an extend or a refresh).
    /// </summary>
    public Guid? WatchingFilmId { get; private set; }

    /// <summary>The room this one runs back (ADR-0044), or null. At most one room runs back a given room.</summary>
    public Guid? PreviousRoomId { get; private set; }

    /// <summary>New members may join in the lobby and while swiping ("late arrivals can still hop in"), not once finished or closed.</summary>
    public bool AcceptsJoins => AcceptsJoinsIn(Status);

    /// <summary>The join rule for a status alone (for reads that project the status instead of loading the room).</summary>
    public static bool AcceptsJoinsIn(RoomStatus status) => status is RoomStatus.Lobby or RoomStatus.Swiping;

    /// <summary>
    /// Someone with an earlier membership may also come back once the room is decided, to read the result (ADR-0042);
    /// never into a closed room.
    /// </summary>
    public static bool AcceptsReturnsIn(RoomStatus status) => AcceptsJoinsIn(status) || status == RoomStatus.Result;

    public static Room Create(string code, string name, RoomMode mode, DateTimeOffset? startsAt, DateTimeOffset now)
    {
        if (RoomCode.Normalize(code) != code)
        {
            throw new DomainException(ErrorCodes.Validation, "The room code is malformed.", "code");
        }

        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > NameMaxLength)
        {
            throw new DomainException(ErrorCodes.Validation, $"name must be 1-{NameMaxLength} characters.", "name");
        }

        if (!Enum.IsDefined(mode))
        {
            throw new DomainException(ErrorCodes.Validation, "Unknown room mode.", "mode");
        }

        return new Room(code, trimmed, mode, startsAt, now);
    }

    /// <summary>
    /// The host runs the room back (ADR-0044): a new lobby with this room's name and mode, linked to this room so its deal
    /// can leave out the films this room was shown. Only a decided room that isn't closed (the caller's check).
    /// </summary>
    public Room RunBack(string code, DateTimeOffset now)
    {
        if (Status != RoomStatus.Result)
        {
            throw new DomainException(ErrorCodes.Validation, "Only a decided room can be run back.");
        }

        var next = Create(code, Name, Mode, startsAt: null, now);
        next.PreviousRoomId = Id;
        return next;
    }

    /// <summary>
    /// The host names the film the group is watching (ADR-0044); that it is one of the result's films is the caller's check.
    /// False when it was already that film (nothing changed, nothing to announce). Only a decided room that isn't closed.
    /// </summary>
    public bool Watch(Guid filmId)
    {
        if (Status != RoomStatus.Result || filmId == Guid.Empty)
        {
            throw new DomainException(ErrorCodes.Validation, "Only a decided room's film can be the one the group is watching.");
        }

        if (WatchingFilmId == filmId)
        {
            return false;
        }

        WatchingFilmId = filmId;
        return true;
    }

    /// <summary>The host starts swiping. False unless the room was in the lobby (nothing changed).</summary>
    public bool Start()
    {
        if (Status != RoomStatus.Lobby)
        {
            return false;
        }

        Status = RoomStatus.Swiping;
        return true;
    }

    /// <summary>
    /// Records the room's result and ends swiping. False unless the room was swiping (nothing changed): a room is decided
    /// once per round (<see cref="Reopen"/> starts another, ADR-0034).
    /// </summary>
    public bool Decide(RoomVerdict verdict, IReadOnlyCollection<Guid> memberIds, IEnumerable<Guid> voteIds, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        ArgumentNullException.ThrowIfNull(memberIds);
        ArgumentNullException.ThrowIfNull(voteIds);
        var valid = verdict.Kind switch
        {
            RoomResultKind.Match => verdict.Picks.Count == 1 && verdict.Recommendations.Count == 0,
            RoomResultKind.Compromise => verdict.Recommendations.Count == 0
                ? verdict.Picks.Count <= RoomResultRules.MaxCompromisePicks
                : verdict.Picks.Count == 1 && verdict.Recommendations.Count <= RoomResultRules.MaxRecommendations,
            _ => false,
        };
        if (!valid || memberIds.Count == 0)
        {
            throw new DomainException(
                ErrorCodes.Validation,
                "A match has one pick; a compromise at most three, or one with up to two recommendations; and someone decided.");
        }

        if (Status != RoomStatus.Swiping)
        {
            return false;
        }

        Status = RoomStatus.Result;
        ResultKind = verdict.Kind;
        DecidedAt = now;
        ResultPicks = [.. verdict.Picks];
        ResultRecommendations = [.. verdict.Recommendations];
        ResultMembers = [.. memberIds];
        ResultVotes = [.. voteIds];
        return true;
    }

    /// <summary>
    /// A taste room goes straight from the lobby to its result (ADR-0035): <paramref name="picks"/> best first, stored as
    /// films outside any deck. False unless the room is a taste room in the lobby (nothing changed).
    /// </summary>
    public bool Blend(IReadOnlyList<BlendPick> picks, IReadOnlyCollection<Guid> memberIds, DateTimeOffset now)
    {
        ValidateBlend(picks, memberIds);

        if (Mode != RoomMode.Taste || Status != RoomStatus.Lobby)
        {
            return false;
        }

        Status = RoomStatus.Result;
        ResultKind = RoomResultKind.Blend;
        ResultRound = 1;
        ResultShownFilms = [];
        StoreBlend(picks, memberIds, now);
        return true;
    }

    /// <summary>
    /// The host refreshes a taste room's blend (ADR-0036): <paramref name="picks"/> (films the room hasn't been shown, the
    /// caller's check) replace the result and start the next round. False unless the room holds a blend and isn't closed
    /// (nothing changed). Whether enough members asked is <see cref="RoomResultRules.CanRefresh"/>, the caller's.
    /// </summary>
    public bool Refresh(IReadOnlyList<BlendPick> picks, IReadOnlyCollection<Guid> memberIds, DateTimeOffset now)
    {
        ValidateBlend(picks, memberIds);
        if (picks.Count == 0 || picks.Any(p => ResultShownFilms.Contains(p.FilmId) || ResultRecommendations.Contains(p.FilmId)))
        {
            throw new DomainException(ErrorCodes.Validation, "A refresh brings at least one film the room hasn't been shown.");
        }

        if (Status != RoomStatus.Result || ResultKind != RoomResultKind.Blend)
        {
            return false;
        }

        ResultRound++;
        StoreBlend(picks, memberIds, now);
        return true;
    }

    private static void ValidateBlend(IReadOnlyList<BlendPick> picks, IReadOnlyCollection<Guid> memberIds)
    {
        ArgumentNullException.ThrowIfNull(picks);
        ArgumentNullException.ThrowIfNull(memberIds);
        if (picks.Count > RoomResultRules.MaxBlendPicks || memberIds.Count == 0
            || picks.Any(p => p.BecauseTmdbIds.Count > RoomResultRules.MaxBlendBecause || p.BecauseTmdbIds.Any(id => id <= 0))
            || picks.DistinctBy(p => p.FilmId).Count() != picks.Count)
        {
            throw new DomainException(ErrorCodes.Validation, $"A blend has at most {RoomResultRules.MaxBlendPicks} distinct films, each with up to {RoomResultRules.MaxBlendBecause} pooled films, and someone decided.");
        }
    }

    private void StoreBlend(IReadOnlyList<BlendPick> picks, IReadOnlyCollection<Guid> memberIds, DateTimeOffset now)
    {
        DecidedAt = now;
        ResultRecommendations = [.. picks.Select(p => p.FilmId)];
        ResultShownFilms = [.. ResultShownFilms, .. ResultRecommendations];
        ResultMatches = [.. picks.Select(p => p.Match)];
        ResultBecause = [.. picks.SelectMany(p => p.BecauseTmdbIds.Concat(Enumerable.Repeat(0, RoomResultRules.MaxBlendBecause - p.BecauseTmdbIds.Count)))];
        ResultMembers = [.. memberIds];
        WatchingFilmId = null; // new films: the group hasn't picked one of them yet (ADR-0044)
    }

    /// <summary>
    /// Stores the reasons for the picks, one per pick in pick order. False when they were already stored (nothing
    /// changed): the first writer wins, so a room's reasons never change once shown.
    /// </summary>
    public bool Explain(IReadOnlyList<string?> reasons)
    {
        ArgumentNullException.ThrowIfNull(reasons);
        if (ResultKind is null || reasons.Count != ResultPicks.Length + ResultRecommendations.Length || reasons.Any(r => r is not null && PickReason.Clean(r) != r))
        {
            throw new DomainException(ErrorCodes.Validation, "A decided room gets one trimmed reason (or none) per pick.");
        }

        if (ResultReasons is not null)
        {
            return false;
        }

        ResultReasons = [.. reasons];
        return true;
    }

    /// <summary>
    /// The host extends a close call (ADR-0034): swiping again, the result cleared; the deal and the deck cap are the
    /// caller's. False unless the room holds a compromise (nothing changed): a match or a closed room stays as it is.
    /// </summary>
    public bool Reopen()
    {
        if (Status != RoomStatus.Result || ResultKind != RoomResultKind.Compromise)
        {
            return false;
        }

        Status = RoomStatus.Swiping;
        ResultKind = null;
        DecidedAt = null;
        ResultPicks = [];
        ResultRecommendations = [];
        ResultMatches = [];
        ResultBecause = [];
        ResultRound = 1;
        ResultShownFilms = [];
        ResultMembers = [];
        ResultVotes = [];
        ResultReasons = null;
        WatchingFilmId = null;
        return true;
    }

    /// <summary>Ends the room for everyone. False when it was already closed (nothing changed, nothing to announce).</summary>
    public bool Close(DateTimeOffset now)
    {
        if (Status == RoomStatus.Closed)
        {
            return false;
        }

        Status = RoomStatus.Closed;
        ClosedAt = now;
        return true;
    }
}
