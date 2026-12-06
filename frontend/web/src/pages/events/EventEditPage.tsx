import { useQuery } from '@tanstack/react-query'
import { Link, useParams } from 'react-router-dom'
import { eventsApi } from '../../api/events'
import { ApiError } from '../../api/client'
import { useAuth } from '../../auth/useAuth'
import EventForm from './EventForm'

export default function EventEditPage() {
  const { eventId = '' } = useParams()
  const { session } = useAuth()
  const detail = useQuery({ queryKey: ['events', session?.user.id, 'detail', eventId], queryFn: ({ signal }) => eventsApi.get(eventId, { signal }) })

  if (detail.isPending) return <div className="mx-auto max-w-3xl p-8 text-text-muted" role="status">Đang tải sự kiện…</div>
  if (detail.data?.canManage) return <EventForm key={detail.data.id} event={detail.data} />

  const message = detail.data
    ? 'Bạn không có quyền chỉnh sửa sự kiện này.'
    : detail.error instanceof ApiError ? detail.error.message : 'Không thể tải sự kiện.'
  return <div className="mx-auto max-w-3xl p-8">
    <p role="alert" className="text-danger">{message}</p>
    <Link to={`/events/${eventId}`} className="mt-4 inline-block text-primary">Quay lại sự kiện</Link>
    {detail.isError && <button type="button" className="ml-4 text-primary" onClick={() => void detail.refetch()}>Thử lại</button>}
  </div>
}
