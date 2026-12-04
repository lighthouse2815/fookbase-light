import { apiRequest } from './client'

export interface PrivacySettings {
  defaultPostPrivacy: string
  friendRequestPolicy: string
  friendListVisibility: string
  followListVisibility: string
  birthdayVisibility: string
  updatedAtUtc: string
}
export const privacyApi = {
  get: (init?: RequestInit) => apiRequest<PrivacySettings>('/api/privacy', init),
  update: (settings: Partial<PrivacySettings>) => apiRequest<PrivacySettings>('/api/privacy', { method: 'PATCH', body: JSON.stringify(settings) }),
}
