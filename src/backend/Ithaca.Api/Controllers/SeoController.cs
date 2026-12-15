using Ithaca.Application.Seo;
using Microsoft.AspNetCore.Mvc;

namespace Ithaca.Api.Controllers;

/// <summary>
/// Files for search engines (ADR-0040 §6). The Worker serves this at <c>/sitemap.xml</c> (OPS-23). XML, not JSON, so
/// it returns content rather than a <c>Result</c>: nothing in it can fail as an expected error.
/// </summary>
[ApiController]
[Route("api/seo")]
[Tags("Seo")]
public sealed class SeoController(SitemapService sitemap) : ControllerBase
{
    [HttpGet("sitemap.xml")]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
    [Produces("application/xml")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "application/xml")]
    public async Task<ContentResult> Sitemap(CancellationToken ct) =>
        Content(await sitemap.GetXmlAsync(ct), "application/xml; charset=utf-8");
}
