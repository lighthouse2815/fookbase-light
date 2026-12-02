import { apiRequest } from '../../api/client'

export interface AnnouncementContent {
  title: string
  body: string
}

export interface SystemAnnouncement extends AnnouncementContent {
  id: string
  senderUserId: string
  senderUsername: string | null
  recipientCount: number
  createdAtUtc: string
}

const path = '/api/admin/announcements'

export const announcementsApi = {
  list: (cursor: string | undefined, signal: AbortSignal) =>
    apiRequest<{ items: SystemAnnouncement[]; nextCursor: string | null }>(
      cursor ? `${path}?${new URLSearchParams({ cursor })}` : path, { signal },
    ),
  publish: (id: string, content: AnnouncementContent) =>
    apiRequest<SystemAnnouncement>(`${path}/${id}`, { method: 'PUT', body: JSON.stringify(content) }),
}
