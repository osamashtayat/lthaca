import { Navigate, Outlet, useLocation } from 'react-router'
import { ErrorState, LoadingState } from '@/shared/ui'
import { useCurrentUser } from '../api/useCurrentUser'
import { isAccount } from '../types'

/**
 * Layout guard for account-only routes (`/profile`): renders the nested routes for a signed-in account, otherwise sends
 * the caller to `/sign-in?next=<where they were going>`. Visitors, room guests and anonymous users (ADR-0039) all go
 * to sign in. The server still enforces access (401); this only saves the round trip and the dead-end screen.
 */
export function RequireAccount() {
  const session = useCurrentUser()
  const location = useLocation()

  if (session.isPending) return <LoadingState label="Checking your session…" />
  if (session.isError) return <ErrorState error={session.error} onRetry={() => void session.refetch()} />
  if (!isAccount(session.data)) {
    const next = `${location.pathname}${location.search}`
    return <Navigate to={`/sign-in?next=${encodeURIComponent(next)}`} replace />
  }
  return <Outlet />
}
