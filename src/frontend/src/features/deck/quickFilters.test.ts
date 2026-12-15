import { describe, expect, it } from 'vitest'
import { deckStartPath, hasQuickFilters, NO_QUICK_FILTERS, quickFiltersFromParams, quickFiltersToParams } from './quickFilters'

describe('quick filters in the URL', () => {
  it('reads every filter, and round-trips', () => {
    const filters = quickFiltersFromParams(new URLSearchParams('runtime=upTo2h&decade=1990&language=KO&genre=Comedy'))
    expect(filters).toEqual({ maxRuntime: 'upTo2h', decade: 1990, language: 'ko', genre: 'Comedy' })
    expect(quickFiltersFromParams(quickFiltersToParams(filters))).toEqual(filters)
  })

  it('treats missing or unknown values as "any"', () => {
    expect(quickFiltersFromParams(new URLSearchParams(''))).toEqual(NO_QUICK_FILTERS)
    expect(quickFiltersFromParams(new URLSearchParams('runtime=forever&decade=1995&language=korean&genre=%20'))).toEqual(NO_QUICK_FILTERS)
  })

  it('a deck without filters starts at /deck', () => {
    expect(hasQuickFilters(NO_QUICK_FILTERS)).toBe(false)
    expect(hasQuickFilters(null)).toBe(false)
    expect(deckStartPath(NO_QUICK_FILTERS)).toBe('/deck')
    expect(deckStartPath({ ...NO_QUICK_FILTERS, decade: 2000, genre: 'Science Fiction' })).toBe('/deck?decade=2000&genre=Science+Fiction')
  })
})
