using Ithaca.Application.Auth;
using Ithaca.Application.Films;
using Ithaca.Domain.Rooms;

namespace Ithaca.Application.Rooms;

/// <summary>
/// What a <c>RoomMember</c> is, as the room sees it: an account, or a guest. An anonymous user's membership (ADR-0039)
/// shows as <see cref="Guest"/>; the room never learns whether a guest has an anonymous user behind it.
/// </summary>
public enum RoomMemberKind
{
    User,
    Guest,
}

/// <summary>A <c>RoomMember</c> as everyone in the room sees it (never their hard nos or mood answers).</summary>
public sealed record RoomMemberDto(Guid Id, string DisplayName, RoomMemberKind Kind, bool IsHost, bool IsReady, DateTimeOffset JoinedAt);

/// <summary>A room as its members see it; <see cref="Me"/> is the caller.</summary>
public sealed record RoomDto(
    Guid Id,
    string Code,
    string Name,
    RoomMode Mode,
    RoomStatus Status,
    DateTimeOffset? StartsAt,
    DateTimeOffset CreatedAt,
    int DeckSize,
    int MaxMembers,
    RoomMemberDto Me,
    IReadOnlyList<RoomMemberDto> Members);

/// <summary>
/// <c>PUT /api/rooms/{code}/mood</c>: the caller, now ready. <see cref="TextIgnored"/> is true when their text wasn't a mood,
/// so only their chips were used; it is only ever sent to that member (ADR-0022). <see cref="TextUnavailable"/> is also true
/// when that was because we couldn't read the text right now (AI failure or the daily AI budget; BE-19).
/// </summary>
public sealed record RoomMoodDto(RoomMemberDto Member, bool TextIgnored, bool TextUnavailable);

/// <summary>What anyone with the link sees before joining.</summary>
public sealed record RoomPreviewDto(
    string Code,
    string Name,
    string HostDisplayName,
    RoomMode Mode,
    RoomStatus Status,
    int MemberCount,
    int MaxMembers);

/// <summary>How many cards one member has voted on.</summary>
public sealed record MemberProgressDto(Guid MemberId, int VotedCount);

/// <summary><c>GET /api/rooms/{code}/progress</c>.</summary>
public sealed record RoomProgressDto(RoomStatus Status, int DeckSize, IReadOnlyList<MemberProgressDto> Members);

/// <summary>Where a pick comes from (ADR-0034).</summary>
public enum RoomPickSource
{
    /// <summary>A card of the deck the group voted on.</summary>
    Deck,

    /// <summary>
    /// A film outside the deck, like the ones the group said yes to (ADR-0034), or a taste room's blend pick (ADR-0035);
    /// nobody voted on it.
    /// </summary>
    Recommended,
}

/// <summary>
/// A picked film. Names who said yes and who has seen it; only counts the noes (A7); a recommended pick has no votes.
/// <see cref="Reason"/> is the AI's one-liner from Wikidata facts and the vote counts (BE-13), null when there is none.
/// A taste room's blend pick (ADR-0035) has <see cref="Match"/> (1–99, closeness to the pooled taste) and
/// <see cref="Because"/> (1–2 pooled films nearest to it, never whose they are); other picks: null and empty.
/// </summary>
public sealed record RoomPickDto(
    int Rank,
    FilmSummaryDto Film,
    int YesCount,
    int NoCount,
    IReadOnlyList<Guid> Yes,
    IReadOnlyList<Guid> Seen,
    string? Reason,
    RoomPickSource Source,
    int? Match,
    IReadOnlyList<FilmSummaryDto> Because);

/// <summary>
/// Match: exactly one pick. Compromise: up to three deck picks, best first, or the best one and up to two recommended
/// (ADR-0034). Blend (a taste room, ADR-0035): up to three recommended films with <c>match</c> and <c>because</c>. <see cref="CanExtend"/>: the host may deal another round (a compromise, the room not closed, the deck
/// under its cap).
/// </summary>
/// <param name="Round">Blend: 1, plus one per host refresh (ADR-0036). Other kinds: 1.</param>
/// <param name="RejectCount">Blend: present members who said "None of these" this round. Other kinds: 0.</param>
/// <param name="CanRefresh">
/// Blend: the host may ask for other films now (at least half the present members said "None of these", the room not
/// closed; <c>RoomResultRules.CanRefresh</c>). The server's answer; the client shows the button to the host only. Other kinds: false.
/// </param>
/// <param name="MeRejected">Blend: the caller said "None of these" this round. Other kinds: false.</param>
/// <param name="WatchingTmdbId">The film the host said the group is watching, one of <see cref="Picks"/> (ADR-0044); null until then.</param>
/// <param name="NextRoomCode">The room that runs this one back, once the host made it (ADR-0044); null until then.</param>
public sealed record RoomResultDto(
    RoomResultKind Kind,
    IReadOnlyList<RoomPickDto> Picks,
    int MemberCount,
    DateTimeOffset DecidedAt,
    bool CanExtend,
    int Round,
    int RejectCount,
    bool CanRefresh,
    bool MeRejected,
    int? WatchingTmdbId,
    string? NextRoomCode);

/// <summary><c>POST /api/rooms/{code}/rematch</c>: the room that runs this one back (ADR-0044); everyone joins it by code.</summary>
public sealed record RoomRematchDto(string Code);
