// Cloudflare Worker on ithacamovies.com (ADR-0030 "B1", amended by ADR-0040).
// 1. /api/* and /hubs/*: forwards each request to the VPS origin unchanged: method, path, query, body, cookies,
//    X-XSRF-TOKEN and WebSocket upgrades. It adds only the client's address, so per-IP rate limits see real users
//    (BE-24, issue #74): the IP from CF-Connecting-IP in X-Ithaca-Client-IP, vouched for by the EDGE_KEY secret in
//    X-Ithaca-Edge-Key (any Cloudflare customer can reach the proxied origin, so the API believes the IP only with the
//    key), plus X-Forwarded-For and X-Forwarded-Proto for logs. No auth, caching or response rewriting there.
// 2. /films/* and /rooms/*: fetches the SPA page from Pages and rewrites its head, so search engines and link-preview
//    bots (which don't run JavaScript) see the film's own tags, or a room card with no room data (ADR-0040 §3).
// 3. /sitemap.xml: the API's GET /api/seo/sitemap.xml (BE-31).

const FORWARDED_PREFIXES = ['/api/', '/hubs/']

/** True for the paths this Worker owns; the routes in wrangler.toml should never send it anything else. */
export function isForwarded(pathname) {
  return FORWARDED_PREFIXES.some((prefix) => pathname.startsWith(prefix))
}

export const KEY_HEADER = 'X-Ithaca-Edge-Key'
export const CLIENT_IP_HEADER = 'X-Ithaca-Client-IP'

/** Builds the request sent to the origin. Pure, so the test can check it without a network. */
export function toOriginRequest(request, origin, edgeKey) {
  const url = new URL(request.url)
  const target = new URL(url.pathname + url.search, origin)
  const headers = new Headers(request.headers)
  // Overwrite, never append: a client-supplied X-Forwarded-For must not reach the API.
  const clientIp = request.headers.get('CF-Connecting-IP')
  if (clientIp) {
    headers.set('X-Forwarded-For', clientIp)
    headers.set(CLIENT_IP_HEADER, clientIp)
  } else {
    headers.delete('X-Forwarded-For')
    headers.delete(CLIENT_IP_HEADER)
  }
  // Whatever the browser sent under this name is replaced by the real key.
  headers.set(KEY_HEADER, edgeKey)
  headers.set('X-Forwarded-Proto', 'https')
  const hasBody = request.method !== 'GET' && request.method !== 'HEAD'
  return new Request(target, {
    method: request.method,
    headers,
    body: hasBody ? request.body : undefined,
    // Redirects and Set-Cookie go back to the browser as the API sent them.
    redirect: 'manual',
    duplex: 'half',
  })
}

// ---------------------------------------------------------------------------------------------------------------
// Page tags (ADR-0040 §3). Everything below the handler is pure, so the test checks it without a network.

const FILM_PATH = /^\/films\/(\d{1,10})\/?$/
const ROOM_PREFIX = '/rooms/'
const SITEMAP_PATH = '/sitemap.xml'
/** The API answers in well under this; past it the page goes out with the site-wide tags (SEO never breaks a page). */
export const FILM_LOOKUP_TIMEOUT_MS = 1500
const FILM_CACHE_SECONDS = 86400
const TMDB_POSTER = 'https://image.tmdb.org/t/p/w500'
const DESCRIPTION_MAX = 155

export const ROOM_TAGS = {
  title: 'Join the movie room · Ithaca',
  description: 'Your friends are picking a movie on Ithaca. Tap to join and vote, no account needed.',
  noindex: true,
}

/** Shortens text to at most `max` characters on a word boundary, with an ellipsis when cut. */
export function clip(text, max = DESCRIPTION_MAX) {
  const clean = text.replace(/\s+/g, ' ').trim()
  if (clean.length <= max) return clean
  const cut = clean.slice(0, max - 1)
  const space = cut.lastIndexOf(' ')
  return `${(space > max / 2 ? cut.slice(0, space) : cut).replace(/[\s.,;:!?-]+$/, '')}…`
}

/** "2h 19m" / "45m". */
function runtime(minutes) {
  const h = Math.floor(minutes / 60)
  const m = minutes % 60
  return h ? `${h}h${m ? ` ${m}m` : ''}` : `${m}m`
}

/** Tags for a film page from the API's FilmDto. TMDB text is display only here (ADR-0017); nothing reaches an LLM. */
export function filmTags(film, siteUrl) {
  const name = film.releaseYear ? `${film.title} (${film.releaseYear})` : film.title
  const facts = [film.releaseYear, film.genres?.slice(0, 3).join(', '), film.runtimeMinutes ? runtime(film.runtimeMinutes) : null]
    .filter(Boolean)
    .join(' · ')
  const description = clip([facts && `${facts}.`, film.overview].filter(Boolean).join(' ') || `${name} on Ithaca.`)
  const url = `${siteUrl}/films/${film.tmdbId}`
  const image = film.posterPath ? TMDB_POSTER + film.posterPath : null
  // No aggregateRating: the TMDB score isn't our users' rating (ADR-0040 §4).
  const movie = {
    '@context': 'https://schema.org',
    '@type': 'Movie',
    name: film.title,
    url,
    ...(film.releaseYear ? { datePublished: String(film.releaseYear) } : {}),
    ...(film.genres?.length ? { genre: film.genres } : {}),
    ...(image ? { image } : {}),
    ...(film.overview ? { description: clip(film.overview, 500) } : {}),
    ...(film.runtimeMinutes ? { duration: `PT${film.runtimeMinutes}M` } : {}),
  }
  return { title: `${name} · Ithaca`, description, url, image, jsonLd: movie }
}

