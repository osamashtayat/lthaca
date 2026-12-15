import { tmdbImageUrl } from '@/shared/ui'
import type { ResultCardContent, ResultCardFilm, ResultCardFormat } from './resultCard'

/**
 * Draws a result card (ADR-0043) on a canvas in the browser and returns it as a PNG. Colours come from the design
 * tokens (CSS variables) and fonts from the ones the app already loads; posters come from TMDB, which allows
 * cross-origin use (`Access-Control-Allow-Origin: *`), so the canvas stays exportable.
 */

const SIZES: Record<ResultCardFormat, { width: number; height: number }> = {
  story: { width: 1080, height: 1920 },
  square: { width: 1080, height: 1080 },
}

type Tokens = { cream: string; ink: string; inkMuted: string; pink: string; pinkText: string; beige: string; sans: string; mono: string; display: string }

/** Colours and font stacks straight from tokens.css, the only place they are defined. */
function readTokens(): Tokens {
  const css = getComputedStyle(document.documentElement)
  const token = (name: string) => css.getPropertyValue(`--${name}`).trim()
  return {
    cream: token('color-cream'),
    ink: token('color-ink'),
    inkMuted: token('color-ink-muted'),
    pink: token('color-pink'),
    pinkText: token('color-pink-text'),
    beige: token('color-beige'),
    sans: token('font-sans'),
    mono: token('font-mono'),
    display: token('font-display'),
  }
}

async function loadFonts(t: Tokens) {
  // Canvas text only uses a web font once it has loaded; the app imports these, so this is usually instant.
  await Promise.all([`400 100px ${t.display}`, `800 80px ${t.sans}`, `500 40px ${t.mono}`].map((font) => document.fonts.load(font).catch(() => [])))
}

function loadPoster(path: string | null): Promise<HTMLImageElement | null> {
  const src = tmdbImageUrl(path, 'w500')
  if (!src) return Promise.resolve(null)
  return new Promise((resolve) => {
    const image = new Image()
    image.crossOrigin = 'anonymous' // keeps the canvas exportable
    image.onload = () => resolve(image)
    image.onerror = () => resolve(null) // a missing poster becomes a plain panel, not a failed card
    image.src = src
  })
}

type Ctx = CanvasRenderingContext2D

/** Cuts a line to `maxWidth`, ending in "…" when it had to. */
function fit(ctx: Ctx, line: string, maxWidth: number): string {
  if (ctx.measureText(line).width <= maxWidth) return line
  let cut = line
  while (cut.length > 1 && ctx.measureText(`${cut}…`).width > maxWidth) cut = cut.slice(0, -1).trimEnd()
  return `${cut}…`
}

/** Splits text into at most `maxLines` lines that fit `maxWidth`; the last one ends in "…" when text is left over. */
function wrap(ctx: Ctx, text: string, maxWidth: number, maxLines: number): string[] {
  const lines: string[] = []
  let line = ''
  for (const word of text.split(/\s+/).filter(Boolean)) {
    const next = line ? `${line} ${word}` : word
    if (!line || ctx.measureText(next).width <= maxWidth) line = next
    else {
      lines.push(line)
      line = word
    }
  }
  if (line) lines.push(line)
  const kept = lines.slice(0, maxLines)
  if (lines.length > maxLines) kept[maxLines - 1] = `${kept[maxLines - 1] ?? ''}…`
  return kept.map((l) => fit(ctx, l, maxWidth))
}

/** Draws lines from a first baseline; returns the baseline after the last line. */
function drawLines(ctx: Ctx, lines: string[], x: number, y: number, lineHeight: number): number {
  lines.forEach((l, i) => ctx.fillText(l, x, y + i * lineHeight))
  return y + (lines.length - 1) * lineHeight
}

function drawPoster(ctx: Ctx, c: Tokens, image: HTMLImageElement | null, x: number, y: number, w: number, h: number) {
  const offset = Math.round(w * 0.04)
  ctx.fillStyle = c.ink
  ctx.fillRect(x + offset, y + offset, w, h) // the hard shadow
  ctx.fillStyle = c.beige
  ctx.fillRect(x, y, w, h)
  if (image) ctx.drawImage(image, x, y, w, h)
  ctx.lineWidth = Math.max(4, Math.round(w * 0.012))
  ctx.strokeStyle = c.ink
  ctx.strokeRect(x, y, w, h)
}

function drawWordmark(ctx: Ctx, c: Tokens, x: number, y: number, size: number, align: CanvasTextAlign) {
  ctx.font = `400 ${size}px ${c.display}`
  ctx.textAlign = align
  const shadow = Math.max(3, Math.round(size * 0.04))
  ctx.fillStyle = c.pink
  ctx.fillText('Ithaca', x + shadow, y + shadow)
  ctx.fillStyle = c.ink
  ctx.fillText('Ithaca', x, y)
}

