import { apiRequest } from './client'
import type { Post } from './posts'
import type { PagedResponse } from './friends'

export interface EventHost {
  type: 'user' | 'group' | 'page'
  id: string
  name: string
  username?: string | null
  avatarUrl?: string | null
}

export interface Event {
  id: string
  name: string
  description: string | null
  displayHost: EventHost
  privacy: 'public' | 'private'
  locationType: 'physical' | 'online'
  locationName: string | null
  address: string | null
  onlineUrl: string | null
  startsAtUtc: string
  endsAtUtc: string | null
  status: 'draft' | 'published' | 'cancelled'
  coverUrl: string | null
  goingCount: number
  interestedCount: number
  viewerRsvpStatus: 'going' | 'interested' | null
  canManage: boolean
  canPost: boolean
  createdAtUtc: string
  updatedAtUtc: string | null
}

type EventInvitationSummary = Pick<Event, 'id' | 'name' | 'startsAtUtc' | 'coverUrl' | 'privacy' | 'goingCount' | 'interestedCount'> & {
  hostName: string
}

export interface EventInvitation {
  id: string
  eventId: string
  status: string
  event: EventInvitationSummary | null
  inviterDisplayName: string | null
  inviterAvatarUrl: string | null
}

export interface EventParticipant {
  userId: string
  displayName: string
  avatarUrl: string
  status: string
  respondedAtUtc: string
}

export interface CreateEventDetails {
  hostType: 'user' | 'group' | 'page'
  hostId?: string | null
  name: string
  description?: string | null
  privacy: 'public' | 'private'
  locationType: 'physical' | 'online'
  locationName?: string | null
  address?: string | null
  onlineUrl?: string | null
  startsAtUtc: string
  endsAtUtc?: string | null
  coverMediaId?: string | null
  status?: 'draft' | 'published'
}

export interface UpdateEventDetails extends Omit<CreateEventDetails, 'hostType' | 'hostId' | 'status'> {
  removeCover?: boolean
}

export interface CreateEventPostDetails {
  content: string
  mediaIds?: string[]
}

function pageQuery(offset = 0, limit = 20) {
  return new URLSearchParams({ offset: String(offset), limit: String(limit) }).toString()
}

export const eventsApi = {
  create: (details: CreateEventDetails) =>
    apiRequest<Event>('/api/events', { method: 'POST', body: JSON.stringify(details) }),
  get: (eventId: string) => apiRequest<Event>(`/api/events/${eventId}`),
  update: (eventId: string, details: UpdateEventDetails) =>
    apiRequest<Event>(`/api/events/${eventId}`, { method: 'PATCH', body: JSON.stringify(details) }),
  delete: (eventId: string) => apiRequest<void>(`/api/events/${eventId}`, { method: 'DELETE' }),
  publish: (eventId: string) =>
    apiRequest<Event>(`/api/events/${eventId}/publish`, { method: 'POST' }),
  cancel: (eventId: string) =>
    apiRequest<Event>(`/api/events/${eventId}/cancel`, { method: 'POST' }),
  discover: (search = '', offset = 0, init?: RequestInit) => {
    const query = new URLSearchParams(pageQuery(offset))
    if (search.trim()) query.set('query', search.trim())
    return apiRequest<PagedResponse<Event>>('/api/events/discover?' + query.toString(), init)
  },
  mine: (offset = 0, init?: RequestInit) =>
    apiRequest<PagedResponse<Event>>('/api/events/mine?' + pageQuery(offset), init),
  upcoming: (offset = 0, init?: RequestInit) =>
    apiRequest<PagedResponse<Event>>('/api/events/upcoming?' + pageQuery(offset), init),
  invitations: (offset = 0, init?: RequestInit) =>
    apiRequest<PagedResponse<EventInvitation>>('/api/events/invitations/mine?' + pageQuery(offset), init),
  rsvp: (eventId: string, status: 'going' | 'interested') =>
    apiRequest<Event>(`/api/events/${eventId}/rsvp`, { method: 'POST', body: JSON.stringify({ status }) }),
  removeRsvp: (eventId: string) => apiRequest<void>(`/api/events/${eventId}/rsvp`, { method: 'DELETE' }),
  participants: (eventId: string, offset = 0, limit = 20) =>
    apiRequest<PagedResponse<EventParticipant>>(`/api/events/${eventId}/participants?${pageQuery(offset, limit)}`),
  invite: (eventId: string, userId: string) =>
    apiRequest<EventInvitation>(`/api/events/${eventId}/invites`, {
      method: 'POST',
      body: JSON.stringify({ userId }),
    }),
  posts: (eventId: string, offset = 0, limit = 20) =>
    apiRequest<PagedResponse<Post>>(`/api/events/${eventId}/posts?${pageQuery(offset, limit)}`),
  createPost: (eventId: string, details: CreateEventPostDetails) =>
    apiRequest<Post>(`/api/events/${eventId}/posts`, { method: 'POST', body: JSON.stringify(details) }),
  acceptInvitation: (invitationId: string) =>
    apiRequest<EventInvitation>(`/api/events/invitations/${invitationId}/accept`, { method: 'POST' }),
  declineInvitation: (invitationId: string) =>
    apiRequest<EventInvitation>(`/api/events/invitations/${invitationId}/decline`, { method: 'POST' }),
}
