import { Link, useNavigate } from 'react-router'
import { notify } from '@/shared/notify'
import { Button } from '@/shared/ui'
import { useCurrentUser } from '../api/useCurrentUser'
import { useSignOut } from '../api/useSignOut'
import { isAccount } from '../types'

/**
 * "Sign in" for visitors, guests and anonymous users (ADR-0039); "Sign out" (with the name) for accounts. Signing out
 * goes home: on a solo screen the session guard would otherwise start a new anonymous user at once.
 * Used in the ☰ menu, the desktop header and Profile.
 */
export function SessionAction({ onNavigate, className = '' }: { onNavigate?: () => void; className?: string }) {
  const session = useCurrentUser()
  const signOut = useSignOut()
  const navigate = useNavigate()

  if (session.isPending || session.isError) return null

  if (!isAccount(session.data)) {
    return (
      <Link
        to="/sign-in"
        onClick={onNavigate}
        className={`inline-flex min-h-11 items-center justify-center rounded-full border-2 border-ink bg-yellow px-5 font-extrabold text-ink no-underline ${className}`}
      >
        Sign in
      </Link>
    )
  }

  return (
    <Button
      variant="outline"
      className={className}
      disabled={signOut.isPending}
      onClick={() => {
        signOut.mutate(undefined, {
          onSuccess: () => {
            onNavigate?.()
            void navigate('/')
          },
          onError: (error) => notify.apiError(error),
        })
      }}
    >
      Sign out · {session.data.displayName}
    </Button>
  )
}
