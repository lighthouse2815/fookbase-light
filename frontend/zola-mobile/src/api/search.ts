import { apiRequest } from './client'
import type { UserProfile } from './users'

type UserProfileSummary = Pick<UserProfile, 'userId' | 'displayName' | 'avatarUrl'> & {
  isFollowing: boolean
  friendshipState: string
}

export interface UserSearchResponse {
  items: UserProfileSummary[]
  offset: number
  limit: number
  total: number
}

export const searchApi = {
  profiles: (query = '', offset = 0, limit = 20) => {
    const params = new URLSearchParams({ offset: String(offset), limit: String(limit) })
    if (query.trim()) params.set('query', query.trim())

    return apiRequest<UserSearchResponse>(`/api/search/profiles?${params.toString()}`)
  },
}
