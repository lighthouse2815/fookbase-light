import { apiRequest } from './client'

interface AdBanner {
  sponsorName: string
  altText: string
  imageUrl: string
  targetUrl: string
}

interface AdProposalDraft {
  sponsorName: string
  altText: string
  mediaId: string
  targetUrl: string
}

interface AdProposal extends AdProposalDraft {
  id: string
  status: 'pending' | 'approved' | 'rejected'
  createdAtUtc: string
  rejectionReason: string | null
}

interface AdProposalPage {
  items: AdProposal[]
  offset: number
  total: number
}

export const adsApi = {
  banner: async (signal?: AbortSignal) =>
    (await apiRequest<AdBanner | null | undefined>('/api/ads/sidebar', { signal })) ?? null,
  proposals: (offset: number, signal?: AbortSignal) =>
    apiRequest<AdProposalPage>(`/api/ads/proposals?offset=${offset}`, { signal }),
  submit: (draft: AdProposalDraft) =>
    apiRequest<AdProposal>('/api/ads/proposals', { method: 'POST', body: JSON.stringify(draft) }),
}
