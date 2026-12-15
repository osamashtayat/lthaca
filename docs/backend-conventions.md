# Backend conventions

Rules are in AGENTS.md §2; this page explains how to follow them. Copy the film slice:
`Controllers/FilmsController.cs` → `Films/FilmQueryService.cs` → `FilmDto`, `FilmErrors` → `FilmsEndpointTests`.

## Controllers and hubs
- `[ApiController]`, `[Route("api/<plural>")]`, `[Tags("<Feature>")]`, sealed, primary-constructor injection of **services only**.
- One action = one service call, then `this.ToActionResult(result)` (200), `this.ToCreatedResult(result, v => url)` (201) or
  `this.ToActionResult(result)` for a non-generic `Result` (204). Nothing else: no `if`, no mapping, no try/catch.
- **Contract stubs** (BE-01 to BE-16, ADR-0021): endpoints whose task hadn't landed answered 501
  `server.not_implemented` through `ContractStub` and documented it with `[ContractStub]`. BE-17 deleted all three once
  every endpoint was live; a later contract-first task that needs stubs re-adds them (api-contract.md §2, §10). BE-25a
  re-added them for the taste recommendation rows (stub methods carried the CA1822 suppression with
  `ContractStub.Justification`) and BE-25 deleted them again once it built both. BE-28a re-added them for the refresh
  rows and `exclude` (ADR-0036), and BE-14b uses them for the film picker rows (`TasteService.PickAsync`,
  `RoomService.SetTasteAsync`); BE-28 built its rows, so BE-14c deleted them again. BE-29a
  re-added them for mood picks (ADR-0038); BE-29 deleted them again. BE-30a re-added them for `POST /api/auth/anonymous`
  (ADR-0039); BE-30 deleted them again.
- **Rate limits** (BE-19): an action that signs in, joins, creates a deck or an import, or calls the AI carries
  `[EnableRateLimiting(RateLimitPolicies.X)]` and `[ProducesResponseType<ProblemDetails>(429)]`. The policies, their
  per-person / per-IP partitioning and the 429 `rate.limited` + `Retry-After` answer live in `Api/RateLimiting/`; the limits
  in the `RateLimits` config section (api-contract.md §2). Tests turn them off (`OfflineProviders`) except `RateLimitTests`.
  Per-IP counts use the client address: locally `X-Forwarded-For` from `RateLimits:TrustedProxyNetworks` (nginx); in
  production only the `X-Ithaca-Client-IP` our Worker sends with the `RateLimits:EdgeProxyKey` secret (`EdgeClientAddress`,
  BE-24), and `X-Forwarded-For` is ignored. A Cloudflare address alone proves nothing: any Cloudflare customer can reach us.
- List queries derive from `PageRequest` and bind camelCase names (`CamelCaseBindingMetadataProvider`).
- Declare `[ProducesResponseType]` for every status; they feed `contracts/openapi.json` and the frontend types.
- Route constraints (`{tmdbId:int:min(1)}`) and DataAnnotations on `…Request` records do input-shape validation
  (automatic 400). Business validation is the service's job and returns `Error.Validation(field, message)`.

## Getting the actor (BE-02, ADR-0023)
- Who is calling comes from `ICurrentActor.Actor` (Application/Auth): `null` when signed out, else `Kind` (user or
  guest), `Id`, and for guests `RoomId`/`RoomCode`. Services never read `HttpContext` or claims; never take a user id
  from a request body.
- User-only endpoints: `[Authorize(Policy = AuthPolicies.User)]` on the controller or action (anonymous and guests →
  401). Member/host checks are service rules returning `RoomErrors.NotMember` / `NotHost`.
- Changing the caller (sign-in, sign-out, issuing a guest cookie) goes through `ISessionManager` and its action carries
  `[IssueXsrfToken]`. Every unsafe action is antiforgery-checked globally; there is no exemption attribute.
- Users are Identity accounts (`ApplicationUser`, Infrastructure); services read them as `UserReadModel` through
  `IAppDbContext.Users`. Tests: `BrowserClient` (Harness) behaves like the SPA (cookies + XSRF header).

## Services
- Live in `Ithaca.Application/<Feature>/`, `sealed`, named `<Feature><Query|Command|…>Service` or by use case; registered one
  per line in `Ithaca.Application/DependencyInjection.cs` (scoped).
- Return `Result<T>` / `Result` for anything a user can cause (not found, invalid, conflict, not allowed). Throw only for bugs.
- Errors: add a code to `Ithaca.Domain/Errors/ErrorCodes.cs` (`area.snake_case`), a static `Error` in `<Feature>Errors`,
  a status in `Ithaca.Api/Errors/ErrorStatusCodes.cs`, a message in `src/frontend/src/shared/api/problem.ts`.
  `ErrorStatusCodesTests` fails until all three exist.
- A service never calls another use-case service; share a rule by extracting it (a small class or a domain method).

## Result and errors (ADR-0004)
- `Result` / `Result<T>` in `Application/Common`. Implicit conversions: `return dto;` or `return FilmErrors.NotFound;`.
- `ResultExtensions` (Api) is the only place a Result becomes HTTP. `ProblemDetailsSetup` gives every error response
  `type`, `title`, `status`, `detail`, `code`, `traceId`. Unknown codes become 500 `server.error` with no internals.
