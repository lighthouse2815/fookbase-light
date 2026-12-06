import { useState } from 'react'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { eventsApi } from '../../api/events'
import { resolveProfileImageUrl } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import AppDialog from '../../shared/components/AppDialog'
import PaginationControls from '../../shared/components/PaginationControls'
import { showToast } from '../../shared/toastState'
import LivePostCard from '../feed/components/LivePostCard'
import EventAvatar from './EventAvatar'
import EventIcon from './EventIcon'
import EventInviteDialog from './EventInviteDialog'
import EventPostComposer from './EventPostComposer'
import './events.css'
import './eventDetail.css'

const dateFormat = new Intl.DateTimeFormat('vi-VN', { dateStyle: 'full', timeStyle: 'short' })
const statusLabels = { draft: 'Bản nháp', published: 'Đã công bố', cancelled: 'Đã hủy' }
const confirmations = {
  publish: { title: 'Công bố sự kiện?', message: 'Sự kiện sẽ hiển thị với người có quyền xem theo cài đặt riêng tư bạn đã chọn.', button: 'Công bố sự kiện', success: 'Đã công bố sự kiện.' },
  cancel: { title: 'Hủy sự kiện?', message: 'Người đã phản hồi sẽ được thông báo. Sự kiện đã hủy sẽ không nhận thêm đăng ký tham gia.', button: 'Hủy sự kiện', success: 'Đã hủy sự kiện.' },
  delete: { title: 'Xóa sự kiện?', message: 'Sự kiện sẽ bị xóa khỏi danh sách. Bạn không thể khôi phục bằng giao diện sau khi xóa.', button: 'Xóa sự kiện', success: 'Đã xóa sự kiện.' },
}

