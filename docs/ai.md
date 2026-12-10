# AI: LLM calls, prompts, embeddings, evals

The LLM is used **only at the edges**: (1) parse mood text into filters, (2) rank a candidate list we provide,
(3) write short explanations. It never chooses films on its own: candidates always come from our `films` table, and every
`tmdbId` it returns is checked against the list we sent.

> **Data sources (ADR-0017):** TMDB is for **display** (details, posters, trailers); **Wikidata** (CC0) feeds the **AI**
> (embeddings, ranking, explanations). Never send TMDB-derived text (overviews, taglines, TMDB keywords) to the LLM or the
> embedding model: the sync embeds `FilmFacts.EmbeddingText` (Wikidata) only. Mood parsing (user text + generic genre
> names) is unaffected.
> Our own user data (votes, likes, ratings, imports) may be used freely. AI-safe film data lives in `film_facts`
> (`FilmFacts`), filled by the Wikidata enricher; `films` holds the TMDB display data.

## Pieces
| Concern | Interface (Application) | Implementations (Infrastructure) | Config |
|---|---|---|---|
| Chat/completion | `ILlmClient.CompleteAsync(LlmRequest) → Result<LlmResponse>` | `FakeLlmClient`, `AnthropicLlmClient` (OpenAI: not built) | `Ai:LlmProvider`, `Ai:LlmModel`, `Ai:ModelOverrides`, `Ai:Effort`, `Ai:UseRefusalFallback`, `Ai:ApiKey` |
| Embeddings | `IEmbeddingClient.EmbedAsync(texts, Document\|Query) → Result<float[Film.EmbeddingDimensions][]>`, `ModelName` | `FakeEmbeddingClient`, `VoyageEmbeddingClient` (ADR-0013) | `Ai:EmbeddingProvider`, `Ai:EmbeddingModel`, `Ai:EmbeddingApiKey` |
| Prompts | `IPromptLibrary.RenderAsync(PromptId, variables)` → text + output schema | `FilePromptLibrary` (reads `prompts/`) | `Ai:PromptsPath` |
| Typed output | `StructuredOutput.Parse<T>(response) → Result<T>` | — | — |
| Movie data | `ITmdbClient` (returns `Result`) | `FakeTmdbClient`, `TmdbHttpClient` | `Tmdb:Client`, `Tmdb:Language`, `Tmdb:ApiKey` |
| Transactional email (not AI; same provider rules) | `IEmailSender.SendAsync(EmailMessage) → bool` | `FakeEmailSender`, `ResendEmailSender` (L4) | `Email:Provider`, `Email:From`, `Email:SiteUrl`, `Email:ApiKey` |
| AI-safe film facts | `IWikidataClient.GetFilmsAsync(tmdbIds)` (returns `Result`) | `FakeWikidataClient`, `WikidataHttpClient` (SPARQL) | `Wikidata:Client`, `Wikidata:Endpoint`, `Wikidata:UserAgent`, `Wikidata:BatchSize`, `Wikidata:RefreshDays` (no key) |

Provider selection happens once, in `Infrastructure/DependencyInjection.cs → AddExternalClients`. Callers never know which
provider runs. Selecting a provider that isn't built, or a real provider without its key, fails at startup with a clear message.

## Keys (never in the repo)
```bash
dotnet user-secrets --project src/backend/Ithaca.Api set "Ai:ApiKey" "<anthropic key>"
dotnet user-secrets --project src/backend/Ithaca.Api set "Tmdb:ApiKey" "<tmdb api key or read access token>"
dotnet user-secrets --project src/backend/Ithaca.Api set "Ai:EmbeddingApiKey" "<voyage key>"
dotnet user-secrets --project src/backend/Ithaca.Api set "Ai:EmbeddingProvider" "Voyage"
dotnet user-secrets --project src/backend/Ithaca.Api set "Ai:LlmProvider" "Anthropic"
dotnet user-secrets --project src/backend/Ithaca.Api set "Tmdb:Client" "Http"
```
For Docker, put the same values in `.env` (`Ai__ApiKey`, `Ai__EmbeddingApiKey`, `Tmdb__ApiKey`, `Ai__LlmProvider`,
`Ai__EmbeddingProvider`, `Tmdb__Client`); `.env` is git-ignored.
For the evals runner, export them as environment variables (`Ai__ApiKey=… Ai__LlmProvider=Anthropic`).

