import { apiRequest } from './client'

export interface AdminDashboard {
  totalUsers: number
  activeUsers: number
  activePosts: number
  pendingReports: number
  activity: { date: string; newUsers: number; newPosts: number; newReports: number }[]
  reportStatuses: { status: ReportStatus; count: number }[]
}

export interface AdminUser {
  id: string
  email: string
  username: string
  avatarUrl: string | null
  isActive: boolean
  createdAt: string
  roles: string[]
  warningCount: number
  suspendedUntilUtc: string | null
  moderationDisabledAtUtc: string | null
}

export interface AdminUserProfile {
  displayName: string
  avatarUrl: string
  bio: string | null
  currentCity: string | null
  hometown: string | null
  workplace: string | null
  education: string | null
  website: string | null
}

export type ReportStatus = 'pending' | 'reviewed' | 'resolved' | 'dismissed'
export type CommunityKind = 'page' | 'group'
export type ReportTargetType = 'user' | 'post' | CommunityKind

export interface AdminCommunity {
  id: string
  name: string
  username: string | null
  avatarUrl: string | null
  ownerUserId: string | null
  ownerUsername: string | null
  audienceCount: number
  isPublic: boolean
  moderationRestrictedAtUtc: string | null
}

export interface HashtagCount {
  tag: string
  displayName: string
  postCount: number
}

export interface ModerationAction {
  id: string
  moderatorUserId: string
  reportId: string | null
  subjectUserId: string
  targetType: ReportTargetType
  targetId: string
  actionType: string
  reason: string
  internalNote: string | null
  createdAtUtc: string
  expiresAtUtc: string | null
}

interface ModerationHistoryPage {
  items: ModerationAction[]
  nextCursor: string | null
}

export interface UserModerationState {
  userId: string
  warningCount: number
  suspendedUntilUtc: string | null
  disabledAtUtc: string | null
  updatedAtUtc: string
}

export interface ReportDetail extends ModerationReport {
  resolvedAtUtc: string | null
  targetPreview: string | null
  subjectUserId: string | null
  recentActions: ModerationAction[]
  reportCount: number
  postMedia?: { mediaId: string; url: string; mediaType: 'image' | 'video' }[]
}

export interface ModerationReport {
  id: string
  reporterUserId: string
  targetType: ReportTargetType
  targetId: string
  reason: string
  details: string | null
  status: ReportStatus
  createdAtUtc: string
}

export interface PagedResponse<T> {
  items: T[]
  offset: number
  limit: number
  total: number
}

interface ModerationQueuePage {
  items: ModerationReport[]
  nextCursor: string | null
}

const jsonBody = (value: unknown) => ({ body: JSON.stringify(value) })

