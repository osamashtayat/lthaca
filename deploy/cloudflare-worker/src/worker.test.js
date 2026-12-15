// Run: node --test deploy/cloudflare-worker   (Node 22+, no dependencies)
import assert from 'node:assert/strict'
import { afterEach, test } from 'node:test'
import { readFileSync } from 'node:fs'
import worker, { CLIENT_IP_HEADER, KEY_HEADER, ROOM_TAGS, clip, filmTags, isForwarded, rewriteHead, toOriginRequest } from './worker.js'

const ORIGIN = 'https://origin.ithacamovies.com'
const EDGE_KEY = 'test-edge-key-0123456789abcdef0123456789'
const ENV = { ORIGIN, EDGE_KEY }
const realFetch = globalThis.fetch
afterEach(() => {
  globalThis.fetch = realFetch
})

test('only /api/ and /hubs/ are forwarded', () => {
  assert.equal(isForwarded('/api/health'), true)
  assert.equal(isForwarded('/hubs/rooms'), true)
  assert.equal(isForwarded('/films/550'), false)
  assert.equal(isForwarded('/apix'), false)
})

test('path, query, method, body, cookies and the XSRF header reach the origin unchanged', async () => {
  const incoming = new Request('https://ithacamovies.com/api/rooms/ABC/votes?x=1&y=2', {
    method: 'POST',
    headers: {
      Cookie: 'ithaca_session=s; ithaca_af=a',
      'X-XSRF-TOKEN': 'token-123',
      'Content-Type': 'application/json',
    },
    body: '{"filmId":550}',
  })
  const out = toOriginRequest(incoming, ORIGIN, EDGE_KEY)
  assert.equal(out.url, 'https://origin.ithacamovies.com/api/rooms/ABC/votes?x=1&y=2')
  assert.equal(out.method, 'POST')
  assert.equal(out.headers.get('Cookie'), 'ithaca_session=s; ithaca_af=a')
  assert.equal(out.headers.get('X-XSRF-TOKEN'), 'token-123')
  assert.equal(out.redirect, 'manual')
  assert.equal(await out.text(), '{"filmId":550}')
})

test('X-Forwarded-For is the Cloudflare client IP and a spoofed value is dropped', () => {
  const spoofed = new Request('https://ithacamovies.com/api/auth/login', {
    headers: { 'CF-Connecting-IP': '203.0.113.7', 'X-Forwarded-For': '1.2.3.4' },
  })
  const out = toOriginRequest(spoofed, ORIGIN, EDGE_KEY)
  assert.equal(out.headers.get('X-Forwarded-For'), '203.0.113.7')
  assert.equal(out.headers.get('X-Forwarded-Proto'), 'https')

  const noIp = toOriginRequest(new Request('https://ithacamovies.com/api/x', { headers: { 'X-Forwarded-For': '1.2.3.4' } }), ORIGIN, EDGE_KEY)
  assert.equal(noIp.headers.get('X-Forwarded-For'), null)
})

test('WebSocket upgrade headers are passed through and the origin response (a 101 in production) is returned as is', async () => {
  let seen
  const upgraded = new Response(null, { status: 200, headers: { 'X-Origin': 'yes' } })
  globalThis.fetch = async (request) => {
    seen = request
    return upgraded
  }
  const incoming = new Request('https://ithacamovies.com/hubs/rooms?id=abc', {
    headers: { Upgrade: 'websocket', Connection: 'Upgrade', 'Sec-WebSocket-Key': 'k', Cookie: 'ithaca_session=s' },
  })
  const response = await worker.fetch(incoming, ENV)
  assert.equal(response, upgraded)
  assert.equal(seen.url, 'https://origin.ithacamovies.com/hubs/rooms?id=abc')
  assert.equal(seen.headers.get('Upgrade'), 'websocket')
  assert.equal(seen.headers.get('Sec-WebSocket-Key'), 'k')
  assert.equal(seen.headers.get('Cookie'), 'ithaca_session=s')
})

test('other paths get 404 and a missing ORIGIN gets 500, without calling the origin', async () => {
  globalThis.fetch = async () => assert.fail('origin must not be called')
  assert.equal((await worker.fetch(new Request('https://ithacamovies.com/browse'), ENV)).status, 404)
  assert.equal((await worker.fetch(new Request('https://ithacamovies.com/films/550', { method: 'POST' }), ENV)).status, 404)
  assert.equal((await worker.fetch(new Request('https://ithacamovies.com/api/health'), {})).status, 500)
  assert.equal((await worker.fetch(new Request('https://ithacamovies.com/api/health'), { ORIGIN })).status, 500)
})

