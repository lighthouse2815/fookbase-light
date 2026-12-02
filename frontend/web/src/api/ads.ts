import { apiRequest } from './client'

interface AdBanner {
  sponsorName: string
  altText: string
  imageUrl: string
  targetUrl: string
}

export interface AdProposalDraft {
  sponsorName: string
  altText: string
  mediaId: string
  targetUrl: string
}

export interface AdProposal extends AdProposalDraft {
  id: string
  status: 'pending' | 'approved' | 'rejected'
  createdAtUtc: string
  rejectionReason: string | null
}

export interface AdProposalPage {
  items: AdProposal[]
  offset: number
  limit: number
  total: number
}

export const sidebarAdQueryKey = ['ads', 'sidebar']

export const adsApi = {
  getSidebar: async (init?: RequestInit) =>
    (await apiRequest<AdBanner | null | undefined>('/api/ads/sidebar', init)) ?? null,
  listMine: (offset: number, init?: RequestInit) =>
    apiRequest<AdProposalPage>(`/api/ads/proposals?offset=${offset}`, init),
  submitProposal: (draft: AdProposalDraft) =>
    apiRequest<AdProposal>('/api/ads/proposals', { method: 'POST', body: JSON.stringify(draft) }),
  updateProposal: (id: string, draft: AdProposalDraft) =>
    apiRequest<AdProposal>(`/api/ads/proposals/${id}`, { method: 'PUT', body: JSON.stringify(draft) }),
}
