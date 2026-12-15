import type { components } from '@/shared/api'
import { getMockSession } from './authStore'
import { mockFilms } from './fixtures'

type FilmDto = components['schemas']['FilmDto']
type RoomDto = components['schemas']['RoomDto']
type RoomMemberDto = components['schemas']['RoomMemberDto']
type RoomMode = components['schemas']['RoomMode']
type RoomStatus = components['schemas']['RoomStatus']
type DeckItemDto = components['schemas']['DeckItemDto']
type SwipeDirection = components['schemas']['SwipeDirection']
type RoomResultDto = components['schemas']['RoomResultDto']
type RoomPickDto = components['schemas']['RoomPickDto']
type RoomProgressDto = components['schemas']['RoomProgressDto']

/** One member's vote on one deck item. */
type StoredVote = { voteId: string; direction: SwipeDirection }

export const MOCK_MAX_MEMBERS = 8
export const MOCK_DECK_SIZE = 15
export const MOCK_MAX_DECK_SIZE = 30
/** A lobby the dev server and tests can join without creating one first (hosted by a mock friend). */
export const MOCK_ROOM_CODE = 'POP-428'
/** A taste room (ADR-0029) to try the lobby's picker step: Omar hosts and is ready, the guest Noor isn't. */
export const MOCK_TASTE_ROOM_CODE = 'BLD-731'

type StoredRoom = Omit<RoomDto, 'me'> & {
  /** itemId → memberId → vote. */
  votes: Record<string, Record<string, StoredVote>>
  result: RoomResultDto | null
  /** Members the server took out while they were away (ADR-0042): they come back as the same member on join. */
  away?: RoomMemberDto[]
}
const KEY = 'ithaca.mock.rooms'
const CODE_WORDS = ['POP', 'REEL', 'CUT', 'FILM', 'SET', 'LOT']

let counter = 0
let rooms = load()

function seedRoom(): StoredRoom {
  const host = mockMember('Omar', { isHost: true, isReady: true, id: '0190c4a2-0000-7000-8000-0000000000a1' })
  const friend = mockMember('Noor', { isReady: false, id: '0190c4a2-0000-7000-8000-0000000000a2' })
  return {
    id: '0190c4a2-0000-7000-8000-0000000000b1',
    code: MOCK_ROOM_CODE,
    name: 'Friday Film Club',
    mode: 'mood',
    status: 'lobby',
    startsAt: null,
    createdAt: '2026-01-01T18:00:00Z',
    deckSize: 0,
    maxMembers: MOCK_MAX_MEMBERS,
    members: [host, friend],
    votes: {},
    result: null,
  }
}

function seedTasteRoom(): StoredRoom {
  const host = mockMember('Omar', { isHost: true, isReady: true, id: '0190c4a2-0000-7000-8000-0000000000c1' })
  const guest = mockMember('Noor', { kind: 'guest', isReady: false, id: '0190c4a2-0000-7000-8000-0000000000c2' })
  return {
    id: '0190c4a2-0000-7000-8000-0000000000d1',
    code: MOCK_TASTE_ROOM_CODE,
    name: 'Blend Night',
    mode: 'taste',
    status: 'lobby',
    startsAt: null,
    createdAt: '2026-01-01T18:00:00Z',
    deckSize: 0,
    maxMembers: MOCK_MAX_MEMBERS,
    members: [host, guest],
    votes: {},
    result: null,
  }
}

function seedRooms(): Map<string, StoredRoom> {
  return new Map([[MOCK_ROOM_CODE, seedRoom()], [MOCK_TASTE_ROOM_CODE, seedTasteRoom()]])
}

function load(): Map<string, StoredRoom> {
  try {
    const raw = globalThis.sessionStorage?.getItem(KEY)
    if (raw) return new Map(JSON.parse(raw) as [string, StoredRoom][])
  } catch {
    // fall through to the seed
  }
  return seedRooms()
}

function persist() {
  try {
    globalThis.sessionStorage?.setItem(KEY, JSON.stringify([...rooms]))
  } catch {
    // No storage: in-memory is enough.
  }
}

function mockMember(
  displayName: string,
  over: Partial<RoomMemberDto> = {},
): RoomMemberDto {
  return {
    id: `0190c4a2-0000-7000-8000-${String(900 + counter++).padStart(12, '0')}`,
    displayName,
    kind: 'user',
    isHost: false,
    isReady: false,
    joinedAt: '2026-01-01T18:00:00Z',
    ...over,
  }
}

const norm = (code: string) => decodeURIComponent(code).trim().toUpperCase()

export function findMockRoom(code: string): StoredRoom | undefined {
  return rooms.get(norm(code))
}

