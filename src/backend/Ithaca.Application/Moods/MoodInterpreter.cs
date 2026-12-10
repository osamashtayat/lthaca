using Ithaca.Application.Ai;
using Ithaca.Application.Common;
using Ithaca.Application.Films;
using Ithaca.Domain.Moods;
using Microsoft.Extensions.Logging;

namespace Ithaca.Application.Moods;

/// <summary>
/// Turns what someone picked on the mood screen into a <see cref="MoodQuery"/> (not saved here). A collaborator of the deck
/// service and of the room mood step (BE-11; a guest has no user id), not a use-case service. The rules (ADR-0022, api-contract.md §5):
/// <list type="bullet">
/// <item>Chips → genres by <see cref="MoodChips"/>; runtime and language are plain filters. No LLM.</item>
/// <item>Empty text → no LLM call.</item>
/// <item>Text → <c>mood-parse</c> (the text is only ever the user message). Its genres are kept only when they exist in our
/// catalog; filters count only when it labels the text a mood.</item>
/// <item>Not a mood: with chips → chips only and <see cref="MoodQuery.TextIgnored"/>; without chips → <c>mood.unclear</c>.</item>
/// <item>A chip's genre is never excluded by the text: chips are the explicit choice.</item>
/// <item>The text is never logged or put in a message.</item>
/// <item>The text can't be read (owner, 2026-11-16; BE-19): provider down or slower than <see cref="Timeout"/>, refusal,
/// invalid reply, or the daily AI budget spent → with chips: chips only, <see cref="MoodQuery.TextIgnored"/> and
/// <see cref="MoodQuery.TextUnavailable"/>; without chips → <c>mood.text_unavailable</c>. Never an <c>ai.*</c> error.</item>
/// </list>
/// </summary>
public sealed partial class MoodInterpreter(IAppDbContext db, AiBudget llm, IPromptLibrary prompts, TimeProvider time, ILogger<MoodInterpreter> logger)
{
    /// <summary>Generous for the small JSON reply.</summary>
    private const int MaxOutputTokens = 512;

    /// <summary>Someone is waiting on the mood screen; after this, the text is treated as unreadable.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public async Task<Result<MoodQuery>> InterpretAsync(Guid? userId, MoodInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var now = time.GetUtcNow();
        var query = MoodQuery.Create(userId, input.Moods, input.MaxRuntime, input.Language, input.Text, now);
        var chips = MoodChips.For(query.Moods);
        var runtime = query.MaxRuntime.MaxMinutes();

        if (query.Text is null)
        {
            query.SetFilters(chips.IncludeGenres, chips.ExcludeGenres, runtime, null, null, [], textIgnored: false);
            return query;
        }

        var reading = await ReadAsync(query.Text, ct);
        if (!reading.IsSuccess)
        {
            if (query.Moods.Length == 0)
            {
                return reading.Error;
            }

            var unavailable = reading.Error == MoodErrors.TextUnavailable;
            query.SetFilters(chips.IncludeGenres, chips.ExcludeGenres, runtime, null, null, [], textIgnored: true, textUnavailable: unavailable);
            return query;
        }

        var text = reading.Value;
        query.SetFilters(
            chips.IncludeGenres.Concat(text.IncludeGenres),
            chips.ExcludeGenres.Concat(text.ExcludeGenres), // SetFilters drops any included genre
            Stricter(runtime, text.MaxRuntimeMinutes),
            text.MinReleaseYear,
            text.MaxReleaseYear,
            text.Keywords,
            textIgnored: false);
        return query;
    }

    /// <summary>
    /// What <c>mood-parse</c> reads in <paramref name="text"/>, genres kept only when our catalog has them (in our spelling):
    /// <c>mood.unclear</c> when it isn't a mood, <c>mood.text_unavailable</c> when the AI couldn't read it. A refine reads
    /// its words with this too (ADR-0038). The text is never logged.
    /// </summary>
    public async Task<Result<MoodReading>> ReadAsync(string text, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var genres = await CatalogGenres.ListAsync(db, ct);
        var prompt = await prompts.RenderAsync(
            Prompts.MoodParse,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["genres"] = string.Join(", ", genres),
                ["year"] = time.GetUtcNow().Year.ToString(System.Globalization.CultureInfo.InvariantCulture),
            },
            ct);
        var parsed = await ParseAsync(prompt, text.Trim(), ct);
        if (!parsed.IsSuccess)
        {
            LogTextUnavailable(logger, prompt.Id, parsed.Error.Code);
            return MoodErrors.TextUnavailable;
        }

        var output = parsed.Value;
        if (output.Intent != MoodIntent.Mood)
        {
            return MoodErrors.Unclear;
        }

        var known = genres.ToDictionary(g => g, g => g, StringComparer.OrdinalIgnoreCase);
        return new MoodReading(
            Known(output.IncludeGenres, known).ToList(),
            Known(output.ExcludeGenres, known).ToList(),
            output.MaxRuntimeMinutes,
            output.MinReleaseYear,
            output.MaxReleaseYear,
            output.Keywords ?? []);
    }

    /// <summary>The model's reading of the text, or why there is none.</summary>
    private async Task<Result<MoodParseOutput>> ParseAsync(RenderedPrompt prompt, string text, CancellationToken ct)
    {
        var reply = await llm.CompleteAsync(new LlmRequest(prompt, text, MaxOutputTokens), Timeout, ct);
        return reply.IsSuccess ? StructuredOutput.Parse<MoodParseOutput>(reply.Value) : reply.Error;
    }

    /// <summary>The model's genres that exist in our catalog, in our spelling; anything else is dropped.</summary>
    private static IEnumerable<string> Known(IEnumerable<string> genres, Dictionary<string, string> known) =>
        genres.Select(g => known.GetValueOrDefault(g.Trim())).OfType<string>();

    private static int? Stricter(int? a, int? b) => (a, b) switch
    {
        (null, _) => b,
        (_, null) => a,
        _ => Math.Min(a.Value, b.Value),
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Prompt {Prompt} failed with {Code}; mood text not used")]
    private static partial void LogTextUnavailable(ILogger logger, PromptId prompt, string code);
}

/// <summary>A mood found in someone's words by <c>mood-parse</c>, after our checks (genres are ours).</summary>
public sealed record MoodReading(
    IReadOnlyList<string> IncludeGenres,
    IReadOnlyList<string> ExcludeGenres,
    int? MaxRuntimeMinutes,
    int? MinReleaseYear,
    int? MaxReleaseYear,
    IReadOnlyList<string> Keywords);
