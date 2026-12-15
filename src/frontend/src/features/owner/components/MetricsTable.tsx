import type { OwnerMetricsCounts, OwnerMetricsDay } from '../types'

/** The columns, in the order of the metrics script (api-contract.md §17 says what each counts). */
const COLUMNS: readonly { key: keyof OwnerMetricsCounts; label: string }[] = [
  { key: 'newUsers', label: 'New users' },
  { key: 'accounts', label: 'Accounts' },
  { key: 'soloDecks', label: 'Solo decks' },
  { key: 'swipes', label: 'Swipes' },
  { key: 'moodQueries', label: 'Mood queries' },
  { key: 'rooms', label: 'Rooms' },
  { key: 'roomsTwoPlus', label: 'Rooms 2+' },
  { key: 'votes', label: 'Votes' },
  { key: 'results', label: 'Results' },
  { key: 'matches', label: 'Matches' },
  { key: 'guests', label: 'Guests' },
  { key: 'imports', label: 'Imports' },
]

/** "Tue 15 Dec" for a `YYYY-MM-DD` day; the date is already the owner's, so it is formatted as UTC to stay put. */
function dayLabel(day: string) {
  return new Intl.DateTimeFormat('en-GB', { weekday: 'short', day: 'numeric', month: 'short', timeZone: 'UTC' }).format(
    new Date(`${day}T00:00:00Z`),
  )
}

const cell = 'border-b border-line px-3 py-2 text-right font-mono tabular-nums'
const stickyCell = 'sticky left-0 z-10 border-b border-r-2 border-line border-r-ink px-3 py-2 text-left whitespace-nowrap'

function Counts({ counts }: { counts: OwnerMetricsCounts }) {
  return COLUMNS.map(({ key }) => (
    <td key={key} className={`${cell} ${counts[key] === 0 ? 'text-ink-muted' : ''}`}>
      {counts[key]}
    </td>
  ))
}

/**
 * One row per day, newest first, with the total on top. On a phone it scrolls sideways inside its card while the day
 * stays pinned on the left.
 */
export function MetricsTable({ days, total }: { days: readonly OwnerMetricsDay[]; total: OwnerMetricsCounts }) {
  return (
    <div className="overflow-x-auto rounded-tile border-2 border-ink bg-cream shadow-hard">
      <table className="w-max min-w-full border-collapse text-sm">
        <caption className="sr-only">Daily product numbers, newest day first, with the total</caption>
        <thead>
          <tr className="bg-beige">
            <th scope="col" className={`${stickyCell} bg-beige font-mono text-xs uppercase tracking-[0.12em] text-ink-muted`}>
              Day
            </th>
            {COLUMNS.map(({ key, label }) => (
              <th key={key} scope="col" className="border-b border-line px-3 py-2 text-right text-xs font-extrabold whitespace-nowrap">
                {label}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          <tr className="bg-yellow font-extrabold">
            <th scope="row" className={`${stickyCell} bg-yellow`}>
              Total
            </th>
            <Counts counts={total} />
          </tr>
          {days.map((row, index) => (
            <tr key={row.day}>
              <th scope="row" className={`${stickyCell} bg-cream font-bold`}>
                {index === 0 ? 'Today' : dayLabel(row.day)}
              </th>
              <Counts counts={row.counts} />
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
