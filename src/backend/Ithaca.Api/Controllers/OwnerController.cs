using Ithaca.Api.Errors;
using Ithaca.Application.Owner;
using Microsoft.AspNetCore.Mvc;

namespace Ithaca.Api.Controllers;

/// <summary>
/// The owner's metrics page (ADR-0046). Without the right <c>X-Owner-Key</c> it answers the 404 of any unknown address.
/// <c>days</c> is a route value with a constraint, not a query parameter, so a bad value also gives that 404, never a
/// 400 that would show the endpoint exists. The range repeats <see cref="OwnerMetricsService.MinDays"/> and
/// <see cref="OwnerMetricsService.MaxDays"/> (a route template must be a constant); the service checks them again.
/// No cache header: it would mark a wrong key's 404 as different from an unknown address's.
/// </summary>
[ApiController]
[Route("api/owner")]
[Tags("Owner")]
public sealed class OwnerController(OwnerMetricsService metrics) : ControllerBase
{
    public const string KeyHeader = "X-Owner-Key";

    [HttpGet("metrics/{days:int:range(1,90)}")]
    [ProducesResponseType<OwnerMetricsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OwnerMetricsDto>> Metrics(int days, [FromHeader(Name = KeyHeader)] string? key, CancellationToken ct) =>
        this.ToActionResult(await metrics.GetAsync(key, days, ct));
}