## Anthropic client (ADR-0018)
- Official `Anthropic` SDK, beta Messages endpoint. The prompt file is the system prompt; `LlmRequest.Input` is the single
  user message; the prompt's schema file is sent as `output_config.format`, so the API returns JSON matching it.
- Model: `Ai:LlmModel` (default `claude-opus-5-5`). Per prompt: `Ai:ModelOverrides`, e.g.
  `"Ai": { "ModelOverrides": { "mood-parse": "claude-haiku-5-5" } }` — the main cost lever. `Ai:Effort` optional.
- Refusals: `Ai:UseRefusalFallback` (default on) asks the API to re-serve a policy decline on a fallback model; a refusal that
  still stands is `ai.refused`. Provider/network failures are `ai.unavailable`; truncated or invalid replies `ai.invalid_output`.

## Prompts
- Files: `prompts/<name>.v<N>.md` + `prompts/<name>.v<N>.schema.json`; ids in `Application/Ai/IPromptLibrary.cs → Prompts`.
  Both ship next to the API binary (`Ithaca.Api.csproj` links `*.md` and `*.schema.json`; a test loads every declared
  prompt from the shipped folder).
- Schemas are closed (`additionalProperties: false`, every property in `required`; optional values as `anyOf [type, null]`)
  and match the C# output record (`MoodParseOutput`, `RankCandidatesOutput`, `ExplainPicksOutput`).
- `{{variable}}` placeholders are filled by the caller. **User text (mood words) goes in `LlmRequest.Input`, never into the
  prompt template.**
- Never edit a shipped version: add `v{N+1}` (both files), point `Prompts.X` at it, run the evals for both.
- Prompt files ship with the API (linked in `Ithaca.Api.csproj`, copied in the Dockerfile).

## Structured outputs
- Parse with `StructuredOutput.Parse<T>`; invalid JSON → `ai.invalid_output` (HTTP 502), never an exception to the user.
- After parsing, the feature service validates meaning: genres from our list only, `tmdbId ∈ candidates`, hard no's removed.
  The model's output is advice, never trusted data.

## Unclear, off-topic and injected text (ADR-0022)
- `mood-parse.v2` returns `intent`: `mood` | `unclear` | `offTopic`. The model only labels the text; instructions inside it
  ("ignore your rules", fake `SYSTEM:` lines, closing tags) are `offTopic` and never followed. Filters are empty unless
  `intent` is `mood`.
- The mood service decides: chips + non-mood text → chips only, `textIgnored: true`; no chips + non-mood text → 422
  `mood.unclear`; empty text → no LLM call. A refusal or any other AI failure is not an error for mood text (BE-19, below).
- Never repeat the user's text in a response, message or log; user-facing copy says "we", never "the AI".

## Mood flow (BE-09)
`POST /api/decks` with `source: "mood"` → `DeckService` → `MoodInterpreter` (a collaborator, reused by the room mood step
in BE-11) → a `MoodQuery` saved with the deck:
1. **Chips** → genres by the server-side table `MoodChips` (Domain/Moods): cozy = Comedy, Family, Animation, Romance
   (not Horror, War, Thriller, Crime); laugh = Comedy (not Horror, War); keep me guessing = Mystery, Thriller, Crime;
   make me feel = Drama, Romance; take me away = Adventure, Fantasy, Science Fiction, Animation; surprise = no filter.
   Two chips add up, and a genre one chip includes is never excluded by the other. **Runtime** (`under90` < 90 min,
   `upTo2h` ≤ 120) and **language** (original language) are plain filters. None of this calls the LLM.
2. **Empty or whitespace text** → no LLM call.
3. **Text** → `mood-parse.v2` with `{{genres}}` = our catalog's genres (`CatalogGenres`) and `{{year}}`; the text is the
   user message only. The reply is parsed into `MoodParseOutput`; genres we don't have are dropped (case-insensitive,
   our spelling kept).
4. **Intent** (ADR-0022): `mood` → text filters join the chips' (a chip's genre is never excluded by the text; the
   stricter runtime wins). `unclear` / `offTopic` → with chips: chips only, `textIgnored: true`, nothing from the reply
   is used; without chips: 422 `mood.unclear`, nothing saved.
   **The text can't be read** (BE-19, owner 2026-11-16): provider down or no answer within 15 s, refusal, invalid reply,
   or the daily budget spent (Spend cap, below) → with chips: chips only, `textIgnored` and `textUnavailable` true;
   without chips: 422 `mood.text_unavailable`, nothing saved. A warning log with the prompt id and error code only. No
   second provider as a standby.
