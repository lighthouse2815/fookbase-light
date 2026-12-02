import { apiRequest } from './client'

export type ReportReason = 'spam' | 'harassment' | 'hateSpeech' | 'nudity' | 'violence' | 'scam' | 'other'
export type ReportTargetType = 'user' | 'post' | 'page' | 'group'

export interface CreateReportDetails {
  reason: ReportReason
  details?: string
}

export interface ContentReport {
  id: string
  targetType: ReportTargetType
  targetId: string
  reason: string
  details: string | null
  status: string
  createdAtUtc: string
}

export const reportsApi = {
  create: (targetType: ReportTargetType, targetId: string, details: CreateReportDetails) =>
    apiRequest<ContentReport>(`/api/reports/${targetType}s/${targetId}`, {
      method: 'POST',
      body: JSON.stringify(details),
    }),
}
