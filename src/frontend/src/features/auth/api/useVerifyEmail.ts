import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api } from '@/shared/api'
import { queryKeys } from '@/shared/query'

export function useVerifyEmail() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: async (token: string): Promise<void> => {
      await api.POST('/api/auth/verify-email', { body: { token } })
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.auth.me })
      void queryClient.invalidateQueries({ queryKey: queryKeys.profile.all })
    },
  })
}
