import { FilmPicker, PICKS_MAX, PICKS_MIN } from '@/features/taste'
import { Button, MonoLabel } from '@/shared/ui'
import { useSetRoomTaste } from '../api/useSetRoomTaste'
import { readyCount } from '../roomCode'
import type { Room } from '../types'

/**
 * "Group — add your taste" (ADR-0029): a taste room member the server doesn't have enough taste for picks 10–20 films.
 * Ready comes back from the API (`isReady`); until then their taste isn't in the blend. They may skip to the lobby.
 */
export function TasteStep({ room, onSkip }: { room: Room; onSkip: () => void }) {
  const save = useSetRoomTaste(room.code)
  return (
    <FilmPicker
      intro={
        <div className="flex flex-col gap-2">
          <MonoLabel>{room.name}</MonoLabel>
          <h1 className="text-4xl font-extrabold tracking-tight">Add your taste</h1>
          <p className="text-ink-muted">
            Your taste isn&apos;t in the blend yet. Pick {PICKS_MIN} to {PICKS_MAX} films you love so tonight&apos;s
            picks count you in.
          </p>
          <p className="font-mono text-xs uppercase tracking-[0.12em] text-ink-muted">{readyCount(room.members)}</p>
        </div>
      }
      submitLabel="Add my taste"
      isPending={save.isPending}
      error={save.error}
      onSubmit={(tmdbIds) => save.mutate({ tmdbIds })}
      footer={
        <Button variant="outline" onClick={onSkip} className="w-full">
          Skip for now
        </Button>
      }
    />
  )
}
