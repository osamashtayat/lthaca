// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import type { ReactNode } from 'react'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { afterEach, describe, expect, it } from 'vitest'
import { getMockSession, MOCK_ANONYMOUS, MOCK_GUEST, MOCK_PASSWORD, MOCK_RESET_TOKEN, MOCK_USER, MOCK_VERIFICATION_TOKEN, setMockSession } from '@/mocks/authStore'
import { PROBLEM_MESSAGES } from '@/shared/api/problem'
import { RequireAccount } from './components/RequireAccount'
import { RequireSession } from './components/RequireSession'
import { SessionAction } from './components/SessionAction'
import { VerifyEmailBanner } from './components/VerifyEmailBanner'
import { ForgotPasswordPage } from './pages/ForgotPasswordPage'
import { ResetPasswordPage } from './pages/ResetPasswordPage'
import { SignInPage } from './pages/SignInPage'
import { VerifyEmailPage } from './pages/VerifyEmailPage'

afterEach(cleanup)

function Where() {
  const l = useLocation()
  return <p data-testid="where">{`${l.pathname}${l.search}`}</p>
}

function renderAt(path: string, ui: ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        {ui}
        <Where />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

const guarded = (
  <Routes>
    <Route element={<RequireSession />}>
      <Route path="/cinema" element={<p>cinema</p>} />
    </Route>
    <Route element={<RequireAccount />}>
      <Route path="/profile" element={<p>profile</p>} />
    </Route>
    <Route path="/sign-in" element={<SignInPage />} />
    <Route path="/" element={<p>home</p>} />
  </Routes>
)

describe('RequireSession (solo routes, ADR-0039)', () => {
  it('lets a signed-in user through', async () => {
    renderAt('/cinema', guarded)
    expect(await screen.findByText('cinema')).toBeTruthy()
  })

  it('starts an anonymous session for a visitor instead of redirecting', async () => {
    setMockSession(null)
    renderAt('/cinema?shelf=liked', guarded)
    expect(await screen.findByText('cinema')).toBeTruthy()
    expect(screen.getByTestId('where').textContent).toBe('/cinema?shelf=liked')
    expect(getMockSession()?.kind).toBe('anonymous')
  })

  it('lets an anonymous user through', async () => {
    setMockSession(MOCK_ANONYMOUS)
    renderAt('/cinema', guarded)
    expect(await screen.findByText('cinema')).toBeTruthy()
  })

  it("shows a room guest the server's 409 with a sign-in link", async () => {
    setMockSession(MOCK_GUEST)
    renderAt('/cinema', guarded)
    expect((await screen.findByRole('alert')).textContent).toContain(PROBLEM_MESSAGES['auth.guest_session'])
    expect(screen.getByRole('link', { name: 'Sign in' }).getAttribute('href')).toBe('/sign-in?next=%2Fcinema')
    expect(screen.queryByText('cinema')).toBeNull()
  })
})

describe('RequireAccount (/profile)', () => {
  it('lets an account through', async () => {
    renderAt('/profile', guarded)
    expect(await screen.findByText('profile')).toBeTruthy()
  })

  it('redirects a visitor to /sign-in?next=…', async () => {
    setMockSession(null)
    renderAt('/profile?tab=x', guarded)
    await screen.findByRole('heading', { name: 'Welcome' })
    expect(screen.getByTestId('where').textContent).toBe('/sign-in?next=%2Fprofile%3Ftab%3Dx')
  })

  it('redirects an anonymous user, who can then sign in', async () => {
    setMockSession(MOCK_ANONYMOUS)
    renderAt('/profile', guarded)
    await screen.findByRole('heading', { name: 'Welcome' })
    expect(screen.getByTestId('where').textContent).toBe('/sign-in?next=%2Fprofile')
    await userEvent.type(screen.getByLabelText('Email'), 'lina@example.com')
    await userEvent.type(screen.getByLabelText('Password'), MOCK_PASSWORD)
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    expect(await screen.findByText('profile')).toBeTruthy()
  })

  it('treats a guest as signed out', async () => {
    setMockSession(MOCK_GUEST)
    renderAt('/profile', guarded)
    await screen.findByRole('heading', { name: 'Welcome' })
    expect(screen.getByTestId('where').textContent).toContain('/sign-in?next=')
  })
})

describe('SignInPage', () => {
  it('opens on Create account with ?mode=register', async () => {
    setMockSession(MOCK_ANONYMOUS)
    renderAt('/sign-in?mode=register', guarded)
    expect(((await screen.findByRole('radio', { name: 'Create account' })) as HTMLInputElement).checked).toBe(true)
  })

  it('shows the invalid-credentials message', async () => {
    setMockSession(null)
    renderAt('/sign-in', guarded)
    await userEvent.type(await screen.findByLabelText('Email'), 'lina@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'wrong-password')
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    expect((await screen.findByRole('alert')).textContent).toContain("don't match")
  })

  it('shows 400 field errors under the fields', async () => {
    setMockSession(null)
    renderAt('/sign-in', guarded)
    await userEvent.click(await screen.findByRole('button', { name: 'Sign in' }))
    await waitFor(() => expect(screen.getByLabelText('Email').getAttribute('aria-invalid')).toBe('true'))
    expect(screen.getByLabelText('Password').getAttribute('aria-invalid')).toBe('true')
  })

  it('trims whitespace around email on register', async () => {
    setMockSession(null)
    renderAt('/sign-in', guarded)
    await userEvent.click(await screen.findByRole('radio', { name: 'Create account' }))
    await userEvent.type(screen.getByLabelText('Name'), 'Sam')
    await userEvent.type(screen.getByLabelText('Email'), '  sam@example.com  ')
    await userEvent.type(screen.getByLabelText('Password'), 'Password1!')
    await userEvent.type(screen.getByLabelText('Confirm password'), 'Password1!')
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }))
    expect(await screen.findByText('home')).toBeTruthy()
  })

  it('signs in and follows ?next=', async () => {
    setMockSession(null)
    renderAt('/sign-in?next=%2Fcinema', guarded)
    await userEvent.type(await screen.findByLabelText('Email'), 'lina@example.com')
    await userEvent.type(screen.getByLabelText('Password'), MOCK_PASSWORD)
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }))
    expect(await screen.findByText('cinema')).toBeTruthy()
  })

  it('creates an account', async () => {
    setMockSession(null)
    renderAt('/sign-in', guarded)
    await userEvent.click(await screen.findByRole('radio', { name: 'Create account' }))
    await userEvent.type(screen.getByLabelText('Name'), 'Sam')
    await userEvent.type(screen.getByLabelText('Email'), 'sam@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'Password1!')
    await userEvent.type(screen.getByLabelText('Confirm password'), 'Password1!')
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }))
    expect(await screen.findByText('home')).toBeTruthy()
  })

  it('shows live password requirements and blocks submit when unmet or mismatched', async () => {
    setMockSession(null)
    renderAt('/sign-in', guarded)
    await userEvent.click(await screen.findByRole('radio', { name: 'Create account' }))
    await userEvent.type(screen.getByLabelText('Name'), 'Sam')
    await userEvent.type(screen.getByLabelText('Email'), 'sam@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'weakpass')
    await userEvent.type(screen.getByLabelText('Confirm password'), 'different')
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }))

    expect(screen.getByText('Meet all password requirements below.')).toBeTruthy()
    expect(screen.getByText("Passwords don't match.")).toBeTruthy()
    expect(screen.getByText('An uppercase letter (A–Z)').closest('li')?.getAttribute('data-met')).toBe('false')
    expect(screen.getByText('A lowercase letter (a–z)').closest('li')?.getAttribute('data-met')).toBe('true')
    expect(screen.queryByText('home')).toBeNull()
  })

  it('reports a taken email', async () => {
    setMockSession(null)
    renderAt('/sign-in', guarded)
    await userEvent.click(await screen.findByRole('radio', { name: 'Create account' }))
    await userEvent.type(screen.getByLabelText('Name'), 'Lina')
    await userEvent.type(screen.getByLabelText('Email'), 'lina@example.com')
    await userEvent.type(screen.getByLabelText('Password'), 'Password1!')
    await userEvent.type(screen.getByLabelText('Confirm password'), 'Password1!')
    await userEvent.click(screen.getByRole('button', { name: 'Create account' }))
    expect((await screen.findByRole('alert')).textContent).toContain('already has an account')
  })

  it('joins a room by code', async () => {
    setMockSession(null)
    renderAt('/sign-in', <Routes><Route path="/sign-in" element={<SignInPage />} /><Route path="/rooms/:code" element={<p>room</p>} /></Routes>)
    await userEvent.type(await screen.findByLabelText('Room code'), 'abcd')
    await userEvent.click(screen.getByRole('button', { name: 'Join' }))
    expect(await screen.findByText('room')).toBeTruthy()
    expect(screen.getByTestId('where').textContent).toBe('/rooms/abcd')
  })
})

