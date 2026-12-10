import { useLocation } from 'react-router'
import { ButtonLink } from '@/shared/ui'
import { useCurrentUser } from '../api/useCurrentUser'
import { isAnonymous } from '../types'

/**
 * "Save your picks: create an account", shown only to anonymous users (ADR-0039) at the natural moments: a deck's top 3,
 * My Cinema, a finished import. A nudge, not a wall. The link opens "Create account" and comes back here; the server
 * moves everything to the account, the client sends nothing extra.
 */
export function AccountNudge({ className = '' }: { className?: string }) {
  const session = useCurrentUser()
  const location = useLocation()
  if (!isAnonymous(session.data)) return null

  const next = encodeURIComponent(`${location.pathname}${location.search}`)
  return (
    <aside
      aria-label="Save your picks"
      className={`flex flex-wrap items-center justify-between gap-3 rounded-card border-2 border-ink bg-yellow px-4 py-3 text-ink shadow-hard ${className}`}
    >
      <div className="flex flex-col gap-0.5">
        <p className="font-extrabold">Save your picks: create an account</p>
        <p className="text-sm">Everything you did here comes with you. Already have one? Sign in instead.</p>
      </div>
      <ButtonLink variant="outline" to={`/sign-in?mode=register&next=${next}`}>
        Create account
      </ButtonLink>
    </aside>
  )
}
