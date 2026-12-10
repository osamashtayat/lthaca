import type { RouteObject } from 'react-router'
import { AppShell } from '@/app/layout/AppShell'
import { NotFoundPage } from '@/app/pages/NotFoundPage'
import { PrivacyPage } from '@/app/pages/PrivacyPage'
import { TermsPage } from '@/app/pages/TermsPage'
import { RouteErrorPage } from '@/app/pages/RouteErrorPage'
import { ForgotPasswordPage, RequireAccount, RequireSession, ResetPasswordPage, SignInPage, VerifyEmailPage } from '@/features/auth'
import { DeckPage, DeckStartPage, DeckTopPage } from '@/features/deck'
import { MoodPage, MoodPicksPage } from '@/features/mood'
import { BrowsePage } from '@/features/browse'
import { CinemaPage } from '@/features/library'
import { FilmPage } from '@/features/films'
import { ImportPage } from '@/features/import'
import { ProfilePage } from '@/features/profile'
import { PickFilmsPage, TastePage } from '@/features/taste'
import { TonightPage } from '@/features/tonight'
import { RoomLayout, RoomPage, RoomResultPage, RoomsPage, RoomSwipePage } from '@/features/rooms'

/**
 * Route table. Paths follow the screens on the design canvas. `PlaceholderPage` marks screens a feature task
 * builds: replace the element with the feature's page (exported from features/<feature>/index.ts), keep the path.
 */
export const routes: RouteObject[] = [
  {
    element: <AppShell />,
    // A render or loader error anywhere below shows the crash screen instead of React Router's default (ADR-0028).
    errorElement: <RouteErrorPage />,
    children: [
      { index: true, element: <TonightPage /> },
      // Solo screens (ADR-0039): any user, an anonymous one included; a visitor gets an anonymous session on the way in.
      {
        element: <RequireSession />,
        children: [
          { path: '/deck', element: <DeckStartPage /> },
          { path: '/deck/:deckId', element: <DeckPage /> },
          { path: '/deck/:deckId/top', element: <DeckTopPage /> },
          { path: '/mood', element: <MoodPage /> },
          { path: '/mood/:moodId', element: <MoodPicksPage /> },
          { path: '/taste', element: <TastePage /> },
          { path: '/taste/pick', element: <PickFilmsPage /> },
          { path: '/cinema', element: <CinemaPage /> },
          { path: '/import', element: <ImportPage /> },
        ],
      },
      // Account-only screens (api-contract §4 "account"): visitors, guests and anonymous users go to /sign-in.
      { element: <RequireAccount />, children: [{ path: '/profile', element: <ProfilePage /> }] },
      { path: '/rooms', element: <RoomsPage /> },
      {
        path: '/rooms/:code',
        element: <RoomLayout />,
        children: [
          { index: true, element: <RoomPage /> },
          { path: 'swipe', element: <RoomSwipePage /> },
          { path: 'result', element: <RoomResultPage /> },
        ],
      },
      { path: '/terms', element: <TermsPage /> },
      { path: '/privacy', element: <PrivacyPage /> },
      { path: '/browse', element: <BrowsePage /> },
      { path: '/sign-in', element: <SignInPage /> },
      { path: '/forgot-password', element: <ForgotPasswordPage /> },
      { path: '/reset-password', element: <ResetPasswordPage /> },
      { path: '/verify-email', element: <VerifyEmailPage /> },
      // Reference slice: the one real page.
      { path: '/films/:tmdbId', element: <FilmPage /> },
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