/** The room as the current session sees it, or `undefined` when the caller isn't a member. */
export function mockRoomFor(code: string): RoomDto | undefined {
  const room = findMockRoom(code)
  const me = room?.members.find((m) => m.id === getMockSession()?.id)
  if (!room || !me) return undefined
  const { votes: _votes, result: _result, ...dto } = room
  return { ...dto, me }
}

/**
 * In a justSwipe room everyone is ready; in a mood room a member is ready after their mood answer (FE-10); in a taste
 * room after their picks, or on joining for a user with enough taste (the join handler passes that, ADR-0029).
 */
const readyFor = (mode: RoomMode) => mode === 'justSwipe'

export function createMockRoom(name: string, mode: RoomMode, host: { id: string; displayName: string }): RoomDto {
  const letters = CODE_WORDS[rooms.size % CODE_WORDS.length]?.slice(0, 3) ?? 'POP'
  let code = ''
  do code = `${letters}-${String(100 + ((rooms.size * 137 + counter++ * 53) % 900))}`
  while (rooms.has(code))
  // A taste room's host is ready by construction: creating one needs a ready taste (422 `taste.not_ready`).
  const member: RoomMemberDto = mockMember(host.displayName, { id: host.id, isHost: true, isReady: readyFor(mode) || mode === 'taste' })
  const room: StoredRoom = {
    id: `0190c4a2-0000-7000-8000-${String(5000 + rooms.size).padStart(12, '0')}`,
    code,
    name,
    mode,
    status: 'lobby',
    startsAt: null,
    createdAt: new Date().toISOString(),
    deckSize: mode === 'justSwipe' ? MOCK_DECK_SIZE : 0,
    maxMembers: MOCK_MAX_MEMBERS,
    members: [member],
    votes: {},
    result: null,
  }
  rooms.set(code, room)
  persist()
  return { ...room, me: member }
}

/** Adds a member (a guest or a user). Scriptable from tests: `addMockRoomMember(code, 'Lina')`. */
export function addMockRoomMember(
  code: string,
  displayName: string,
  over: Partial<RoomMemberDto> = {},
): RoomMemberDto | undefined {
  const room = findMockRoom(code)
  if (!room) return undefined
  const member = mockMember(displayName, { isReady: readyFor(room.mode), ...over })
  room.members.push(member)
  persist()
  return member
}

export function removeMockRoomMember(code: string, memberId: string) {
  const room = findMockRoom(code)
  if (!room) return
  room.members = room.members.filter((m) => m.id !== memberId)
  persist()
}

/**
 * ADR-0042: the server takes a member who stays away out of the room (hosting passes on), without signing them out.
 * Scriptable from tests: `markMockMemberAway(code, memberId)`.
 */
export function markMockMemberAway(code: string, memberId: string) {
  const room = findMockRoom(code)
  const member = room?.members.find((m) => m.id === memberId)
  if (!room || !member) return
  room.members = room.members.filter((m) => m.id !== memberId)
  const next = room.members[0]
  if (member.isHost && next) next.isHost = true
  room.away = [...(room.away ?? []).filter((m) => m.id !== memberId), { ...member, isHost: false }]
  if (room.members.length === 0) room.status = 'closed' // the last one out closes the room
  persist()
}

/** A member who was away comes back as the same member (votes kept), no longer host; undefined when they weren't away. */
export function returnMockMember(code: string, memberId: string): RoomMemberDto | undefined {
  const room = findMockRoom(code)
  const member = room?.away?.find((m) => m.id === memberId)
  if (!room || !member) return undefined
  room.away = room.away?.filter((m) => m.id !== memberId)
  room.members.push(member)
  persist()
  return member
}

/**
 * The anonymous upgrade (ADR-0039) for room memberships: the anonymous user's rows become the account's, votes and
 * all; where the account is already a member, the anonymous membership ends instead (api-contract §4).
 */
export function moveMockRoomMembers(fromId: string, to: { id: string; displayName: string }) {
  for (const room of rooms.values()) {
    const member = room.members.find((m) => m.id === fromId)
    if (!member) continue
    if (room.members.some((m) => m.id === to.id)) {
      room.members = room.members.filter((m) => m.id !== fromId)
      continue
    }
    Object.assign(member, { id: to.id, kind: 'user', displayName: to.displayName })
    for (const byMember of Object.values(room.votes)) {
      const vote = byMember[fromId]
      if (!vote) continue
      byMember[to.id] = vote
      delete byMember[fromId]
    }
  }
  persist()
}

export function setMockRoomStatus(code: string, status: RoomStatus) {
  const room = findMockRoom(code)
  if (room) {
    room.status = status
    // The mock deck is 15 films at start (ADR-0034); it exists once swiping starts.
    if (status === 'swiping' && room.deckSize === 0) room.deckSize = MOCK_DECK_SIZE
    persist()
  }
}

