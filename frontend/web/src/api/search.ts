import { apiRequest } from './client'
import type { UserProfile } from './users'
import type { Post } from './posts'

export type SearchType = 'all' | 'people' | 'groups' | 'pages' | 'posts' | 'reels' | 'events'

export interface SearchPerson {
  userId: string
  username: string
  displayName: string
  avatarUrl: string | null
  bio: string | null
  followerCount: number
  followingCount: number
  isFollowing: boolean | null
  isFollowedBy: boolean | null
  friendshipState: string | null
}

export interface SearchGroup {
  groupId: string
  name: string
  description: string | null
  privacy: 'public' | 'private'
  coverUrl: string | null
  memberCount: number
  viewerMembershipState: 'member' | 'pending' | null
}

export interface SearchPage {
  pageId: string
  name: string
  username: string
  category: string
  bio: string | null
  avatarUrl: string | null
  followerCount: number
  viewerIsFollowing: boolean
}

export interface SearchPost extends Pick<Post, 'authorUserId' | 'mediaIds' | 'commentCount' | 'reactionCounts' | 'containerType' | 'displayAuthor'> {
  postId: string
  snippet: string
  containerId: string
  createdAtUtc: string
  post?: Post
  groupName?: string | null
}

export interface SearchReel {
  reelId: string
  author: {
    userId: string
    username: string
    displayName: string
    avatarUrl: string | null
  }
  snippet: string
  media: {
    mediaId: string
    durationMs: number
    width: number
    height: number
    videoAccessPath: string
    posterAccessPath: string
  }
  commentCount: number
  reactionCount: number
  viewCount: number
  createdAtUtc: string
}

export interface SearchHashtag {
  tag: string
  displayName: string
}

export interface SearchEvent {
  eventId: string
  name: string
  hostType: string
  hostId: string
  hostName: string
  startsAtUtc: string
  locationType: string
  locationName: string | null
  coverUrl: string | null
  goingCount: number
  interestedCount: number
}

export interface GlobalSearchResponse {
  people: SearchPerson[]
  groups: SearchGroup[]
  pages: SearchPage[]
  posts: SearchPost[]
  reels: SearchReel[]
  nextCursor: string | null
  hashtags?: SearchHashtag[]
  events?: SearchEvent[]
}

export interface SearchSuggestions {
  people: SearchPerson[]
  groups: SearchGroup[]
  pages: SearchPage[]
}

export type UserProfileSummary = Pick<UserProfile, 'userId' | 'displayName' | 'avatarUrl'> & {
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
  search: (q: string, type: SearchType = 'all', cursor?: string, limit = 20, init?: RequestInit) => {
    const params = new URLSearchParams({ q: q.trim(), type, limit: String(limit) })
    if (cursor) params.set('cursor', cursor)
    return apiRequest<GlobalSearchResponse>('/api/search?' + params.toString(), init)
  },
  suggestions: (q: string, init?: RequestInit) =>
    apiRequest<SearchSuggestions>('/api/search/suggestions?' + new URLSearchParams({ q: q.trim(), limit: '5' }), init),
}
