import { apiRequest } from '../../api/client'

export type AdminAuditOutcome = 'succeeded' | 'failed' | 'pending'

export interface AdminAuditEntry {
  id: string
  actorUserId: string
  actorUsername: string | null
  operation: string
  method: string
  route: string
  targetType: string
  targetId: string | null
  statusCode: number | null
  requestId: string
  createdAtUtc: string
}

export const adminAuditApi = {
  list: (query: string, outcome: AdminAuditOutcome | '', cursor: string | undefined, signal: AbortSignal) => {
    const params = new URLSearchParams()
    if (query) params.set('query', query)
    if (outcome) params.set('outcome', outcome)
    if (cursor) params.set('cursor', cursor)
    return apiRequest<{ items: AdminAuditEntry[]; nextCursor: string | null }>(`/api/admin/audit-log?${params}`, { signal })
  },
}
