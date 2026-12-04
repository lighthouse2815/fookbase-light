import { apiBaseUrl, apiRequest, getAccessToken } from './client'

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

export interface CurrentUserProfile extends UserProfile {
  dateOfBirth: string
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
  getFollowers: (userId: string, cursor?: string, limit = 20, init?: RequestInit, search?: string) => {
    const query = new URLSearchParams({ limit: String(limit) })
    if (cursor) query.set('cursor', cursor)
    if (search) query.set('search', search)
    return apiRequest<CursorPageResponse<UserFollow>>(`/api/users/${userId}/followers?${query.toString()}`, init)
  },
  getFollowing: (userId: string, cursor?: string, limit = 20, init?: RequestInit, search?: string) => {
    const query = new URLSearchParams({ limit: String(limit) })
    if (cursor) query.set('cursor', cursor)
    if (search) query.set('search', search)
    return apiRequest<CursorPageResponse<UserFollow>>(`/api/users/${userId}/following?${query.toString()}`, init)
  },
}

export const birthdaysApi = {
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
