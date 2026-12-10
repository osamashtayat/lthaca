import { useState } from 'react'
import { isUser, RoomCodeForm, useCurrentUser } from '@/features/auth'
import { ButtonLink, MonoLabel, SegmentedControl, TicketCard } from '@/shared/ui'
import { dayLabelFor, greetingFor } from '../greeting'

type Who = 'solo' | 'group'
const WHO = [
  { value: 'solo', label: 'Just me' },
  { value: 'group', label: 'With friends' },
] as const

/**
 * "Tonight": the home screen. A visitor can toggle and join by code; every other action leads to `/sign-in` (with
 * `next` set so they land where they were going). Who may do what is the server's call; this only picks the link.
 */
export function TonightPage({ now: given }: { now?: Date }) {
  const [now] = useState(() => given ?? new Date())
  const session = useCurrentUser()
  const [who, setWho] = useState<Who>('solo')

  const user = isUser(session.data) ? session.data : null
  const signedIn = user !== null
  // FE-12 acceptance: visitors may toggle and join by code; every other action (hosting a room included) leads to sign-in.
  // While the session loads the links point at the real page: its own guard sends a visitor to sign-in anyway.
  const to = (path: string) => (signedIn || session.isPending ? path : `/sign-in?next=${encodeURIComponent(path)}`)
  const name = user?.displayName ?? null

  return (
    <div className="mx-auto flex w-full max-w-md flex-col gap-6 pb-6 lg:max-w-3xl">
      <div className="flex flex-col gap-2">
        <MonoLabel>{dayLabelFor(now)}</MonoLabel>
        <h1 className="text-4xl font-extrabold tracking-tight">
          {greetingFor(now)}
          {name ? `, ${name}` : ''}
        </h1>
        <p className="text-ink-muted">What are we watching tonight?</p>
      </div>

      <SegmentedControl label="Who is watching" options={WHO} value={who} onChange={setWho} />

      <div className="flex flex-col gap-6 lg:grid lg:grid-cols-2">
        <TicketCard
          className="lg:col-span-2"
          stubLabel={who === 'solo' ? 'ADMIT 1' : 'ADMIT 2–8'}
          stubValue={who === 'solo' ? '1' : '+'}
        >
          <div className="flex flex-col gap-3">
            <h2 className="text-2xl font-extrabold tracking-tight">{who === 'solo' ? 'Just swipe' : 'Start a room'}</h2>
            <p className="text-ink-muted">
              {who === 'solo'
                ? 'Swipe a deck: right if you would watch it, left if not, up if you have seen it.'
                : 'Share a link, everyone swipes, and the room finds the film you all agree on.'}
            </p>
            <ButtonLink to={who === 'solo' ? to('/deck') : to('/rooms')}>
              {who === 'solo' ? 'Just swipe' : 'Start a room'}
            </ButtonLink>
          </div>
        </TicketCard>

        <TicketCard stubLabel="BY MOOD" stubValue="~">
          <div className="flex flex-1 flex-col gap-3">
            <h2 className="text-xl font-extrabold tracking-tight">{who === 'solo' ? 'By mood' : 'Group by mood'}</h2>
            <p className="text-ink-muted">
              {who === 'solo'
                ? 'Tell us the vibe and we pick three films for you.'
                : "Pick a vibe together, then swipe the room's matches."}
            </p>
            <ButtonLink className="mt-auto" to={who === 'solo' ? to('/mood') : to('/rooms?mode=mood')}>
              {who === 'solo' ? 'Pick a mood' : 'Start a mood room'}
            </ButtonLink>
          </div>
        </TicketCard>

        <TicketCard stubLabel="BY TASTE" stubValue="♥">
          <div className="flex flex-1 flex-col gap-3">
            <h2 className="text-xl font-extrabold tracking-tight">{who === 'solo' ? 'By taste' : 'Blend your tastes'}</h2>
            <p className="text-ink-muted">
              {who === 'solo'
                ? 'A deck built from the films you have loved.'
                : "Pool everyone's favourites and get three picks for the group."}
            </p>
            <ButtonLink className="mt-auto" to={who === 'solo' ? to('/taste') : to('/rooms?mode=taste')}>
              {who === 'solo' ? 'Build from my taste' : 'Start a taste room'}
            </ButtonLink>
          </div>
        </TicketCard>
      </div>

      <RoomCodeForm />
    </div>
  )
}