test('the client IP goes with the edge key, and values the browser sent under those names are replaced', () => {
  const forged = new Request('https://ithacamovies.com/api/auth/sign-in', {
    headers: { 'CF-Connecting-IP': '203.0.113.7', [CLIENT_IP_HEADER]: '1.2.3.4', [KEY_HEADER]: 'guess' },
  })
  const out = toOriginRequest(forged, ORIGIN, EDGE_KEY)
  assert.equal(out.headers.get(CLIENT_IP_HEADER), '203.0.113.7')
  assert.equal(out.headers.get(KEY_HEADER), EDGE_KEY)

  const noIp = new Request('https://ithacamovies.com/api/x', { headers: { [CLIENT_IP_HEADER]: '1.2.3.4' } })
  assert.equal(toOriginRequest(noIp, ORIGIN, EDGE_KEY).headers.get(CLIENT_IP_HEADER), null)
})

// ---- Page tags (ADR-0040 §3, OPS-23) ----

// The real index.html, so a change to its tags that the rewrite can't follow fails here.
const INDEX_HTML = readFileSync(new URL('../../../src/frontend/index.html', import.meta.url), 'utf8')
const FIGHT_CLUB = {
  tmdbId: 550,
  title: 'Fight Club',
  releaseYear: 1999,
  overview: 'A ticking-time-bomb insomniac and a slippery soap salesman channel primal male aggression into a shocking new form of therapy.',
  posterPath: '/pB8BM7pdSp6B6Ih7QZ4DrQ3PmJK.jpg',
  runtimeMinutes: 139,
  genres: ['Drama', 'Thriller'],
}
const pageHtml = () => new Response(INDEX_HTML, { status: 200, headers: { 'Content-Type': 'text/html', 'Content-Security-Policy': "default-src 'self'" } })
const metaContent = (html, attr, key) => new RegExp(`<meta ${attr}="${key}" content="([^"]*)"`).exec(html)?.[1] ?? null
const count = (html, needle) => html.split(needle).length - 1

test('film tags: title, description from facts and overview, poster, canonical and Movie JSON-LD without a rating', () => {
  const tags = filmTags(FIGHT_CLUB, 'https://ithacamovies.com')
  assert.equal(tags.title, 'Fight Club (1999) · Ithaca')
  assert.ok(tags.description.startsWith('1999 · Drama, Thriller · 2h 19m. A ticking-time-bomb'))
  assert.ok(tags.description.length <= 155)
  assert.equal(tags.url, 'https://ithacamovies.com/films/550')
  assert.equal(tags.image, 'https://image.tmdb.org/t/p/w500/pB8BM7pdSp6B6Ih7QZ4DrQ3PmJK.jpg')
  assert.equal(tags.jsonLd['@type'], 'Movie')
  assert.equal(tags.jsonLd.duration, 'PT139M')
  assert.equal(tags.jsonLd.aggregateRating, undefined)

  const bare = filmTags({ tmdbId: 1, title: 'Untitled', releaseYear: null, overview: null, posterPath: null, runtimeMinutes: null, genres: [] }, 'https://ithacamovies.com')
  assert.equal(bare.title, 'Untitled · Ithaca')
  assert.equal(bare.description, 'Untitled on Ithaca.')
  assert.equal(bare.image, null)
})

test('clip cuts on a word boundary with an ellipsis', () => {
  assert.equal(clip('short'), 'short')
  const long = clip('word '.repeat(60))
  assert.ok(long.length <= 155)
  assert.ok(long.endsWith('word…'))
})

test('rewriteHead replaces index.html tags in place, adds canonical and JSON-LD once, and escapes text', () => {
  const tags = filmTags({ ...FIGHT_CLUB, title: 'A "quoted" <b>title</b>', overview: '</script><script>alert(1)</script>' }, 'https://ithacamovies.com')
  const html = rewriteHead(INDEX_HTML, tags)
  assert.equal(count(html, '<title>'), 1)
  assert.ok(html.includes('<title>A "quoted" &lt;b&gt;title&lt;/b&gt; (1999) · Ithaca</title>'))
  assert.equal(count(html, 'name="description"'), 1)
  assert.equal(count(html, 'property="og:title"'), 1)
  assert.equal(metaContent(html, 'property', 'og:title'), 'A &quot;quoted&quot; &lt;b&gt;title&lt;/b&gt; (1999) · Ithaca')
  assert.equal(metaContent(html, 'property', 'og:image'), tags.image)
  assert.equal(metaContent(html, 'property', 'og:image:width'), null)
  assert.equal(metaContent(html, 'property', 'og:url'), 'https://ithacamovies.com/films/550')
  assert.equal(count(html, 'rel="canonical"'), 1)
  assert.ok(!html.includes('</script><script>alert(1)'))
  assert.ok(html.includes('\\u003c/script>'))
  // The site-wide WebSite JSON-LD stays; the Movie one is added.
  assert.equal(count(html, 'application/ld+json'), 2)
  assert.equal(metaContent(html, 'name', 'robots'), null)
})

