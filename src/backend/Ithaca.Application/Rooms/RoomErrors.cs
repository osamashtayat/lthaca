using Ithaca.Application.Common;
using Ithaca.Domain.Errors;

namespace Ithaca.Application.Rooms;

/// <summary>The room errors, defined once (api-contract.md §2). A card that isn't in the room's deck is <c>DeckErrors.ItemNotFound</c>.</summary>
public static class RoomErrors
{
    public static readonly Error NotFound = Error.NotFound(ErrorCodes.RoomNotFound, "No open or recent room has that code.");

    public static readonly Error NotMember = new(ErrorCodes.RoomNotMember, "You are not a member of this room.");

    public static readonly Error NotHost = new(ErrorCodes.RoomNotHost, "Only the host can do this.");

    public static readonly Error AlreadyVoted = Error.Conflict(ErrorCodes.RoomAlreadyVoted, "You already voted on this card.");

    public static readonly Error Closed = Error.Conflict(ErrorCodes.RoomClosed, "This room is closed.");

    public static readonly Error Full = Error.Conflict(ErrorCodes.RoomFull, "This room is full.");

    public static readonly Error InvalidState = Error.Conflict(ErrorCodes.RoomInvalidState, "The room's current state doesn't allow this.");

    public static readonly Error DeckFull = Error.Conflict(ErrorCodes.RoomDeckFull, "This room's deck can't grow any more.");

    public static readonly Error NoResult = Error.Conflict(ErrorCodes.RoomNoResult, "This room has no result yet.");

    /// <summary>A taste room's refresh before at least half the present members said "None of these" (ADR-0036).</summary>
    public static readonly Error RefreshNotAllowed =
        Error.Conflict(ErrorCodes.RoomRefreshNotAllowed, "At least half the room must ask for other films first.");

    /// <summary>A taste room's refresh found no film the room hasn't been shown (ADR-0036).</summary>
    public static readonly Error NoMoreFilms = Error.Conflict(ErrorCodes.RoomNoMoreFilms, "There are no other films to show this room.");
}
