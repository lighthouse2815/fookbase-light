import { apiRequest } from './client'
import type { PagedResponse } from './friends'
import type { Post } from './posts'

export interface EventHost { type: 'user' | 'group' | 'page'; id: string; name: string; username?: string | null; avatarUrl?: string | null }
export interface Event { id: string; name: string; description: string | null; displayHost: EventHost; privacy: 'public' | 'private'; locationType: 'physical' | 'online'; locationName: string | null; address: string | null; onlineUrl: string | null; startsAtUtc: string; endsAtUtc: string | null; status: 'draft' | 'published' | 'cancelled'; coverUrl: string | null; goingCount: number; interestedCount: number; viewerRsvpStatus: 'going' | 'interested' | null; canManage: boolean; canPost: boolean; createdAtUtc: string; updatedAtUtc: string | null }
export type EventInvitationSummary = Pick<Event, 'id' | 'name' | 'startsAtUtc' | 'coverUrl' | 'privacy' | 'goingCount' | 'interestedCount'> & {
  hostName: string
}
export interface EventInvitation {
  id: string
  eventId: string
  inviterUserId: string
  inviteeUserId: string
  status: string
  createdAtUtc: string
  respondedAtUtc: string | null
  event: EventInvitationSummary | null
  inviterDisplayName: string | null
  inviterAvatarUrl: string | null
}
export interface EventParticipant { userId: string; displayName: string; avatarUrl: string; status: string; respondedAtUtc: string }
export interface EventDetails { hostType: 'user' | 'group' | 'page'; hostId?: string; name: string; description?: string; privacy: 'public' | 'private'; locationType: 'physical' | 'online'; locationName?: string; address?: string; onlineUrl?: string; startsAtUtc: string; endsAtUtc?: string; coverMediaId?: string; status?: 'draft' | 'published' }
const body = (value: unknown) => ({ body: JSON.stringify(value) })
const query = (offset = 0, limit = 20) => new URLSearchParams({ offset: String(offset), limit: String(limit) }).toString()
export const eventsApi = {
  create: (value: EventDetails) => apiRequest<Event>('/api/events', { method: 'POST', ...body(value) }),
  get: (id: string) => apiRequest<Event>(`/api/events/${id}`), update: (id: string, value: EventDetails) => apiRequest<Event>(`/api/events/${id}`, { method: 'PATCH', ...body(value) }),
  publish: (id: string) => apiRequest<Event>(`/api/events/${id}/publish`, { method: 'POST' }), cancel: (id: string) => apiRequest<Event>(`/api/events/${id}/cancel`, { method: 'POST' }), delete: (id: string) => apiRequest<void>(`/api/events/${id}`, { method: 'DELETE' }),
  rsvp: (id: string, status: 'going' | 'interested') => apiRequest<Event>(`/api/events/${id}/rsvp`, { method: 'POST', ...body({ status }) }), removeRsvp: (id: string) => apiRequest<void>(`/api/events/${id}/rsvp`, { method: 'DELETE' }),
  mine: (offset = 0) => apiRequest<PagedResponse<Event>>(`/api/events/mine?${query(offset)}`), upcoming: (offset = 0) => apiRequest<PagedResponse<Event>>(`/api/events/upcoming?${query(offset)}`), discover: (search = '', offset = 0) => apiRequest<PagedResponse<Event>>(`/api/events/discover?${query(offset)}${search.trim() ? `&query=${encodeURIComponent(search.trim())}` : ''}`),
  invitations: (offset = 0) => apiRequest<PagedResponse<EventInvitation>>(`/api/events/invitations/mine?${query(offset)}`), acceptInvite: (id: string) => apiRequest<EventInvitation>(`/api/events/invitations/${id}/accept`, { method: 'POST' }), declineInvite: (id: string) => apiRequest<EventInvitation>(`/api/events/invitations/${id}/decline`, { method: 'POST' }), invite: (eventId: string, userId: string) => apiRequest<EventInvitation>(`/api/events/${eventId}/invites`, { method: 'POST', ...body({ userId }) }),
  participants: (id: string, offset = 0) => apiRequest<PagedResponse<EventParticipant>>(`/api/events/${id}/participants?${query(offset)}`), posts: (id: string, offset = 0) => apiRequest<PagedResponse<Post>>(`/api/events/${id}/posts?${query(offset)}`), createPost: (id: string, content: string, mediaIds: string[] = []) => apiRequest<Post>(`/api/events/${id}/posts`, { method: 'POST', ...body({ content, mediaIds }) }),
}