test('a film page goes out with its own tags, the Pages headers, and the API asked through the edge key', async () => {
  const calls = []
  globalThis.fetch = async (request, init) => {
    calls.push({ url: request.url, key: request.headers.get(KEY_HEADER), init })
    if (request.url.startsWith(ORIGIN)) return Response.json(FIGHT_CLUB)
    return pageHtml()
  }
  const response = await worker.fetch(new Request('https://ithacamovies.com/films/550'), ENV)
  assert.equal(response.status, 200)
  assert.equal(response.headers.get('Content-Security-Policy'), "default-src 'self'")
  const html = await response.text()
  assert.ok(html.includes('<title>Fight Club (1999) · Ithaca</title>'))
  const api = calls.find((c) => c.url.startsWith(ORIGIN))
  assert.equal(api.url, 'https://origin.ithacamovies.com/api/films/550')
  assert.equal(api.key, EDGE_KEY)
  assert.equal(api.init.cf.cacheTtl, 86400)
  assert.ok(calls.some((c) => c.url === 'https://ithacamovies.com/films/550'))
})

test('an unknown film answers 404 with noindex', async () => {
  globalThis.fetch = async (request) =>
    request.url.startsWith(ORIGIN) ? Response.json({ code: 'film.not_found' }, { status: 404 }) : pageHtml()
  const response = await worker.fetch(new Request('https://ithacamovies.com/films/999999999'), ENV)
  assert.equal(response.status, 404)
  assert.equal(response.headers.get('X-Robots-Tag'), 'noindex')
  assert.equal(metaContent(await response.text(), 'name', 'robots'), 'noindex')
})

test('when the API is down or slow the page goes out unchanged', async () => {
  globalThis.fetch = async (request) => {
    if (request.url.startsWith(ORIGIN)) throw new Error('timeout')
    return pageHtml()
  }
  const down = await worker.fetch(new Request('https://ithacamovies.com/films/550'), ENV)
  assert.equal(down.status, 200)
  assert.equal(await down.text(), INDEX_HTML)

  globalThis.fetch = async (request) =>
    request.url.startsWith(ORIGIN) ? new Response('oops', { status: 502 }) : pageHtml()
  assert.equal(await (await worker.fetch(new Request('https://ithacamovies.com/films/550'), ENV)).text(), INDEX_HTML)
})

test('a room link gets the fixed room card, noindex, and never calls the API', async () => {
  globalThis.fetch = async (request) => {
    assert.ok(!request.url.startsWith(ORIGIN), 'the API must not be called for rooms')
    return pageHtml()
  }
  const response = await worker.fetch(new Request('https://ithacamovies.com/rooms/ABC123/swipe'), ENV)
  assert.equal(response.headers.get('X-Robots-Tag'), 'noindex')
  const html = await response.text()
  assert.equal(metaContent(html, 'property', 'og:title'), ROOM_TAGS.title)
  assert.equal(metaContent(html, 'property', 'og:description'), ROOM_TAGS.description)
  assert.ok(!html.includes('ABC123'))
})

test('PAGES_ORIGIN, when set, is where the page comes from', async () => {
  const seen = []
  globalThis.fetch = async (request) => {
    seen.push(request.url)
    return pageHtml()
  }
  await worker.fetch(new Request('https://ithacamovies.com/rooms/ABC123'), { ...ENV, PAGES_ORIGIN: 'https://ithaca.pages.dev' })
  assert.deepEqual(seen, ['https://ithaca.pages.dev/rooms/ABC123'])
})

test('/sitemap.xml is the API sitemap, asked with the edge key', async () => {
  let seen
  globalThis.fetch = async (request) => {
    seen = request
    return new Response('<urlset/>', { headers: { 'Content-Type': 'application/xml' } })
  }
  const response = await worker.fetch(new Request('https://ithacamovies.com/sitemap.xml'), ENV)
  assert.equal(await response.text(), '<urlset/>')
  assert.equal(seen.url, 'https://origin.ithacamovies.com/api/seo/sitemap.xml')
  assert.equal(seen.headers.get(KEY_HEADER), EDGE_KEY)
})
