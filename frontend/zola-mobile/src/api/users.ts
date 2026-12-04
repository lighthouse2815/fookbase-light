import { apiRequest } from './client'
import { getApiBaseUrl } from '../config/env'

export const maximumDisplayNameLength = 20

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

export interface CursorPageResponse<T> {
  items: T[]
  nextCursor: string | null
  total: number
}

export interface UserFollow {
  userId: string
  username: string
  displayName: string
  avatarUrl: string | null
  followedAtUtc: string
}

export const usersApi = {
  getById: (userId: string) => apiRequest<UserProfile>(`/api/user-profiles/${userId}`),
  getCurrent: () => apiRequest<UserProfile>('/api/user-profiles/me'),
  updateCurrent: (details: UpdateUserProfileDetails) =>
    apiRequest<UserProfile>('/api/user-profiles/me', {
      method: 'PATCH',
      body: JSON.stringify(details),
    }),
  follow: (userId: string) =>
    apiRequest<void>(`/api/users/${userId}/follow`, { method: 'POST' }),
  unfollow: (userId: string) =>
    apiRequest<void>(`/api/users/${userId}/follow`, { method: 'DELETE' }),
  getFollowers: (userId: string, cursor?: string, limit = 20) => {
    const query = new URLSearchParams({ limit: String(limit) })
    if (cursor) query.set('cursor', cursor)
    return apiRequest<CursorPageResponse<UserFollow>>(`/api/users/${userId}/followers?${query.toString()}`)
  },
  getFollowing: (userId: string, cursor?: string, limit = 20) => {
    const query = new URLSearchParams({ limit: String(limit) })
    if (cursor) query.set('cursor', cursor)
    return apiRequest<CursorPageResponse<UserFollow>>(`/api/users/${userId}/following?${query.toString()}`)
  },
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
