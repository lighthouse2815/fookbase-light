import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../../api/client'
import { friendsApi } from '../../api/friends'
import { resolveProfileImageUrl } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import { usePreferences } from '../../preferences'
import PaginationControls from '../../shared/components/PaginationControls'
import PostActionsMenu from '../feed/components/PostActionsMenu'

const pageSize = 20

export default function BlockedUsersPage() {
  const { session } = useAuth()
  const { t } = usePreferences()
  const queryClient = useQueryClient()
  const queryKey = ['blocked-users', session?.user.id]
  const query = useInfiniteQuery({
    queryKey,
    initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => friendsApi.getBlockedUsers(pageParam, pageSize, { signal }),
    getNextPageParam: (page) => {
      const nextOffset = page.offset + page.items.length
      return page.items.length > 0 && nextOffset < page.total ? nextOffset : undefined
    },
  })
  const unblock = useMutation({
    mutationFn: friendsApi.unblock,
    onSuccess: async () => {
      await Promise.all([
        queryClient.invalidateQueries({ queryKey }),
        queryClient.invalidateQueries({ queryKey: ['relationship-directory'] }),
      ])
    },
  })

  const blockedUsers = new Map(query.data?.pages.flatMap((page) => page.items.map((user) => [user.userId, user])))
  const loadError = query.error instanceof ApiError ? query.error.message : t('unableLoadBlockedUsers')

  return (
    <section className="mx-auto w-full max-w-2xl px-4 py-6 sm:px-6">
      <h1 className="font-heading text-2xl font-bold text-text">{t('blockedUsersMenu')}</h1>
      <div className="mt-4 flex flex-col gap-4">
        {unblock.error && (
          <p role="alert" className="rounded-lg border border-danger/40 bg-danger/10 px-4 py-3 text-sm text-danger">
            {unblock.error instanceof ApiError ? unblock.error.message : t('unableUpdateRelationship')}
          </p>
        )}
        {query.isPending && <p role="status" className="text-sm text-text-muted">{t('loading')}</p>}
        {query.isError && !query.isFetchNextPageError && (
          <PaginationControls hasMore={false} isLoading={query.isFetching} error={loadError} label={t('retry')} onLoadMore={() => void query.refetch()} />
        )}
        {query.isSuccess && blockedUsers.size === 0 && (
          <p className="rounded-xl border border-border bg-surface p-4 text-sm text-text-muted">{t('noBlockedUsers')}</p>
        )}
        {blockedUsers.size > 0 && (
          <ul className="divide-y divide-border rounded-xl border border-border bg-surface">
            {Array.from(blockedUsers.values()).map(({ userId, profile }) => {
              const name = profile?.displayName || t('unknownUser')
              return (
                <li key={userId} className="flex items-center gap-3 px-4 py-3">
                  <span aria-hidden="true" className="grid size-10 shrink-0 place-items-center overflow-hidden rounded-full bg-surface-2 text-xs font-bold text-text">
                    {profile?.avatarUrl
                      ? <img src={resolveProfileImageUrl(profile.avatarUrl)} alt="" loading="lazy" className="size-full object-cover" />
                      : name.slice(0, 2).toUpperCase()}
                  </span>
                  <span className="min-w-0 flex-1 truncate text-sm font-semibold text-text">{name}</span>
                  <PostActionsMenu label={`${t('moreOptions')} · ${name}`} icon={<span aria-hidden="true" className="text-xl leading-none">⋯</span>}>
                    <button type="button" role="menuitem" disabled={unblock.isPending} onClick={() => unblock.mutate(userId)} className="w-full rounded-lg px-3 py-2 text-left text-sm font-medium text-text hover:bg-surface-2 disabled:opacity-60">
                      {unblock.isPending && unblock.variables === userId ? t('updating') : t('unblock')}
                    </button>
                  </PostActionsMenu>
                </li>
              )
            })}
          </ul>
        )}
        <PaginationControls
          hasMore={query.hasNextPage}
          isLoading={query.isFetching}
          error={query.isFetchNextPageError ? loadError : null}
          label={t('loadMoreBlockedUsers')}
          onLoadMore={() => void query.fetchNextPage()}
        />
      </div>
    </section>
  )
}