export default function EventDetailPage() {
  const { eventId = '' } = useParams()
  const { session } = useAuth()
  const cache = useQueryClient()
  const navigate = useNavigate()
  const [params, setParams] = useSearchParams()
  const [confirmation, setConfirmation] = useState<keyof typeof confirmations | null>(null)
  const [failedCover, setFailedCover] = useState<string | null>(null)
  const detailKey = ['events', session?.user.id, 'detail', eventId]
  const detail = useQuery({ queryKey: detailKey, queryFn: ({ signal }) => eventsApi.get(eventId, { signal }) })
  const event = detail.data
  const people = useInfiniteQuery({
    queryKey: ['events', session?.user.id, 'participants', eventId], enabled: !!event, initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => eventsApi.participants(eventId, pageParam, { signal }),
    getNextPageParam: (page) => page.items.length > 0 && page.offset + page.items.length < page.total ? page.offset + page.items.length : undefined,
  })
  const posts = useInfiniteQuery({
    queryKey: ['events', session?.user.id, 'posts', eventId], enabled: !!event, initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => eventsApi.posts(eventId, pageParam, { signal }),
    getNextPageParam: (page) => page.items.length > 0 && page.offset + page.items.length < page.total ? page.offset + page.items.length : undefined,
  })
  const rsvp = useMutation({
    mutationFn: async (status: 'going' | 'interested' | null) => { if (status) await eventsApi.rsvp(eventId, status); else await eventsApi.removeRsvp(eventId) },
    onSuccess: async () => { showToast('Đã cập nhật phản hồi của bạn.', 'success'); await cache.invalidateQueries({ queryKey: ['events', session?.user.id] }) },
    onError: (reason) => showToast(reason instanceof Error ? reason.message : 'Không thể cập nhật phản hồi.'),
  })
  const management = useMutation({
    mutationFn: async (kind: keyof typeof confirmations) => {
      if (kind === 'delete') { await eventsApi.delete(eventId); return }
      return kind === 'publish' ? await eventsApi.publish(eventId) : await eventsApi.cancel(eventId)
    },
    onSuccess: (updated, kind) => {
      showToast(confirmations[kind].success, 'success')
      setConfirmation(null)
      if (kind === 'delete') {
        navigate('/events?view=mine', { replace: true })
        cache.removeQueries({ queryKey: ['events', session?.user.id, 'detail', eventId], exact: true })
        void cache.invalidateQueries({ queryKey: ['events', session?.user.id], refetchType: 'inactive' })
      } else if (updated) {
        cache.setQueryData(detailKey, updated)
        void cache.invalidateQueries({ queryKey: ['events', session?.user.id] })
      }
    },
  })
  const ask = (kind: keyof typeof confirmations) => { management.reset(); setConfirmation(kind) }
  const participants = people.data?.pages.flatMap((page) => page.items) ?? []
  const discussion = posts.data?.pages.flatMap((page) => page.items) ?? []
  const onlineUrl = event?.onlineUrl && /^https?:\/\//i.test(event.onlineUrl) ? event.onlineUrl : null
  const refreshPosts = () => { void cache.invalidateQueries({ queryKey: ['events', session?.user.id, 'posts', eventId] }) }

  if (detail.isPending) return <div className="event-detail-page" role="status">Đang tải sự kiện…</div>
  if (!event) return <div className="event-detail-page"><div className="event-detail-panel"><p role="alert" className="text-danger">{detail.error instanceof Error ? detail.error.message : 'Không thể tải sự kiện.'}</p><div className="mt-4 flex gap-3"><Link to="/events" className="event-button">Quay lại sự kiện</Link><button type="button" className="event-button event-button-primary" onClick={() => void detail.refetch()}>Thử lại</button></div></div></div>

  return <div className="event-detail-page">
    <Link to="/events" className="event-detail-back"><EventIcon name="back" />Sự kiện</Link>
    <header className="event-detail-header">
      <div className="event-detail-cover">{event.coverUrl && failedCover !== event.coverUrl ? <img src={resolveProfileImageUrl(event.coverUrl)} alt="" onError={() => setFailedCover(event.coverUrl)} /> : <EventIcon name="calendar" />}</div>
      <div className="event-detail-intro">
        <div className="event-detail-badges"><span>{statusLabels[event.status]}</span><span><EventIcon name={event.privacy === 'public' ? 'globe' : 'lock'} />{event.privacy === 'public' ? 'Công khai' : 'Riêng tư'}</span></div>
        <p className="event-detail-date">{dateFormat.format(new Date(event.startsAtUtc))}</p>
        <h1>{event.name}</h1>
        <div className="event-detail-host"><EventAvatar name={event.displayHost.name} avatarUrl={event.displayHost.avatarUrl} /><span>Được tổ chức bởi <strong>{event.displayHost.name}</strong></span></div>
        <div className="event-detail-toolbar">
          {event.status === 'published' && <div className="event-detail-rsvp"><button type="button" className={`event-button ${event.viewerRsvpStatus === 'going' ? 'event-button-selected' : 'event-button-primary'}`} disabled={rsvp.isPending || management.isPending} aria-pressed={event.viewerRsvpStatus === 'going'} onClick={() => rsvp.mutate(event.viewerRsvpStatus === 'going' ? null : 'going')}><EventIcon name="check" />{event.viewerRsvpStatus === 'going' ? 'Đã đăng ký tham gia' : 'Sẽ tham gia'}</button><button type="button" className={`event-button ${event.viewerRsvpStatus === 'interested' ? 'event-button-selected' : ''}`} disabled={rsvp.isPending || management.isPending} aria-pressed={event.viewerRsvpStatus === 'interested'} onClick={() => rsvp.mutate(event.viewerRsvpStatus === 'interested' ? null : 'interested')}><EventIcon name="star" />{event.viewerRsvpStatus === 'interested' ? 'Đã quan tâm' : 'Quan tâm'}</button>{event.viewerRsvpStatus && <button type="button" className="event-button" disabled={rsvp.isPending || management.isPending} onClick={() => rsvp.mutate(null)}>Xóa phản hồi</button>}</div>}
          {event.canManage && <div className="event-detail-manage"><Link to={`/events/${event.id}/edit`} className="event-button">Chỉnh sửa</Link>{event.status === 'published' && <button type="button" className="event-button" disabled={management.isPending} onClick={() => setParams({ invite: '1' })}><EventIcon name="mail" />Mời tham gia</button>}{event.status === 'draft' && <button type="button" className="event-button event-button-primary" disabled={management.isPending} onClick={() => ask('publish')}>Công bố</button>}{event.status === 'published' && <button type="button" className="event-button event-detail-danger" disabled={management.isPending || rsvp.isPending} onClick={() => ask('cancel')}>Hủy sự kiện</button>}<button type="button" className="event-button event-detail-danger" disabled={management.isPending || rsvp.isPending} onClick={() => ask('delete')}>Xóa</button></div>}
        </div>
      </div>
    </header>

    <div className="event-detail-columns">
      <div className="event-detail-main">
        <section className="event-detail-panel"><h2>Giới thiệu sự kiện</h2><dl className="event-detail-facts"><div><dt><EventIcon name="calendar" />Thời gian</dt><dd>{dateFormat.format(new Date(event.startsAtUtc))}{event.endsAtUtc && <span>Kết thúc: {dateFormat.format(new Date(event.endsAtUtc))}</span>}</dd></div><div><dt><EventIcon name={event.locationType === 'online' ? 'globe' : 'pin'} />{event.locationType === 'online' ? 'Trực tuyến' : 'Địa điểm'}</dt><dd>{event.locationType === 'online' ? onlineUrl ? <a href={onlineUrl} target="_blank" rel="noreferrer">Tham gia sự kiện trực tuyến ↗</a> : 'Liên kết chưa được cập nhật' : <>{event.locationName || 'Địa điểm sẽ được cập nhật'}{event.address && <span>{event.address}</span>}</>}</dd></div></dl>{event.description ? <p className="event-detail-description">{event.description}</p> : <p className="text-sm text-text-muted">Người tổ chức chưa thêm mô tả.</p>}</section>
        <section className="event-detail-panel"><div className="event-detail-section-heading"><h2>Thảo luận</h2><span>{posts.data?.pages[0]?.total ?? 0} bài viết</span></div>{event.canPost && <EventPostComposer key={eventId} eventId={eventId} />}
          {posts.isPending ? <p className="mt-4 text-sm text-text-muted" role="status">Đang tải bài thảo luận…</p> : posts.isError && !posts.data ? <div role="alert" className="mt-4 text-sm text-danger"><p>{posts.error instanceof Error ? posts.error.message : 'Không thể tải thảo luận.'}</p><button type="button" className="event-button mt-3" onClick={() => void posts.refetch()}>Thử lại</button></div> : !discussion.length && <p className="py-6 text-center text-sm text-text-muted">Chưa có bài thảo luận. Hãy bắt đầu cuộc trò chuyện.</p>}
          <div className="mt-5 grid gap-4">{discussion.map((post) => <LivePostCard key={post.id} post={post} currentUserId={session!.user.id} onPostUpdated={refreshPosts} onPostDeleted={refreshPosts} />)}</div>
          <div className="mt-4"><PaginationControls hasMore={!!posts.hasNextPage} isLoading={posts.isFetchingNextPage} error={posts.isFetchNextPageError ? 'Không thể tải thêm bài thảo luận.' : null} label="Xem thêm bài thảo luận" onLoadMore={() => void posts.fetchNextPage()} /></div>
        </section>
      </div>
      <aside className="event-detail-panel event-detail-people"><h2>Người tham gia</h2><div className="event-detail-counts"><span><strong>{event.goingCount.toLocaleString('vi-VN')}</strong>Sẽ tham gia</span><span><strong>{event.interestedCount.toLocaleString('vi-VN')}</strong>Quan tâm</span></div>
        {people.isPending ? <p className="text-sm text-text-muted" role="status">Đang tải người tham gia…</p> : people.isError && !people.data ? <div role="alert" className="text-sm text-danger"><p>{people.error instanceof Error ? people.error.message : 'Không thể tải người tham gia.'}</p><button type="button" className="event-button mt-3" onClick={() => void people.refetch()}>Thử lại</button></div> : !participants.length && <p className="text-sm text-text-muted">Chưa có người phản hồi.</p>}
        <ul className="event-detail-participants">{participants.map((person) => <li key={person.userId}><Link to={`/profile/${person.userId}`}><EventAvatar name={person.displayName} avatarUrl={person.avatarUrl} /><span><strong>{person.displayName}</strong><small>{person.status === 'going' ? 'Sẽ tham gia' : 'Quan tâm'}</small></span></Link></li>)}</ul>
        <PaginationControls hasMore={!!people.hasNextPage} isLoading={people.isFetchingNextPage} error={people.isFetchNextPageError ? 'Không thể tải thêm người tham gia.' : null} label="Xem thêm người tham gia" onLoadMore={() => void people.fetchNextPage()} />
      </aside>
    </div>

    {params.get('invite') === '1' && event.canManage && event.status === 'published' && <EventInviteDialog event={event} onClose={() => setParams((current) => { const next = new URLSearchParams(current); next.delete('invite'); return next }, { replace: true })} />}
    {confirmation && <AppDialog title={confirmations[confirmation].title} closeLabel="Đóng" closeDisabled={management.isPending} onClose={() => { if (!management.isPending) setConfirmation(null) }}>
      <p className="mt-4 font-semibold text-text">{event.name}</p><p className="mt-3 text-sm leading-6 text-text-muted">{confirmations[confirmation].message}</p>
      {management.isError && <p role="alert" className="mt-3 text-sm text-danger">{management.error instanceof Error ? management.error.message : 'Không thể thực hiện thao tác. Vui lòng thử lại.'}</p>}
      <div className="mt-6 flex justify-end gap-2"><button type="button" data-dialog-initial-focus className="event-button" disabled={management.isPending} onClick={() => setConfirmation(null)}>Quay lại</button><button type="button" className={`event-button ${confirmation === 'publish' ? 'event-button-primary' : 'bg-danger! text-white!'}`} disabled={management.isPending} onClick={() => management.mutate(confirmation)}>{management.isPending ? 'Đang xử lý…' : confirmations[confirmation].button}</button></div>
    </AppDialog>}
  </div>
}
