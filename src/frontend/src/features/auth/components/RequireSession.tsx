import { useEffect, useRef } from 'react'
import { Outlet, useLocation } from 'react-router'
import { ApiError, toUserMessage } from '@/shared/api'
import { ButtonLink, ErrorState, LoadingState, TicketCard } from '@/shared/ui'
import { useCurrentUser } from '../api/useCurrentUser'
import { useEnsureSession } from '../api/useEnsureSession'
import { isUser } from '../types'

/**
 * Layout guard for the solo routes (deck, mood, taste, My Cinema, import; ADR-0039): renders them for any user, an
 * anonymous one included. Without a session it asks the server for an anonymous one first, so a visitor goes
 * straight in. A room guest gets 409 `auth.guest_session` and sees that message with a sign-in link.
 */
export function RequireSession() {
  const session = useCurrentUser()
  const ensure = useEnsureSession()
  const location = useLocation()
  const asked = useRef(false)
  const needsSession = session.isSuccess && !isUser(session.data)

  useEffect(() => {
    // Asked once per signed-out spell: a guest's 409 doesn't loop, and signing out later asks again.
    if (!needsSession) {
      asked.current = false
      return
    }
    if (asked.current) return
    asked.current = true
    ensure.mutate()
  }, [needsSession, ensure])

  if (session.isPending) return <LoadingState label="Checking your session…" />
  if (session.isError) return <ErrorState error={session.error} onRetry={() => void session.refetch()} />
  if (isUser(session.data)) return <Outlet />

  if (ensure.error instanceof ApiError && ensure.error.code === 'auth.guest_session') {
    const next = `${location.pathname}${location.search}`
    return (
      <div className="mx-auto flex w-full max-w-md flex-col gap-6">
        <TicketCard stubLabel="GUEST" stubValue="!">
          <div role="alert" className="flex flex-col gap-4">
            <p className="font-bold">{toUserMessage(ensure.error)}</p>
            <ButtonLink variant="yellow" className="self-start" to={`/sign-in?next=${encodeURIComponent(next)}`}>
              Sign in
            </ButtonLink>
          </div>
        </TicketCard>
      </div>
    )
  }
  if (ensure.isError) return <ErrorState error={ensure.error} onRetry={() => ensure.mutate()} />
  return <LoadingState label="Getting things ready…" />
}
