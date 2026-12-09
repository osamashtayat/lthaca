using Ithaca.Api.Auth;
using Ithaca.Api.Errors;
using Ithaca.Api.OpenApi;
using Ithaca.Api.RateLimiting;
using Ithaca.Application.Moods;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ithaca.Api.Controllers;

/// <summary>By mood: 3 picks with a reason, refined by talking back (api-contract.md §15, ADR-0038). Signed-in users only.</summary>
[ApiController]
[Route("api/moods")]
[Tags("Moods")]
[Authorize(Policy = AuthPolicies.User)]
public sealed class MoodsController(MoodPickService moods) : ControllerBase
{
    [HttpPost]
    [ContractStub]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [ProducesResponseType<MoodPicksDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<MoodPicksDto>> Create(MoodInput request, CancellationToken ct) =>
        this.ToCreatedResult(await moods.CreateAsync(request, ct), picks => $"/api/moods/{picks.Id}");

    [HttpGet("{moodId:guid}")]
    [ContractStub]
    [ProducesResponseType<MoodPicksDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MoodPicksDto>> Get(Guid moodId, CancellationToken ct) =>
        this.ToActionResult(await moods.GetAsync(moodId, ct));

    [HttpPost("{moodId:guid}/refine")]
    [ContractStub]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [ProducesResponseType<MoodPicksDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<MoodPicksDto>> Refine(Guid moodId, RefineMoodRequest request, CancellationToken ct) =>
        this.ToActionResult(await moods.RefineAsync(moodId, request, ct));
}