export function setMockMemberReady(code: string, memberId: string, isReady: boolean) {
  const member = findMockRoom(code)?.members.find((m) => m.id === memberId)
  if (member) {
    member.isReady = isReady
    persist()
  }
}

/** Called from src/test/setup.ts after every test. */
export function resetMockRooms() {
  counter = 0
  rooms = seedRooms()
  try {
    globalThis.sessionStorage?.removeItem(KEY)
  } catch {
    // ignore
  }
}

const itemId = (room: StoredRoom, position: number) => `${room.id.slice(0, 24)}${String(position).padStart(12, '0')}`

/**
 * Room-only film lookup: positions 1..12 use `mockFilms` (so existing ids stay stable), while 13..32 are synthesized
 * locally so a 30-card extended deck plus outside-the-deck recommendations work without changing `mockFilms.length`.
 */
function roomFilmAt(position: number): FilmDto {
  const fromCatalog = mockFilms[position - 1]
  if (fromCatalog) return fromCatalog
  return {
    tmdbId: 910000 + position,
    title: `Late Night Feature #${position}`,
    releaseYear: 2010 + (position % 15),
    overview: 'A crowd-pleasing film picked for group night.',
    posterPath: null,
    runtimeMinutes: 108,
    genres: ['Drama', 'Thriller'],
    backdropPath: null,
    voteAverage: 7.8,
    voteCount: 4200,
    originalLanguage: null,
  }
}

/** The room deck as the current member sees it: `swipe` is their own vote. */
export function mockRoomDeck(code: string, fromPosition = 0): DeckItemDto[] | undefined {
  const room = findMockRoom(code)
  const me = getMockSession()?.id
  if (!room) return undefined
  return Array.from({ length: room.deckSize }, (_, i) => i + 1)
    .filter((position) => position >= fromPosition)
    .map((position) => {
      const film = roomFilmAt(position)
      const id = itemId(room, position)
      const mine = me ? room.votes[id]?.[me] : undefined
      return { id, position, film, swipe: mine ? { direction: mine.direction, seenVerdict: null } : null, onWatchlist: false }
    })
}

export type VoteOutcome = 'ok' | 'item_not_found' | 'already_voted'

/** Records a vote; repeating the same `voteId` is a no-op success. A unanimous `right` makes the match (the real rule is the server's). */
export function castMockVote(code: string, memberId: string, vote: { voteId: string; deckItemId: string; direction: SwipeDirection }): VoteOutcome {
  const room = findMockRoom(code)
  if (!room) return 'item_not_found'
  const known = Array.from({ length: room.deckSize }, (_, i) => itemId(room, i + 1))
  if (!known.includes(vote.deckItemId)) return 'item_not_found'
  const byMember = (room.votes[vote.deckItemId] ??= {})
  const existing = byMember[memberId]
  if (existing) return existing.voteId === vote.voteId ? 'ok' : 'already_voted'
  byMember[memberId] = { voteId: vote.voteId, direction: vote.direction }
  const everyoneSaidYes = room.members.every((m) => byMember[m.id]?.direction === 'right')
  if (everyoneSaidYes && !room.result) {
    const film = roomFilmAt(known.indexOf(vote.deckItemId) + 1)
    matchMockRoom(code, film.tmdbId)
  }
  persist()
  return 'ok'
}

/** Scripts a friend's votes: `{ [position]: direction }` (1-based). For tests and the dev server. */
export function scriptMockVotes(code: string, memberId: string, byPosition: Record<number, SwipeDirection>) {
  const room = findMockRoom(code)
  if (!room) return
  for (const [position, direction] of Object.entries(byPosition)) {
    castMockVote(code, memberId, { voteId: `script-${memberId}-${position}`, deckItemId: itemId(room, Number(position)), direction })
  }
}

export function mockRoomProgress(code: string): RoomProgressDto | undefined {
  const room = findMockRoom(code)
  if (!room) return undefined
  return {
    status: room.status,
    deckSize: room.deckSize,
    members: room.members.map((m) => ({ memberId: m.id, votedCount: Object.values(room.votes).filter((v) => v[m.id]).length })),
  }
}

function pickFor(room: StoredRoom, position: number, rank: number): RoomPickDto {
  const film = roomFilmAt(position)
  const votes = room.votes[itemId(room, position)] ?? {}
  const ids = (direction: SwipeDirection) => room.members.filter((m) => votes[m.id]?.direction === direction).map((m) => m.id)
  return { rank, film, yesCount: ids('right').length, noCount: ids('left').length, yes: ids('right'), seen: ids('up'), reason: null, source: 'deck', match: null, because: [] }
}

/**
 * A taste room's start (ADR-0035): straight to a `blend` result, no swiping. Kept dumb: the first catalog films with a
 * falling `match`, each "because" one or two of the last catalog films (standing in for the pooled films, never whose);
 * the real pooling is the server's.
 */
