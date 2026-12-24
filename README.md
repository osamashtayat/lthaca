<div align="center">

<img src="src/frontend/public/icon-192.png" width="88" alt="Ithaca app icon">

# Ithaca

**Pick a movie tonight, alone or with friends.**

[![CI](https://github.com/osamashtayat/lthaca/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/osamashtayat/lthaca/actions/workflows/ci.yml)

[ithacamovies.com](https://ithacamovies.com) · [Architecture](docs/architecture.md) · [API contract](docs/api-contract.md) · [Decisions](docs/decisions/README.md)

</div>

Ithaca is a website, built for phones first, that ends the "what should we watch?" conversation. Swipe through films on
your own, describe the mood you're in, or open a room and send your friends the link. Everyone swipes the same deck, and
the room stops when you all say yes to the same film. You can try it without an account, and friends join a room with
just a name.

| Just swipe | By mood | Open a room | Match |
|:---:|:---:|:---:|:---:|
| <img src="docs/images/just-swipe.jpg" width="200" alt="A swipe deck showing Fight Club, with pass, seen it and yes buttons and quick filters on top"> | <img src="docs/images/by-mood.jpg" width="200" alt="Three film picks for a mood, each with a one-line reason"> | <img src="docs/images/room-lobby.jpg" width="200" alt="A room lobby with a room code, an invite button and three members ready"> | <img src="docs/images/room-match.jpg" width="200" alt="The match screen: all three members want to watch Parasite"> |

<sub>Screenshots use sample data. Film posters come from TMDB.</sub>

## What it does

**On your own**

- **Just swipe:** right if you'd watch it, left if not, up if you've seen it. Filter by runtime, decade, language or genre.
- **By mood:** pick a mood or describe it in your own words and get three films. Not quite right? Ask for something
  lighter, shorter or older, for up to four rounds.
- **By taste:** films close to the ones you love. Import your Letterboxd history or tap 10 to 20 favourites.
- **My Cinema:** what you've seen, liked, rated and saved for later.

**With friends (2 to 8 people)**

- **Swipe together:** a deck of 15 films, votes in real time, and a match when everyone says yes.
- **No match?** The room gets its best compromise, and the host can deal 15 more films.
- **Blend your tastes:** skip the swiping and get three films from everyone's favourites combined.
- **Share the result** as a picture for a story or a chat.

## How it works

```mermaid
flowchart LR
    phone["React app"] -->|"/api"| api["ASP.NET Core API"]
    phone <-->|"/hubs · SignalR"| api
    api --> db[("PostgreSQL + pgvector")]
    api -->|"mood text, short reasons"| claude["Claude"]
    api -->|"embeddings"| voyage["Voyage AI"]
    tmdb["TMDB"] -->|"catalog sync"| api
    wikidata["Wikidata"] -->|"film facts for the AI"| api
```

- **The AI never invents a film.** Claude reads the mood, chooses from a list of films we send it, and writes the short
  reasons. Every film id it returns is checked against that list. If it's down or over budget, the app carries on
  without it.
- **Films come from our own catalog**, synced from TMDB into PostgreSQL, so building a deck never waits on TMDB.
- **TMDB is for display, Wikidata is for the AI.** TMDB text is never sent to a model ([ADR-0017](docs/decisions/0017-tmdb-terms-and-ai.md)).
- **Votes are plain HTTP requests.** SignalR only tells the room what changed ([ADR-0015](docs/decisions/0015-votes-over-http.md)).

| Part | Built with |
|---|---|
| Backend | .NET 10, ASP.NET Core, EF Core, SignalR |
| Frontend | React 19, TypeScript, Vite, Tailwind CSS v4, TanStack Query |
| Data | PostgreSQL 17 with pgvector |
| AI | Claude (Anthropic), Voyage AI embeddings |
| Production | Cloudflare Pages and a Worker in front of one VPS running Docker |

## Run it locally

No API keys needed: every external service has an offline fake that is on by default.

### Everything in Docker

```bash
cp .env.example .env
docker compose up --build
```

Open <http://localhost:8080>. The database starts with three sample films, enough to check that it runs. For real decks,
[add a real catalog](#use-real-films-and-ai).

### Only the frontend

The quickest way to see every screen. Needs Node 22 or newer. The dev server answers from a mock API, so there is no
backend or database to start.

```bash
cd src/frontend
npm install
npm run dev
```

Open <http://localhost:5273>.

### Backend and frontend together

Needs the .NET 10 SDK, Node 22 or newer, and Docker for the database. From the repo root:

```bash
cp .env.example .env                 # skip if you already have one
docker compose up -d db
set -a; source .env; set +a          # dotnet doesn't read .env by itself
dotnet tool restore
dotnet ef database update --project src/backend/Ithaca.Infrastructure --startup-project src/backend/Ithaca.Api
dotnet run --project src/backend/Ithaca.Api
```

Then, in a second terminal:

```bash
cd src/frontend
npm install
VITE_API_MOCKS=off npm run dev
```

The API runs on port 5280 and the site on <http://localhost:5273>. <http://localhost:5273/dev/status> shows whether the
two are talking.

### Use real films and AI

Set these in `.env`, which git ignores:

| For | Settings |
|---|---|
| Films (TMDB) | `Tmdb__Client=Http`, `Tmdb__ApiKey` |
| Film facts (Wikidata) | `Wikidata__Client=Http`, no key needed |
| Mood and reasons (Claude) | `Ai__LlmProvider=Anthropic`, `Ai__ApiKey` |
| Taste matching (Voyage AI) | `Ai__EmbeddingProvider=Voyage`, `Ai__EmbeddingApiKey` |

Then load `.env` again and fill the catalog once:

```bash
set -a; source .env; set +a
dotnet run --project src/backend/Ithaca.Api -- --sync-catalog
```

[docs/ai.md](docs/ai.md) covers models, prompts and spending limits.

## Test it

```bash
dotnet build Ithaca.slnx
dotnet test tests/backend/Ithaca.Tests      # needs Docker running
dotnet run --project evals/Ithaca.Evals     # AI evals on recorded replies, no network

cd src/frontend
npm run typecheck && npm run lint && npm test && npm run build
```

CI runs all of this on every pull request, checks that the API contract, generated types and migrations are up to date,
and starts the full Docker stack.

## Find your way around

```
src/backend/     API, services, domain and data access
src/frontend/    the React app
tests/backend/   unit, architecture, contract and database tests
contracts/       OpenAPI file and real-time event names
prompts/         versioned AI prompts
evals/           test cases for the prompts
deploy/          Cloudflare Worker, Pages headers and server setup
docs/            architecture, conventions, backlog and decisions
```

| To | Read |
|---|---|
| Understand the code | [docs/architecture.md](docs/architecture.md) |
| Change something, as a person or a coding agent | [AGENTS.md](AGENTS.md) |
| See what's planned | [docs/backlog.md](docs/backlog.md) |
| Learn why it's built this way | [docs/decisions/](docs/decisions/README.md) |
| Deploy or roll back | [docs/deployment.md](docs/deployment.md) |

Found a bug? [Open an issue](https://github.com/osamashtayat/lthaca/issues).

## Credits

Film data and images come from [TMDB](https://www.themoviedb.org), film facts from [Wikidata](https://www.wikidata.org).

This website uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.
