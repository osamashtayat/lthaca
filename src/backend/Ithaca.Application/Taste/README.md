# Taste

`TasteProfile` (taste vector) built from likes, ratings and imports; similarity search over `films.embedding`.

- `TasteService.GetAsync` → `TasteDto` (readiness + taste receipt; api-contract.md §12). `TasteErrors.NotReady` (`taste.not_ready`).
- `TasteService.RecommendationsAsync` / `DismissAsync` → the By taste list and "Not for me" (ADR-0033, BE-25): the 200
  nearest eligible films (`IAppDbContext.NearestAsync`, iterative HNSW scan) ranked by `TasteRecommender`; dismissals are
  `TasteDismissal` rows (−0.5 in the profile). `Taste:MinVoteCount` keeps obscure films out.
- `TasteRecommender`: pure ranking (cosine + quality prior, MMR λ 0.8, `match` 1–99, `because`), unit-tested.
- `TasteProfileReader`: collaborator for readiness (`Taste:SignalsNeeded`, `TasteOptions`) and profiles (with their source films, `TasteAsync`), used by
  `DeckService` (decks by taste), `RoomService` (host readiness) and `RoomDeckService` (the blended room deck).
- `TasteReceipt`: pure receipt rules (`topGenres`, `notForYou`), unit-tested.
- The vector math (`WeightOf`, `Build`, `Blend`) is the domain's `Ithaca.Domain.Taste.TasteProfile`; `DeckSampler.Closeness`
  turns it into a ranking boost.
