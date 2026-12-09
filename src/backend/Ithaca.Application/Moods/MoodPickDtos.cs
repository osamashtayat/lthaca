using System.ComponentModel.DataAnnotations;
using Ithaca.Application.Films;
using Ithaca.Domain.Moods;

namespace Ithaca.Application.Moods;

/// <summary>
/// "Not quite": steer a mood's picks with a <see cref="Nudge"/>, a few words, or both (ADR-0038). At least one is
/// required (400 <c>errors.nudge</c>). <see cref="Text"/> goes through the same guard as the mood text (ADR-0022).
/// </summary>
public sealed record RefineMoodRequest(
    MoodNudge? Nudge,
    [MaxLength(MoodQuery.TextMaxLength)] string? Text);

/// <summary>One picked film and why it fits. <see cref="Reason"/> is null when we couldn't get one (ADR-0038).</summary>
public sealed record MoodPickDto(FilmDto Film, string? Reason);

/// <summary>
/// One round of picks: turn 1 answers the mood, each later turn answers a refine. <see cref="FeedbackIgnored"/> is true when
/// the refine text wasn't used (not a mood, or we couldn't read it); the nudge, if any, still was. The text itself is
/// never sent back. <see cref="ReasonsUnavailable"/> is true when the picks come from our own order without reasons.
/// </summary>
public sealed record MoodTurnDto(
    int Index,
    MoodNudge? Nudge,
    bool FeedbackIgnored,
    bool ReasonsUnavailable,
    IReadOnlyList<MoodPickDto> Picks);

/// <summary>
/// A by-mood session (ADR-0038): the mood as asked and every turn so far, oldest first; the last one is current.
/// <see cref="CanRefine"/> is false once <see cref="MaxTurns"/> turns exist.
/// </summary>
public sealed record MoodPicksDto(
    Guid Id,
    MoodQueryDto Mood,
    IReadOnlyList<MoodTurnDto> Turns,
    int MaxTurns,
    bool CanRefine);
