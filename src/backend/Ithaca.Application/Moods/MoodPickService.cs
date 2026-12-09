using System.Diagnostics.CodeAnalysis;
using Ithaca.Application.Common;

namespace Ithaca.Application.Moods;

/// <summary>
/// By mood as 3 picks with a "why", refined by talking back (ADR-0038, api-contract.md §15). Contract stub (BE-29a):
/// every method answers 501 <c>server.not_implemented</c> after its input checks; BE-29 builds them.
/// </summary>
[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = ContractStub.Justification)]
public sealed class MoodPickService
{
    /// <summary>The most turns one session has: the first picks and three refines.</summary>
    public const int MaxTurns = 4;

    public Task<Result<MoodPicksDto>> CreateAsync(MoodInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ContractStub.Of<MoodPicksDto>();
    }

    public Task<Result<MoodPicksDto>> GetAsync(Guid moodId, CancellationToken ct) => ContractStub.Of<MoodPicksDto>();

    public Task<Result<MoodPicksDto>> RefineAsync(Guid moodId, RefineMoodRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Nudge is null && string.IsNullOrWhiteSpace(request.Text))
            return Task.FromResult(Result<MoodPicksDto>.Failure(MoodErrors.NudgeOrTextRequired));
        return ContractStub.Of<MoodPicksDto>();
    }
}