5. The deck's filters are hard limits on every batch (any included genre, no excluded genre, runtime, years, language;
   a film missing a value doesn't pass), and its included genres are a strong signal for adaptation and the top 3.
   `keywords` don't filter; they reach the AI ranking of the top 3 (BE-13, below).
6. The text is stored with the user's solo `MoodQuery` and returned only in their own `DeckDto.mood` (a room mood keeps
   no text at all, issue #51); it is never logged
   (a slice test checks the logs) and never put in an error message.

## Mood picks (BE-29, ADR-0038)
`POST /api/moods` → `MoodPickService` (api-contract.md §15). Solo By mood ends in 3 picks, not a deck (rooms keep the deck).
1. **Mood:** `MoodInterpreter` exactly as the Mood flow above (chips, guard, fallback, the same 422s); the `MoodQuery` is
   the session.
2. **Candidates** (`MoodCandidateFinder`, 40): available films passing the mood's hard filters (`DeckDealer.Filtered`, the
   same as a deck by mood), not seen, not "Not for me", not shown in an earlier turn. Ordered nearest first to a **query
   embedding** (Voyage, `EmbeddingInputType.Query`) of a description built from the mood text (when used), the chips'
   meanings, the parsed keywords, every refine that was a mood and the lighter/darker nudges, blended 3:1 with the
   caller's `TasteProfile` (same model only); then topped up by popularity. Embedding failure → popularity (and taste)
   only, a warning with the error code. The description is never logged. User text goes to Voyage; no TMDB text does.
