// Cloudflare Worker on ithacamovies.com/api/* and ithacamovies.com/hubs/* (ADR-0030, "B1").
// Forwards each request to the VPS origin unchanged: method, path, query, body, cookies, X-XSRF-TOKEN and WebSocket
// upgrades. It adds only the client's address, so per-IP rate limits see real users (BE-24, issue #74): the IP from
// CF-Connecting-IP in X-Ithaca-Client-IP, vouched for by the EDGE_KEY secret in X-Ithaca-Edge-Key (any Cloudflare
// customer can reach the proxied origin, so the API believes the IP only with the key), plus X-Forwarded-For and
// X-Forwarded-Proto for logs. No auth, caching or response rewriting.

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

export default {
  async fetch(request, env) {
    if (!env.ORIGIN || !env.EDGE_KEY) {
      return new Response('Worker misconfigured: ORIGIN or EDGE_KEY is not set.', { status: 500 })
    }
    if (!isForwarded(new URL(request.url).pathname)) {
      return new Response('Not found', { status: 404 })
    }
    // The origin's response, including a 101 WebSocket upgrade, is returned as is.
    return fetch(toOriginRequest(request, env.ORIGIN, env.EDGE_KEY))
  },
}
