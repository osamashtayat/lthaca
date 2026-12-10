import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, requireData } from '@/shared/api'
import type { CurrentUser } from '../types'
import { setSession } from './sessionCache'

/**
 * `POST /api/auth/anonymous` (ADR-0039): a visitor gets an anonymous user behind the normal session cookie; a user or an
 * anonymous user gets their own session back. A room guest gets 409 `auth.guest_session`. Sets `auth.me` like sign-in.
 */
export function useEnsureSession() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (): Promise<CurrentUser> => {
      const { data } = await api.POST('/api/auth/anonymous')
      return requireData(data)
    },
    onSuccess: (user) => setSession(queryClient, user),
  })
}
