using System.ComponentModel.DataAnnotations;
using Ithaca.Api.Auth;
using Ithaca.Api.Errors;
using Ithaca.Api.RateLimiting;
using Ithaca.Application.Decks;
using Ithaca.Application.Rooms;
using Ithaca.Application.Taste;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Ithaca.Api.Controllers;

/// <summary>
/// Group rooms and votes (api-contract.md §6, ADR-0015). Votes are HTTP; the hub only broadcasts. Join and leave can change
/// the caller (a guest session starts or ends), so they issue a fresh <c>XSRF-TOKEN</c>.
/// </summary>
[ApiController]
[Route("api/rooms")]
[Tags("Rooms")]
public sealed class RoomsController(RoomService rooms, RoomDeckService swiping, RoomResultService results) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = AuthPolicies.Account)]
    [ProducesResponseType<RoomDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)] // taste.not_ready (§12)
    public async Task<ActionResult<RoomDto>> Create(CreateRoomRequest request, CancellationToken ct) =>
        this.ToCreatedResult(await rooms.CreateAsync(request, ct), room => $"/api/rooms/{room.Code}");

    [HttpGet("{code}/preview")]
    [ProducesResponseType<RoomPreviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoomPreviewDto>> Preview(string code, CancellationToken ct) =>
        this.ToActionResult(await rooms.GetPreviewAsync(code, ct));

    [HttpPost("{code}/join")]
    [EnableRateLimiting(RateLimitPolicies.RoomJoin)]
    [IssueXsrfToken]
    [ProducesResponseType<RoomDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<RoomDto>> Join(string code, JoinRoomRequest request, CancellationToken ct) =>
        this.ToActionResult(await rooms.JoinAsync(code, request, ct));

    [HttpGet("{code}")]
    [ProducesResponseType<RoomDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoomDto>> Get(string code, CancellationToken ct) =>
        this.ToActionResult(await rooms.GetAsync(code, ct));

    [HttpPut("{code}/mood")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [ProducesResponseType<RoomMoodDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<RoomMoodDto>> SetMood(string code, SetRoomMoodRequest request, CancellationToken ct) =>
        this.ToActionResult(await swiping.SetMoodAsync(code, request, ct));

    [HttpPut("{code}/taste")]
    [ProducesResponseType<RoomMemberDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoomMemberDto>> SetTaste(string code, TastePicksRequest request, CancellationToken ct) =>
        this.ToActionResult(await rooms.SetTasteAsync(code, request, ct));

    [HttpPost("{code}/start")]
    [ProducesResponseType<RoomDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoomDto>> Start(string code, CancellationToken ct) =>
        this.ToActionResult(await swiping.StartAsync(code, ct));

    [HttpGet("{code}/deck")]
    [ProducesResponseType<IReadOnlyList<DeckItemDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IReadOnlyList<DeckItemDto>>> Deck(
        string code, [FromQuery, Range(0, int.MaxValue)] int fromPosition, CancellationToken ct) =>
        this.ToActionResult(await swiping.GetDeckAsync(code, fromPosition, ct));

    [HttpPost("{code}/votes")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> Vote(string code, CastVoteRequest request, CancellationToken ct) =>
        this.ToActionResult(await swiping.CastVoteAsync(code, request, ct));

    [HttpGet("{code}/progress")]
    [ProducesResponseType<RoomProgressDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoomProgressDto>> Progress(string code, CancellationToken ct) =>
        this.ToActionResult(await swiping.GetProgressAsync(code, ct));

    [HttpPost("{code}/finish")]
    [ProducesResponseType<RoomResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoomResultDto>> Finish(string code, CancellationToken ct) =>
        this.ToActionResult(await results.FinishAsync(code, ct));

    [HttpPost("{code}/extend")]
    [ProducesResponseType<RoomDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoomDto>> Extend(string code, CancellationToken ct) =>
        this.ToActionResult(await swiping.ExtendAsync(code, ct));

    [HttpGet("{code}/result")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [ProducesResponseType<RoomResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<RoomResultDto>> Result(string code, CancellationToken ct) =>
        this.ToActionResult(await results.GetResultAsync(code, ct));

    [HttpPut("{code}/result/rejection")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> Reject(string code, CancellationToken ct) =>
        this.ToActionResult(await results.RejectAsync(code, ct));

    [HttpDelete("{code}/result/rejection")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> WithdrawRejection(string code, CancellationToken ct) =>
        this.ToActionResult(await results.WithdrawRejectionAsync(code, ct));

    [HttpPost("{code}/result/refresh")]
    [ProducesResponseType<RoomResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoomResultDto>> Refresh(string code, CancellationToken ct) =>
        this.ToActionResult(await results.RefreshAsync(code, ct));

    [HttpPut("{code}/result/watching")]
    [ProducesResponseType<RoomResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoomResultDto>> Watch(string code, WatchingRequest request, CancellationToken ct) =>
        this.ToActionResult(await results.WatchAsync(code, request, ct));

    [HttpPost("{code}/rematch")]
    [ProducesResponseType<RoomRematchDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)] // taste.not_ready (§12)
    public async Task<ActionResult<RoomRematchDto>> Rematch(string code, CancellationToken ct) =>
        this.ToActionResult(await rooms.RematchAsync(code, ct));

    [HttpPost("{code}/leave")]
    [IssueXsrfToken]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Leave(string code, CancellationToken ct) =>
        this.ToActionResult(await rooms.LeaveAsync(code, ct));

    [HttpPost("{code}/close")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Close(string code, CancellationToken ct) =>
        this.ToActionResult(await rooms.CloseAsync(code, ct));
}
