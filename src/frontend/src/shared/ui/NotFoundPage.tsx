import { usePageMeta } from '@/shared/seo'
import { ButtonLink } from './Button'
import { MonoLabel } from './MonoLabel'

/**
 * Page Not Found (ADR-0046 §5): any unknown address, and any screen that must look like one (the owner's page without a
 * working key). Kept out of search results. In `shared` so a feature can show it as its own answer.
 */
export function NotFoundPage() {
  usePageMeta({ title: 'Page not found', noindex: true })
  return (
    <section className="mx-auto flex w-full max-w-md flex-col items-start gap-5 py-6">
      <MonoLabel>Error 404 · Page not found</MonoLabel>
      <h1 className="font-display text-5xl leading-tight">Lost the plot</h1>
      <p className="text-lg">
        This page doesn't exist, or it has moved. The films are still where you left them.
      </p>
      <nav aria-label="Ways back" className="flex w-full flex-col gap-3 rounded-card border-2 border-ink bg-beige p-5 shadow-hard">
        <ButtonLink to="/" variant="yellow" size="lg" className="w-full">
          Back to tonight
        </ButtonLink>
        <div className="grid grid-cols-2 gap-3">
          <ButtonLink to="/deck" variant="outline" className="w-full">
            Just swipe
          </ButtonLink>
          <ButtonLink to="/rooms" variant="outline" className="w-full">
            Rooms
          </ButtonLink>
        </div>
      </nav>
    </section>
  )
}