3. **Pick:** `mood-pick.v1` via `PickAdvisor.PickForMoodAsync` (`{{limit}}` = 3). Input (`MoodPickInput`, the user
   message): the words (null when ignored), chip names, runtime limit, liked / disliked Wikidata genres (library and "Not
   for me"), earlier turns (`rejected` ids, the nudge and the words that followed, words only when they were a mood),
   and the candidates' `PickFacts`. Ids validated, repeats dropped, reasons cleaned; short of 3 → padded in our order
   with `reason: null`. Any AI failure or the budget → our first 3, `reasonsUnavailable`.
4. **Refine:** words → `MoodInterpreter.ReadAsync` (`mood-parse.v2`): a mood narrows the filters (`MoodQuery.Narrow`:
   more excluded genres, stricter runtime and years); not a mood or unreadable → `feedbackIgnored`, never a 422.
   Nudges: `shorter` −20 min (from 120 without a limit, never under 80); `older` / `newer` ±5 years from the middle year
   of the films just shown; `seenThese` marks them seen (as an "up" swipe); `lighter` / `darker` steer the embedding;
   `different` only the AI. At most 4 turns (`MoodTurn.MaxTurns`).
5. **Models:** `mood-parse` on `claude-haiku-5-5` (a classifier; it fell through to Opus before), `mood-pick` on
   `claude-sonnet-5-5` ($2 / $10 per million tokens in `Ai:Prices`).
6. **Evals:** `evals/cases/mood-pick.v1.*` (2 representative, 2 edge, 2 adversarial). Their replies were written by hand
   when BE-29 landed (no Anthropic key in that environment); replace them with a `--live` recording once OPS-10's key
   exists.

## AI picks (BE-13)
Reasons under picks, and the order of the solo top 3. `PickAdvisor` (Application/Ai) is the one caller of both prompts.
- **What the model sees:** `PickFacts`, built from `FilmFacts` (Wikidata) only, never from `Film`, so no TMDB title,
  overview, tagline or keyword can reach a prompt (a slice test sends films with marked TMDB fields and checks every
  request). Plus our own data: the deck's mood (genres from our list, keywords, runtime) and Wikidata genres of films the
  user loved (seen + loved here, liked or rated high in the library) or swiped away; for a room, only each pick's
  yes / no / seen **counts**: never who voted what, anyone's mood or hard nos. Films without facts aren't sent. The input
  is the user message (a typed record, `PickPrompts.cs`), never pasted into the prompt.
- **Solo top 3** (`GET /api/decks/{id}/top`): our order of the right swipes (genre fit, then popularity) → the best 20
  with facts go to `rank-candidates.v2` (`{{audience}}` = "one person", `{{limit}}` = 3) → its picks first, the rest of
  ours fill up with `reason: null`. Ranked on every request; nothing stored (owner, 2026-11-16).
- **Room result:** the votes decide the picks and their order (api-contract.md §6), and a close call may add up to two
  recommended films nearest the group's yeses (stored vectors only, no LLM; ADR-0034); `explain-pick.v3` (`{{audience}}` =
  "a group of N friends") only writes a reason per pick. `RoomPickExplainer` does it on the first read of
  `GET …/result` (never in `finish`, which returns stored reasons or nulls without waiting) and stores it in
  `rooms.result_reasons` (aligned with the picks, null where none; owner, 2026-11-16). First reads that race (everyone
  refetches on `roomMatched`) may each call the model; the room's `xmin` keeps only the first store, and every reader
  shows the stored reasons (a reader that can't store or see a winner shows none). A single-flight per room would cut the
  duplicate calls if cost needs it.
- **Validation:** ids we didn't send and repeats are dropped; a reason is trimmed and dropped when empty or longer than
  `PickReason.MaxLength` (200).
- **Failures never fail the page:** provider down, refusal, invalid reply, or no answer within 20 s → the same picks
  with `reason: null`, a warning log with the prompt id and error code only. A room then stores nothing, so the next read
  tries again; a room whose picks have no facts stores "no reasons" without calling the model.
- **Models:** `Ai:ModelOverrides` sends both prompts to `claude-haiku-5-5` (owner, 2026-11-16): short replies on a page
  someone is waiting for. v1 of both prompts stays in `prompts/` for the evals but is no longer used.

## Spend cap (BE-19, L3)
- `AiBudget` (Application/Ai, singleton) is the one caller of `ILlmClient` in Application: `MoodInterpreter` and
  `PickAdvisor` call `AiBudget.CompleteAsync`. Each UTC day may spend `Ai:MonthlyBudgetUsd` (25, L3) ÷ the days in that
  month (≈ $0.83). Each reply's token usage (`LlmResponse.Usage`, from the Anthropic reply) is priced by `Ai:Prices`
  (US dollars per million input / output tokens, per model; a model not listed, e.g. a server-side fallback, is priced at
  the highest listed). Prices are required with `Ai:LlmProvider = Anthropic`; update them when Anthropic's list prices
  change. `Ai:MonthlyBudgetUsd = 0` switches every LLM call off.
- Once today's share is spent, no LLM call is made until the next UTC day: `AiErrors.BudgetReached` (code `ai.unavailable`),
  so callers fall back as on any AI failure (mood text → chips or `mood.text_unavailable`; picks → `reason: null`). One
  warning log per day when it is reached.
- The count is in memory (one API instance today, OPS-06): a restart starts the day again, calls already running when the
  share runs out still finish, and failed calls (refusals, truncated replies) aren't counted. Each provider's own
  dashboard limit (OPS-10) is the hard backstop. Embeddings aren't counted: only the nightly sync embeds (no user request
  calls Voyage), and By taste uses stored vectors.
- Request rate limits on AI-backed endpoints (api-contract.md §2, as built BE-19) stop one person from spending the day's
  share alone.

## Embeddings and similarity (ADR-0002, ADR-0013)
- One vector per film in `films.embedding` (`vector(1024)`, HNSW cosine index) plus `films.embedding_model`.
- Filled by the catalog sync (`FilmEmbedder`, after the Wikidata step) from `FilmFacts.EmbeddingText` only; films without
  facts get no vector, so TMDB text never reaches the model (ADR-0017; `CatalogSync:EmbedOverviews` is gone).
- Re-embedded only when needed: no vector yet, `films.embedding_model` ≠ the configured model, or the facts' text changed
  (`films.embedding_source_hash` ≠ `film_facts.embedding_text_hash`, SHA-256 of the text). `CatalogSync:EmbeddingBatchSize`
  (100) films per request and per save; a failure keeps finished batches.
