import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { api, requireData } from '@/shared/api'
import { queryKeys } from '@/shared/query'
import type { PickerFilm } from '../types'

/** How many films the picker shows at once: popular films when the search is empty, else the title matches. */
export const PICKER_PAGE_SIZE = 30

/** The picker's catalog list (`GET /api/films`, open to guests): popular first, or the films whose title matches. */
export function usePickerFilms(search: string) {
  const term = search.trim()
  return useQuery({
    queryKey: queryKeys.films.picker(term),
    queryFn: async (): Promise<PickerFilm[]> => {
      const { data } = await api.GET('/api/films', {
        params: { query: { search: term || undefined, sort: 'popular', page: 1, pageSize: PICKER_PAGE_SIZE } },
      })
      return requireData(data).items
    },
    placeholderData: keepPreviousData,
  })
}
