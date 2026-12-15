import type { components } from '@/shared/api'

/** How long a film may run (api-contract §3): the choices By mood and Just swipe's quick filters offer. */
export const RUNTIME_OPTIONS: readonly { value: components['schemas']['RuntimeLimit']; label: string }[] = [
  { value: 'under90', label: 'Under 90' },
  { value: 'upTo2h', label: 'Up to 2h' },
  { value: 'any', label: 'Any' },
]

/** ISO 639-1 codes the language pickers offer (By mood, quick filters); `null` is "any language". */
export const LANGUAGE_OPTIONS: readonly { value: string; label: string }[] = [
  { value: '', label: 'Any language' },
  { value: 'en', label: 'English' },
  { value: 'ar', label: 'Arabic' },
  { value: 'fr', label: 'French' },
  { value: 'es', label: 'Spanish' },
  { value: 'de', label: 'German' },
  { value: 'it', label: 'Italian' },
  { value: 'ja', label: 'Japanese' },
  { value: 'ko', label: 'Korean' },
]
