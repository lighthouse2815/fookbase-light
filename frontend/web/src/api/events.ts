import { apiRequest } from './client'
import type { PagedResponse } from './friends'
import type { Post } from './posts'

export interface EventHost { type: 'user' | 'group' | 'page'; id: string; name: string; username?: string | null; avatarUrl?: string | null }
export interface Event { id: string; name: string; description: string | null; displayHost: EventHost; privacy: 'public' | 'private'; locationType: 'physical' | 'online'; locationName: string | null; address: string | null; onlineUrl: string | null; startsAtUtc: string; endsAtUtc: string | null; status: 'draft' | 'published' | 'cancelled'; coverUrl: string | null; goingCount: number; interestedCount: number; viewerRsvpStatus: 'going' | 'interested' | null; viewerRespondedAtUtc?: string | null; canManage: boolean; canPost: boolean; createdAtUtc: string; updatedAtUtc: string | null }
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
export interface UpdateEventDetails extends Omit<EventDetails, 'hostType' | 'hostId' | 'status'> { removeCover?: boolean }
export interface EventListFilters {
  startsFromUtc?: string
  startsBeforeUtc?: string
  locationType?: Event['locationType']
  rsvp?: NonNullable<Event['viewerRsvpStatus']>
  sort?: 'date' | 'popular'
}

const body = (value: unknown) => ({ body: JSON.stringify(value) })
function query(offset: number, filters: EventListFilters = {}, search?: string) {
  const params = new URLSearchParams({ offset: String(offset), limit: '20' })
  for (const [key, value] of Object.entries(filters)) {
    if (value) params.set(key, value)
  }
  if (search?.trim()) params.set('query', search.trim())
  return params.toString()
}

export const eventsApi = {
  create: (value: EventDetails) => apiRequest<Event>('/api/events', { method: 'POST', ...body(value) }),
  get: (id: string, init?: RequestInit) => apiRequest<Event>(`/api/events/${id}`, init), update: (id: string, value: UpdateEventDetails) => apiRequest<Event>(`/api/events/${id}`, { method: 'PATCH', ...body(value) }),
  publish: (id: string) => apiRequest<Event>(`/api/events/${id}/publish`, { method: 'POST' }), cancel: (id: string) => apiRequest<Event>(`/api/events/${id}/cancel`, { method: 'POST' }), delete: (id: string) => apiRequest<void>(`/api/events/${id}`, { method: 'DELETE' }),
  rsvp: (id: string, status: 'going' | 'interested') => apiRequest<Event>(`/api/events/${id}/rsvp`, { method: 'POST', ...body({ status }) }), removeRsvp: (id: string) => apiRequest<void>(`/api/events/${id}/rsvp`, { method: 'DELETE' }),
  mine: (offset = 0, init?: RequestInit, filters?: EventListFilters) => apiRequest<PagedResponse<Event>>(`/api/events/mine?${query(offset, filters)}`, init),
  upcoming: (offset = 0, init?: RequestInit, filters?: EventListFilters) => apiRequest<PagedResponse<Event>>(`/api/events/upcoming?${query(offset, filters)}`, init),
  discover: (search = '', offset = 0, init?: RequestInit, filters?: EventListFilters) => apiRequest<PagedResponse<Event>>(`/api/events/discover?${query(offset, filters, search)}`, init),
  friendsAndFollowing: (offset = 0, init?: RequestInit, filters?: EventListFilters) => apiRequest<PagedResponse<Event>>(`/api/events/friends-and-following?${query(offset, filters)}`, init),
  history: (offset = 0, init?: RequestInit, filters?: EventListFilters) => apiRequest<PagedResponse<Event>>(`/api/events/history?${query(offset, filters)}`, init),
  invitations: (offset = 0, init?: RequestInit) => apiRequest<PagedResponse<EventInvitation>>(`/api/events/invitations/mine?${query(offset)}`, init), acceptInvite: (id: string) => apiRequest<EventInvitation>(`/api/events/invitations/${id}/accept`, { method: 'POST' }), declineInvite: (id: string) => apiRequest<EventInvitation>(`/api/events/invitations/${id}/decline`, { method: 'POST' }), invite: (eventId: string, userId: string) => apiRequest<EventInvitation>(`/api/events/${eventId}/invites`, { method: 'POST', ...body({ userId }) }),
  participants: (id: string, offset = 0, init?: RequestInit) => apiRequest<PagedResponse<EventParticipant>>(`/api/events/${id}/participants?${query(offset)}`, init), posts: (id: string, offset = 0, init?: RequestInit) => apiRequest<PagedResponse<Post>>(`/api/events/${id}/posts?${query(offset)}`, init), createPost: (id: string, content: string, mediaIds: string[] = []) => apiRequest<Post>(`/api/events/${id}/posts`, { method: 'POST', ...body({ content, mediaIds }) }),
}
