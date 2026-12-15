import type { ComponentType } from 'react'
import type { RouteObject } from 'react-router'
import { AppShell } from '@/app/layout/AppShell'
import { RouteErrorPage } from '@/app/pages/RouteErrorPage'
// Auth is in the main bundle anyway (the shell and Tonight use it), so its pages aren't split off.
import { ForgotPasswordPage, RequireAccount, RequireSession, ResetPasswordPage, SignInPage, VerifyEmailPage } from '@/features/auth'
import { TonightPage } from '@/features/tonight'
import { LoadingState, NotFoundPage } from '@/shared/ui'

/**
 * Loads a page's feature only when its route is first visited, so phones download less before the first screen
 * (ADR-0040 §7). Tonight, the shell and auth stay in the main bundle: they are on every first load.
 */
function page<M>(load: () => Promise<M>, pick: (module: M) => ComponentType) {
  return async () => ({ Component: pick(await load()) })
}

const deck = () => import('@/features/deck')
const mood = () => import('@/features/mood')
const taste = () => import('@/features/taste')
const rooms = () => import('@/features/rooms')

/**
 * Route table. Paths follow the screens on the design canvas. `PlaceholderPage` marks screens a feature task
 * builds: replace the element with the feature's page (exported from features/<feature>/index.ts), keep the path.
 */
export const routes: RouteObject[] = [
  {
    element: <AppShell />,
    // A render or loader error anywhere below shows the crash screen instead of React Router's default (ADR-0028).
    errorElement: <RouteErrorPage />,
    // Shown on a first visit while a lazy page's code loads (only on a cold start straight into that page).
    hydrateFallbackElement: <LoadingState label="Loading…" />,
    children: [
      { index: true, element: <TonightPage /> },
      // Solo screens (ADR-0039): any user, an anonymous one included; a visitor gets an anonymous session on the way in.
      {
        element: <RequireSession />,
        children: [
          { path: '/deck', lazy: page(deck, (m) => m.DeckStartPage) },
          { path: '/deck/:deckId', lazy: page(deck, (m) => m.DeckPage) },
          { path: '/deck/:deckId/top', lazy: page(deck, (m) => m.DeckTopPage) },
          { path: '/mood', lazy: page(mood, (m) => m.MoodPage) },
          { path: '/mood/:moodId', lazy: page(mood, (m) => m.MoodPicksPage) },
          { path: '/taste', lazy: page(taste, (m) => m.TastePage) },
          { path: '/taste/pick', lazy: page(taste, (m) => m.PickFilmsPage) },
          { path: '/cinema', lazy: page(() => import('@/features/library'), (m) => m.CinemaPage) },
          { path: '/import', lazy: page(() => import('@/features/import'), (m) => m.ImportPage) },
        ],
      },
      // Account-only screens (api-contract §4 "account"): visitors, guests and anonymous users go to /sign-in.
      { element: <RequireAccount />, children: [{ path: '/profile', lazy: page(() => import('@/features/profile'), (m) => m.ProfilePage) }] },
      { path: '/rooms', lazy: page(rooms, (m) => m.RoomsPage) },
      {
        path: '/rooms/:code',
        lazy: page(rooms, (m) => m.RoomLayout),
        children: [
          { index: true, lazy: page(rooms, (m) => m.RoomPage) },
          { path: 'swipe', lazy: page(rooms, (m) => m.RoomSwipePage) },
          { path: 'result', lazy: page(rooms, (m) => m.RoomResultPage) },
        ],
      },
      { path: '/terms', lazy: page(() => import('@/app/pages/TermsPage'), (m) => m.TermsPage) },
      { path: '/privacy', lazy: page(() => import('@/app/pages/PrivacyPage'), (m) => m.PrivacyPage) },
      { path: '/browse', lazy: page(() => import('@/features/browse'), (m) => m.BrowsePage) },
      { path: '/sign-in', element: <SignInPage /> },
      { path: '/forgot-password', element: <ForgotPasswordPage /> },
      { path: '/reset-password', element: <ResetPasswordPage /> },
      { path: '/verify-email', element: <VerifyEmailPage /> },
      // Reference slice: the one real page.
      { path: '/films/:tmdbId', lazy: page(() => import('@/features/films'), (m) => m.FilmPage) },
      // The owner's metrics (ADR-0046): Page Not Found to anyone without the server's key. Linked from nowhere.
      { path: '/owner', lazy: page(() => import('@/features/owner'), (m) => m.OwnerPage) },
      // Dev builds only: the import is dynamic, so production bundles don't contain the page at all.
      ...(import.meta.env.DEV
        ? [
            { path: '/dev/status', lazy: async () => ({ Component: (await import('@/app/dev/DevStatusPage')).DevStatusPage }) },
            { path: '/dev/ui', lazy: async () => ({ Component: (await import('@/app/dev/UiGalleryPage')).UiGalleryPage }) },
            { path: '/dev/crash', lazy: async () => ({ Component: (await import('@/app/dev/CrashTestPage')).CrashTestPage }) },
          ]
        : []),
      { path: '*', element: <NotFoundPage /> },
    ],
  },
]
