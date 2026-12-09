import { describe, expect, it } from 'vitest'
import { canSubmitPicks, PICKS_MAX, PICKS_MIN, pickCounter } from './pickLimits'

describe('picker limits (ADR-0029)', () => {
  it('allows a submit only with 10–20 films', () => {
    expect([0, 9, 10, 15, 20, 21].map(canSubmitPicks)).toEqual([false, false, true, true, true, false])
    expect([PICKS_MIN, PICKS_MAX]).toEqual([10, 20])
  })

  it('counts towards 10, then towards 20', () => {
    expect(pickCounter(7)).toBe('7 of 10')
    expect(pickCounter(10)).toBe('10 of 20')
    expect(pickCounter(20)).toBe('20 of 20')
  })
})
