using Ithaca.Api.Auth;
using Ithaca.Api.Errors;
using Ithaca.Api.RateLimiting;
using Ithaca.Application.Auth;
using Ithaca.Application.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ithaca.Api.Controllers;

/// <summary>
/// Cookie sessions for users and guests (api-contract.md §4, ADR-0012). Every action issues a fresh <c>XSRF-TOKEN</c>:
/// <c>me</c> hands out the first one, the others change the caller the token is bound to. Forgot-password and email
/// verification change nobody's principal, so they don't.
/// </summary>
[ApiController]
[Route("api/auth")]
[Tags("Auth")]
public sealed class AuthController(
    AuthService auth,
    AnonymousService anonymous,
    PasswordResetService passwordReset,
    EmailVerificationService verification) : ControllerBase
{
    [HttpGet("me")]
    [IssueXsrfToken]
    [ProducesResponseType<CurrentUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CurrentUserDto>> Me(CancellationToken ct) =>
        this.ToActionResult(await auth.GetCurrentAsync(ct));

    /// <summary>A session for a visitor: a new anonymous user, or the caller's own session (ADR-0039).</summary>
    [HttpPost("anonymous")]
    [EnableRateLimiting(RateLimitPolicies.Anonymous)]
    [IssueXsrfToken]
    [ProducesResponseType<CurrentUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<CurrentUserDto>> Anonymous(CancellationToken ct) =>
        this.ToActionResult(await anonymous.CreateAsync(ct));

    [HttpPost("register")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [IssueXsrfToken]
    [ProducesResponseType<CurrentUserDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<CurrentUserDto>> Register(RegisterRequest request, CancellationToken ct) =>
        this.ToCreatedResult(await auth.RegisterAsync(request, ct), _ => "/api/auth/me");

    [HttpPost("sign-in")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [IssueXsrfToken]
    [ProducesResponseType<CurrentUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<CurrentUserDto>> SignIn(SignInRequest request, CancellationToken ct) =>
        this.ToActionResult(await auth.SignInAsync(request, ct));

    [HttpPost("sign-out")]
    [IssueXsrfToken]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> SignOut(CancellationToken ct) =>
        this.ToActionResult(await auth.SignOutAsync(ct));

    [HttpPost("forgot-password")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct) =>
        this.ToActionResult(await passwordReset.ForgotPasswordAsync(request, ct));

    [HttpPost("reset-password")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [IssueXsrfToken]
    [ProducesResponseType<CurrentUserDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<CurrentUserDto>> ResetPassword(ResetPasswordRequest request, CancellationToken ct) =>
        this.ToActionResult(await passwordReset.ResetPasswordAsync(request, ct));

    [HttpPost("verify-email")]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> VerifyEmail(VerifyEmailRequest request, CancellationToken ct) =>
        this.ToActionResult(await verification.VerifyAsync(request, ct));

    [HttpPost("resend-verification")]
    [Authorize(Policy = AuthPolicies.Account)]
    [EnableRateLimiting(RateLimitPolicies.Auth)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult> ResendVerification(CancellationToken ct) =>
        this.ToActionResult(await verification.ResendAsync(ct));
}
