import { skipToken, useQueries, type QueryFunctionContext } from '@tanstack/react-query'
import { pagesApi, type Page } from '../../api/pages'
import { resolveProfileImageUrl } from '../../api/users'
import { useAuth } from '../../auth/useAuth'

export function usePageImages(page: Page | null) {
  const { session } = useAuth()
  const userId = session?.user.id
  const needsAccess = page?.status === 'unpublished'
  const [avatar, cover] = useQueries({
    queries: (['avatar', 'cover'] as const).map((slot) => {
      const imageUrl = slot === 'avatar' ? page?.avatarUrl : page?.coverUrl
      return {
        queryKey: ['page-image-access', userId, page?.id, slot, page?.updatedAtUtc ?? page?.createdAtUtc],
        queryFn: needsAccess && page && userId && imageUrl
          ? ({ signal }: QueryFunctionContext) => pagesApi.getImageAccess(page.id, slot, signal)
          : skipToken,
      }
    }),
  })

  return {
    avatarUrl: needsAccess ? avatar.data?.url : page?.avatarUrl ? resolveProfileImageUrl(page.avatarUrl) : undefined,
    coverUrl: needsAccess ? cover.data?.url : page?.coverUrl ? resolveProfileImageUrl(page.coverUrl) : undefined,
  }
}
