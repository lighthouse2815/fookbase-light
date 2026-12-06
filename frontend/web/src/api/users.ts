import { apiBaseUrl, apiRequest, getAccessToken } from './client'
import type { PagedResponse } from './friends'

export const currentProfileQueryKey = (userId?: string) => ['current-profile', userId] as const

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
  requestId: string | null
  hometown?: string | null
  workplace?: string | null
  education?: string | null
  website?: string | null
}

export interface CurrentUserProfile extends UserProfile {
  dateOfBirth: string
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

let pendingCurrentProfile: { accessToken: string | null; request: Promise<CurrentUserProfile> } | null = null

function getCurrentProfile() {
  const accessToken = getAccessToken()
  if (pendingCurrentProfile?.accessToken === accessToken) return pendingCurrentProfile.request

  const request = apiRequest<CurrentUserProfile>('/api/user-profiles/me').finally(() => {
    if (pendingCurrentProfile?.request === request) pendingCurrentProfile = null
  })
  pendingCurrentProfile = { accessToken, request }
  return request
}

async function patchCurrentProfile(path: string, details: UpdateUserProfileDetails | { mediaId: string }) {
  const profile = await apiRequest<CurrentUserProfile>(path, {
    method: 'PATCH',
    body: JSON.stringify(details),
  })
  pendingCurrentProfile = null
  return profile
}

export const usersApi = {
  getById: (userId: string, init?: RequestInit) => apiRequest<UserProfile>(`/api/user-profiles/${userId}`, init),
  getCurrent: getCurrentProfile,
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
}

export const birthdaysApi = {
  getPage: (view: 'friends' | 'today' | 'upcoming', offset: number, limit: number, search: string, days: number, init?: RequestInit) => {
    const params = new URLSearchParams({ offset: String(offset), limit: String(limit) })
    if (view === 'upcoming') params.set('days', String(days))
    if (search) params.set('search', search)
    const path = view === 'friends' ? '/api/birthdays' : `/api/birthdays/${view}`
    return apiRequest<PagedResponse<BirthdayFriend>>(`${path}?${params}`, init)
  },
  getAll: (init?: RequestInit) => apiRequest<BirthdayFriend[]>('/api/birthdays', init),
  getToday: (init?: RequestInit) => apiRequest<BirthdayFriend[]>('/api/birthdays/today', init),
  getUpcoming: (days = 7, init?: RequestInit) => apiRequest<BirthdayFriend[]>(`/api/birthdays/upcoming?days=${days}`, init),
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
  return url.startsWith('/') ? `${apiBaseUrl}${url}` : url
}
