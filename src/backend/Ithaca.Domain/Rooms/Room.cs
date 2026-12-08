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

    /// <summary>New members may join in the lobby and while swiping ("late arrivals can still hop in"), not once finished or closed.</summary>
    public bool AcceptsJoins => AcceptsJoinsIn(Status);

    /// <summary>The join rule for a status alone (for reads that project the status instead of loading the room).</summary>
    public static bool AcceptsJoinsIn(RoomStatus status) => status is RoomStatus.Lobby or RoomStatus.Swiping;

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
        ResultMembers = [];
        ResultVotes = [];
        ResultReasons = null;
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
