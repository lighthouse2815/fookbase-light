import { apiRequest } from './client'

export interface PagedResponse<T> {
  items: T[]
  offset: number
  limit: number
  total: number
}

export interface Friend {
  userId: string
  friendsSinceUtc: string
  profile: ProfileSummary | null
}

interface ProfileSummary {
  userId: string
  displayName: string
  avatarUrl: string
}

export interface FriendRequest {
  id: string
  senderUserId: string
  receiverUserId: string
  status: string
  createdAtUtc: string
  respondedAtUtc: string | null
  senderProfile: ProfileSummary | null
  receiverProfile: ProfileSummary | null
}

export interface BlockedUser {
  userId: string
  blockedAtUtc: string
  profile: ProfileSummary | null
}

export interface FriendSuggestion {
  profile: ProfileSummary
  mutualFriendCount: number
  isFollowing: boolean
}

const pageQuery = (offset = 0, limit = 100) => `?offset=${offset}&limit=${limit}`

export const friendsApi = {
  getFriends: (offset = 0, limit = 100) =>
    apiRequest<PagedResponse<Friend>>(`/api/friends${pageQuery(offset, limit)}`),
  getVisibleFriends: (userId: string, offset = 0, limit = 20, init?: RequestInit, search?: string) =>
    apiRequest<PagedResponse<Friend>>(`/api/users/${userId}/friends${pageQuery(offset, limit)}${search ? `&search=${encodeURIComponent(search)}` : ''}`, init),
  getVisibleFriendCount: async (userId: string) => {
    const { total } = await friendsApi.getVisibleFriends(userId, 0, 1, { cache: 'no-store' })
    return total
  },
  getIncomingRequests: (offset = 0, limit = 100) =>
    apiRequest<PagedResponse<FriendRequest>>(`/api/friends/requests/incoming${pageQuery(offset, limit)}`),
  getOutgoingRequests: (offset = 0, limit = 100) =>
    apiRequest<PagedResponse<FriendRequest>>(`/api/friends/requests/outgoing${pageQuery(offset, limit)}`),
  getMutualFriends: (userId: string, offset = 0, limit = 100, init?: RequestInit, search?: string) =>
    apiRequest<MutualFriends>(`/api/friends/mutual/${userId}${pageQuery(offset, limit)}${search ? `&search=${encodeURIComponent(search)}` : ''}`, init),
  getSuggestions: (offset = 0, limit = 20, init?: RequestInit) =>
    apiRequest<PagedResponse<FriendSuggestion>>(`/api/friends/suggestions${pageQuery(offset, limit)}`, init),
  sendRequest: (userId: string) =>
    apiRequest<FriendRequest>(`/api/friends/requests/${userId}`, { method: 'POST' }),
  acceptRequest: (requestId: string) =>
    apiRequest<Friend>(`/api/friends/requests/${requestId}/accept`, { method: 'POST' }),
  declineRequest: (requestId: string) =>
    apiRequest<void>(`/api/friends/requests/${requestId}/decline`, { method: 'POST' }),
  cancelRequest: (requestId: string) =>
    apiRequest<void>(`/api/friends/requests/${requestId}`, { method: 'DELETE' }),
  unfriend: (userId: string) =>
    apiRequest<void>(`/api/friends/${userId}`, { method: 'DELETE' }),
  getBlockedUsers: (offset = 0, limit = 100, init?: RequestInit) =>
    apiRequest<PagedResponse<BlockedUser>>(`/api/friends/blocks${pageQuery(offset, limit)}`, init),
  block: (userId: string) =>
    apiRequest<void>(`/api/friends/blocks/${userId}`, { method: 'POST' }),
  unblock: (userId: string) =>
    apiRequest<void>(`/api/friends/blocks/${userId}`, { method: 'DELETE' }),
}

export interface MutualFriends {
  count: number
  userIds: string[]
  offset: number
  limit: number
  profiles: ProfileSummary[]
}
