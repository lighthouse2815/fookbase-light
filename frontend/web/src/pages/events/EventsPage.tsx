import { useEffect, useState } from 'react'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'
import { eventsApi, type Event, type EventInvitation, type EventInvitationSummary, type EventListFilters } from '../../api/events'
import { ApiError } from '../../api/client'
import { useAuth } from '../../auth/useAuth'
import AppDialog from '../../shared/components/AppDialog'
import PaginationControls from '../../shared/components/PaginationControls'
import { showToast } from '../../shared/toastState'
import EventCard from './EventCard'
import EventIcon from './EventIcon'
import EventNotifications from './EventNotifications'
import './events.css'

const views = {
  discover: { label: 'Trang chủ', title: 'Khám phá sự kiện', icon: 'calendar', empty: 'Chưa có sự kiện phù hợp' },
  social: { label: 'Bạn bè & đang theo dõi', title: 'Sự kiện từ bạn bè & người bạn theo dõi', icon: 'group', empty: 'Chưa có sự kiện sắp tới từ bạn bè hoặc người bạn theo dõi' },
  upcoming: { label: 'Tất cả sắp tới', title: 'Sự kiện sắp tới của bạn', icon: 'calendar', empty: 'Chưa có sự kiện sắp tới' },
  going: { label: 'Sẽ tham gia', title: 'Sự kiện bạn sẽ tham gia', icon: 'check', empty: 'Bạn chưa đăng ký tham gia sự kiện nào' },
  invitations: { label: 'Lời mời', title: 'Lời mời dành cho bạn', icon: 'mail', empty: 'Bạn chưa có lời mời nào' },
  interested: { label: 'Quan tâm', title: 'Sự kiện bạn quan tâm', icon: 'star', empty: 'Bạn chưa quan tâm sự kiện nào' },
  mine: { label: 'Tổ chức', title: 'Sự kiện do bạn tổ chức', icon: 'host', empty: 'Bạn chưa tổ chức sự kiện nào' },
  history: { label: 'Sự kiện đã qua', title: 'Sự kiện bạn đã đăng ký tham gia', icon: 'calendar', empty: 'Chưa có sự kiện đã qua' },
  notifications: { label: 'Thông báo', title: 'Thông báo sự kiện', icon: 'bell', empty: 'Chưa có thông báo sự kiện' },
} as const
type EventView = keyof typeof views
type EventAction = { type: 'rsvp'; eventId: string; status: 'going' | 'interested' | null } | { type: 'invitation'; eventId: string; invitationId: string; accept: boolean }
type DateFilter = 'all' | 'today' | 'week' | 'month'

function eventDateRange(filter: DateFilter, now: number, history: boolean) {
  if (filter === 'all') return {}
  const start = new Date(now)
  start.setHours(0, 0, 0, 0)
  if (filter === 'month') start.setDate(1)
  const end = new Date(start)
  if (filter === 'month') end.setMonth(end.getMonth() + 1, 1)
  else if (filter === 'week' && history) {
    start.setDate(start.getDate() - 6)
    end.setDate(end.getDate() + 1)
  } else end.setDate(end.getDate() + (filter === 'today' ? 1 : 7))
  return { startsFromUtc: start.toISOString(), startsBeforeUtc: end.toISOString() }
}

