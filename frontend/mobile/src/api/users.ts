import { apiRequest } from './client'
import type { Friend, PagedResponse } from './friends'
import { getApiBaseUrl } from '../config/env'

export const maximumDisplayNameLength = 50

interface Birthday {
  month: number
  day: number
}

export interface UserProfile {
  userId: string
  displayName: string
  bio: string | null
  avatarUrl: string
  coverUrl: string
  dateOfBirth?: string | null
  currentCity: string | null
  createdAt: string
  followerCount: number
  followingCount: number
  isFollowing: boolean | null
  isFollowedBy: boolean | null
  friendshipState: string | null
  requestId: string | null
  hometown?: string | null
  workplace?: string | null
  education?: string | null
  website?: string | null
}

export interface BirthdayFriend {
  userId: string
  displayName: string
  avatarUrl: string | null
  birthday: Birthday
}

export interface UserFollow {
  userId: string
  displayName: string
  avatarUrl: string
  followedAtUtc: string
}

export type UserFriend = Friend

function patchCurrentProfile(path: string, details: UpdateUserProfileDetails | { mediaId: string }) {
  return apiRequest<UserProfile>(path, {
    method: 'PATCH',
    body: JSON.stringify(details),
  })
}

export const usersApi = {
  getById: (userId: string) => apiRequest<UserProfile>(`/api/user-profiles/${userId}`),
  getCurrent: () => apiRequest<UserProfile>('/api/user-profiles/me'),
  updateCurrent: (details: UpdateUserProfileDetails) => patchCurrentProfile('/api/user-profiles/me', details),
  updateAvatar: (mediaId: string) => patchCurrentProfile('/api/user-profiles/me/avatar', { mediaId }),
  updateCover: (mediaId: string) => patchCurrentProfile('/api/user-profiles/me/cover', { mediaId }),
  follow: (userId: string) =>
    apiRequest<void>(`/api/users/${userId}/follow`, { method: 'POST' }),
  unfollow: (userId: string) =>
    apiRequest<void>(`/api/users/${userId}/follow`, { method: 'DELETE' }),
  getFollowers: (userId: string, offset = 0, limit = 20, init?: RequestInit, search?: string) => {
    const query = new URLSearchParams({ offset: String(offset), limit: String(limit) })
    if (search) query.set('search', search)
    return apiRequest<PagedResponse<UserFollow>>(`/api/users/${userId}/followers?${query.toString()}`, init)
  },
  getFollowing: (userId: string, offset = 0, limit = 20, init?: RequestInit, search?: string) => {
    const query = new URLSearchParams({ offset: String(offset), limit: String(limit) })
    if (search) query.set('search', search)
    return apiRequest<PagedResponse<UserFollow>>(`/api/users/${userId}/following?${query.toString()}`, init)
  },
  getFriends: (userId: string, offset = 0, limit = 20, init?: RequestInit, search?: string) =>
    apiRequest<PagedResponse<UserFriend>>(
      `/api/users/${userId}/friends?offset=${offset}&limit=${limit}${search ? `&search=${encodeURIComponent(search)}` : ''}`, init,
    ),
}

export const birthdaysApi = {
  getToday: () => apiRequest<BirthdayFriend[]>('/api/birthdays/today'),
  getUpcoming: (days = 7) => apiRequest<BirthdayFriend[]>(`/api/birthdays/upcoming?days=${days}`),
}

export interface UpdateUserProfileDetails {
  displayName: string
  dateOfBirth: string
  bio?: string | null
  currentCity?: string | null
  hometown?: string | null
  workplace?: string | null
  education?: string | null
  website?: string | null
}

export function resolveProfileImageUrl(url: string) {
  return url.startsWith('/') ? `${getApiBaseUrl()}${url}` : url
}
