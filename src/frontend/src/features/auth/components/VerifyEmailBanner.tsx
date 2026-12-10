import { useState } from 'react'
import { notify } from '@/shared/notify'
import { Button } from '@/shared/ui'
import { useCurrentUser } from '../api/useCurrentUser'
import { useResendVerification } from '../api/useResendVerification'
import { isAccount } from '../types'

const DISMISSED_PREFIX = 'ithaca.verify-banner.dismissed.'

function isDismissed(userId: string): boolean {
  try {
    return globalThis.localStorage?.getItem(DISMISSED_PREFIX + userId) === '1'
  } catch {
    return false
  }
}

function markDismissed(userId: string) {
  try {
    globalThis.localStorage?.setItem(DISMISSED_PREFIX + userId, '1')
  } catch {
    // Private mode / storage unavailable: local component state still hides it for this session.
  }
}

/**
 * Shown once at the top of the page for unverified signed-in users. Once dismissed, it stays hidden and the
 * verification prompt remains on Profile until the email is verified.
 */
export function VerifyEmailBanner() {
  const session = useCurrentUser()
  const resend = useResendVerification()
  const [dismissedId, setDismissedId] = useState<string | null>(null)

  if (!isAccount(session.data) || session.data.emailVerified) return null
  const userId = session.data.id
  if (dismissedId === userId || isDismissed(userId)) return null

  return (
    <output className="mx-auto mb-5 flex w-full max-w-(--content-max-width) flex-wrap items-center justify-between gap-3 rounded-card border-2 border-ink bg-yellow px-4 py-3 text-ink shadow-hard-sm">
      <p className="text-sm font-bold">Check your inbox to verify your email.</p>
      <div className="flex items-center gap-2">
        <Button
          variant="outline"
          disabled={resend.isPending}
          onClick={() => {
            resend.mutate(undefined, {
              onSuccess: () => notify.success('Verification link sent. Check your email.'),
              onError: (error) => notify.apiError(error),
            })
          }}
        >
          Resend link
        </Button>
        <button
          type="button"
          aria-label="Dismiss"
          onClick={() => {
            markDismissed(userId)
            setDismissedId(userId)
          }}
          className="inline-flex min-h-11 min-w-11 items-center justify-center rounded-full border-2 border-ink bg-cream px-3 text-sm font-extrabold text-ink"
        >
          ✕
        </button>
      </div>
    </output>
  )
}
