// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, describe, expect, it } from 'vitest'
import { NotFoundPage } from './NotFoundPage'

afterEach(cleanup)

describe('NotFoundPage (FE-38)', () => {
  it('says the page is missing, offers ways back and keeps out of search results', () => {
    render(
      <MemoryRouter>
        <NotFoundPage />
      </MemoryRouter>,
    )
    expect(screen.getByRole('heading', { name: 'Lost the plot' })).toBeTruthy()
    const ways = screen.getByRole('navigation', { name: 'Ways back' })
    expect(screen.getByRole('link', { name: 'Back to tonight' }).getAttribute('href')).toBe('/')
    expect(screen.getByRole('link', { name: 'Just swipe' }).getAttribute('href')).toBe('/deck')
    expect(screen.getByRole('link', { name: 'Rooms' }).getAttribute('href')).toBe('/rooms')
    expect(ways).toBeTruthy()
    expect(document.querySelector('meta[name="robots"]')?.getAttribute('content')).toBe('noindex')
  })
})
