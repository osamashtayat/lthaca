import { useState } from 'react'
import { LANGUAGE_OPTIONS, RUNTIME_OPTIONS, useGenres } from '@/features/films'
import { LoadingState, Sheet, ToggleChip } from '@/shared/ui'
import { DECADE_OPTIONS, decadeLabel, hasQuickFilters, NO_QUICK_FILTERS, type QuickFilters } from '../quickFilters'

type Picker = 'runtime' | 'decade' | 'language' | 'genre'

type Option = { key: string; label: string; selected: boolean; apply: QuickFilters }

type QuickFilterBarProps = {
  /** The deck's filters; null when it has none. */
  value: QuickFilters | null
  /** A new set of filters: the caller starts a fresh deck with them. */
  onChange: (filters: QuickFilters) => void
}

const TITLES: Record<Picker, string> = { runtime: 'How long?', decade: 'Which decade?', language: 'Which language?', genre: 'Which genre?' }

/**
 * Just swipe's quick filters (FE-37): a row of chips above the card (Runtime, Decade, Language, Genre). Each opens a sheet
 * with one choice; picking one hands the new filters to `onChange`. The server applies them (api-contract §5).
 */
export function QuickFilterBar({ value, onChange }: QuickFilterBarProps) {
  const filters = value ?? NO_QUICK_FILTERS
  const [open, setOpen] = useState<Picker | null>(null)
  const genres = useGenres()

  const languageLabel = LANGUAGE_OPTIONS.find((o) => o.value === filters.language)?.label ?? filters.language?.toUpperCase()
  const chips: { picker: Picker; label: string; active: boolean }[] = [
    {
      picker: 'runtime',
      label: filters.maxRuntime !== 'any' ? (RUNTIME_OPTIONS.find((o) => o.value === filters.maxRuntime)?.label ?? 'Runtime') : 'Runtime',
      active: filters.maxRuntime !== 'any',
    },
    { picker: 'decade', label: filters.decade !== null ? decadeLabel(filters.decade) : 'Decade', active: filters.decade !== null },
    { picker: 'language', label: (filters.language && languageLabel) || 'Language', active: !!filters.language },
    { picker: 'genre', label: filters.genre ?? 'Genre', active: !!filters.genre },
  ]

  function options(picker: Picker): Option[] {
    switch (picker) {
      case 'runtime':
        return RUNTIME_OPTIONS.map((o) => ({
          key: o.value,
          label: o.label,
          selected: filters.maxRuntime === o.value,
          apply: { ...filters, maxRuntime: o.value },
        }))
      case 'decade':
        return [null, ...DECADE_OPTIONS].map((d) => ({
          key: String(d),
          label: d === null ? 'Any decade' : decadeLabel(d),
          selected: filters.decade === d,
          apply: { ...filters, decade: d },
        }))
      case 'language':
        return LANGUAGE_OPTIONS.map((o) => ({
          key: o.value || 'any',
          label: o.label,
          selected: (filters.language ?? '') === o.value,
          apply: { ...filters, language: o.value || null },
        }))
      case 'genre':
        return [null, ...(genres.data ?? [])].map((g) => ({
          key: g ?? 'any',
          label: g ?? 'Any genre',
          selected: filters.genre === g,
          apply: { ...filters, genre: g },
        }))
    }
  }

  function choose(option: Option) {
    setOpen(null)
    if (!option.selected) onChange(option.apply)
  }

  return (
    <>
      <fieldset className="-mx-4 flex min-w-0 gap-2 overflow-x-auto border-0 px-4 pb-1">
        <legend className="sr-only">Quick filters</legend>
        {chips.map((c) => (
          <ToggleChip
            key={c.picker}
            selected={c.active}
            aria-haspopup="dialog"
            aria-label={`${TITLES[c.picker]} ${c.active ? c.label : 'Any'}`}
            className="shrink-0"
            onClick={() => setOpen(c.picker)}
          >
            {c.label}
          </ToggleChip>
        ))}
        {hasQuickFilters(value) && (
          <button
            type="button"
            className="inline-flex min-h-11 shrink-0 items-center px-2 font-bold text-pink-text"
            onClick={() => onChange(NO_QUICK_FILTERS)}
          >
            Clear
          </button>
        )}
      </fieldset>

      <Sheet open={open !== null} onClose={() => setOpen(null)} title={open ? TITLES[open] : ''}>
        {open === 'genre' && genres.isPending ? (
          <LoadingState label="Loading genres…" />
        ) : (
          <div className="flex flex-wrap gap-2">
            {open &&
              options(open).map((o) => (
                <ToggleChip key={o.key} selected={o.selected} onClick={() => choose(o)}>
                  {o.label}
                </ToggleChip>
              ))}
          </div>
        )}
      </Sheet>
    </>
  )
}
