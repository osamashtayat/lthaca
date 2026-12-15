import { useEffect, useMemo, useState } from 'react'
import { notify } from '@/shared/notify'
import { Button, SegmentedControl, ShareIcon, Sheet, shareFileOrDownload } from '@/shared/ui'
import { resultCardContent, resultCardFileName, resultCardShareText, type ResultCardFormat } from '../resultCard'
import { renderResultCard } from '../resultCardImage'
import type { RoomResult } from '../types'

const FORMATS = [
  { value: 'story', label: 'Stories' },
  { value: 'square', label: 'Chats' },
] as const

type Card = { format: ResultCardFormat; blob: Blob; url: string }

/**
 * "Share result": a picture of the room's match or top picks, made in the browser (ADR-0043), in 9:16 for Stories or
 * 1:1 for chats. The picture is made when the sheet opens, so the share itself runs straight from the tap (phones
 * only open the share sheet from a tap).
 */
export function ShareResult({ result }: { result: Pick<RoomResult, 'kind' | 'picks'> }) {
  const content = useMemo(() => resultCardContent(result), [result])
  const [open, setOpen] = useState(false)
  const [format, setFormat] = useState<ResultCardFormat>('story')
  const [card, setCard] = useState<Card | null>(null)
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    if (!open || !content) return
    let active = true
    let url: string | null = null
    renderResultCard(content, format).then(
      (blob) => {
        if (!active) return
        url = URL.createObjectURL(blob)
        setCard({ format, blob, url })
      },
      () => active && setFailed(true),
    )
    return () => {
      active = false
      if (url) URL.revokeObjectURL(url)
    }
  }, [open, content, format])

  if (!content) return null

  // A new picture is made on every open and size change; the old one's URL is revoked by the effect's cleanup.
  const start = (next: ResultCardFormat) => {
    setCard(null)
    setFailed(false)
    setFormat(next)
  }

  const share = async () => {
    if (!card) return
    const file = new File([card.blob], resultCardFileName(content, card.format), { type: 'image/png' })
    const outcome = await shareFileOrDownload(file, { title: 'Ithaca', text: resultCardShareText(content) })
    if (outcome === 'downloaded') notify.success('Picture saved')
    if (outcome !== 'cancelled') setOpen(false)
  }

  return (
    <>
      <Button variant="yellow" onClick={() => {
          start(format)
          setOpen(true)
        }}>
        <ShareIcon size={20} />
        Share result
      </Button>
      <Sheet open={open} onClose={() => setOpen(false)} title="Share your result">
        <div className="flex flex-col gap-4">
          <SegmentedControl label="Picture size" options={FORMATS} value={format} onChange={start} />
          <div className="flex h-[50dvh] max-h-96 items-center justify-center rounded-card bg-beige p-3">
            {card ? (
              <img
                src={card.url}
                alt={content.kind === 'match' ? `Card: our room matched on ${content.films[0]?.title ?? ''}` : `Card: ${content.headline.toLowerCase()}`}
                className="max-h-full max-w-full border-2 border-ink shadow-hard"
              />
            ) : failed ? (
              <p role="alert" className="text-sm font-bold">
                Couldn&apos;t make the picture. Try again in a moment.
              </p>
            ) : (
              <p className="text-sm text-ink-muted">Making your picture…</p>
            )}
          </div>
          <Button size="lg" disabled={!card} onClick={() => void share()}>
            <ShareIcon size={20} />
            Share picture
          </Button>
        </div>
      </Sheet>
    </>
  )
}
