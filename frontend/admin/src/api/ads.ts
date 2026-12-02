import type { PagedResponse } from './admin'
import { apiRequest } from './client'

export type AdProposalStatus = 'pending' | 'approved' | 'rejected'

export interface AdProposal {
  id: string
  userId: string
  sponsorName: string
  altText: string
  targetUrl: string
  status: AdProposalStatus
  createdAtUtc: string
  reviewedAtUtc: string | null
  rejectionReason: string | null
}

interface SidebarBanner {
  sponsorName: string
  enabled: boolean
  sourceProposalId: string | null
}

const basePath = '/api/admin/ads'

export const adminAdsApi = {
  getSidebar: (init?: RequestInit) => apiRequest<SidebarBanner | undefined>(`${basePath}/sidebar`, init),
  list: (status: AdProposalStatus | '', offset: number, init?: RequestInit) => {
    const query = new URLSearchParams({ offset: String(offset) })
    if (status) query.set('status', status)
    return apiRequest<PagedResponse<AdProposal>>(`${basePath}/proposals?${query}`, init)
  },
  getImage: (id: string, init?: RequestInit) => apiRequest<{ url: string }>(`${basePath}/proposals/${id}/image`, init),
  approve: (id: string) => apiRequest<AdProposal>(`${basePath}/proposals/${id}/approve`, { method: 'POST' }),
  reject: (id: string, reason: string) => apiRequest<AdProposal>(`${basePath}/proposals/${id}/reject`, {
    method: 'POST', body: JSON.stringify({ reason }),
  }),
  publish: (id: string) => apiRequest<SidebarBanner>(`${basePath}/proposals/${id}/publish`, { method: 'PUT' }),
}