export function blendMockRoom(code: string) {
  const room = findMockRoom(code)
  if (!room) return
  const pooled = mockFilms.slice(-2)
  room.result = {
    kind: 'blend',
    picks: mockFilms.slice(0, 3).map((film, i) => ({
      rank: i + 1, film, yesCount: 0, noCount: 0, yes: [], seen: [], reason: null, source: 'recommended', match: 96 - i * 5,
      because: pooled.slice(0, 1 + (i % 2)),
    })),
    memberCount: room.members.length,
    decidedAt: new Date().toISOString(),
    canExtend: false,
    round: 1,
    rejectCount: 0,
    canRefresh: false,
    meRejected: false,
    watchingTmdbId: null,
    nextRoomCode: null,
  }
  room.status = 'result'
  persist()
}

/** Scripts the match (every member said yes). The `roomMatched` event is the test's to fire. */
export function matchMockRoom(code: string, tmdbId: number) {
  const room = findMockRoom(code)
  const position = mockFilms.findIndex((f) => f.tmdbId === tmdbId) + 1
  if (!room || position === 0) return
  const film = mockFilms[position - 1]
  if (!film) return
  const everyone = room.members.map((m) => m.id)
  room.result = {
    kind: 'match',
    picks: [{ rank: 1, film, yesCount: everyone.length, noCount: 0, yes: everyone, seen: [], reason: null, source: 'deck', match: null, because: [] }],
    memberCount: room.members.length,
    decidedAt: new Date().toISOString(),
    canExtend: false,
    round: 1,
    rejectCount: 0,
    canRefresh: false,
    meRejected: false,
    watchingTmdbId: null,
    nextRoomCode: null,
  }
  room.status = 'result'
  persist()
}

/** The host's "finish": best compromise deck card + 2 recommended films outside the deck (ADR-0034), or empty if no yeses. */
export function finishMockRoom(code: string): RoomResultDto | undefined {
  const room = findMockRoom(code)
  if (!room) return undefined
  if (!room.result) {
    const deckPicks = Array.from({ length: room.deckSize }, (_, i) => pickFor(room, i + 1, 0))
      .filter((p) => p.yesCount > 0)
      .sort((a, b) => b.yesCount - a.yesCount || a.noCount - b.noCount)
    const best = deckPicks[0]
    const picks: RoomPickDto[] = !best
      ? []
      : [
          { ...best, rank: 1 },
          ...[1, 2].map((offset) => ({
            rank: offset + 1,
            film: roomFilmAt(MOCK_MAX_DECK_SIZE + offset),
            yesCount: 0,
            noCount: 0,
            yes: [],
            seen: [],
            reason: null,
            source: 'recommended' as const,
            match: null,
            because: [],
          })),
        ]
    room.result = {
      kind: 'compromise',
      picks,
      memberCount: room.members.length,
      decidedAt: new Date().toISOString(),
      canExtend: room.status !== 'closed' && room.deckSize < MOCK_MAX_DECK_SIZE,
      round: 1,
      rejectCount: 0,
      canRefresh: false,
      meRejected: false,
      watchingTmdbId: null,
      nextRoomCode: null,
    }
    room.status = 'result'
    persist()
  }
  return room.result
}

export type ExtendOutcome = 'ok' | 'closed' | 'deck_full' | 'invalid_state'

/** The host's "extend" (ADR-0034): returns a compromise result to swiping with 15 more cards (up to 30). */
export function extendMockRoom(code: string): ExtendOutcome {
  const room = findMockRoom(code)
  if (!room) return 'invalid_state'
  if (room.status === 'closed') return 'closed'
  if (room.status === 'result' && room.result?.kind === 'compromise' && room.deckSize >= MOCK_MAX_DECK_SIZE) {
    return 'deck_full'
  }
  if (room.status !== 'result' || room.result?.kind !== 'compromise') return 'invalid_state'
  room.status = 'swiping'
  room.result = null
  room.deckSize = Math.min(room.deckSize + MOCK_DECK_SIZE, MOCK_MAX_DECK_SIZE)
  persist()
  return 'ok'
}

const mockPickReason = (pick: RoomPickDto) => `${pick.film.title} is a strong fit for the group tonight.`

/** Mirrors GET /api/rooms/{code}/result: populates and stores pick reasons on first read (BE-13). */
export function mockRoomResult(code: string): RoomResultDto | null | undefined {
  const room = findMockRoom(code)
  if (!room) return undefined
  // Blend results have no AI reason (ADR-0035).
  if (room.result && room.result.kind !== 'blend' && room.result.picks.some((p) => p.reason == null)) {
    room.result = {
      ...room.result,
      picks: room.result.picks.map((p) => (p.reason == null ? { ...p, reason: mockPickReason(p) } : p)),
    }
    persist()
  }
  return room.result
}