describe('SessionAction', () => {
  it('offers Sign out to a user, then Sign in, and goes home', async () => {
    renderAt('/cinema', <SessionAction />)
    await userEvent.click(await screen.findByRole('button', { name: /Sign out/ }))
    expect(await screen.findByRole('link', { name: 'Sign in' })).toBeTruthy()
    expect(screen.getByTestId('where').textContent).toBe('/')
  })

  it('offers Sign in to an anonymous user (ADR-0039)', async () => {
    setMockSession(MOCK_ANONYMOUS)
    renderAt('/', <SessionAction />)
    expect(await screen.findByRole('link', { name: 'Sign in' })).toBeTruthy()
  })
})

const resetRoutes = (
  <Routes>
    <Route path="/sign-in" element={<SignInPage />} />
    <Route path="/forgot-password" element={<ForgotPasswordPage />} />
    <Route path="/reset-password" element={<ResetPasswordPage />} />
    <Route path="/" element={<p>home</p>} />
  </Routes>
)

describe('Forgot password', () => {
  it('is linked from the sign-in form', async () => {
    setMockSession(null)
    renderAt('/sign-in', resetRoutes)
    await userEvent.click(await screen.findByRole('link', { name: 'Forgot password?' }))
    expect(await screen.findByRole('heading', { name: 'Forgot your password?' })).toBeTruthy()
  })

  it('gives the same answer for any well-formed email', async () => {
    setMockSession(null)
    renderAt('/forgot-password', resetRoutes)
    await userEvent.type(await screen.findByLabelText('Email'), 'nobody@example.com')
    await userEvent.click(screen.getByRole('button', { name: 'Send reset link' }))
    expect((await screen.findByRole('status')).textContent).toContain('If an account exists')
  })

  it('shows a 400 under the email field', async () => {
    setMockSession(null)
    renderAt('/forgot-password', resetRoutes)
    await userEvent.type(await screen.findByLabelText('Email'), 'nope')
    await userEvent.click(screen.getByRole('button', { name: 'Send reset link' }))
    await waitFor(() => expect(screen.getByLabelText('Email').getAttribute('aria-invalid')).toBe('true'))
  })
})