function drawFooter(ctx: Ctx, c: Tokens, width: number, height: number, band: number, size: number) {
  ctx.fillStyle = c.ink
  ctx.fillRect(0, height - band, width, band)
  ctx.fillStyle = c.cream
  ctx.font = `500 ${size}px ${c.mono}`
  ctx.textAlign = 'center'
  ctx.fillText('PICK A MOVIE TOGETHER · ITHACAMOVIES.COM', width / 2, height - band / 2 + size * 0.35, width - 80)
}

function drawYear(ctx: Ctx, c: Tokens, film: ResultCardFilm, x: number, y: number, size: number) {
  if (film.year == null) return
  ctx.font = `500 ${size}px ${c.mono}`
  ctx.fillStyle = c.inkMuted
  ctx.fillText(String(film.year), x, y)
}

function drawStory(ctx: Ctx, c: Tokens, content: ResultCardContent, posters: (HTMLImageElement | null)[]) {
  const { width } = SIZES.story
  drawWordmark(ctx, c, width / 2, 220, 132, 'center')
  ctx.font = `500 40px ${c.mono}`
  ctx.fillStyle = c.inkMuted
  ctx.fillText(content.headline.toUpperCase(), width / 2, 340)

  if (content.kind === 'match') {
    const film = content.films[0]
    if (!film) return
    drawPoster(ctx, c, posters[0] ?? null, 210, 400, 660, 990)
    ctx.font = `800 84px ${c.sans}`
    ctx.fillStyle = c.ink
    ctx.textAlign = 'center'
    const last = drawLines(ctx, wrap(ctx, film.title, 920, 2), width / 2, 1520, 94)
    drawYear(ctx, c, film, width / 2, last + 72, 44)
    return
  }

  content.films.forEach((film, i) => {
    const top = 420 + i * 420
    drawPoster(ctx, c, posters[i] ?? null, 110, top, 240, 360)
    ctx.textAlign = 'left'
    ctx.font = `500 38px ${c.mono}`
    ctx.fillStyle = c.pinkText
    ctx.fillText(`PICK ${i + 1}`, 410, top + 70)
    ctx.font = `800 60px ${c.sans}`
    ctx.fillStyle = c.ink
    const last = drawLines(ctx, wrap(ctx, film.title, 560, 3), 410, top + 150, 68)
    drawYear(ctx, c, film, 410, last + 60, 38)
  })
}

function drawSquare(ctx: Ctx, c: Tokens, content: ResultCardContent, posters: (HTMLImageElement | null)[]) {
  drawWordmark(ctx, c, 80, 150, 92, 'left')
  ctx.font = `500 34px ${c.mono}`
  ctx.fillStyle = c.inkMuted
  ctx.fillText(content.headline.toUpperCase(), 80, 225)

  if (content.kind === 'match') {
    const film = content.films[0]
    if (!film) return
    drawPoster(ctx, c, posters[0] ?? null, 80, 270, 400, 600)
    ctx.font = `800 66px ${c.sans}`
    ctx.fillStyle = c.ink
    ctx.textAlign = 'left'
    const last = drawLines(ctx, wrap(ctx, film.title, 470, 4), 540, 360, 74)
    drawYear(ctx, c, film, 540, last + 64, 36)
    return
  }

  content.films.forEach((film, i) => {
    const left = 80 + i * 320
    drawPoster(ctx, c, posters[i] ?? null, left, 270, 280, 420)
    ctx.textAlign = 'left'
    ctx.font = `500 26px ${c.mono}`
    ctx.fillStyle = c.pinkText
    ctx.fillText(`PICK ${i + 1}`, left, 750)
    ctx.font = `800 36px ${c.sans}`
    ctx.fillStyle = c.ink
    const last = drawLines(ctx, wrap(ctx, film.title, 290, 2), left, 800, 42)
    drawYear(ctx, c, film, left, last + 44, 26)
  })
}

export async function renderResultCard(content: ResultCardContent, format: ResultCardFormat): Promise<Blob> {
  const { width, height } = SIZES[format]
  const c = readTokens()
  const [, posters] = await Promise.all([loadFonts(c), Promise.all(content.films.map((f) => loadPoster(f.posterPath)))])
  const canvas = document.createElement('canvas')
  canvas.width = width
  canvas.height = height
  const ctx = canvas.getContext('2d')
  if (!ctx) throw new Error('Canvas is not available')
  ctx.fillStyle = c.cream
  ctx.fillRect(0, 0, width, height)
  ctx.textBaseline = 'alphabetic'
  if (format === 'story') {
    drawStory(ctx, c, content, posters)
    drawFooter(ctx, c, width, height, 150, 36)
  } else {
    drawSquare(ctx, c, content, posters)
    drawFooter(ctx, c, width, height, 100, 28)
  }
  return new Promise((resolve, reject) => {
    canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('Could not make the image'))), 'image/png')
  })
}
