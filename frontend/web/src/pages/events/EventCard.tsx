import { useState } from 'react'
import { Link } from 'react-router-dom'
import type { Event, EventInvitation, EventInvitationSummary } from '../../api/events'
import { resolveProfileImageUrl } from '../../api/users'
import EventAvatar from './EventAvatar'
import EventIcon from './EventIcon'

const dateFormat = new Intl.DateTimeFormat('vi-VN', { weekday: 'short', day: 'numeric', month: 'long', hour: '2-digit', minute: '2-digit' })
const countFormat = new Intl.NumberFormat('vi-VN', { notation: 'compact', maximumFractionDigits: 1 })

export default function EventCard({ event, invitation, pending, onRsvp, onRespond, onShare }: {
  event: Event | EventInvitationSummary
  invitation?: EventInvitation
  pending: boolean
  onRsvp: (event: Event, status: 'going' | 'interested' | null) => void
  onRespond: (invitation: EventInvitation, accept: boolean) => void
  onShare: (event: Event | EventInvitationSummary) => void
}) {
  const [failedCoverUrl, setFailedCoverUrl] = useState<string | null>(null)
  const detail = 'displayHost' in event ? event : null
  const hostName = 'hostName' in event ? event.hostName : event.displayHost.name
  const response = detail?.viewerRsvpStatus
  const canRsvp = detail?.status === 'published'
  const location = detail ? detail.locationType === 'online' ? 'Sự kiện trực tuyến' : detail.locationName || detail.address || 'Địa điểm sẽ được cập nhật' : hostName

  return (
    <article className="event-card">
      <div className="event-card-cover">
        <Link to={`/events/${event.id}`} aria-label={`Xem sự kiện ${event.name}`}>
          {event.coverUrl && event.coverUrl !== failedCoverUrl
            ? <img src={resolveProfileImageUrl(event.coverUrl)} alt="" loading="lazy" onError={() => setFailedCoverUrl(event.coverUrl)} />
            : <div className="event-cover-fallback"><EventIcon name="calendar" /><span>{new Date(event.startsAtUtc).toLocaleDateString('vi-VN', { day: 'numeric', month: 'long' })}</span></div>}
        </Link>
        <details className="event-card-menu">
          <summary aria-label={`Tùy chọn cho ${event.name}`}><EventIcon name="more" /></summary>
          <div className="event-menu-items" onClick={(click) => click.currentTarget.closest('details')?.removeAttribute('open')}>
            <Link to={`/events/${event.id}`}>Xem chi tiết</Link>
            {detail?.canManage && <Link to={`/events/${event.id}/edit`}>Chỉnh sửa sự kiện</Link>}
            {detail?.canManage && canRsvp && <Link to={`/events/${event.id}?invite=1`}><EventIcon name="mail" />Mời tham gia</Link>}
            {detail && <button type="button" disabled={pending || !canRsvp} onClick={() => onRsvp(detail, response === 'going' ? null : 'going')}><EventIcon name="check" />{response === 'going' ? 'Bỏ tham gia' : 'Sẽ tham gia'}</button>}
            {detail && response && <button type="button" disabled={pending || !canRsvp} onClick={() => onRsvp(detail, null)}>Xóa phản hồi</button>}
            <button type="button" onClick={() => onShare(event)}><EventIcon name="share" />Chia sẻ liên kết</button>
          </div>
        </details>
      </div>
      <div className="event-card-body">
        <Link to={`/events/${event.id}`} className="event-card-info">
          <time dateTime={event.startsAtUtc}>{dateFormat.format(new Date(event.startsAtUtc))}</time>
          <h3>{event.name}</h3>
          <p className="event-card-location" title={location}>{location}</p>
        </Link>
        <div className="event-card-host">
          {detail && <EventAvatar name={hostName} avatarUrl={detail.displayHost.avatarUrl} />}
          <span title={hostName}>{hostName}</span>
          {detail?.status === 'draft' && <span className="event-status">Bản nháp</span>}
          {detail?.status === 'cancelled' && <span className="event-status event-status-cancelled">Đã hủy</span>}
        </div>
        <p className="event-card-counts">{countFormat.format(event.interestedCount)} người quan tâm · {countFormat.format(event.goingCount)} người sẽ tham gia</p>
        {invitation && <p className="event-card-inviter">
          {invitation.inviterDisplayName && <EventAvatar name={invitation.inviterDisplayName} avatarUrl={invitation.inviterAvatarUrl} />}
          <span>{invitation.inviterDisplayName ? `${invitation.inviterDisplayName} đã mời bạn` : 'Bạn được mời tham gia'}</span>
        </p>}
        <div className="event-card-actions">
          {invitation ? <>
            <button type="button" className="event-button event-button-primary" disabled={pending} onClick={() => onRespond(invitation, true)}>{pending ? 'Đang xử lý…' : 'Chấp nhận'}</button>
            <button type="button" className="event-button" disabled={pending} onClick={() => onRespond(invitation, false)}>Từ chối</button>
          </> : detail && <button type="button" className={`event-button ${response ? 'event-button-selected' : ''}`} aria-pressed={!!response} disabled={pending || !canRsvp} onClick={() => onRsvp(detail, response ? null : 'interested')}>
            <EventIcon name={response === 'going' ? 'check' : 'star'} />{pending ? 'Đang lưu…' : response === 'going' ? 'Sẽ tham gia' : response === 'interested' ? 'Đã quan tâm' : 'Quan tâm'}
          </button>}
          <button type="button" className="event-button event-share-button" aria-label={`Chia sẻ ${event.name}`} onClick={() => onShare(event)}><EventIcon name="share" /></button>
        </div>
      </div>
    </article>
  )
}
