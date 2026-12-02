import { apiBaseUrl, apiRequest, getAccessToken } from './client'

export const maximumDisplayNameLength = 20

export interface UserProfile {
  userId: string
  username: string
  displayName: string
  bio: string | null
  avatarUrl: string | null
  coverUrl: string | null
  dateOfBirth: string | null
  currentCity: string | null
  createdAt: string
  followerCount: number
  followingCount: number
  isFollowing: boolean | null
  isFollowedBy: boolean | null
  friendshipState: string | null
  birthday?: { month: number; day: number } | null
  birthdayVisibility?: 'onlyme' | 'friends' | 'public' | null
  hometown?: string | null
  workplace?: string | null
  education?: string | null
  website?: string | null
}

export interface BirthdayFriend {
  userId: string
  username: string
  displayName: string
  avatarUrl: string | null
  month: number
  day: number
  friendshipState: string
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

let pendingCurrentProfile: { accessToken: string | null; request: Promise<UserProfile> } | null = null

function getCurrentProfile() {
  const accessToken = getAccessToken()
  if (pendingCurrentProfile?.accessToken === accessToken) return pendingCurrentProfile.request

  const request: Promise<UserProfile> = apiRequest<UserProfile>('/api/user-profiles/me').finally(() => {
    if (pendingCurrentProfile?.request === request) pendingCurrentProfile = null
  })
  pendingCurrentProfile = { accessToken, request }
  return request
}

export const usersApi = {
  getById: (userId: string, init?: RequestInit) => apiRequest<UserProfile>(`/api/user-profiles/${userId}`, init),
  search: (query = '', offset = 0, limit = 20) => {
    const params = new URLSearchParams({ offset: String(offset), limit: String(limit) })
    if (query.trim()) params.set('query', query.trim())

    return apiRequest<UserSearchResponse>(`/api/user-profiles/search?${params.toString()}`)
  },
  getCurrent: getCurrentProfile,
  updateCurrent: async (details: UpdateUserProfileDetails) => {
    const profile = await apiRequest<UserProfile>('/api/user-profiles/me', {
      method: 'PATCH',
      body: JSON.stringify(details),
    })
    pendingCurrentProfile = null
    return profile
  },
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

export interface UserSearchResponse {
  items: UserProfile[]
  offset: number
  limit: number
  total: number
}

export interface UpdateUserProfileDetails {
  displayName?: string | null
  bio?: string | null
  dateOfBirth?: string | null
  currentCity?: string | null
  avatarMediaId?: string | null
  coverMediaId?: string | null
  birthdayVisibility?: number | null
  hometown?: string | null
  workplace?: string | null
  education?: string | null
  website?: string | null
}

export function resolveProfileImageUrl(url: string) {
  return url.startsWith('/') ? `${apiBaseUrl}${url}` : url
}