- Entities can't return Results: they throw `DomainException(code, message, field)`; the global
  `ProblemDetailsExceptionHandler` maps it the same way. Any other exception = 500.

## Domain
- Entities in `Ithaca.Domain/<Feature>/`: private setters, private parameterless ctor for EF, static `Create(...)` that
  enforces invariants, ids from `SequentialGuid.NewV7(time)`, time passed in (from `TimeProvider`).
- Constants for limits (`Film.TitleMaxLength`, `Film.EmbeddingDimensions`) live on the entity; configurations use them.

## Persistence
- `IAppDbContext` exposes a `DbSet` per aggregate; no repositories (ADR-0001).
- Reads: `AsNoTracking()` + `Select(new XDto(...))`, order before paging, `Paging.ToPagedResultAsync(page, ct)` for lists
  (`PageRequest` is the base of every list query; `PagedResult<T>` is the response).
- Writes: load, call entity methods, `SaveChangesAsync` **once**, then publish realtime. Exception: a resumable batch job
  (e.g. `CatalogSyncService`) may save once per batch; say so in the service's doc comment. Exception: `RoomReferee`
  decides a room with its own save after the triggering request's commit (ADR-0026). Exception: `RoomDeparture` closes
  an empty room with its own save after the leave's commit, so the last two leaving at once can't both miss it (issue
  #39, ADR-0042).
- Configurations: `Infrastructure/Persistence/Configurations/<Entity>Configuration.cs`, explicit table and index names,
  snake_case via `EFCore.NamingConventions`. Vectors: `HasColumnType($"vector({N})")` + converter from `float[]` + HNSW index.
- Migrations: `/new-migration` or AGENTS.md §1. Generated files are `generated_code` in `.editorconfig`; never edit an
  applied one.

## Configuration
- One options class per section, implementing `IConfigSection` (`static string SectionName`), next to its consumer.
- Register with `services.AddValidatedOptions<T>(configuration)` (binds, validates DataAnnotations, fails at startup).
  Application's options are registered in `AddInfrastructure`; the Api's own (`RateLimitOptions`) in its setup method.
- Defaults in `appsettings.json`; secrets only via env vars / user-secrets; every key in `.env.example` with a placeholder.

## File uploads (BE-15)
- The one upload so far is the Letterboxd import (api-contract.md §13). Copy it: the `IFormFile` request record lives
  next to its controller (Api), the action converts it with one helper into an Application record (`ImportUpload`:
  stream, name, length) and calls one service method.
- Limits: `[RequestSizeLimit]` from a constant + `[ReadFormFirst]` (413 `request.too_large` as ProblemDetails);
  `[RequestFormLimits(MemoryBufferThreshold = …)]` at the same size so the form is buffered in memory, never to a temp
  file. Everything else is checked by the service while reading: type by content (signature/header, never extension or
  `Content-Type`), archive entry count, decompressed bytes counted as they are read (never trust archive headers), row
  caps. Limits that may change are an options class (`ImportOptions`).
- **Never store an upload.** Parse it in memory, keep only the fields the feature needs, and let the stream go before
  the response. Never log its content (titles reveal what someone watches).

## Logging
- JSON console logs. Use `[LoggerMessage]` source-generated methods. Never log user free text, mood text, emails or keys.
- Levels mean something (ADR-0028), because Sentry reads them: **Error** = a bug or an unexpected failure someone must look
  at (it opens a Sentry issue and emails the owner); **Warning** = a handled failure worth counting (provider down, AI
  fallback, retry; searchable in Sentry Logs, alertable by count); **Information** and below stay in the console (and
  become breadcrumbs on the next issue). Don't log an expected outcome (a 4xx, a lost race that is retried) at Error.

## Error tracking (Sentry, ADR-0028)
- `ErrorTracking` (Api/Monitoring) sets up `Sentry.AspNetCore` from the `Sentry` section (`ErrorTrackingOptions`). Off
  without `Sentry:Dsn`, so tests and CI send nothing; set the DSN with user-secrets or `.env` to see local errors
  (environment `development`).
- What reaches Sentry: unhandled exceptions (via `ProblemDetailsExceptionHandler`'s Error log), every Error log from
  requests, background jobs and the room hub (`HubErrorLoggingFilter`), Warning-and-above as Sentry Logs, request
  traces (100% in Development, 10% otherwise), and the catalog-sync cron check-ins (`CatalogSyncJob`). EF Core's own logs
  are excluded (`Logging:Sentry`): it logs every handled write conflict at Error.
- Privacy: `SendDefaultPii` off, no request bodies; `SentryScrubber` drops cookies, every header but a short allowlist,
  user fields but the id, and query strings on outgoing calls (TMDB's `api_key`). The user is the internal id and
  kind only (`ErrorTrackingUserMiddleware`). Services never call Sentry: they log.

## Tests
- `tests/backend/Ithaca.Tests/<Area>/`, xUnit v3 + Shouldly, names `Method_Condition_Result`.
- HTTP/database tests: `[Collection(DatabaseCollectionDefinition.Name)]` + `IthacaApiFactory.StartAsync(postgres.ConnectionString)`
  (Testcontainers `pgvector/pgvector:pg17`, real migrations, dev seed: films 550, 27205, 496243).
- Guard tests already present: layer dependencies, no DbContext in controllers/hubs, sealed services, error-code mapping,
  frontend messages per code, OpenAPI drift, realtime contract drift, prompt files exist.