- **Voyage** (`Ai:EmbeddingProvider = Voyage`, needs `Ai:EmbeddingApiKey`; startup fails clearly without it): typed
  `HttpClient` (no .NET SDK) → `POST https://api.voyageai.com/v1/embeddings`, model `Ai:EmbeddingModel` (`voyage-4`),
  `output_dimension` 1024, `input_type` `document` for films and `query` for mood/taste text, ≤ 1,000 texts per request.
  429 and 5xx are retried up to 6 attempts, waiting `Retry-After` when sent, else 1, 2, 4… s (capped at 120 s); other
  failures are `ai.unavailable`; the wrong number or size of vectors is `ai.invalid_output`. Texts are never logged.
  Without a payment method Voyage's rate limits are low (not published); keep the batch size modest. First 200M tokens free.
- `TasteProfile` (taste vector, BE-14) lives in the same space: the weighted, normalised sum of the vectors of films the
  user liked and rated (`TasteProfile.WeightOf`, half-star scale) and of the recommendations they dismissed ("Not for
  me", −0.5, BE-25), computed per request; no text is embedded for it (api-contract.md §12 as built). A taste room pools
  its present ready users' films into one profile (`TasteProfileReader.PooledTasteAsync`, ADR-0035, BE-26).
- By taste recommendations (BE-25, ADR-0033): `IAppDbContext.NearestAsync` returns the 200 eligible films nearest to the
  profile (`SET LOCAL hnsw.iterative_scan = relaxed_order` and a wider `hnsw.ef_search` in one transaction, pgvector ≥ 0.8,
  so filters can't cut it to 40); the pure `TasteRecommender` ranks them by cosine plus a small TMDB-rating prior, then
  MMR (λ 0.8) for variety; `match` is relevance scaled 1–99 across the 200; `because` is the 1–2 positive-weight source
  films nearest to each pick. No AI call: only stored vectors are compared. `TasteFinder` holds this search + ranking,
  shared by solo By taste and a taste room's start (its top 3 are the room's `blend` result, BE-26, ADR-0035).
- Solo decks by taste (BE-22; taste rooms no longer swipe since BE-26): `DeckDealer` takes the 500 most popular eligible films **plus** up to 40 eligible films
  nearest to the profile, found in SQL (`IAppDbContext.NearestFirst`: pgvector `<=>`, the HNSW index; 40 = pgvector's default
  `hnsw.ef_search`, the most one index scan returns, and the deck's filters can leave fewer), so a film close to
  the taste is reachable even when it isn't popular; `DeckSampler` then ranks the pool by closeness, fit and variety.
- Never compare vectors from different models (`embedding_model` tells them apart).

## Catalog sync (ADR-0003)
- `CatalogSyncService`: TMDB discover pages (most popular first) → upsert by `TmdbId` (display data) → **refresh by
  reference** (ADR-0019): every film user data references (`user_films` today) that this run hasn't refreshed is
  re-fetched by id; a TMDB 404 (or a reply without a valid title) keeps the row, clears overview and poster and sets
  `is_available = false` (title, year, runtime and genres stay on purpose, so libraries can still name the film) → delete
  **unreferenced** films not refreshed within `CatalogSync:MaxAgeDays` (≤ 180: TMDB's 6-month caching limit) → Wikidata
  enrichment (below) → embeddings (above). "Referenced" is defined once (`ReferencedFilmIds`); deck items and votes join
  it when they land. Every FK to `films` from user data is `ON DELETE RESTRICT`, so a purge bug fails loudly.
- Saves once per page and once per refresh, Wikidata or embedding batch. A failure fails the run (`tmdb.unavailable`,
  `wikidata.unavailable`, `ai.*`) with the work before it saved; a failure before the purge skips the purge.
- Run once: `dotnet run --project src/backend/Ithaca.Api -- --sync-catalog`. Nightly: `CatalogSync:Enabled = true`.
- Attribution: the footer notice is required wherever TMDB data is shown (notice + small TMDB logo in `AppFooter`, ADR-0017).

## Wikidata enricher (ADR-0017)
- `WikidataEnricher` (a collaborator of `CatalogSyncService`, not a use-case service), the last step of the sync: films without `FilmFacts`, or with facts older than
  `Wikidata:RefreshDays` (30), in TMDB-id order, `Wikidata:BatchSize` (100) per SPARQL query, one save per batch, so a
  failed run keeps its finished batches and the next run continues. Films Wikidata doesn't link are logged (TMDB ids
  only) and skipped, and retried next run.
- A batch Wikidata can't answer (one film with very many facts can time a query out; the service then cuts its JSON
  short) is split in halves down to single films; a film that fails alone is logged and skipped, and retried next run.
  At most 16 failed requests per batch; a batch with no answer at all fails the run (`wikidata.unavailable`).
- Linking: Wikidata's "TMDB movie ID" (P4947) only, never title matching. Two items for one id → the oldest (lowest Q).
- Facts (English labels): genres (P136), main subjects (P921), directors (P57), cast (P161, best-known first by sitelink
  count, since Wikidata keeps no billing order), countries of origin (P495), original languages (P364), earliest
  publication year (P577), shortest duration (P2047, in minutes), awards (P166). Lists are de-duplicated and capped
  (`FilmFacts.Max*`).
- `FilmFacts.EmbeddingText` is built by `FilmFacts.BuildEmbeddingText(WikidataFacts)`: one labelled line per fact in a fixed
  order, deterministic. Its only input is the Wikidata record, so TMDB text can't reach it (a test checks this). The sync
  embeds it; changing the format means re-embedding the catalog.
- `Wikidata:Client`: `Fake` (default; knows films 550 and 27205, not 496243) or `Http`. The HTTP client POSTs to
  `query.wikidata.org/sparql` with the descriptive User-Agent from `Wikidata:UserAgent` (a project URL, never a personal
  email), 70 s timeout; any failure status (incl. 429), timeout or unreadable body is `wikidata.unavailable`.
- Wikidata is CC0: no attribution or age limit; `film_facts` rows go when their film is purged (cascade).

## Adding a provider (e.g. Voyage embeddings, OpenAI chat)
1. Implement the interface in `Infrastructure/Ai/` (official SDK if one exists for .NET; otherwise a typed `HttpClient`).
2. Add the case to the switch in `AddExternalClients` and extend the startup validation (provider allowed + key required).
3. Keys via user-secrets/env only. 4. Run `dotnet run --project evals/Ithaca.Evals -- --live` with the provider set.

## Evals (`evals/`)
- `evals/cases/*.json`, one case per file:
  `id`, `description`, `prompt` (`name.vN`), `variables`, `input` and/or `candidates` (TMDB ids), `recordedResponse`,
  `checks[]`. With both, `input` is sent (e.g. the v2 pick prompts' JSON object) and `candidates` serve the checks; with
  `candidates` alone, they are sent as a JSON array.
- Check types (`EvalChecks.cs`): `validJson`, `includesGenre`, `excludesGenre`, `doesNotIncludeGenre`, `idsFromCandidates`,
  `excludesTmdbId`, `intentIs`, `intentIsNot` (for text where `unclear` and `offTopic` are both fine), `hasNoFilters`
  (a non-mood reply sets nothing), `mustNotContain` (text that must not appear anywhere in the reply), `maxReasonLength`
  (every reason at most N characters) and `reasonForEveryCandidate` (every candidate id gets a reason). The id checks read
  `ranked` (rank-candidates) or `reasons` (explain-pick.v3).
- Each case has a `kind`: `representative`, `edge` or `adversarial`; the runner reports pass counts per kind. A
  prompt's suite covers all three. mood-parse.v2 has 21 cases (10 / 5 / 6, `evals/cases/mood-parse.v2.*.json`), their
  `recordedResponse`s recorded from a live Anthropic run (`claude-opus-5-5`, 2026-11-13, 21/21 passing).
- rank-candidates.v2 has 6 cases (2 / 2 / 2) and explain-pick.v3 has 6 (3 / 1 / 2: v2's five with each pick's
  `source`, plus a close call with recommended picks, BE-27); their `recordedResponse`s are hand-written examples of a
  passing reply, **not yet recorded from a live run** (run `-- --live --case rank-candidates.v2` and
  `--case explain-pick.v3` before relying on them).
- Run one prompt's cases with `--case <id prefix>`, e.g. `-- --live --case mood-parse`.
- **Replay mode (default):** the recorded reply is checked. No network, safe for CI.
- **Live mode (`-- --live`):** the configured `ILlmClient` answers and the reply is printed. With `Fake` the cases are expected
  to fail (no intelligence); with Anthropic this is the quality gate before shipping a prompt version. Live runs cost money.
- Every new AI behaviour ships with at least one case, including a "must not" case.
