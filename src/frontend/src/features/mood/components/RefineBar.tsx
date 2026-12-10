import { useState } from 'react'
import { Button, TextArea, ToggleChip } from '@/shared/ui'
import { MAX_TEXT_LENGTH } from '../moodState'
import type { MoodNudge, RefineMoodRequest } from '../types'

/** The one-tap ways to steer (api-contract §15); the server decides what each one does. */
const NUDGE_LABELS: Record<MoodNudge, string> = {
  lighter: 'Lighter',
  darker: 'Darker',
  shorter: 'Shorter',
  older: 'Older',
  newer: 'Newer',
  different: 'Something different',
  seenThese: 'Seen these',
}
const NUDGES = Object.entries(NUDGE_LABELS).map(([value, label]) => ({ value: value as MoodNudge, label }))

type RefineBarProps = {
  onRefine: (refine: RefineMoodRequest) => void
  pending: boolean
  /** A problem with the words or nudge (400); shown on the field. */
  fieldError?: string | undefined
  /** Anything else (limit, rate, server); shown above the button. */
  error?: string | undefined
}

/**
 * "Not quite?": tap a nudge, write a few words, or both, then ask for others. Needs at least one (the button says so).
 * Keeps what was typed when the request fails; the page remounts it (key = turn) once a new turn arrives.
 */
export function RefineBar({ onRefine, pending, fieldError, error }: RefineBarProps) {
  const [nudge, setNudge] = useState<MoodNudge | null>(null)
  const [text, setText] = useState('')
  const ready = nudge !== null || text.trim() !== ''

  return (
    <form
      className="flex flex-col gap-4 rounded-card border-2 border-ink bg-cream p-4"
      onSubmit={(e) => {
        e.preventDefault()
        if (!ready) return
        onRefine({ nudge, text: text.trim() === '' ? null : text.trim() })
      }}
    >
      <h2 className="text-xl font-extrabold tracking-tight">Not quite?</h2>
      <fieldset className="flex flex-wrap gap-2">
        <legend className="sr-only">Nudge the picks</legend>
        {NUDGES.map((n) => (
          <ToggleChip key={n.value} selected={nudge === n.value} disabled={pending} onClick={() => setNudge(nudge === n.value ? null : n.value)}>
            {n.label}
          </ToggleChip>
        ))}
      </fieldset>
      <TextArea
        label="Or tell us more"
        placeholder="e.g. less violent, something from the 90s"
        maxLength={MAX_TEXT_LENGTH}
        counter={`${text.length} / ${MAX_TEXT_LENGTH}`}
        value={text}
        disabled={pending}
        error={fieldError}
        onChange={(e) => setText(e.target.value)}
      />
      {error && (
        <p role="alert" className="font-bold text-pink-text">
          {error}
        </p>
      )}
      <Button type="submit" disabled={!ready || pending} className="w-full">
        {pending ? 'Finding others…' : 'Show me others'}
      </Button>
    </form>
  )
}
