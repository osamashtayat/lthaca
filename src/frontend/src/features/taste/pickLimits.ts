/**
 * The film picker's limits (ADR-0029, api-contract §12: `TastePicks.Min` / `Max`). They are not in the OpenAPI schema,
 * so they live here once. The server validates the same range (400 `errors.tmdbIds`); this only shapes the screen.
 */
export const PICKS_MIN = 10
export const PICKS_MAX = 20

/** Submit is allowed only with 10–20 films picked. */
export const canSubmitPicks = (count: number) => count >= PICKS_MIN && count <= PICKS_MAX

/** "7 of 10" until the minimum, then "12 of 20" towards the most the picker takes. */
export const pickCounter = (count: number) => `${count} of ${count < PICKS_MIN ? PICKS_MIN : PICKS_MAX}`
