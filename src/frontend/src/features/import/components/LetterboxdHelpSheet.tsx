import { useRef, useState } from 'react'
import { IconButton, Sheet } from '@/shared/ui'

/**
 * The "?" next to anything that needs the Letterboxd export (FE-13's empty state, FE-14's `/import`): a 44px button
 * that opens the steps in a bottom sheet and gives focus back to itself when the sheet closes. The steps live here once.
 */
export function LetterboxdHelpSheet() {
  const [open, setOpen] = useState(false)
  const trigger = useRef<HTMLButtonElement>(null)

  function close() {
    setOpen(false)
    trigger.current?.focus()
  }

  return (
    <>
      <IconButton ref={trigger} aria-label="How to get your Letterboxd file" aria-haspopup="dialog" onClick={() => setOpen(true)}>
        <span aria-hidden="true" className="text-lg font-extrabold">
          ?
        </span>
      </IconButton>
      <Sheet open={open} onClose={close} title="Get your Letterboxd ZIP">
        <ol className="flex list-decimal flex-col gap-3 pl-5">
          <li>
            Open{' '}
            <a href="https://letterboxd.com" target="_blank" rel="noopener noreferrer" className="font-semibold underline">
              letterboxd.com
            </a>{' '}
            in your browser (not the app) and sign in.
          </li>
          <li>
            Go to <strong className="font-semibold">Settings → Data → Export your data</strong> (or open{' '}
            <a href="https://letterboxd.com/user/exportdata/" target="_blank" rel="noopener noreferrer" className="font-semibold underline">
              letterboxd.com/user/exportdata
            </a>
            ).
          </li>
          <li>
            Tap <strong className="font-semibold">Export Data</strong> to download the ZIP, then upload it here.
          </li>
        </ol>
        <p className="mt-4 text-ink-muted">We only read your watched films, ratings, likes, and watchlist. The file isn&apos;t saved.</p>
      </Sheet>
    </>
  )
}
