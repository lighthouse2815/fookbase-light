import { useEffect } from 'react'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { notificationsApi } from '../../api/notifications'
import { useAuth } from '../../auth/useAuth'
import { useRealtime } from '../../realtime/useRealtime'
import NotificationAvatar from '../../shared/components/NotificationAvatar'
import PaginationControls from '../../shared/components/PaginationControls'
import { formatPostTimestamp } from '../../shared/formatPostTimestamp'
import { getNotificationPresentation } from '../../shared/notificationPresentation'
import { showToast } from '../../shared/toastState'
import EventIcon from './EventIcon'

export default function EventNotifications() {
  const { session } = useAuth()
  const { latestNotification, reloadNotifications } = useRealtime()
  const cache = useQueryClient()
  const userId = session?.user.id
  const notifications = useInfiniteQuery({
    queryKey: ['events', userId, 'notifications'],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => notificationsApi.getPage(pageParam, 20, 'Event', { signal }),
    getNextPageParam: (page) => page.nextCursor ?? undefined,
  })
  useEffect(() => {
    if (latestNotification?.entityType === 'Event') void cache.invalidateQueries({ queryKey: ['events', userId, 'notifications'] })
  }, [latestNotification, cache, userId])

  const read = useMutation({
    mutationFn: notificationsApi.markRead,
    onSuccess: () => {
      reloadNotifications()
      void cache.invalidateQueries({ queryKey: ['events', userId, 'notifications'] })
    },
    onError: (error) => showToast(error.message),
  })
  const items = notifications.data?.pages.flatMap((page) => page.items) ?? []

  if (notifications.isPending) return <div className="events-empty" role="status"><p>Đang tải thông báo…</p></div>
  if (notifications.isError && !notifications.data) return <div className="events-empty" role="alert"><p>{notifications.error.message}</p><button type="button" className="event-button" onClick={() => void notifications.refetch()}>Thử lại</button></div>
  if (!items.length) return <div className="events-empty"><span className="events-empty-icon"><EventIcon name="bell" /></span><h3>Chưa có thông báo sự kiện</h3></div>

  return <div className="max-w-2xl">
    <ul className="space-y-2">{items.map((notification) => {
      const presentation = getNotificationPresentation(notification)
      const time = formatPostTimestamp(notification.createdAtUtc)
      const destination = notification.type === 'EventInvite' ? '/events?view=invitations' : presentation.destination
      return <li key={notification.id}>
        <Link to={destination} onClick={() => { if (!notification.isRead) read.mutate(notification.id) }} className={`flex items-center gap-3 rounded-xl border border-border px-4 py-3 text-text no-underline hover:bg-surface-2 ${notification.isRead ? '' : 'bg-primary/10'}`}>
          <NotificationAvatar notification={notification} compact />
          <div className="min-w-0 flex-1">
            <p className="text-sm">{presentation.actor ? <><strong>{presentation.actor}</strong> {presentation.message}</> : presentation.text}</p>
            <time dateTime={notification.createdAtUtc} title={time.absolute} className="mt-1 block text-xs text-text-muted">{time.compact}</time>
          </div>
          {!notification.isRead && <span className="size-2.5 shrink-0 rounded-full bg-primary"><span className="sr-only">Chưa đọc</span></span>}
        </Link>
      </li>
    })}</ul>
    <div className="mt-4"><PaginationControls hasMore={!!notifications.hasNextPage} isLoading={notifications.isFetchingNextPage} error={notifications.isFetchNextPageError ? 'Không thể tải thêm thông báo.' : null} label="Xem thêm thông báo" onLoadMore={() => void notifications.fetchNextPage()} /></div>
  </div>
}
