import { useEffect } from 'react'

/** The production origin, for canonical URLs. Keep in sync with `og:image` in index.html (FE-18) and the Worker. */
const SITE_URL = 'https://ithacamovies.com'

export type PageMeta = {
  /** Page title without the suffix; " · Ithaca" is added. Leave out to keep the site-wide title. */
  title?: string
  /** One or two sentences for search results and link previews. Leave out to keep the site-wide description. */
  description?: string
  /** Path for the canonical URL, e.g. `/browse`. Leave out on pages that shouldn't name one. */
  path?: string
  /** Asks search engines not to index the page (not-found). Private screens get a header instead (ADR-0040 §5). */
  noindex?: boolean
}

type Tag = { selector: string; create: () => HTMLElement; attr: 'content' | 'href' }

const meta = (attr: 'name' | 'property', key: string): Tag => ({
  selector: `meta[${attr}="${key}"]`,
  create: () => document.createElement('meta'),
  attr: 'content',
})

/**
 * Sets the page's title, description, Open Graph title/description, canonical URL and robots tag (ADR-0040 §1).
 * It updates the tags index.html already has instead of adding copies (crawlers read the first one), and puts the
 * site-wide values back when the page unmounts.
 */
export function usePageMeta({ title, description, path, noindex }: PageMeta): void {
  useEffect(() => {
    const restore: Array<() => void> = []
    const set = (tag: Tag, keyAttr: [string, string] | null, value: string | undefined) => {
      if (value === undefined) return
      let el = document.head.querySelector<HTMLElement>(tag.selector)
      if (el) {
        const previous = el.getAttribute(tag.attr)
        const node = el
        restore.push(() => (previous === null ? node.removeAttribute(tag.attr) : node.setAttribute(tag.attr, previous)))
      } else {
        el = tag.create()
        if (keyAttr) el.setAttribute(keyAttr[0], keyAttr[1])
        document.head.appendChild(el)
        const node = el
        restore.push(() => node.remove())
      }
      el.setAttribute(tag.attr, value)
    }

    const fullTitle = title === undefined ? undefined : `${title} · Ithaca`
    if (fullTitle !== undefined) {
      const previousTitle = document.title
      document.title = fullTitle
      restore.push(() => (document.title = previousTitle))
    }
    set(meta('name', 'description'), ['name', 'description'], description)
    set(meta('property', 'og:title'), ['property', 'og:title'], fullTitle)
    set(meta('property', 'og:description'), ['property', 'og:description'], description)
    set(
      { selector: 'link[rel="canonical"]', create: () => document.createElement('link'), attr: 'href' },
      ['rel', 'canonical'],
      path === undefined ? undefined : SITE_URL + path,
    )
    set(meta('name', 'robots'), ['name', 'robots'], noindex ? 'noindex' : undefined)

    return () => {
      for (const undo of restore.reverse()) undo()
    }
  }, [title, description, path, noindex])
}
