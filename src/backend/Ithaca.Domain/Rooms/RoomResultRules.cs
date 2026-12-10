namespace Ithaca.Domain.Rooms;

/// <summary>One card of a room's shared deck with the votes of the members who count (the present ones).</summary>
/// <param name="FilmId">The card's film (a close call recommends films like the ones said yes to, ADR-0034).</param>
/// <param name="Yes">Votes "right".</param>
/// <param name="No">Votes "left".</param>
/// <param name="Votes">All votes, "up" (seen it) included.</param>
public sealed record CardTally(Guid DeckItemId, Guid FilmId, int Position, double? Popularity, int Yes, int No, int Votes);

/// <summary>
/// One film of a taste room's result (ADR-0035): <paramref name="Match"/> 1–99 and up to
/// <see cref="RoomResultRules.MaxBlendBecause"/> TMDB ids of pooled films nearest to it ("Because the group loved …").
/// </summary>
public sealed record BlendPick(Guid FilmId, int Match, IReadOnlyList<int> BecauseTmdbIds);

/// <summary>
/// What a room decided: the picks are deck item ids, best first; then the recommended films (film ids, outside the deck),
/// best first, only on a close call (ADR-0034).
/// </summary>
public sealed record RoomVerdict(RoomResultKind Kind, IReadOnlyList<Guid> Picks)
{
    public IReadOnlyList<Guid> Recommendations { get; init; } = [];
}

/// <summary>
/// How the server decides a room (api-contract.md §6, BE-12). Only present members' votes count (owner, 2026-11-15).
/// <list type="bullet">
/// <item><b>Match:</b> every present member voted "right" on the same card; with several, the earliest in the deck.</item>
/// <item><b>Best compromise:</b> when every present member voted on every card without a match, or when the host
/// finishes. Cards with at least one "right" vote (owner, 2026-11-15), ranked by "right" votes, then fewer "left", then
/// TMDB popularity (unknown last), then deck position; the top <see cref="MaxCompromisePicks"/>. With recommendations
/// (<see cref="WithRecommendations"/>, ADR-0034) only the best card stays, followed by up to
/// <see cref="MaxRecommendations"/> films like the ones said yes to.</item>
/// </list>
/// </summary>
public static class RoomResultRules
{
    public const int MaxCompromisePicks = 3;

    /// <summary>Films outside the deck a close call may add after its best card (ADR-0034).</summary>
    public const int MaxRecommendations = 2;

    /// <summary>Films a taste room's result holds (ADR-0035).</summary>
    public const int MaxBlendPicks = 3;

    /// <summary>Pooled films named per blend pick (as solo By taste names loved films).</summary>
    public const int MaxBlendBecause = 2;

    /// <summary>The verdict a vote (or a member leaving) brings about, or null while swiping goes on.</summary>
    public static RoomVerdict? Due(IReadOnlyCollection<CardTally> cards, int memberCount) =>
        Match(cards, memberCount) ?? (EveryoneFinished(cards, memberCount) ? Compromise(cards) : null);

    /// <summary>The host ends swiping: the match if there is one, else the best compromise.</summary>
    public static RoomVerdict OnFinish(IReadOnlyCollection<CardTally> cards, int memberCount) =>
        Match(cards, memberCount) ?? Compromise(cards);

    public static RoomVerdict? Match(IReadOnlyCollection<CardTally> cards, int memberCount)
    {
        ArgumentNullException.ThrowIfNull(cards);
        if (memberCount < 1)
        {
            return null;
        }

        var match = cards.Where(c => c.Yes >= memberCount).OrderBy(c => c.Position).FirstOrDefault();
        return match is null ? null : new RoomVerdict(RoomResultKind.Match, [match.DeckItemId]);
    }

    /// <summary>Every present member voted on every card (an empty deck or room never counts as finished).</summary>
    public static bool EveryoneFinished(IReadOnlyCollection<CardTally> cards, int memberCount)
    {
        ArgumentNullException.ThrowIfNull(cards);
        return memberCount > 0 && cards.Count > 0 && cards.All(c => c.Votes >= memberCount);
    }

    public static RoomVerdict Compromise(IReadOnlyCollection<CardTally> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var picks = cards
            .Where(c => c.Yes > 0)
            .OrderByDescending(c => c.Yes)
            .ThenBy(c => c.No)
            .ThenByDescending(c => c.Popularity ?? double.NegativeInfinity)
            .ThenBy(c => c.Position)
            .Take(MaxCompromisePicks)
            .Select(c => c.DeckItemId)
            .ToList();
        return new RoomVerdict(RoomResultKind.Compromise, picks);
    }

    /// <summary>
    /// The host may deal another round (ADR-0034): the room holds a close call and its deck is under
    /// <see cref="Decks.Deck.RoomMaxItems"/>. The one rule behind <c>canExtend</c> and <c>POST …/extend</c>.
    /// </summary>
    public static bool CanExtend(RoomStatus status, RoomResultKind? kind, int dealt) =>
        status == RoomStatus.Result && kind == RoomResultKind.Compromise && dealt < Decks.Deck.RoomMaxItems;

    /// <summary>
    /// The host may refresh a taste room's blend (ADR-0036): the room holds a blend, isn't closed, and at least half its
    /// present members said "None of these" this round (<paramref name="rejects"/>: present members' rejections only). The
    /// one rule behind <c>canRefresh</c> and <c>POST …/result/refresh</c>.
    /// </summary>
    public static bool CanRefresh(RoomStatus status, RoomResultKind? kind, int rejects, int present) =>
        status == RoomStatus.Result && kind == RoomResultKind.Blend && present > 0 && rejects * 2 >= present;

    /// <summary>
    /// A close call with recommendations keeps its best card and adds them (at most <see cref="MaxRecommendations"/>). A
    /// match, a close call without picks, or no recommendations: the verdict as it was.
    /// </summary>
    public static RoomVerdict WithRecommendations(RoomVerdict verdict, IReadOnlyList<Guid> recommendations)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        ArgumentNullException.ThrowIfNull(recommendations);
        if (verdict.Kind != RoomResultKind.Compromise || verdict.Picks.Count == 0 || recommendations.Count == 0)
        {
            return verdict;
        }

        return new RoomVerdict(RoomResultKind.Compromise, [verdict.Picks[0]])
        {
            Recommendations = [.. recommendations.Distinct().Take(MaxRecommendations)],
        };
    }
}
