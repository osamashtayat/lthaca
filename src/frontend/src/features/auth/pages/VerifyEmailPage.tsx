import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { toUserMessage } from '@/shared/api'
import { ErrorState, LoadingState, TicketCard } from '@/shared/ui'
import { useCurrentUser } from '../api/useCurrentUser'
import { useVerifyEmail } from '../api/useVerifyEmail'
import { isAccount } from '../types'

/** The emailed verification link's page: `/verify-email?token=…`. Strips the token from the URL and posts it. */
export function VerifyEmailPage() {
  const session = useCurrentUser()
  const [params] = useSearchParams()
  const [token] = useState(() => params.get('token') ?? '')
  const navigate = useNavigate()
  const verify = useVerifyEmail()
  const submitted = useRef(false)

  useEffect(() => {
    if (params.has('token')) {
      void navigate('/verify-email', { replace: true })
    }
  }, [navigate, params])

  // Wait for `/api/auth/me` so the XSRF cookie is set before posting the token.
  useEffect(() => {
    if (session.isPending || session.isError || token === '' || submitted.current) return
    submitted.current = true
    verify.mutate(token)
  }, [session.isError, session.isPending, token, verify])

  if (session.isPending) return <LoadingState label="Verifying your email…" />
  if (session.isError) return <ErrorState error={session.error} onRetry={() => void session.refetch()} />

  const signedIn = isAccount(session.data)
  const fallbackHref = signedIn ? '/profile' : '/sign-in'
  const fallbackLabel = signedIn ? 'Go to profile' : 'Back to sign in'

  return (
    <div className="mx-auto flex w-full max-w-md flex-col gap-8">
      <div className="flex flex-col gap-2">
        <h1 className="text-4xl font-extrabold tracking-tight">Email verification</h1>
      </div>

      <TicketCard stubLabel="VERIFY" stubValue="✓">
        {token === '' ? (
          <div role="alert" className="flex flex-col gap-4">
            <p className="font-bold text-pink-text">
              This verification link is incomplete. Open the link from your email again, or ask for a new one.
            </p>
            <Link to={fallbackHref} className="inline-flex min-h-11 items-center font-bold text-ink underline">
              {fallbackLabel}
            </Link>
          </div>
        ) : verify.isPending || verify.isIdle ? (
          <LoadingState label="Verifying your email…" />
        ) : verify.isError ? (
          <div role="alert" className="flex flex-col gap-4">
            <p className="font-bold text-pink-text">{toUserMessage(verify.error)}</p>
            <Link to={fallbackHref} className="inline-flex min-h-11 items-center font-bold text-ink underline">
              {fallbackLabel}
            </Link>
          </div>
        ) : (
          <output className="flex flex-col gap-4">
            <p className="font-bold">Your email is verified.</p>
            <p className="text-ink-muted">You’re all set.</p>
            <Link to="/" className="inline-flex min-h-11 items-center font-bold text-ink underline">
              Start picking
            </Link>
          </output>
        )}
      </TicketCard>
    </div>
  )
}
