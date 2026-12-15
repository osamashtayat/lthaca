// @vitest-environment jsdom
import { cleanup, render } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { usePageMeta, type PageMeta } from './usePageMeta'

function Page(props: PageMeta) {
  usePageMeta(props)
  return null
}

const content = (selector: string) => document.head.querySelector(selector)?.getAttribute('content') ?? null

beforeEach(() => {
  document.head.innerHTML =
    '<title>Ithaca: pick a movie</title><meta name="description" content="Site-wide"><meta property="og:title" content="Site OG"><meta property="og:description" content="Site OG desc">'
})
afterEach(cleanup)

describe('usePageMeta (ADR-0040 §1)', () => {
  it('updates the existing tags and adds a canonical, without duplicating tags', () => {
    render(<Page title="Browse" description="Every film." path="/browse" />)
    expect(document.title).toBe('Browse · Ithaca')
    expect(content('meta[name="description"]')).toBe('Every film.')
    expect(content('meta[property="og:title"]')).toBe('Browse · Ithaca')
    expect(content('meta[property="og:description"]')).toBe('Every film.')
    expect(document.head.querySelector('link[rel="canonical"]')?.getAttribute('href')).toBe('https://ithacamovies.com/browse')
    expect(document.head.querySelectorAll('meta[name="description"]')).toHaveLength(1)
    expect(document.head.querySelector('meta[name="robots"]')).toBeNull()
  })

  it('puts the site-wide values back when the page unmounts', () => {
    const { unmount } = render(<Page title="Gone" description="Nope" path="/x" noindex />)
    expect(content('meta[name="robots"]')).toBe('noindex')
    unmount()
    expect(document.title).toBe('Ithaca: pick a movie')
    expect(content('meta[name="description"]')).toBe('Site-wide')
    expect(content('meta[property="og:title"]')).toBe('Site OG')
    expect(document.head.querySelector('link[rel="canonical"]')).toBeNull()
    expect(document.head.querySelector('meta[name="robots"]')).toBeNull()
  })

  it('leaves tags it was not given alone', () => {
    render(<Page path="/" />)
    expect(document.title).toBe('Ithaca: pick a movie')
    expect(content('meta[name="description"]')).toBe('Site-wide')
  })
})
