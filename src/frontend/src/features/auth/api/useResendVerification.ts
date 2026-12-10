import { useMutation } from '@tanstack/react-query'
import { api } from '@/shared/api'

export function useResendVerification() {
  return useMutation({
    mutationFn: async (): Promise<void> => {
      await api.POST('/api/auth/resend-verification')
    },
  })
}