export const adminApi = {
  getDashboard: () => apiRequest<AdminDashboard>('/api/admin/dashboard'),
  getTopHashtags: (days: number, signal: AbortSignal) =>
    apiRequest<HashtagCount[]>(`/api/admin/hashtags?days=${days}`, { signal }),
  getCommunities: (kind: CommunityKind, query: string, offset: number, signal: AbortSignal) => {
    const params = new URLSearchParams({ offset: String(offset) })
    if (query) params.set('query', query)
    return apiRequest<PagedResponse<AdminCommunity>>(`/api/admin/communities/${kind}?${params}`, { signal })
  },
  getCommunityHistory: (kind: CommunityKind, id: string, cursor?: string, signal?: AbortSignal) => {
    const params = cursor ? `?cursor=${encodeURIComponent(cursor)}` : ''
    return apiRequest<ModerationHistoryPage>(
      `/api/admin/communities/${kind}/${id}/history${params}`, { signal },
    )
  },
  setCommunityRestriction: (kind: CommunityKind, id: string, restricted: boolean, reason: string) =>
    apiRequest<ModerationAction>(`/api/admin/communities/${kind}/${id}/restriction`, {
      method: 'PATCH', ...jsonBody({ restricted, reason }),
    }),
  getUsers: (query = '', offset = 0, limit = 20) => {
    const params = new URLSearchParams({ offset: String(offset), limit: String(limit) })
    if (query.trim()) params.set('query', query.trim())
    return apiRequest<PagedResponse<AdminUser>>(`/api/admin/users?${params.toString()}`)
  },
  updateUserStatus: (userId: string, isActive: boolean) =>
    apiRequest<AdminUser>(`/api/admin/users/${userId}/status`, { method: 'PATCH', ...jsonBody({ isActive }) }),
  getUserProfile: (userId: string, signal: AbortSignal) =>
    apiRequest<AdminUserProfile>(`/api/user-profiles/${encodeURIComponent(userId)}`, { signal }),
  getUserHistory: (userId: string, cursor?: string, signal?: AbortSignal) => {
    const params = cursor ? `?cursor=${encodeURIComponent(cursor)}` : ''
    return apiRequest<ModerationHistoryPage>(`/api/admin/users/${encodeURIComponent(userId)}/moderation-history${params}`, { signal })
  },
  getReports: (status?: ReportStatus, offset = 0, limit = 20, signal?: AbortSignal) => {
    const params = new URLSearchParams({ offset: String(offset), limit: String(limit) })
    if (status) params.set('status', status)
    return apiRequest<PagedResponse<ModerationReport>>(`/api/admin/reports?${params}`, { signal })
  },
  getReportQueue: (targetType: ReportTargetType, status?: ReportStatus, cursor?: string, signal?: AbortSignal) => {
    const params = new URLSearchParams({ targetType })
    if (status) params.set('status', status)
    if (cursor) params.set('cursor', cursor)
    return apiRequest<ModerationQueuePage>(`/api/admin/reports?${params}`, { signal })
  },
  getReport: (reportId: string, signal?: AbortSignal) => apiRequest<ReportDetail>(`/api/admin/reports/${reportId}`, { signal }),
  updateReportStatus: (reportId: string, status: Exclude<ReportStatus, 'pending'>) =>
    apiRequest<ModerationReport>(`/api/admin/reports/${reportId}/status`, { method: 'PATCH', ...jsonBody({ status }) }),
  deletePost: (postId: string) => apiRequest<void>(`/api/admin/posts/${postId}`, { method: 'DELETE' }),
  restrictReportedCommunity: (reportId: string, reason: string) =>
    apiRequest<ModerationAction>(`/api/admin/reports/${reportId}/restrict-community`, {
      method: 'POST', ...jsonBody({ reason }),
    }),
  dismissReport: (reportId: string, reason?: string) => apiRequest<ModerationAction>(`/api/admin/reports/${reportId}/dismiss`, {
    method: 'POST', ...jsonBody({ reason }),
  }),
  removeReportedContent: (reportId: string, reason?: string) => apiRequest<ModerationAction>(`/api/admin/reports/${reportId}/remove-content`, {
    method: 'POST', ...jsonBody({ reason }),
  }),
  warnReportedUser: (reportId: string, reason?: string) => apiRequest<ModerationAction>(`/api/admin/reports/${reportId}/warn-user`, {
    method: 'POST', ...jsonBody({ reason }),
  }),
  suspendReportedUser: (reportId: string, durationHours: number, reason?: string) => apiRequest<ModerationAction>(`/api/admin/reports/${reportId}/suspend-user`, {
    method: 'POST', ...jsonBody({ reason, durationHours }),
  }),
  getModerationState: (userId: string) => apiRequest<UserModerationState>(`/api/admin/users/${userId}/moderation-state`),
  warnUser: (userId: string, reason?: string) => apiRequest<ModerationAction>(`/api/admin/users/${userId}/warn`, { method: 'POST', ...jsonBody({ reason }) }),
  suspendUser: (userId: string, durationHours: number, reason?: string) => apiRequest<ModerationAction>(`/api/admin/users/${userId}/suspend`, { method: 'POST', ...jsonBody({ reason, durationHours }) }),
  unsuspendUser: (userId: string) => apiRequest<ModerationAction>(`/api/admin/users/${userId}/unsuspend`, { method: 'POST', ...jsonBody({}) }),
  disableUser: (userId: string, reason?: string) => apiRequest<ModerationAction>(`/api/admin/users/${userId}/disable`, { method: 'POST', ...jsonBody({ reason }) }),
  enableUser: (userId: string) => apiRequest<ModerationAction>(`/api/admin/users/${userId}/enable`, { method: 'POST', ...jsonBody({}) }),
}
