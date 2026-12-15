import { useQueryClient } from '@tanstack/react-query'
import { useEffect, useReducer, useState } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { ApiError } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import { usePageMeta } from '@/shared/seo'
import { Button, ErrorState, LoadingState, MonoLabel, NotFoundPage, SegmentedControl } from '@/shared/ui'
import { useOwnerMetrics } from '../api/useOwnerMetrics'
import { MetricsTable } from '../components/MetricsTable'
import { keyFromHash, ownerKey } from '../ownerKey'
import type { OwnerMetrics } from '../types'

const RANGES = [
  { value: '7', label: '7 days' },
  { value: '14', label: '14 days' },
  { value: '30', label: '30 days' },
] as const

type Range = (typeof RANGES)[number]['value']

/**
 * The owner's daily metrics (ADR-0046). Without a key on this device, or when the server says the key is wrong (404),
 * it is exactly Page Not Found, so nobody else can tell it exists. The key comes once in `#key=…` and leaves the
 * address bar straight away.
 */
export function OwnerPage() {
  const { hash, pathname, search } = useLocation()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  // Read on every render: the hash wins until the effect below has stored it; "Forget" clears storage and re-renders.
  const [, rerender] = useReducer((n: number) => n + 1, 0)
  const key = keyFromHash(hash) ?? ownerKey.read()
  const [range, setRange] = useState<Range>('14')
  const metrics = useOwnerMetrics(key, Number(range))

  useEffect(() => {
    const fromHash = keyFromHash(hash)
    if (fromHash === null) return
    ownerKey.save(fromHash)
    // A new key: nothing answered for another key may stand (a cached 404 or someone else's numbers).
    queryClient.removeQueries({ queryKey: queryKeys.owner.all })
    void navigate({ pathname, search, hash: '' }, { replace: true })
  }, [hash, pathname, search, navigate, queryClient])

  const forget = () => {
    ownerKey.forget()
    queryClient.removeQueries({ queryKey: queryKeys.owner.all })
    rerender()
  }

  if (key === null || (metrics.error instanceof ApiError && metrics.error.status === 404)) return <NotFoundPage />
  // Until the server has accepted the key once, show nothing that says this page exists: a neutral spinner or error.
  if (metrics.data === undefined) {
    return metrics.isError ? (
      <ErrorState error={metrics.error} onRetry={() => void metrics.refetch()} />
    ) : (
      <LoadingState label="Loading…" />
    )
  }
  return <OwnerMetricsView metrics={metrics} data={metrics.data} range={range} onRange={setRange} onForget={forget} />
}

/** `Asia/Amman` → `Amman`. */
const zoneName = (zone: string) => (zone.split('/').at(-1) ?? zone).replaceAll('_', ' ')

type MetricsQuery = ReturnType<typeof useOwnerMetrics>

/** The visible page; its own component so Page Not Found's title and noindex stand when the page is hidden. */
function OwnerMetricsView({
  metrics,
  data,
  range,
  onRange,
  onForget,
}: {
  metrics: MetricsQuery
  data: OwnerMetrics
  range: Range
  onRange: (range: Range) => void
  onForget: () => void
}) {
  usePageMeta({ title: 'Daily numbers', noindex: true })
  return (
    <section className="flex flex-col gap-5">
      <header className="flex flex-col gap-1">
        <MonoLabel>Owner · {zoneName(data.timeZone)} time</MonoLabel>
        <h1 className="text-3xl font-extrabold tracking-tight">Daily numbers</h1>
      </header>
      <div className="max-w-sm">
        <SegmentedControl label="How many days" options={RANGES} value={range} onChange={onRange} />
      </div>
      {metrics.isError ? (
        <ErrorState error={metrics.error} onRetry={() => void metrics.refetch()} />
      ) : (
        <div className={`transition-opacity ${metrics.isPlaceholderData ? 'opacity-60' : ''}`}>
          <MetricsTable days={data.days} total={data.total} />
        </div>
      )}
      <div>
        <Button variant="outline" onClick={onForget}>
          Forget key on this device
        </Button>
      </div>
    </section>
  )
}
