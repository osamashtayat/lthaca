namespace Ithaca.Domain.Errors;

/// <summary>
/// Every stable, machine-readable error code, <c>area.snake_case</c>. Adding a code means updating this file,
/// <c>Ithaca.Api/Errors/ErrorStatusCodes.cs</c> (a test fails otherwise) and <c>src/frontend/src/shared/api/problem.ts</c>.
/// </summary>
public static class ErrorCodes
{
    public const string Validation = "validation";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";
    public const string ServerError = "server.error";

    /// <summary>Contract stub (api-contract.md §10.4): the endpoint exists, its backlog task hasn't landed. Removed once nothing is stubbed.</summary>
    public const string ServerNotImplemented = "server.not_implemented";

    /// <summary>Readiness: the database can't be reached (ADR-0028). Only <c>GET /api/health/ready</c> returns it.</summary>
    public const string HealthDatabaseUnavailable = "health.database_unavailable";

    public const string AuthAntiforgeryFailed = "auth.antiforgery_failed";
    public const string AuthUnauthenticated = "auth.unauthenticated";
    public const string AuthInvalidCredentials = "auth.invalid_credentials";
    public const string AuthForbidden = "auth.forbidden";
    public const string AuthEmailTaken = "auth.email_taken";

    /// <summary>A room guest asked for an anonymous session; they sign in or leave the room first (api-contract.md §4, ADR-0039).</summary>
    public const string AuthGuestSession = "auth.guest_session";

    /// <summary>A password reset token that is malformed, unknown, expired or already used, never saying which (api-contract.md §4).</summary>
    public const string AuthInvalidResetToken = "auth.invalid_reset_token";

    /// <summary>An email verification token that is malformed, unknown, expired or mismatched, never saying which (api-contract.md §4).</summary>
    public const string AuthInvalidVerificationToken = "auth.invalid_verification_token";

    public const string FilmNotFound = "film.not_found";

    public const string DeckNotFound = "deck.not_found";
    public const string DeckItemNotFound = "deck.item_not_found";
    public const string DeckAlreadySwiped = "deck.already_swiped";
    public const string DeckNoYeses = "deck.no_yeses";

    /// <summary>By taste needs more history: fewer positive signals than the threshold (api-contract.md §12, A16).</summary>
    public const string TasteNotReady = "taste.not_ready";

    /// <summary>"Show me others" sent more film ids to skip than one request takes (api-contract.md §12, ADR-0036).</summary>
    public const string TasteTooManyExcluded = "taste.too_many_excluded";

    /// <summary>The request body is over the endpoint's limit; the pipeline refuses it before any service runs.</summary>
    public const string RequestTooLarge = "request.too_large";

    /// <summary>Password change or account deletion with a wrong current password (api-contract.md §14).</summary>
    public const string ProfileWrongPassword = "profile.wrong_password";

    public const string ImportNotFound = "import.not_found";
    public const string ImportInvalidFile = "import.invalid_file";
    public const string ImportAlreadyRunning = "import.already_running";
    public const string ImportFileTooLarge = "import.file_too_large";
    public const string ImportNothingToImport = "import.nothing_to_import";
    public const string ImportTooManyFilms = "import.too_many_films";

    public const string RoomNotFound = "room.not_found";
    public const string RoomNotMember = "room.not_member";
    public const string RoomNotHost = "room.not_host";
    public const string RoomAlreadyVoted = "room.already_voted";
    public const string RoomClosed = "room.closed";
    public const string RoomFull = "room.full";
    public const string RoomInvalidState = "room.invalid_state";
    public const string RoomNoResult = "room.no_result";
    public const string RoomDeckFull = "room.deck_full";

    /// <summary>The host asked for other films before half the present members said "None of these" (ADR-0036).</summary>
    public const string RoomRefreshNotAllowed = "room.refresh_not_allowed";

    /// <summary>A taste room's refresh found no film the room hasn't been shown yet (ADR-0036).</summary>
    public const string RoomNoMoreFilms = "room.no_more_films";

    /// <summary>Mood text isn't a mood (unclear or off-topic) and no chips were tapped; nothing is created (ADR-0022).</summary>
    public const string MoodUnclear = "mood.unclear";

    /// <summary>
    /// Mood text we couldn't read right now (the AI failed or the daily AI budget is used up) and no chips were tapped;
    /// nothing is created. The screens ask for a few moods instead (BE-19).
    /// </summary>
    public const string MoodTextUnavailable = "mood.text_unavailable";

    /// <summary>No mood-picks session with that id belongs to the caller (api-contract.md §15, ADR-0038).</summary>
    public const string MoodNotFound = "mood.not_found";

    /// <summary>A mood-picks session already has its last turn; start a new mood instead (api-contract.md §15, ADR-0038).</summary>
    public const string MoodRefineLimit = "mood.refine_limit";

    /// <summary>Too many requests from one person or address for this kind of call; the response carries <c>Retry-After</c> (BE-19).</summary>
    public const string RateLimited = "rate.limited";

    public const string AiInvalidOutput = "ai.invalid_output";
    public const string AiUnavailable = "ai.unavailable";
    public const string AiRefused = "ai.refused";

    public const string TmdbUnavailable = "tmdb.unavailable";

    /// <summary>Catalog sync only; never reaches a user request.</summary>
    public const string WikidataUnavailable = "wikidata.unavailable";
}
