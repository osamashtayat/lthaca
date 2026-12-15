// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it } from 'vitest'
import { PrivacyPage } from './PrivacyPage'
import { TermsPage } from './TermsPage'

afterEach(cleanup)

describe('legal pages (L5 texts)', () => {
  it('Terms: eight points, TMDB sentence, details filled in', () => {
    render(<TermsPage />)
    expect(screen.getByRole('heading', { level: 1, name: 'Terms of Use' })).toBeTruthy()
    expect(screen.getAllByRole('heading', { level: 2 })).toHaveLength(8)
    expect(screen.getByText(/not endorsed or certified by TMDB/)).toBeTruthy()
    expect(screen.getByText(/Run by osama/)).toBeTruthy()
    expect(screen.getByText('Last updated: 16 November 2026')).toBeTruthy()
  })

  it('Privacy: six points, four services (ADR-0041 adds analytics), details filled in, no server location', () => {
    render(<PrivacyPage />)
    expect(screen.getByRole('heading', { level: 1, name: 'Privacy Policy' })).toBeTruthy()
    expect(screen.getAllByRole('heading', { level: 2 })).toHaveLength(6)
    expect(screen.getAllByRole('listitem').filter((li) => li.closest('ul'))).toHaveLength(4)
    expect(screen.queryByText(/servers are in/)).toBeNull()
    expect(screen.getByText(/hello@ithacamovies.com/)).toBeTruthy()
  })
})
