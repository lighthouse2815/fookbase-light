import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../../api/client'
import { friendsApi } from '../../api/friends'
import type { Friend, FriendRequest, FriendSuggestion, PagedResponse } from '../../api/friends'
import { resolveProfileImageUrl } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import RelationshipDirectory from '../profile/RelationshipDirectory'
import { usePreferences } from '../../preferences'
import { Mascot } from 'page-mascot'
import PaginationControls from '../../shared/components/PaginationControls'

type FriendsView = 'home' | 'requests' | 'suggestions' | 'all' | 'followers' | 'following'
type CardPerson = Pick<FriendSuggestion['profile'], 'userId' | 'displayName' | 'avatarUrl'>
type RequestDirection = 'incoming' | 'outgoing'
const requestPageSize = 6
const emptyRequestPage = { items: [] as FriendRequest[], nextOffset: 0, total: 0 }

function toRequestList(page: PagedResponse<FriendRequest>) {
  return { items: page.items, nextOffset: page.offset + page.items.length, total: page.total }
}
const requestLoaders = {
  incoming: friendsApi.getIncomingRequests,
  outgoing: friendsApi.getOutgoingRequests,
}
const suggestionPageSize = 12
const friendPageSize = 20

const navigation: Array<{ id: FriendsView; label: string; icon: string }> = [
  { id: 'home', label: 'Trang chủ', icon: '👥' },
  { id: 'requests', label: 'Lời mời kết bạn', icon: '♟' },
  { id: 'suggestions', label: 'Gợi ý', icon: '✦' },
  { id: 'all', label: 'Tất cả bạn bè', icon: '👤' },
]

const followLinks = [
  { tab: 'followers', label: 'followersTitle', icon: '↓' },
  { tab: 'following', label: 'following', icon: '↑' },
] as const

function Avatar({ person, className = '' }: { person: CardPerson; className?: string }) {
  const initials = person.displayName.slice(0, 2).toUpperCase()

  return person.avatarUrl ? (
    <img src={resolveProfileImageUrl(person.avatarUrl)} alt="" className={`object-cover ${className}`} />
  ) : (
    <span className={`flex items-center justify-center bg-surface-2 font-bold text-text-muted ${className}`} aria-hidden="true">
      {initials}
    </span>
  )
}

function FriendCard({
  person,
  detail,
  primaryLabel,
  secondaryLabel,
  onPrimary,
  onSecondary,
  isUpdating,
  disabled = false,
}: {
  person: CardPerson
  detail: string
  primaryLabel?: string
  secondaryLabel?: string
  onPrimary?: () => void
  onSecondary?: () => void
  isUpdating: boolean
  disabled?: boolean
}) {
  return (
    <article className="overflow-hidden rounded-xl border border-border bg-surface shadow-sm">
      <Link to={`/profile/${person.userId}`} className="block aspect-[1.08] bg-surface-2">
        <Avatar person={person} className="h-full w-full" />
      </Link>
      <div className="p-2.5">
        <Link to={`/profile/${person.userId}`} className="block truncate text-[15px] font-bold text-text no-underline hover:underline">
          {person.displayName}
        </Link>
        <p className="mt-1 h-4 truncate text-xs text-text-muted">{detail}</p>
        {primaryLabel && <div className="mt-2 flex flex-col gap-1.5">
          <button type="button" disabled={disabled || isUpdating} onClick={onPrimary} className="h-8 rounded-md border-0 bg-primary px-3 text-[13px] font-semibold text-white hover:bg-primary-hover disabled:opacity-60">
            {isUpdating ? 'Đang xử lý...' : primaryLabel}
          </button>
          {secondaryLabel && <button type="button" disabled={disabled || isUpdating} onClick={onSecondary} className="h-8 rounded-md border-0 bg-surface-2 px-3 text-[13px] font-semibold text-text hover:bg-border disabled:opacity-60">
            {secondaryLabel}
          </button>}
        </div>}
      </div>
    </article>
  )
}

