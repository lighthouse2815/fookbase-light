import { useInfiniteQuery, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { eventsApi, type Event } from '../../api/events'
import { memoriesApi } from '../../api/memories'
import { resolveProfileImageUrl } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import PaginationControls from '../../shared/components/PaginationControls'
import { normalizeSearchText } from '../../shared/normalizeSearchText'
import EventIcon from '../events/EventIcon'
import LivePostCard from '../feed/components/LivePostCard'
import '../events/events.css'

const views = [
  { id: 'home', path: '/memories', label: 'Trang chủ kỷ niệm', title: 'Ngày này năm xưa', icon: 'star' },
  { id: 'posts', path: '/memories?view=posts', label: 'Bài đăng', title: 'Bài đăng ngày này', icon: 'image' },
  { id: 'events', path: '/memories?view=events', label: 'Sự kiện', title: 'Sự kiện đã đăng ký tham gia', icon: 'calendar' },
] as const

const eventDateFormat = new Intl.DateTimeFormat('vi-VN', { day: 'numeric', month: 'long', year: 'numeric' })

function MemoryEventLink({ event }: { event: Event }) {
  const respondedAtUtc = event.viewerRespondedAtUtc
  return (
    <Link to={`/events/${event.id}`} className="flex h-full items-center gap-3 rounded-xl p-3 hover:bg-surface-2 focus-visible:outline-2 focus-visible:outline-primary">
      <span className="relative grid size-12 shrink-0 place-items-center overflow-hidden rounded-lg bg-surface-2 text-text-muted [&_svg]:size-5">
        <EventIcon name="calendar" />
        {event.coverUrl && (
          <img
            src={resolveProfileImageUrl(event.coverUrl)}
            alt=""
            loading="lazy"
            className="absolute inset-0 size-full object-cover"
            onError={(error) => { error.currentTarget.hidden = true }}
          />
        )}
      </span>
      <span className="min-w-0">
        <span className="block wrap-anywhere font-semibold text-text">{event.name}</span>
        <span className="block text-xs text-text-muted">
          Diễn ra ngày <time dateTime={event.startsAtUtc}>{eventDateFormat.format(new Date(event.startsAtUtc))}</time>
        </span>
        {respondedAtUtc && (
          <span className="block text-xs text-text-muted">
            Đăng ký tham gia ngày <time dateTime={respondedAtUtc}>{eventDateFormat.format(new Date(respondedAtUtc))}</time>
          </span>
        )}
      </span>
    </Link>
  )
}

function MemoryLoadError({ message, retry }: { message: string; retry: () => void }) {
  return (
    <div className="flex flex-wrap items-center gap-3 rounded-xl border border-border px-4 py-3 text-sm text-text-muted" role="alert">
      <p>{message}</p>
      <button className="event-button" type="button" onClick={retry}>Thử lại</button>
    </div>
  )
}

export default function MemoriesPage() {
  const { session } = useAuth()
  const cache = useQueryClient()
  const [params] = useSearchParams()
  const [query, setQuery] = useState('')
  const activeView = views.find(({ id }) => id === params.get('view')) ?? views[0]
  const view = activeView.id
  const isHome = view === 'home'
  const showPosts = view !== 'events'
  const showEvents = view !== 'posts'
  const userId = session?.user.id

  const posts = useQuery({
    queryKey: ['memories', userId, 'today'],
    queryFn: ({ signal }) => memoriesApi.getToday({ signal }),
    enabled: !!userId && showPosts,
  })
  const events = useInfiniteQuery({
    queryKey: ['events', userId, 'history', 'memories'],
    queryFn: ({ pageParam, signal }) => eventsApi.history(pageParam, { signal }),
    enabled: !!userId && showEvents,
    initialPageParam: 0,
    getNextPageParam: (page) => {
      const nextOffset = page.offset + page.items.length
      return page.items.length > 0 && nextOffset < page.total ? nextOffset : undefined
    },
  })

  if (!userId) return null

  const search = normalizeSearchText(query.trim())
  const years = posts.data?.years ?? []
  const visibleYears = search ? years
    .map((year) => ({ ...year, items: year.items.filter((post) => normalizeSearchText(post.content).includes(search)) }))
    .filter((year) => year.items.length > 0) : years
  const [month, day] = posts.data?.date.split('-') ?? []
  const eventHistory = events.data?.pages.flatMap((page) => page.items) ?? []
  const matchingEvents = search ? eventHistory.filter((event) => normalizeSearchText(event.name).includes(search)) : eventHistory
  const visibleEvents = isHome ? matchingEvents.slice(0, 2) : matchingEvents
  const eventError = events.error instanceof ApiError ? events.error.message : 'Không thể tải lịch sử sự kiện.'
  const refreshPosts = () => { void cache.invalidateQueries({ queryKey: ['memories', userId, 'today'] }) }

  return (
    <div className="events-layout">
      <aside className="events-sidebar">
        <h1>Kỷ niệm</h1>
        <label className="events-search">
          <EventIcon name="search" />
          <span className="sr-only">Tìm kiếm kỷ niệm</span>
          <input type="search" placeholder="Tìm kiếm kỷ niệm" value={query} onChange={(change) => setQuery(change.target.value)} />
        </label>
        <nav aria-label="Kỷ niệm">
          {views.map(({ id, path, label, icon }) => (
            <Link key={id} to={path} className={`events-nav-item ${view === id ? 'is-active' : ''}`} aria-current={view === id ? 'page' : undefined}>
              <span className="events-nav-icon"><EventIcon name={icon} /></span>
              <span>{label}</span>
            </Link>
          ))}
        </nav>
      </aside>

      <section className="events-content" aria-labelledby="memories-heading">
        <div className="events-panel">
          <header className="events-heading">
            <h2 id="memories-heading">{activeView.title}</h2>
            {search ? <button className="event-button" type="button" onClick={() => setQuery('')}>Xóa tìm kiếm</button>
              : showPosts && month && day && <span>{Number(day)} tháng {Number(month)}</span>}
          </header>

          <div className="mt-5 grid gap-6" aria-live="polite">
            {showPosts && (
              <section className="grid min-w-0 gap-3" aria-busy={posts.isPending}>
                {isHome && <h3 className="text-base font-semibold">Bài đăng ngày này</h3>}
                {posts.isPending ? <p className="text-sm text-text-muted" role="status">Đang tải bài đăng…</p>
                  : posts.isError && !posts.data ? (
                    <MemoryLoadError
                      message={posts.error instanceof ApiError ? posts.error.message : 'Không thể tải kỷ niệm bài đăng.'}
                      retry={() => void posts.refetch()}
                    />
                  ) : visibleYears.length === 0 ? (
                    <p className="rounded-xl border border-border px-4 py-3 text-sm text-text-muted">
                      {search ? 'Không tìm thấy bài đăng phù hợp.' : 'Hôm nay chưa có bài đăng để ôn lại.'}
                    </p>
                  ) : visibleYears.map((year) => (
                    <div className="grid w-full max-w-2xl gap-3" key={year.year}>
                      <p className="text-sm font-semibold">{year.yearsAgo} năm trước <span className="ml-1 font-normal text-text-muted">{year.year}</span></p>
                      {year.items.map((post) => (
                        <LivePostCard key={post.id} post={post} currentUserId={userId} onPostUpdated={refreshPosts} onPostDeleted={refreshPosts} />
                      ))}
                    </div>
                  ))}
              </section>
            )}

            {showEvents && (
              <section className="grid min-w-0 gap-3" aria-busy={events.isPending}>
                {isHome && (
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <h3 className="text-base font-semibold">Sự kiện đã đăng ký tham gia</h3>
                    {eventHistory.length > 0 && <Link to={views[2].path} className="event-button">Xem tất cả</Link>}
                  </div>
                )}
                {search && events.hasNextPage && <p className="text-xs text-text-muted">Đang tìm trong các sự kiện đã tải.</p>}
                {events.isPending ? <p className="text-sm text-text-muted" role="status">Đang tải sự kiện…</p>
                  : events.isError && !events.data ? <MemoryLoadError message={eventError} retry={() => void events.refetch()} />
                    : visibleEvents.length === 0 ? (
                      <p className="rounded-xl border border-border px-4 py-3 text-sm text-text-muted">
                        {search ? 'Không tìm thấy sự kiện phù hợp.' : 'Chưa có sự kiện đã qua trong lịch sử tham gia của bạn.'}
                      </p>
                    ) : (
                      <ul className="events-grid">
                        {visibleEvents.map((event) => <li key={event.id} className="event-card"><MemoryEventLink event={event} /></li>)}
                      </ul>
                    )}
                {!isHome && events.data && (
                  <PaginationControls
                    hasMore={events.hasNextPage}
                    isLoading={events.isFetchingNextPage}
                    error={events.isFetchNextPageError ? eventError : null}
                    label="Xem thêm sự kiện"
                    onLoadMore={() => void events.fetchNextPage()}
                  />
                )}
              </section>
            )}
          </div>
        </div>
      </section>
    </div>
  )
}
