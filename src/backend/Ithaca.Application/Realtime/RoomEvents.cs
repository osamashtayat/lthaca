using Ithaca.Application.Rooms;

namespace Ithaca.Application.Realtime;

/// <summary>
/// Server → client event names on the room hub. Source of truth: <c>contracts/realtime-events.json</c>, which the
/// frontend imports directly; a test fails if these constants and that file differ. Add an event in BOTH (docs/realtime.md).
/// In Application (ADR-0025) because the services that publish after their commit choose the event.
/// </summary>
public static class RoomEvents
{
    public const string HubPath = "/hubs/rooms";

    public const string MemberJoined = "memberJoined";
    public const string MemberLeft = "memberLeft";
    public const string MemberReady = "memberReady";
    public const string RoomStarted = "roomStarted";
    public const string VoteCast = "voteCast";
    public const string DeckExtended = "deckExtended";
    public const string RoomMatched = "roomMatched";
    public const string ResultRejected = "resultRejected";
    public const string RoomWatching = "roomWatching";
    public const string RoomRematched = "roomRematched";
    public const string RoomClosed = "roomClosed";

    /// <summary>The SignalR group holding every connection of one room.</summary>
    public static string GroupFor(Guid roomId) => $"room:{roomId:N}";
}

/// <summary><c>memberJoined</c>: the new or returning member as everyone in the room sees them (ADR-0031).</summary>
public sealed record MemberJoinedEvent(Guid RoomId, Guid MemberId, RoomMemberDto Member);

/// <summary><c>memberLeft</c>: who left and who hosts now (null when no present members remain; ADR-0031).</summary>
public sealed record MemberLeftEvent(Guid RoomId, Guid MemberId, Guid? NewHostMemberId);

/// <summary><c>memberReady</c>.</summary>
public sealed record RoomMemberEvent(Guid RoomId, Guid MemberId);

/// <summary><c>roomStarted</c>: swiping began with <paramref name="DeckSize"/> cards dealt (ADR-0031).</summary>
public sealed record RoomStartedEvent(Guid RoomId, int DeckSize);

/// <summary><c>roomClosed</c>.</summary>
public sealed record RoomEvent(Guid RoomId);

/// <summary><c>voteCast</c>: room-public progress for the voter, never the vote's direction or verdict (ADR-0015, ADR-0031).</summary>
public sealed record VoteCastEvent(Guid RoomId, Guid DeckItemId, Guid MemberId, int VotedCount, int DeckSize);

/// <summary><c>deckExtended</c>: the first position of the new batch and the deck's new size (ADR-0031).</summary>
public sealed record DeckExtendedEvent(Guid RoomId, int FromPosition, int DeckSize);

/// <summary>
/// <c>roomMatched</c>: the matched film, or the compromise's or a taste blend's #1 (ADR-0035); null when the result has no
/// pick.
/// </summary>
public sealed record RoomMatchedEvent(Guid RoomId, int? TmdbId);

/// <summary>
/// <c>resultRejected</c> (ADR-0036): how many present members said "None of these" this round, of how many present; never
/// who. Published after a rejection is added or taken back (BE-28).
/// </summary>
public sealed record ResultRejectedEvent(Guid RoomId, int RejectCount, int MemberCount);

/// <summary><c>roomWatching</c> (ADR-0044): the film the host said the group is watching, one of the result's films.</summary>
public sealed record RoomWatchingEvent(Guid RoomId, int TmdbId);

/// <summary><c>roomRematched</c> (ADR-0044): the code of the room that runs this one back; members join it by code.</summary>
public sealed record RoomRematchedEvent(Guid RoomId, string Code);
