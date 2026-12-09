using System.ComponentModel.DataAnnotations;
using Ithaca.Api.Auth;
using Ithaca.Api.Errors;
using Ithaca.Api.OpenApi;
using Ithaca.Application.Taste;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ithaca.Api.Controllers;

/// <summary>
/// The caller's taste: readiness for By taste, the taste receipt, recommendations (api-contract.md §12, ADR-0033) and the
/// film picker (ADR-0029).
/// Signed-in users only.
/// </summary>
[ApiController]
[Route("api/taste")]
[Tags("Taste")]
[Authorize(Policy = AuthPolicies.User)]
public sealed class TasteController(TasteService taste) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<TasteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TasteDto>> Get(CancellationToken ct) =>
        this.ToActionResult(await taste.GetAsync(ct));

    [HttpGet("recommendations")]
    [ContractStub] // with exclude (BE-28a); BE-28 builds it
    [ProducesResponseType<TasteRecommendationsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TasteRecommendationsDto>> Recommendations(
        [FromQuery, Range(1, TasteRecommendationLimits.Max)] int limit = TasteRecommendationLimits.Default,
        [FromQuery] string? exclude = null,
        CancellationToken ct = default) =>
        this.ToActionResult(await taste.RecommendationsAsync(limit, exclude, ct));

    [HttpPost("dismissals")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Dismiss(DismissRecommendationRequest request, CancellationToken ct) =>
        this.ToActionResult(await taste.DismissAsync(request, ct));

    [HttpPost("picks")]
    [ContractStub]
    [ProducesResponseType<TasteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TasteDto>> Pick(TastePicksRequest request, CancellationToken ct) =>
        this.ToActionResult(await taste.PickAsync(request, ct));
}
