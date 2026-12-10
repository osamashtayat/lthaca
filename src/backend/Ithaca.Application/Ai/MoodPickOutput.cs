namespace Ithaca.Application.Ai;

/// <summary>Typed output of <c>prompts/mood-pick.v1.md</c>: the picks best first, ids ONLY from the candidates we sent (ADR-0038).</summary>
public sealed record MoodPickOutput(IReadOnlyList<RankedCandidate> Picks);