const escapeAttr = (value) =>
  String(value).replace(/&/g, '&amp;').replace(/"/g, '&quot;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
const escapeText = (value) => String(value).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')

/** Sets `content` on a meta tag of index.html, or adds the tag before </head> when it isn't there. */
function setMeta(html, attr, key, value) {
  const pattern = new RegExp(`<meta\\s+${attr}="${key}"\\s+content="[^"]*"\\s*/?>`)
  const tag = `<meta ${attr}="${key}" content="${escapeAttr(value)}" />`
  return pattern.test(html) ? html.replace(pattern, () => tag) : html.replace('</head>', () => `    ${tag}\n  </head>`)
}

/**
 * Rewrites the head of index.html (our own file, ADR-0040 §3): title, description, og:*, twitter:title, canonical,
 * robots and JSON-LD. Tags it isn't given keep their site-wide values.
 */
export function rewriteHead(html, tags) {
  let out = html
  if (tags.title) {
    out = out.replace(/<title>[^<]*<\/title>/, () => `<title>${escapeText(tags.title)}</title>`)
    out = setMeta(out, 'property', 'og:title', tags.title)
    out = setMeta(out, 'name', 'twitter:title', tags.title)
  }
  if (tags.description) {
    out = setMeta(out, 'name', 'description', tags.description)
    out = setMeta(out, 'property', 'og:description', tags.description)
  }
  if (tags.image) {
    out = setMeta(out, 'property', 'og:image', tags.image)
    // A poster isn't 1200×630: drop the site image's size and alt rather than state wrong ones.
    out = out.replace(/\s*<meta property="og:image:(?:type|width|height|alt)" content="[^"]*"\s*\/?>/g, '')
  }
  if (tags.url) {
    out = setMeta(out, 'property', 'og:url', tags.url)
    out = out.replace('</head>', () => `    <link rel="canonical" href="${escapeAttr(tags.url)}" />\n  </head>`)
  }
  if (tags.noindex) out = setMeta(out, 'name', 'robots', 'noindex')
  if (tags.jsonLd) {
    // `<` escaped so the data can't close the script element.
    const json = JSON.stringify(tags.jsonLd).replace(/</g, '\\u003c')
    out = out.replace('</head>', () => `    <script type="application/ld+json">${json}</script>\n  </head>`)
  }
  return out
}

/** The page from Pages, with the same headers (CSP, cache) and the new body. */
async function withHead(page, tags, status = page.status) {
  const headers = new Headers(page.headers)
  headers.delete('Content-Length')
  headers.delete('ETag')
  if (tags.noindex) headers.set('X-Robots-Tag', 'noindex')
  return new Response(rewriteHead(await page.text(), tags), { status, headers })
}

/** The SPA page. PAGES_ORIGIN (a *.pages.dev URL) only if the route can't reach Pages with the request itself. */
function fetchPage(request, env) {
  if (!env.PAGES_ORIGIN) return fetch(request)
  const url = new URL(request.url)
  return fetch(new Request(new URL(url.pathname + url.search, env.PAGES_ORIGIN), request))
}

/** The film from our API (cached at the edge for a day), or null when it is slow, down or answers oddly. */
async function lookUpFilm(tmdbId, request, env) {
  const apiRequest = toOriginRequest(new Request(new URL(`/api/films/${tmdbId}`, request.url), { headers: { Accept: 'application/json' } }), env.ORIGIN, env.EDGE_KEY)
  try {
    const response = await fetch(apiRequest, {
      signal: AbortSignal.timeout(FILM_LOOKUP_TIMEOUT_MS),
      cf: { cacheTtl: FILM_CACHE_SECONDS, cacheEverything: true },
    })
    if (response.status === 404) return { notFound: true }
    if (!response.ok) return null
    return { film: await response.json() }
  } catch {
    return null
  }
}

async function filmPage(request, env, tmdbId) {
  const [page, lookup] = await Promise.all([fetchPage(request, env), lookUpFilm(tmdbId, request, env)])
  if (!page.ok || !lookup) return page
  if (lookup.notFound) return withHead(page, { title: 'Film not found · Ithaca', noindex: true }, 404)
  return withHead(page, filmTags(lookup.film, new URL(request.url).origin))
}

export default {
  async fetch(request, env) {
    if (!env.ORIGIN || !env.EDGE_KEY) {
      return new Response('Worker misconfigured: ORIGIN or EDGE_KEY is not set.', { status: 500 })
    }
    const { pathname } = new URL(request.url)
    // The origin's response, including a 101 WebSocket upgrade, is returned as is.
    if (isForwarded(pathname)) return fetch(toOriginRequest(request, env.ORIGIN, env.EDGE_KEY))
    if (request.method === 'GET' || request.method === 'HEAD') {
      if (pathname === SITEMAP_PATH) {
        const sitemap = new Request(new URL('/api/seo/sitemap.xml', request.url), { method: request.method })
        return fetch(toOriginRequest(sitemap, env.ORIGIN, env.EDGE_KEY))
      }
      const film = FILM_PATH.exec(pathname)
      if (film) return filmPage(request, env, Number(film[1]))
      if (pathname.startsWith(ROOM_PREFIX)) {
        const page = await fetchPage(request, env)
        return page.ok ? withHead(page, ROOM_TAGS) : page
      }
    }
    return new Response('Not found', { status: 404 })
  },
}