export default function EventsPage() {
  const { session } = useAuth()
  const cache = useQueryClient()
  const [params, setParams] = useSearchParams()
  const selectedView = params.get('view') ?? 'discover'
  const view: EventView = Object.hasOwn(views, selectedView) ? selectedView as EventView : 'discover'
  const [query, setQuery] = useState('')
  const [search, setSearch] = useState('')
  const [expanded, setExpanded] = useState(true)
  const [date, setDate] = useState<DateFilter>('all')
  const [locationType, setLocationType] = useState<Event['locationType'] | 'all'>('all')
  const [sort, setSort] = useState<'date' | 'popular'>('date')
  const [sharedEvent, setSharedEvent] = useState<Event | EventInvitationSummary | null>(null)
  const [sharing, setSharing] = useState(false)
  const [now] = useState(() => Date.now())
  const source = view === 'going' || view === 'interested' ? 'upcoming' : view
  const dateRange = eventDateRange(date, now, view === 'history')
  const filters: EventListFilters = {
    ...dateRange,
    locationType: locationType === 'all' ? undefined : locationType,
    rsvp: view === 'going' || view === 'interested' ? view : undefined,
    sort,
  }

  useEffect(() => {
    const timer = window.setTimeout(() => setSearch(query.trim()), 300)
    return () => window.clearTimeout(timer)
  }, [query])

  const events = useInfiniteQuery({
    queryKey: ['events', session?.user.id, source, { ...filters, query: source === 'discover' ? search : undefined }],
    enabled: view !== 'invitations' && view !== 'notifications',
    initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => {
      const init = { signal }
      switch (source) {
        case 'discover': return eventsApi.discover(search, pageParam, init, filters)
        case 'social': return eventsApi.friendsAndFollowing(pageParam, init, filters)
        case 'mine': return eventsApi.mine(pageParam, init, filters)
        case 'history': return eventsApi.history(pageParam, init, filters)
        default: return eventsApi.upcoming(pageParam, init, filters)
      }
    },
    getNextPageParam: (page) => page.items.length > 0 && page.offset + page.items.length < page.total ? page.offset + page.items.length : undefined,
  })
  const invitations = useInfiniteQuery({
    queryKey: ['events', session?.user.id, 'invitations'],
    enabled: view === 'invitations',
    initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => eventsApi.invitations(pageParam, { signal }),
    getNextPageParam: (page) => page.items.length > 0 && page.offset + page.items.length < page.total ? page.offset + page.items.length : undefined,
  })
  const action = useMutation({
    mutationFn: async (work: EventAction) => {
      if (work.type === 'invitation') {
        if (work.accept) await eventsApi.acceptInvite(work.invitationId)
        else await eventsApi.declineInvite(work.invitationId)
      } else if (work.status) await eventsApi.rsvp(work.eventId, work.status)
      else await eventsApi.removeRsvp(work.eventId)
    },
    onSuccess: async (_, work) => {
      showToast(work.type === 'invitation' ? work.accept ? 'Đã chấp nhận lời mời.' : 'Đã từ chối lời mời.' : 'Đã cập nhật phản hồi của bạn.', 'success')
      await cache.invalidateQueries({ queryKey: ['events', session?.user.id] })
    },
    onError: (reason) => showToast(reason instanceof ApiError ? reason.message : 'Không thể cập nhật sự kiện. Vui lòng thử lại.'),
  })

  const matchesSearch = (event: Event | EventInvitationSummary) => {
    if (!search || source === 'discover') return true
    const fields = 'displayHost' in event
      ? [event.name, event.description, event.locationName, event.address, event.displayHost.name]
      : [event.name, event.hostName]
    return fields.some((value) => value?.toLocaleLowerCase('vi-VN').includes(search.toLocaleLowerCase('vi-VN')))
  }
  const visibleEvents = (events.data?.pages.flatMap((page) => page.items) ?? []).filter(matchesSearch)
  const visibleInvitations = (invitations.data?.pages.flatMap((page) => page.items) ?? [])
    .filter(({ event }) => event ? matchesSearch(event) : !search)
  const listing = view === 'invitations' ? invitations : events
  const visibleCount = view === 'invitations' ? visibleInvitations.length : visibleEvents.length
  const isPending = listing.isPending
  const error = listing.error instanceof ApiError ? listing.error.message : 'Không thể tải sự kiện. Vui lòng thử lại.'
  const shareUrl = sharedEvent ? new URL(`/events/${sharedEvent.id}`, window.location.origin).href : ''
  const rsvp = (event: Event, status: 'going' | 'interested' | null) => action.mutate({ type: 'rsvp', eventId: event.id, status })
  const respond = (invitation: EventInvitation, accept: boolean) => action.mutate({ type: 'invitation', eventId: invitation.eventId, invitationId: invitation.id, accept })
  const changeView = (next: EventView) => {
    setParams(next === 'discover' ? {} : { view: next })
    setQuery('')
    setSearch('')
    setDate('all')
    setLocationType('all')
    setSort('date')
  }
  const resetFilters = () => { setQuery(''); setSearch(''); setDate('all'); setLocationType('all'); setSort('date') }
  const copyLink = async () => {
    try {
      await navigator.clipboard.writeText(shareUrl)
      showToast('Đã sao chép liên kết sự kiện.', 'success')
    } catch {
      showToast('Không thể sao chép tự động. Bạn có thể chọn và sao chép liên kết bên dưới.', 'info')
    }
  }

  return (
    <div className="events-page">
      <aside className="events-sidebar">
        <h1>Sự kiện</h1>
        {view !== 'notifications' && <label className="events-search"><EventIcon name="search" /><span className="sr-only">Tìm kiếm sự kiện</span><input type="search" placeholder="Tìm kiếm sự kiện" value={query} onChange={(change) => setQuery(change.target.value)} /></label>}
        <nav aria-label="Sự kiện">
          <button type="button" className={`events-nav-item ${view === 'discover' ? 'is-active' : ''}`} aria-current={view === 'discover' ? 'page' : undefined} onClick={() => changeView('discover')}><span className="events-nav-icon"><EventIcon name="calendar" /></span>Trang chủ</button>
          <button type="button" className={`events-nav-item ${view === 'social' ? 'is-active' : ''}`} aria-current={view === 'social' ? 'page' : undefined} onClick={() => changeView('social')}><span className="events-nav-icon"><EventIcon name="group" /></span>{views.social.label}</button>
          <button type="button" className="events-nav-item" aria-expanded={expanded} aria-controls="events-your-views" onClick={() => setExpanded(!expanded)}><span className="events-nav-icon"><EventIcon name="user" /></span>Sự kiện của bạn<span className={`events-nav-chevron ${expanded ? 'is-expanded' : ''}`}><EventIcon name="chevron" /></span></button>
          <div id="events-your-views" className="events-subnav" hidden={!expanded}>
            {(['upcoming', 'going', 'invitations', 'interested', 'mine', 'history'] as const).map((key) => <button type="button" key={key} className={`events-nav-item ${view === key ? 'is-active' : ''}`} aria-current={view === key ? 'page' : undefined} onClick={() => changeView(key)}><span className="events-nav-icon"><EventIcon name={views[key].icon} /></span>{views[key].label}</button>)}
          </div>
          <button type="button" className={`events-nav-item ${view === 'notifications' ? 'is-active' : ''}`} aria-current={view === 'notifications' ? 'page' : undefined} onClick={() => changeView('notifications')}><span className="events-nav-icon"><EventIcon name="bell" /></span>Thông báo</button>
        </nav>
        <Link to="/events/create" className="event-button event-button-primary events-create"><EventIcon name="plus" />Tạo sự kiện mới</Link>
      </aside>

      <section className="events-content" aria-labelledby="events-title">
        <div className="events-panel">
          <header className="events-heading"><h2 id="events-title">{views[view].title}</h2>{view !== 'notifications' && !isPending && !listing.isError && <span>{search && source !== 'discover' ? `${visibleCount} kết quả${listing.hasNextPage ? ' đã tải' : ''}` : `${listing.data?.pages[0]?.total ?? visibleCount} ${view === 'invitations' ? 'lời mời' : 'sự kiện'}`}</span>}</header>
          {view === 'notifications' ? <div className="mt-5"><EventNotifications /></div> : <>
          {view !== 'invitations' && <div className="events-filters">
            <label className="events-filter-select"><EventIcon name="pin" /><span className="sr-only">Hình thức sự kiện</span><select value={locationType} onChange={(change) => setLocationType(change.target.value as typeof locationType)}><option value="all">Mọi hình thức</option><option value="physical">Trực tiếp</option><option value="online">Trực tuyến</option></select></label>
            <label className="events-filter-select"><EventIcon name="calendar" /><span className="sr-only">Ngày diễn ra</span><select value={date} onChange={(change) => setDate(change.target.value as DateFilter)}><option value="all">Ngày bất kỳ</option><option value="today">Hôm nay</option><option value="week">{view === 'history' ? '7 ngày gần đây' : '7 ngày tới'}</option><option value="month">Tháng này</option></select></label>
            <div className="events-sort" aria-label="Sắp xếp sự kiện"><button type="button" className={sort === 'date' ? 'is-active' : ''} aria-pressed={sort === 'date'} onClick={() => setSort('date')}>{view === 'history' ? 'Gần đây' : 'Theo ngày'}</button><button type="button" className={sort === 'popular' ? 'is-active' : ''} aria-pressed={sort === 'popular'} onClick={() => setSort('popular')}>Phổ biến</button></div>
            {(search || date !== 'all' || locationType !== 'all') && <button type="button" className="events-reset" onClick={resetFilters}>Xóa bộ lọc</button>}
          </div>}
          {search && source !== 'discover' && listing.hasNextPage && <p className="mb-3 text-xs text-text-muted">Tìm tên trong danh sách đã tải. Chọn “Xem thêm” để tìm tiếp.</p>}
          <div aria-live="polite" aria-busy={isPending} className={view === 'invitations' ? 'mt-5' : undefined}>
            {isPending ? <div className="events-empty"><span className="events-empty-icon"><EventIcon name="calendar" /></span><p>Đang tải sự kiện…</p></div>
              : listing.isError && !listing.data ? <div className="events-empty" role="alert"><p>{error}</p><button type="button" className="event-button" onClick={() => void listing.refetch()}>Thử lại</button></div>
                : visibleCount === 0 ? <div className="events-empty"><span className="events-empty-icon"><EventIcon name={views[view].icon} /></span><h3>{search || date !== 'all' || locationType !== 'all' ? 'Không tìm thấy sự kiện phù hợp' : views[view].empty}</h3><p>{listing.hasNextPage ? 'Hãy tải thêm sự kiện hoặc thay đổi bộ lọc.' : 'Khám phá sự kiện mới hoặc tạo một cuộc hẹn của riêng bạn.'}</p>{view !== 'discover' && <button type="button" className="event-button" onClick={() => changeView('discover')}>Khám phá sự kiện</button>}</div>
                  : <div className="events-grid">
                    {view === 'invitations' ? visibleInvitations.map((invitation) => invitation.event
                      ? <EventCard key={invitation.id} event={invitation.event} invitation={invitation} pending={action.isPending && action.variables?.eventId === invitation.eventId} onRsvp={rsvp} onRespond={respond} onShare={setSharedEvent} />
                      : <article key={invitation.id} className="events-unavailable"><EventIcon name="mail" /><h3>Sự kiện không còn khả dụng</h3><p>Bạn vẫn có thể từ chối lời mời này.</p><button type="button" className="event-button" disabled={action.isPending} onClick={() => respond(invitation, false)}>Từ chối lời mời</button></article>)
                      : visibleEvents.map((event) => <EventCard key={event.id} event={event} pending={action.isPending && action.variables?.eventId === event.id} onRsvp={rsvp} onRespond={respond} onShare={setSharedEvent} />)}
                  </div>}
          </div>
          {!isPending && <div className="events-pagination"><PaginationControls hasMore={!!listing.hasNextPage} isLoading={listing.isFetchingNextPage} error={listing.isFetchNextPageError ? error : null} label="Xem thêm sự kiện" onLoadMore={() => void listing.fetchNextPage()} /></div>}
          </>}
        </div>
      </section>

      {sharedEvent && <AppDialog title="Chia sẻ sự kiện" closeLabel="Đóng" closeDisabled={sharing} onClose={() => { if (!sharing) setSharedEvent(null) }}>
        <p className="mt-3 font-semibold text-text">{sharedEvent.name}</p>
        <label className="mt-4 grid gap-2 text-sm text-text-muted">Liên kết sự kiện<input readOnly value={shareUrl} onFocus={(focus) => focus.target.select()} className="min-w-0 rounded-lg border border-border bg-surface-2 p-3 text-sm text-text" /></label>
        <div className="mt-4 flex flex-wrap gap-2"><button type="button" className="event-button event-button-primary" onClick={() => void copyLink()}>Sao chép liên kết</button>
          {typeof navigator.share === 'function' && <button type="button" className="event-button" disabled={sharing} onClick={async () => {
            setSharing(true)
            try { await navigator.share({ title: sharedEvent.name, url: shareUrl }) }
            catch (reason) { if (!(reason instanceof DOMException && reason.name === 'AbortError')) showToast('Không thể chia sẻ. Hãy sao chép liên kết sự kiện.') }
            finally { setSharing(false) }
          }}>{sharing ? 'Đang chia sẻ…' : 'Chia sẻ qua…'}</button>}
        </div>
      </AppDialog>}
    </div>
  )
}
