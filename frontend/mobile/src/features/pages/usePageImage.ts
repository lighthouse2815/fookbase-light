import { useQuery } from '@tanstack/react-query'
import { pagesApi, type Page } from '../../api/pages'
import { resolveProfileImageUrl } from '../../api/users'
import { useAuth } from '../../auth/AuthProvider'

export function usePageImage(page: Page | undefined, slot: 'avatar' | 'cover') {
  const { session } = useAuth()
  const url = page?.[slot === 'avatar' ? 'avatarUrl' : 'coverUrl']
  const requiresSignIn = page?.status === 'unpublished' && !!url?.startsWith('/')
  const image = useQuery({
    queryKey: ['pages', 'image', session?.user.id, page?.id, slot, url],
    queryFn: () => pagesApi.getMediaAccess(page!.id, slot),
    enabled: !!page && requiresSignIn,
    staleTime: 60_000,
  })
  if (requiresSignIn) return image.data?.url ?? null
  return url ? resolveProfileImageUrl(url) : null
}