describe('Reset password', () => {
  it('strips the token from the URL, sets the password, signs in and goes home', async () => {
    setMockSession(null)
    renderAt(`/reset-password?token=${MOCK_RESET_TOKEN}`, resetRoutes)
    const passwordInput = await screen.findByLabelText('New password')
    expect(screen.getByTestId('where').textContent).toBe('/reset-password')
    await userEvent.type(passwordInput, 'BrandNew1!')
    await userEvent.type(screen.getByLabelText('Confirm new password'), 'BrandNew1!')
    await userEvent.click(screen.getByRole('button', { name: 'Save password' }))
    expect(await screen.findByText('home')).toBeTruthy()
  })

  it('shows unmet requirements and blocks submit for a weak or mismatched password', async () => {
    setMockSession(null)
    renderAt(`/reset-password?token=${MOCK_RESET_TOKEN}`, resetRoutes)
    await userEvent.type(await screen.findByLabelText('New password'), 'short')
    await userEvent.type(screen.getByLabelText('Confirm new password'), 'other')
    await userEvent.click(screen.getByRole('button', { name: 'Save password' }))
    await waitFor(() => expect(screen.getByLabelText('New password').getAttribute('aria-invalid')).toBe('true'))
    expect(screen.getByText("Passwords don't match.")).toBeTruthy()
  })

  it('explains an expired or used link and offers a new one', async () => {
    setMockSession(null)
    renderAt('/reset-password?token=stale', resetRoutes)
    await userEvent.type(await screen.findByLabelText('New password'), 'BrandNew1!')
    await userEvent.type(screen.getByLabelText('Confirm new password'), 'BrandNew1!')
    await userEvent.click(screen.getByRole('button', { name: 'Save password' }))
    expect((await screen.findByRole('alert')).textContent).toContain('expired or was already used')
    await userEvent.click(screen.getByRole('link', { name: 'Ask for a new link' }))
    expect(await screen.findByRole('heading', { name: 'Forgot your password?' })).toBeTruthy()
  })

  it('handles a link without a token', async () => {
    setMockSession(null)
    renderAt('/reset-password', resetRoutes)
    expect((await screen.findByRole('alert')).textContent).toContain('incomplete')
  })
})

describe('Email verification', () => {
  it('strips the token from the URL and verifies the email', async () => {
    setMockSession({ ...MOCK_USER, emailVerified: false })
    renderAt(
      `/verify-email?token=${MOCK_VERIFICATION_TOKEN}`,
      <Routes>
        <Route path="/verify-email" element={<VerifyEmailPage />} />
        <Route path="/" element={<p>home</p>} />
      </Routes>,
    )
    expect(await screen.findByText('Your email is verified.')).toBeTruthy()
    expect(screen.getByTestId('where').textContent).toBe('/verify-email')
  })

  it('explains an invalid verification link', async () => {
    setMockSession(null)
    renderAt(
      '/verify-email?token=bad',
      <Routes>
        <Route path="/verify-email" element={<VerifyEmailPage />} />
        <Route path="/sign-in" element={<SignInPage />} />
      </Routes>,
    )
    expect((await screen.findByRole('alert')).textContent).toContain('not valid or has expired')
  })

  it('shows the banner once for unverified users and hides it after dismissal', async () => {
    localStorage.clear()
    setMockSession({ ...MOCK_USER, emailVerified: false })
    const { unmount } = renderAt('/', <VerifyEmailBanner />)
    expect((await screen.findByRole('status')).textContent).toContain('verify your email')
    await userEvent.click(screen.getByRole('button', { name: 'Dismiss' }))
    expect(screen.queryByRole('status')).toBeNull()

    // Re-mounting stays dismissed for that user.
    unmount()
    renderAt('/', <VerifyEmailBanner />)
    await waitFor(() => expect(screen.queryByRole('status')).toBeNull())
  })
})
