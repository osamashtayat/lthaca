// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { afterEach, describe, expect, it } from 'vitest'
import { MOCK_OWNER_KEY } from '@/mocks/handlers'
import { ownerKey } from './ownerKey'
import { OwnerPage } from './pages/OwnerPage'

afterEach(() => {
  cleanup()
  ownerKey.forget()
})

function Where() {
  const l = useLocation()
  return <p data-testid="where">{`${l.pathname}${l.search}${l.hash}`}</p>
}

function renderOwner(path = '/owner') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/owner" element={<OwnerPage />} />
        </Routes>
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const notFound = () => screen.findByRole('heading', { name: 'Lost the plot' })

describe('OwnerPage (FE-38, ADR-0046)', () => {
  it('is Page Not Found without a key', async () => {
    renderOwner()
    expect(await notFound()).toBeTruthy()
    expect(screen.queryByText('Daily numbers')).toBeNull()
  })

  it('is Page Not Found when the server says the key is wrong, and never shows a sign of the page first', async () => {
    const seen: string[] = []
    const watch = new MutationObserver(() => seen.push(document.body.textContent ?? ''))
    watch.observe(document.body, { childList: true, subtree: true, characterData: true })
    renderOwner('/owner#key=not-the-key')
    expect(await notFound()).toBeTruthy()
    watch.disconnect()
    expect(seen.some((text) => text.includes('Daily numbers') || text.includes('Owner'))).toBe(false)
    expect(document.title).not.toContain('Daily numbers')
    expect(screen.getByTestId('where').textContent).toBe('/owner')
  })

  it('takes the key from the address once, drops it from the address bar and shows the table', async () => {
    renderOwner(`/owner#key=${MOCK_OWNER_KEY}`)
    const table = await screen.findByRole('table')
    expect(screen.getByRole('heading', { name: 'Daily numbers' })).toBeTruthy()
    expect(screen.getByTestId('where').textContent).toBe('/owner')
    expect(ownerKey.read()).toBe(MOCK_OWNER_KEY)
    const rows = within(table).getAllByRole('row')
    // Header, total, then 14 days with today first.
    expect(rows).toHaveLength(16)
    expect(within(rows[1] as HTMLElement).getByRole('rowheader').textContent).toBe('Total')
    expect(within(rows[2] as HTMLElement).getByRole('rowheader').textContent).toBe('Today')
    expect(within(table).getByRole('columnheader', { name: 'Mood queries' })).toBeTruthy()
  })

  it('replaces a wrong kept key with a right one from the address', async () => {
    ownerKey.save('not-the-key')
    renderOwner()
    expect(await notFound()).toBeTruthy()
    cleanup()
    renderOwner(`/owner#key=${MOCK_OWNER_KEY}`)
    expect(await screen.findByRole('table')).toBeTruthy()
  })

  it('uses the key kept on this device and switches the range', async () => {
    ownerKey.save(MOCK_OWNER_KEY)
    const user = userEvent.setup()
    renderOwner()
    await screen.findByRole('table')
    await user.click(screen.getByRole('radio', { name: '7 days' }))
    await waitFor(() => expect(within(screen.getByRole('table')).getAllByRole('row')).toHaveLength(9))
  })

  it('forgets the key and becomes Page Not Found', async () => {
    ownerKey.save(MOCK_OWNER_KEY)
    const user = userEvent.setup()
    renderOwner()
    await user.click(await screen.findByRole('button', { name: 'Forget key on this device' }))
    expect(await notFound()).toBeTruthy()
    expect(ownerKey.read()).toBeNull()
  })
})
