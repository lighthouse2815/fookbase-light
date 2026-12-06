import { useEffect, useState } from 'react'
import { useInfiniteQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { friendsApi } from '../../api/friends'
import { resolveProfileImageUrl, usersApi } from '../../api/users'
import { usePreferences } from '../../preferences'
import PaginationControls from '../../shared/components/PaginationControls'

const tabs = [
  { id: 'friends', label: 'friends' },
  { id: 'mutual', label: 'mutualFriendsTitle' },
  { id: 'followers', label: 'followersTitle' },
  { id: 'following', label: 'following' },
] as const

type DirectoryTab = (typeof tabs)[number]['id']

interface DirectoryPerson {
  userId: string
  displayName: string
  avatarUrl: string | null
  friendsSinceUtc?: string
}

interface DirectoryPage {
  people: DirectoryPerson[]
  next: number | undefined
  total: number
}

const pageSize = 20

function nextOffset(offset: number, length: number, total: number) {
  return length > 0 && offset + length < total ? offset + length : undefined
}

async function loadPage(
  userId: string,
  tab: DirectoryTab,
  offset: number,
  search: string,
  signal: AbortSignal,
): Promise<DirectoryPage> {
  if (tab === 'friends') {
    const page = await friendsApi.getVisibleFriends(userId, offset, pageSize, { signal }, search)
    return {
      people: page.items.flatMap(({ profile, friendsSinceUtc }) => profile ? [{ ...profile, friendsSinceUtc }] : []),
      next: nextOffset(page.offset, page.items.length, page.total),
      total: page.total,
    }
  }
  if (tab === 'mutual') {
    const page = await friendsApi.getMutualFriends(userId, offset, pageSize, { signal }, search)
    return { people: page.profiles ?? [], next: nextOffset(page.offset, page.userIds.length, page.count), total: page.count }
  }

  const getFollowPage = tab === 'followers' ? usersApi.getFollowers : usersApi.getFollowing
  const page = await getFollowPage(userId, offset, pageSize, { signal }, search)
  return { people: page.items, next: nextOffset(page.offset, page.items.length, page.total), total: page.total }
}

interface RelationshipDirectoryProps {
  userId: string
  viewerUserId: string
  heading?: 'h1' | 'h2'
  followTab?: 'followers' | 'following'
  onUnfriend?: (userId: string) => void
  pendingUnfriendUserId?: string | null
}

export default function RelationshipDirectory({
  userId,
  viewerUserId,
  heading: Heading = 'h1',
  followTab,
  onUnfriend,
  pendingUnfriendUserId,
}: RelationshipDirectoryProps) {
  const { t, language } = usePreferences()
  const locale = language === 'vi' ? 'vi-VN' : 'en-US'
  const [params, setParams] = useSearchParams()
  const isOwnProfile = userId === viewerUserId
  const visibleTabs = isOwnProfile ? tabs.filter((item) => item.id !== 'mutual') : tabs
  const tab = followTab ?? visibleTabs.find((item) => item.id === params.get('tab'))?.id ?? 'friends'
  const unfriend = isOwnProfile && tab === 'friends' ? onUnfriend : undefined
  const [input, setInput] = useState('')
  const [search, setSearch] = useState('')
  const searchPending = input.trim() !== search

  useEffect(() => {
    const timer = window.setTimeout(() => setSearch(input.trim()), 250)
    return () => window.clearTimeout(timer)
  }, [input])

  const query = useInfiniteQuery({
    queryKey: ['relationship-directory', viewerUserId, userId, tab, search],
    initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => loadPage(userId, tab, pageParam, search, signal),
    getNextPageParam: (page) => page.next,
    enabled: !searchPending,
    retry: false,
  })
  const people = new Map<string, DirectoryPerson>()
  const isFollowList = tab === 'followers' || tab === 'following'
  const followTotal = isFollowList && !searchPending && !query.error ? query.data?.pages.at(-1)?.total : undefined
  for (const page of query.data?.pages ?? []) {
    for (const person of page.people) people.set(person.userId, person)
  }
  const listError = query.error instanceof ApiError && query.error.status === 404
    ? t('relationshipDirectoryUnavailable')
    : t('unableLoadFriends')

  return (
    <section aria-labelledby="relationship-directory-title" className="rounded-2xl border border-border bg-surface p-4 card-shadow sm:p-5">
      <header className="flex flex-wrap items-center justify-between gap-3">
        <Heading id="relationship-directory-title" className="font-heading text-xl font-bold text-text">
          {t(tab === 'followers' ? 'followersTitle' : tab === 'following' ? 'following' : 'friends')}
          {followTotal !== undefined && <span className="ml-2 text-sm font-semibold tabular-nums text-text-muted">({followTotal.toLocaleString(locale)})</span>}
        </Heading>
        <label className="flex min-h-10 w-full items-center gap-2 rounded-full border border-transparent bg-surface-2 px-3 focus-within:border-primary sm:w-[228px]">
          <span aria-hidden="true" className="relative mr-0.5 size-3 shrink-0 rounded-full border-2 border-text-muted after:absolute after:-bottom-0.5 after:-right-1 after:h-0.5 after:w-1.5 after:rotate-45 after:rounded-full after:bg-text-muted" />
          <span className="sr-only">{t('searchRelationshipDirectory')}</span>
          <input type="search" className="w-full bg-transparent text-sm text-text outline-none placeholder:text-text-muted" maxLength={100} placeholder={t('searchRelationshipDirectory')} value={input} onChange={(event) => setInput(event.target.value)} />
        </label>
      </header>

      {followTab ? <div className="mb-4 mt-4 border-b border-border" /> : <nav aria-label={t('friends')} className="mb-4 mt-4 flex gap-1 overflow-x-auto border-b border-border">
        {visibleTabs.map(({ id, label }) => (
          <button
            key={id}
            type="button"
            aria-pressed={tab === id}
            onClick={() => {
              const next = new URLSearchParams(params)
              if (id === 'friends') next.delete('tab')
              else next.set('tab', id)
              setParams(next, { preventScrollReset: true })
            }}
            className={`shrink-0 border-b-[3px] px-3 py-3 text-sm font-semibold transition-colors hover:bg-surface-2 focus-visible:outline-primary sm:px-4 ${tab === id ? 'border-primary text-primary' : 'border-transparent text-text-muted'}`}
          >
            {t(label)}
          </button>
        ))}
      </nav>}

      {searchPending || query.isPending ? (
        <p role="status" className="py-8 text-center text-sm text-text-muted">{t('loading')}</p>
      ) : (
        <div className="flex flex-col gap-4" aria-busy={query.isFetching}>
          {people.size === 0 && !query.error && <p role="status" className="py-8 text-center text-sm text-text-muted">{query.hasNextPage ? t('relationshipDirectoryEmptyPage') : search ? t('noMatchingRelationships') : t('relationshipDirectoryEmpty')}</p>}
          {people.size > 0 && <ul className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
            {[...people.values()].map((person) => (
              <li key={person.userId} className="flex items-center overflow-hidden rounded-xl border border-border bg-surface-2/35">
                <Link to={`/profile/${person.userId}`} className="group flex min-h-24 min-w-0 flex-1 items-center gap-3 self-stretch px-3 py-3 text-text no-underline transition-colors hover:bg-surface-hover focus-visible:outline-primary sm:gap-4 sm:p-4">
                  <span className="flex size-14 shrink-0 items-center justify-center overflow-hidden rounded-xl bg-surface-3 font-bold text-text-muted sm:size-[72px]" aria-hidden="true">
                    {person.avatarUrl ? <img src={resolveProfileImageUrl(person.avatarUrl)} alt="" loading="lazy" className="size-full object-cover" /> : person.displayName.slice(0, 2).toUpperCase()}
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block break-words font-semibold leading-snug group-hover:underline">{person.displayName}</span>
                    {person.friendsSinceUtc && <span className="mt-1 block text-xs text-text-muted">{t('friendsSince')} {new Date(person.friendsSinceUtc).toLocaleDateString(locale)}</span>}
                  </span>
                  {!unfriend && <span className="shrink-0 text-text-muted transition-colors group-hover:text-primary" aria-hidden="true">›</span>}
                </Link>
                {unfriend && <button
                  type="button"
                  onClick={() => unfriend(person.userId)}
                  disabled={Boolean(pendingUnfriendUserId)}
                  className="mr-3 shrink-0 rounded-lg border border-border bg-surface px-2.5 py-2 text-xs font-semibold text-text hover:bg-surface-hover disabled:opacity-60 sm:mr-4"
                >
                  {pendingUnfriendUserId === person.userId ? t('updating') : t('unfriend')}
                </button>}
              </li>
            ))}
          </ul>}
          <PaginationControls
            hasMore={query.hasNextPage}
            isLoading={query.isFetching}
            error={query.error ? listError : null}
            label={t('loadMorePeople')}
            onLoadMore={() => void (query.hasNextPage ? query.fetchNextPage() : query.refetch())}
          />
        </div>
      )}
    </section>
  )
}
