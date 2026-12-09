# Taste

`TasteProfile` (taste vector) built from likes, ratings and imports; similarity search over `films.embedding`.

- `TasteService.GetAsync` → `TasteDto` (readiness + taste receipt; api-contract.md §12). `TasteErrors.NotReady` (`taste.not_ready`).
- `TasteService.PickAsync` → the solo film picker (ADR-0029, `TastePicksRequest`): contract stub until BE-14c.
- `TasteService.DismissAsync` → "Not for me" (ADR-0033, BE-25): a `TasteDismissal` row, idempotent.
- `TasteExclusions`: parses the recommendations' `exclude` ("Show me others", ADR-0036): an extra filter on the films
  searched, for this request only (BE-28).
- `TasteService.RecommendationsAsync` → the By taste list (ADR-0033, BE-25): the 200 nearest eligible films
  (`IAppDbContext.NearestAsync`, iterative HNSW scan) ranked by `TasteRecommender`; `Taste:MinVoteCount` keeps obscure
  films out.
- `TasteProfileReader`: collaborator for readiness (`Taste:SignalsNeeded`, `TasteOptions`) and profiles (with their source films, `TasteAsync`; dismissals weigh −0.5), used by
  `DeckService` (decks by taste), `RoomService` (host readiness) and `RoomDeckService` (the blended room deck).
- `TasteRecommender`: pure ranking of recommendations (cosine + quality prior, MMR λ 0.8, `match` 1–99, `because`),
  unit-tested.
- `TasteReceipt`: pure receipt rules (`topGenres`, `notForYou`), unit-tested.
- The vector math (`WeightOf`, `Build`, `Blend`) is the domain's `Ithaca.Domain.Taste.TasteProfile`; `DeckSampler.Closeness`
  turns it into a ranking boost.