export default function ExplorePage() {
  const { t } = usePreferences()
  const { session } = useAuth()
  const queryClient = useQueryClient()
  const [view, setView] = useState<FriendsView>('home')
  const [requestPages, setRequestPages] = useState({ incoming: emptyRequestPage, outgoing: emptyRequestPage })
  const [loadingRequestPage, setLoadingRequestPage] = useState<RequestDirection | null>(null)
  const requestFocus = useRef<RequestDirection | null>(null)
  const [suggestions, setSuggestions] = useState<FriendSuggestion[]>([])
  const [suggestionOffset, setSuggestionOffset] = useState(0)
  const [suggestionTotal, setSuggestionTotal] = useState(0)
  const [isLoadingMoreSuggestions, setIsLoadingMoreSuggestions] = useState(false)
  const [suggestionsError, setSuggestionsError] = useState<string | null>(null)
  const [friendsPage, setFriendsPage] = useState<{ items: Friend[]; nextOffset: number; total: number }>({ items: [], nextOffset: 0, total: 0 })
  const [isLoadingMoreFriends, setIsLoadingMoreFriends] = useState(false)
  const [friendsPageError, setFriendsPageError] = useState<string | null>(null)
  const [isLoading, setIsLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)
  const [updatingId, setUpdatingId] = useState<string | null>(null)

  useEffect(() => {
    let isCurrent = true

    void Promise.all([
      requestLoaders.incoming(0, requestPageSize),
      requestLoaders.outgoing(0, requestPageSize),
      friendsApi.getSuggestions(0, suggestionPageSize),
      friendsApi.getFriends(0, friendPageSize),
    ])
      .then(([incoming, outgoing, suggested, friendPage]) => {
        if (!isCurrent) return

        setRequestPages({ incoming: toRequestList(incoming), outgoing: toRequestList(outgoing) })
        setSuggestions(suggested.items)
        setSuggestionOffset(suggested.offset + suggested.items.length)
        setSuggestionTotal(suggested.total)
        setFriendsPage({ items: friendPage.items, nextOffset: friendPage.offset + friendPage.items.length, total: friendPage.total })
      })
      .catch((loadError: unknown) => {
        if (isCurrent) setError(loadError instanceof ApiError ? loadError.message : t('unableLoadFriends'))
      })
      .finally(() => { if (isCurrent) setIsLoading(false) })

    return () => { isCurrent = false }
  }, [t])

  const loadMoreSuggestions = async () => {
    if (isLoadingMoreSuggestions || updatingId || suggestionOffset >= suggestionTotal) return
    setIsLoadingMoreSuggestions(true)
    setSuggestionsError(null)
    try {
      const page = await friendsApi.getSuggestions(suggestionOffset, suggestionPageSize)
      setSuggestions((current) => [
        ...current,
        ...page.items.filter((item) => !current.some((existing) => existing.profile.userId === item.profile.userId)),
      ])
      setSuggestionOffset(page.offset + page.items.length)
      setSuggestionTotal(page.total)
    } catch (loadError) {
      setSuggestionsError(loadError instanceof ApiError ? loadError.message : t('unableLoadFriends'))
    } finally {
      setIsLoadingMoreSuggestions(false)
    }
  }

  useEffect(() => {
    if (view !== 'requests' || !requestFocus.current) return
    document.getElementById(`friend-requests-${requestFocus.current}`)?.scrollIntoView({ block: 'start' })
    requestFocus.current = null
  }, [view])

  const loadRequestPage = async (direction: RequestDirection, offset: number) => {
    setLoadingRequestPage(direction)
    try {
      const page = await requestLoaders[direction](offset, requestPageSize)
      setRequestPages((current) => ({
        ...current,
        [direction]: {
          ...toRequestList(page),
          items: offset === 0 ? page.items : [...new Map(
            [...current[direction].items, ...page.items].map((request) => [request.id, request]),
          ).values()],
        },
      }))
    } catch (loadError) {
      setError(loadError instanceof ApiError ? loadError.message : t('unableLoadFriends'))
    } finally {
      setLoadingRequestPage(null)
    }
  }

  const updateRequest = async (request: FriendRequest, action: 'accept' | 'decline') => {
    if (updatingId || loadingRequestPage || isLoadingMoreFriends) return
    setUpdatingId(request.id)
    setError(null)
    try {
      if (action === 'accept') {
        const accepted = await friendsApi.acceptRequest(request.id)
        const friend = { ...accepted, profile: accepted.profile ?? request.senderProfile }
        setFriendsPage((current) => current.items.some((item) => item.userId === friend.userId) ? current : {
          items: [friend, ...current.items],
          total: current.total + 1,
          nextOffset: current.nextOffset + 1,
        })
        void queryClient.invalidateQueries({ queryKey: ['relationship-directory'] })
      } else {
        await friendsApi.declineRequest(request.id)
      }
      await loadRequestPage('incoming', 0)
    } catch (actionError) {
      setError(actionError instanceof ApiError ? actionError.message : t('unableUpdateRelationship'))
    } finally {
      setUpdatingId(null)
    }
  }

  const sendRequest = async (suggestion: FriendSuggestion) => {
    if (isLoadingMoreSuggestions || updatingId || loadingRequestPage) return
    setUpdatingId(suggestion.profile.userId)
    setError(null)
    try {
      await friendsApi.sendRequest(suggestion.profile.userId)
      await loadRequestPage('outgoing', 0)
      setSuggestions((current) => current.filter((item) => item.profile.userId !== suggestion.profile.userId))
      setSuggestionOffset((current) => Math.max(0, current - 1))
      setSuggestionTotal((current) => Math.max(0, current - 1))
    } catch (actionError) {
      setError(actionError instanceof ApiError ? actionError.message : t('unableUpdateRelationship'))
    } finally {
      setUpdatingId(null)
    }
  }

  const cancelOutgoingRequest = async (requestId: string) => {
    if (updatingId || isLoadingMoreSuggestions || loadingRequestPage) return
    setUpdatingId(requestId)
    setError(null)
    try {
      await friendsApi.cancelRequest(requestId)
      await loadRequestPage('outgoing', 0)
      await friendsApi.getSuggestions(0, suggestionPageSize)
        .then((page) => {
          setSuggestions(page.items)
          setSuggestionOffset(page.offset + page.items.length)
          setSuggestionTotal(page.total)
        })
        .catch(() => setError(t('unableLoadFriends')))
    } catch (actionError) {
      setError(actionError instanceof ApiError ? actionError.message : t('unableUpdateRelationship'))
    } finally {
      setUpdatingId(null)
    }
  }

  const showRequests = view === 'home' || view === 'requests'
  const showSuggestions = view === 'home' || view === 'suggestions'
  const loadMoreFriends = async () => {
    if (isLoadingMoreFriends || updatingId || friendsPage.nextOffset >= friendsPage.total) return
    setIsLoadingMoreFriends(true)
    setFriendsPageError(null)
    try {
      const page = await friendsApi.getFriends(friendsPage.nextOffset, friendPageSize)
      setFriendsPage((current) => ({
        items: [...new Map([...current.items, ...page.items].map((friend) => [friend.userId, friend])).values()],
        nextOffset: page.offset + page.items.length,
        total: page.total,
      }))
    } catch (loadError) {
      setFriendsPageError(loadError instanceof ApiError ? loadError.message : t('unableLoadFriends'))
    } finally {
      setIsLoadingMoreFriends(false)
    }
  }

  return (
    <div className="flex min-h-[calc(100vh-56px)] bg-bg">
      <aside className="hidden h-[calc(100vh-56px)] w-[308px] shrink-0 border-r border-border bg-surface xl:block">
        <div className="flex items-center justify-between px-6 pb-2 pt-4">
          <div className="flex items-center gap-3">
            <Mascot
              directions="/mascots/astronaut-directions.webp"
              reactions="/mascots/astronaut-reactions.webp"
              size={52}
              label="Explore Astronaut"
            />
            <h1 className="text-2xl font-bold text-text">Bạn bè</h1>
          </div>
          <span className="flex h-8 w-8 items-center justify-center rounded-full bg-surface-2 text-text-muted" aria-label="Cài đặt bạn bè">⚙</span>
        </div>
        <nav className="px-2" aria-label="Danh mục bạn bè">
          {navigation.map((item) => (
            <button key={item.id} type="button" onClick={() => setView(item.id)} className={`flex w-full items-center gap-3 rounded-lg px-4 py-3 text-left text-[15px] font-semibold ${view === item.id ? 'bg-surface-2 text-text' : 'text-text-muted hover:bg-surface-2'}`}>
              <span className="flex h-8 w-8 items-center justify-center rounded-full bg-surface-2 text-sm" aria-hidden="true">{item.icon}</span>
              {item.label}
            </button>
          ))}
          {followLinks.map(({ tab, label, icon }) => (
            <button key={tab} type="button" onClick={() => setView(tab)} aria-pressed={view === tab} className="flex items-center gap-3 rounded-lg px-4 py-3 text-[15px] font-semibold text-text-muted text-left w-full hover:bg-surface-2 aria-pressed:bg-surface-2">
              <span className="flex h-8 w-8 items-center justify-center rounded-full bg-surface-2 text-sm" aria-hidden="true">{icon}</span>
              {t(label)}
            </button>
          ))}
          <Link to="/birthdays" className="flex items-center gap-3 rounded-lg px-4 py-3 text-[15px] font-semibold text-text-muted no-underline hover:bg-surface-2">
            <span className="flex h-8 w-8 items-center justify-center rounded-full bg-surface-2" aria-hidden="true">🎁</span>
            Sinh nhật
          </Link>
        </nav>
      </aside>

      <div className="min-w-0 flex-1 px-4 py-6 md:px-7">
        {error && <div className="mb-4 flex items-center justify-between rounded-lg border border-danger/40 bg-danger/10 px-4 py-3 text-sm text-danger"><span>{error}</span><button type="button" onClick={() => setError(null)} aria-label="Đóng thông báo">×</button></div>}
        <div className="mb-4 flex items-center justify-between xl:hidden">
          <div className="flex items-center gap-3">
            <Mascot
              directions="/mascots/astronaut-directions.webp"
              reactions="/mascots/astronaut-reactions.webp"
              size={48}
              label="Explore Astronaut"
            />
            <h1 className="text-2xl font-bold text-text">Bạn bè</h1>
          </div>
        </div>
        <nav aria-label="Bộ lọc bạn bè" className="mb-4 flex flex-wrap gap-2 xl:hidden">
          {navigation.map((item) => <button key={item.id} type="button" onClick={() => setView(item.id)} aria-pressed={view === item.id} className={`rounded-full px-3 py-2 text-sm font-semibold ${view === item.id ? 'bg-primary text-white' : 'bg-surface text-text hover:bg-surface-2'}`}>{item.label}</button>)}
          {followLinks.map(({ tab, label }) => <button key={tab} type="button" onClick={() => setView(tab)} aria-pressed={view === tab} className="rounded-full bg-surface px-3 py-2 text-sm font-semibold text-text hover:bg-surface-2 aria-pressed:bg-primary aria-pressed:text-white">{t(label)}</button>)}
          <Link to="/birthdays" className="rounded-full bg-surface px-3 py-2 text-sm font-semibold text-text no-underline hover:bg-surface-2">Sinh nhật</Link>
        </nav>
        {(view === 'followers' || view === 'following') && session ? (
          <RelationshipDirectory key={view} userId={session.user.id} viewerUserId={session.user.id} heading="h2" followTab={view} />
        ) : isLoading ? <p className="py-10 text-center text-text-muted">Đang tải bạn bè...</p> : <>
          {showRequests && (['incoming', 'outgoing'] as const).map((direction) => {
            const incoming = direction === 'incoming'
            const page = requestPages[direction]
            const disabled = Boolean(updatingId || loadingRequestPage) || isLoadingMoreSuggestions
            const items = view === 'home' ? page.items.slice(0, requestPageSize) : page.items
            return (
              <section key={direction} id={`friend-requests-${direction}`} aria-busy={loadingRequestPage === direction}
                className={`scroll-mt-[calc(var(--app-header-height)+1rem)] ${incoming ? '' : 'mt-5 border-t border-border pt-5'}`}>
                <div className="mb-3 flex items-center justify-between gap-4">
                  <h2 className="text-xl font-bold text-text">{incoming ? 'Lời mời kết bạn' : 'Lời mời đã gửi'}{page.total > 0 ? ` (${page.total})` : ''}</h2>
                  {view === 'home' && <button type="button" onClick={() => { requestFocus.current = direction; setView('requests') }} className="shrink-0 text-sm font-semibold text-primary hover:underline">Xem tất cả</button>}
                </div>
                {items.length > 0 ? <div className="grid grid-cols-2 gap-2 sm:grid-cols-3 lg:grid-cols-4 2xl:grid-cols-6">
                  {items.map((request) => (
                    <FriendCard
                      key={request.id}
                      person={(incoming ? request.senderProfile : request.receiverProfile) ?? {
                        userId: incoming ? request.senderUserId : request.receiverUserId, displayName: t('user'), avatarUrl: '',
                      }}
                      detail={incoming ? 'Có thể bạn quen' : 'Đang chờ phản hồi'}
                      primaryLabel={incoming ? 'Xác nhận' : t('cancelRequest')}
                      secondaryLabel={incoming ? 'Xóa' : undefined}
                      onPrimary={() => void (incoming ? updateRequest(request, 'accept') : cancelOutgoingRequest(request.id))}
                      onSecondary={incoming ? () => void updateRequest(request, 'decline') : undefined}
                      isUpdating={updatingId === request.id}
                      disabled={disabled}
                    />
                  ))}
                </div> : <p className="rounded-xl bg-surface px-4 py-6 text-sm text-text-muted">{incoming ? 'Bạn không có lời mời kết bạn mới.' : 'Bạn chưa có lời mời kết bạn đã gửi.'}</p>}
                {view === 'requests' && <div className="mt-3">
                  <PaginationControls hasMore={page.nextOffset < page.total} isLoading={disabled} error={null}
                    label="Xem thêm lời mời" onLoadMore={() => {
                      if (disabled) return
                      setError(null)
                      void loadRequestPage(direction, page.nextOffset)
                    }} />
                </div>}
              </section>
            )
          })}

          {showSuggestions && <section className={showRequests ? 'mt-5 border-t border-border pt-5' : ''}>
            <div className="mb-3 flex items-center justify-between gap-4">
              <h2 className="text-xl font-bold text-text">Những người bạn có thể biết</h2>
              {view === 'home' && <button type="button" onClick={() => setView('suggestions')} className="border-0 bg-transparent text-sm font-semibold text-primary hover:underline">Xem tất cả</button>}
            </div>
            {suggestions.length > 0 ? <div className="grid grid-cols-2 gap-2 sm:grid-cols-3 lg:grid-cols-4 2xl:grid-cols-6">
              {suggestions.map((suggestion) => <FriendCard key={suggestion.profile.userId} person={suggestion.profile} detail={suggestion.mutualFriendCount > 0 ? `${suggestion.mutualFriendCount} bạn chung` : 'Gợi ý cho bạn'} primaryLabel="Thêm bạn bè" secondaryLabel="Gỡ" onPrimary={() => void sendRequest(suggestion)} onSecondary={() => setSuggestions((current) => current.filter((item) => item.profile.userId !== suggestion.profile.userId))} isUpdating={updatingId === suggestion.profile.userId} />)}
            </div> : <p className="rounded-xl bg-surface px-4 py-6 text-sm text-text-muted">Hiện không có gợi ý kết bạn mới.</p>}
            <PaginationControls hasMore={suggestionOffset < suggestionTotal} isLoading={isLoadingMoreSuggestions} error={suggestionsError} label="Xem thêm gợi ý" onLoadMore={() => void loadMoreSuggestions()} />
          </section>}

          {view === 'all' && <section>
            <h2 className="mb-3 text-xl font-bold text-text">Tất cả bạn bè ({friendsPage.total})</h2>
            {friendsPage.items.length > 0 ? <div className="grid grid-cols-2 gap-2 sm:grid-cols-3 lg:grid-cols-4 2xl:grid-cols-6">
              {friendsPage.items.map((friend) => (
                <FriendCard key={friend.userId}
                  person={friend.profile ?? { userId: friend.userId, displayName: t('user'), avatarUrl: '' }}
                  detail={`${t('friendsSince')} ${new Date(friend.friendsSinceUtc).toLocaleDateString('vi-VN')}`}
                  isUpdating={false} />
              ))}
            </div> : <p className="rounded-xl bg-surface px-4 py-6 text-sm text-text-muted">Bạn chưa có bạn bè nào.</p>}
            <div className="mt-3">
              <PaginationControls hasMore={friendsPage.nextOffset < friendsPage.total} isLoading={isLoadingMoreFriends || Boolean(updatingId)}
                error={friendsPageError} label="Xem thêm bạn bè" onLoadMore={() => void loadMoreFriends()} />
            </div>
          </section>}
        </>}
      </div>
    </div>
  )
}
