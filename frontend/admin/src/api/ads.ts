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
  contentVersion?: string
}

export interface SidebarBannerSettings {
  userId: string | null
  sponsorName: string
  altText: string
  mediaId: string
  targetUrl: string
  enabled: boolean
}

interface SidebarBanner extends SidebarBannerSettings {
  sourceProposalId: string | null
}

const basePath = '/api/admin/ads'

function proposalAction(id: string, action: string, contentVersion?: string) {
  const path = `${basePath}/proposals/${id}/${action}`
  return contentVersion ? `${path}?${new URLSearchParams({ contentVersion })}` : path
}

export const adminAdsApi = {
  getSidebar: async (init?: RequestInit) =>
    (await apiRequest<SidebarBanner | null | undefined>(`${basePath}/sidebar`, init)) ?? null,
  updateSidebar: (settings: SidebarBannerSettings) =>
    apiRequest<SidebarBanner>(`${basePath}/sidebar`, { method: 'PUT', body: JSON.stringify(settings) }),
  list: (status: AdProposalStatus | '', offset: number, init?: RequestInit) => {
    const query = new URLSearchParams({ offset: String(offset) })
    if (status) query.set('status', status)
    return apiRequest<PagedResponse<AdProposal>>(`${basePath}/proposals?${query}`, init)
  },
  getImage: (id: string, contentVersion?: string, init?: RequestInit) =>
    apiRequest<{ url: string }>(proposalAction(id, 'image', contentVersion), init),
  approve: (id: string, contentVersion?: string) =>
    apiRequest<AdProposal>(proposalAction(id, 'approve', contentVersion), { method: 'POST' }),
  reject: (id: string, reason: string, contentVersion?: string) =>
    apiRequest<AdProposal>(proposalAction(id, 'reject', contentVersion), { method: 'POST', body: JSON.stringify({ reason }) }),
  publish: (id: string, contentVersion?: string) =>
    apiRequest<SidebarBanner>(proposalAction(id, 'publish', contentVersion), { method: 'PUT' }),
}
