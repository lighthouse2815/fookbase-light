import { apiRequest } from './client'

export interface AuthenticatedUser {
  id: string
  email: string
  username: string
  emailConfirmed: boolean
  roles: string[]
}

export interface AuthenticationResponse {
  user: AuthenticatedUser
  accessToken: string
  accessTokenExpiresAt: string
  refreshToken?: string
  refreshTokenExpiresAt: string
}

export interface TwoFactorChallenge {
  twoFactorRequired: true
  challenge: string
  expiresAtUtc: string
}

export type LoginResponse = AuthenticationResponse | TwoFactorChallenge

export interface AuthSessionInfo {
  sessionId: string
  device: string | null
  createdAtUtc: string
  lastSeenAtUtc: string
  expiresAtUtc: string
  isCurrent: boolean
}

export interface SecurityState {
  hasPassword: boolean
  twoFactorEnabled: boolean
  recoveryCodesRemaining: number
}

export interface TwoFactorSetup {
  sharedKey: string
}

interface RecoveryCodes {
  recoveryCodes: string[]
}

const jsonBody = (value: unknown) => ({ body: JSON.stringify(value) })

export const authApi = {
  login: (identifier: string, password: string) => apiRequest<LoginResponse>('/api/auth/login', {
    method: 'POST',
    ...jsonBody({ identifier, password }),
  }),
  verifyTwoFactor: (challenge: string, code: string) => apiRequest<AuthenticationResponse>('/api/auth/2fa/verify', {
    method: 'POST', ...jsonBody({ challenge, code }),
  }),
  refresh: (refreshToken?: string) => apiRequest<AuthenticationResponse>('/api/auth/refresh', {
    method: 'POST',
    ...jsonBody(refreshToken ? { refreshToken } : {}),
  }),
  logout: (refreshToken?: string) => apiRequest<void>('/api/auth/logout', {
    method: 'POST',
    ...jsonBody(refreshToken ? { refreshToken } : {}),
  }),
  getCurrentUser: () => apiRequest<AuthenticatedUser>('/api/auth/me'),
  getSecurity: (signal: AbortSignal) => apiRequest<SecurityState>('/api/auth/security', { signal }),
  getSessions: (signal: AbortSignal) => apiRequest<AuthSessionInfo[]>('/api/auth/sessions', { signal }),
  revokeSession: (id: string) => apiRequest<void>(`/api/auth/sessions/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  revokeOtherSessions: () => apiRequest<void>('/api/auth/sessions/revoke-others', { method: 'POST' }),
  changePassword: (currentPassword: string, newPassword: string, confirmPassword: string) =>
    apiRequest<AuthenticationResponse>('/api/auth/password/change', {
      method: 'POST', ...jsonBody({ currentPassword, newPassword, confirmPassword }),
    }),
  setupTwoFactor: () => apiRequest<TwoFactorSetup>('/api/auth/2fa/setup', { method: 'POST' }),
  enableTwoFactor: (code: string) => apiRequest<RecoveryCodes>('/api/auth/2fa/enable', {
    method: 'POST', ...jsonBody({ code }),
  }),
  regenerateRecoveryCodes: () => apiRequest<RecoveryCodes>('/api/auth/2fa/recovery-codes/regenerate', { method: 'POST' }),
  disableTwoFactor: (currentPassword: string) => apiRequest<void>('/api/auth/2fa/disable', {
    method: 'POST', ...jsonBody({ currentPassword }),
  }),
}
