# Decks

Solo decks (`Deck`, `DeckItem`, `Swipe`; api-contract.md §5). Built: "Just swipe" (BE-08), with optional quick filters
(BE-34: `QuickFilters` on the deck, applied through `DeckFilter.FromQuickFilters`). By mood: BE-09. By taste: BE-14
(the sampler adds closeness to the user's `TasteProfile`, see `../Taste/`).

- `DeckService`: the use cases (create, get, next batch, swipe, top 3). Reads and writes through `IAppDbContext` only.
- `DeckDealer`: collaborator that deals a batch for solo decks and rooms' shared decks (`RoomDeckService`); `DeckFilter`
  holds the hard limits (a mood, or a room's combined moods and hard nos).
  Candidates: the most popular eligible films, plus (by taste) the eligible films nearest to the `TasteProfile` in SQL
  (`IAppDbContext.NearestFirst`, pgvector, BE-22).
- `DeckSampler`: pure picking logic (sampler variety, fit with signals, top-3 ranking), unit-tested without a database.
- `DeckSignals`: how much each swipe or library row counts.
- The top 3 is our order, then re-ranked with a reason each by `PickAdvisor` (Application/Ai, BE-13; docs/ai.md → AI picks).
- Films come from our own `films` table (ADR-0003). Deck items reference films, so the sync never purges them (ADR-0019).
