/** Codes are case-insensitive (`pop-428` = `POP-428`); the URL, the cache keys and the hub use this one spelling. */
export const normalizeRoomCode = (code: string): string => code.trim().toUpperCase()

export const MODE_LABEL = { justSwipe: 'Just swipe', mood: 'By mood', taste: 'By taste' } as const

export type ValidRoomMode = keyof typeof MODE_LABEL

export const parseRoomMode = (raw: string | null): ValidRoomMode =>
  raw === 'mood' || raw === 'taste' || raw === 'justSwipe' ? raw : 'justSwipe'

export const MODE_OPTIONS = [
  { value: 'justSwipe', label: MODE_LABEL.justSwipe },
  { value: 'mood', label: MODE_LABEL.mood },
  // Needs the host to be ready (422 `taste.not_ready`, ADR-0029); members who aren't can pick films in the lobby.
  { value: 'taste', label: MODE_LABEL.taste },
] as const

/** Taste rooms (ADR-0029): who the blend leaves out. A display from `isReady`, never a rule; the server decides. */
export const notReadyNames = (members: readonly { isReady: boolean; displayName: string }[]) =>
  members.filter((m) => !m.isReady).map((m) => m.displayName)

/** "2 OF 3 READY": what the host sees on the start button. */
export const readyCount = (members: readonly { isReady: boolean }[]) =>
  `${members.filter((m) => m.isReady).length} OF ${members.length} READY`

/** "Anything you'd rather skip?" Private to the member: the group never sees these (api-contract §6). */
export const HARD_NO_OPTIONS = [
  { value: 'horror', label: 'Horror' },
  { value: 'gore', label: 'Gore' },
  { value: 'subtitles', label: 'Subtitles' },
  { value: 'musicals', label: 'Musicals' },
  { value: 'sadEndings', label: 'Sad endings' },
] as const
