using Ithaca.Application.Common;
using Ithaca.Domain.Errors;

namespace Ithaca.Application.Moods;

/// <summary>The mood errors, defined once. Messages never repeat the person's text (ADR-0022).</summary>
public static class MoodErrors
{
    public static readonly Error Unclear = new(ErrorCodes.MoodUnclear, "We couldn't find a mood in that text.");

    /// <summary>The text couldn't be read right now (AI failure or budget) and there are no chips to fall back on (BE-19).</summary>
    public static readonly Error TextUnavailable = new(ErrorCodes.MoodTextUnavailable, "Mood text can't be read right now; pick a few moods instead.");

    public static readonly Error NotFound = Error.NotFound(ErrorCodes.MoodNotFound, "No such mood picks.");

    /// <summary>The session already has its last turn (ADR-0038).</summary>
    public static readonly Error RefineLimit = Error.Conflict(ErrorCodes.MoodRefineLimit, "These picks can't be refined further; start a new mood.");

    /// <summary>Two refines of one session at once: the other one saved this turn first (ADR-0038).</summary>
    public static readonly Error RefineConflict = Error.Conflict(ErrorCodes.Conflict, "These picks just changed. Refresh to see them.");

    public static readonly Error NudgeOrTextRequired = Error.Validation("nudge", "Pick a nudge or write a few words.");
}
