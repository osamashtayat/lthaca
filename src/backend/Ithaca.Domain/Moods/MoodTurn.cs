using Ithaca.Domain.Common;
using Ithaca.Domain.Errors;

namespace Ithaca.Domain.Moods;

/// <summary>
/// One round of by-mood picks (glossary: <c>MoodTurn</c>, ADR-0038): up to <see cref="MaxPicks"/> films in order, each with a
/// reason or none, and what asked for them. Turn 1 answers the <see cref="MoodQuery"/>; each refine adds the next turn, up to
/// <see cref="MaxTurns"/>. <see cref="FeedbackText"/> is the person's own words, kept only so later turns can read them; it
/// is never logged or sent back (ADR-0022), and is null when it wasn't a mood (<see cref="FeedbackIgnored"/>).
/// </summary>
public sealed class MoodTurn
{
    public const int MaxTurns = 4;
    public const int MaxPicks = 3;

    private MoodTurn(DateTimeOffset now)
    {
        Id = SequentialGuid.NewV7(now);
        CreatedAt = now;
    }

    /// <summary>For persistence materialization only.</summary>
    private MoodTurn()
    {
    }

    public Guid Id { get; private set; }

    public Guid MoodQueryId { get; private set; }

    /// <summary>1 for the first picks, then one more per refine.</summary>
    public int Index { get; private set; }

    public MoodNudge? Nudge { get; private set; }

    public string? FeedbackText { get; private set; }

    public bool FeedbackIgnored { get; private set; }

    /// <summary>The picks came from our own order, without reasons (the AI couldn't help).</summary>
    public bool ReasonsUnavailable { get; private set; }

    /// <summary>The picked films, best first.</summary>
    public Guid[] FilmIds { get; private set; } = [];

    /// <summary>One per film in <see cref="FilmIds"/>; an empty string means no reason.</summary>
    public string[] Reasons { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public static MoodTurn Create(
        Guid moodQueryId,
        int index,
        MoodNudge? nudge,
        string? feedbackText,
        bool feedbackIgnored,
        IReadOnlyList<(Guid FilmId, string? Reason)> picks,
        bool reasonsUnavailable,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(picks);
        if (index is < 1 or > MaxTurns)
        {
            throw new DomainException(ErrorCodes.MoodRefineLimit, $"A mood has at most {MaxTurns} turns.");
        }

        if (picks.Count > MaxPicks || picks.Select(p => p.FilmId).Distinct().Count() != picks.Count)
        {
            throw new DomainException(ErrorCodes.Validation, $"A turn has at most {MaxPicks} distinct films.");
        }

        var text = string.IsNullOrWhiteSpace(feedbackText) || feedbackIgnored ? null : feedbackText.Trim();
        if (text is { Length: > MoodQuery.TextMaxLength })
        {
            throw new DomainException(ErrorCodes.Validation, $"text must be at most {MoodQuery.TextMaxLength} characters.", "text");
        }

        return new MoodTurn(now)
        {
            MoodQueryId = moodQueryId,
            Index = index,
            Nudge = nudge,
            FeedbackText = text,
            FeedbackIgnored = feedbackIgnored,
            ReasonsUnavailable = reasonsUnavailable,
            FilmIds = picks.Select(p => p.FilmId).ToArray(),
            Reasons = picks.Select(p => p.Reason ?? "").ToArray(),
        };
    }

    /// <summary>The reason for the pick at <paramref name="position"/>, or null when there is none.</summary>
    public static string? ReasonAt(string[] reasons, int position) =>
        reasons is not null && position < reasons.Length && reasons[position].Length > 0 ? reasons[position] : null;
}
